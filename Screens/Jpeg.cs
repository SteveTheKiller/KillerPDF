namespace KillerPDF.Screens
{
    /// <summary>A baseline JPEG writer for gray and color samples, so pictures shrink the same way on every
    /// system: Android writes only color JPEGs, and Linux has no writer the app can count on. It uses the
    /// tables the JPEG standard gives (Annex K), every component at full size.</summary>
    internal static class Jpeg
    {
        /// <summary>Tightly packed gray (one byte a pixel) or red, green, blue samples as a JPEG. Quality runs
        /// from 1 to 100 as the IJG library scales it.</summary>
        internal static byte[] Encode(ReadOnlySpan<byte> samples, int width, int height, int components, int quality)
        {
            if (components is not (1 or 3)) throw new ArgumentOutOfRangeException(nameof(components));
            if (width <= 0 || height <= 0 || width > 65535 || height > 65535) throw new ArgumentOutOfRangeException(nameof(width));
            if (samples.Length < width * height * components) throw new ArgumentException("Too few samples.", nameof(samples));
            var luma = Scaled(LumaTable, quality);
            var chroma = Scaled(ChromaTable, quality);
            using var output = new MemoryStream();
            var bits = new Bits(output);
            Header(output, width, height, components, luma, chroma);

            float[] y = new float[64], cb = new float[64], cr = new float[64];
            int lastY = 0, lastCb = 0, lastCr = 0;
            for (int top = 0; top < height; top += 8)
                for (int left = 0; left < width; left += 8)
                {
                    // The block, its edge repeated where the picture stops short of it, less 128.
                    for (int row = 0; row < 8; row++)
                    {
                        int sy = Math.Min(top + row, height - 1);
                        for (int col = 0; col < 8; col++)
                        {
                            int sx = Math.Min(left + col, width - 1), at = (sy * width + sx) * components, i = row * 8 + col;
                            if (components == 1) { y[i] = samples[at] - 128f; continue; }
                            float r = samples[at], g = samples[at + 1], b = samples[at + 2];
                            y[i] = 0.299f * r + 0.587f * g + 0.114f * b - 128f;
                            cb[i] = -0.168736f * r - 0.331264f * g + 0.5f * b;
                            cr[i] = 0.5f * r - 0.418688f * g - 0.081312f * b;
                        }
                    }
                    lastY = Block(bits, y, luma, lastY, DcLuma, AcLuma);
                    if (components == 3)
                    {
                        lastCb = Block(bits, cb, chroma, lastCb, DcChroma, AcChroma);
                        lastCr = Block(bits, cr, chroma, lastCr, DcChroma, AcChroma);
                    }
                }
            bits.Flush();
            output.Write([0xFF, 0xD9]);
            return output.ToArray();
        }

        /// <summary>Blue, green, red and alpha pixels, as the screens keep them, as a color JPEG.</summary>
        internal static byte[] FromBgra(byte[] bgra, int width, int height, int quality = 85)
        {
            var rgb = new byte[width * height * 3];
            for (int i = 0, j = 0; j < rgb.Length; i += 4, j += 3) (rgb[j], rgb[j + 1], rgb[j + 2]) = (bgra[i + 2], bgra[i + 1], bgra[i]);
            return Encode(rgb, width, height, 3, quality);
        }

        // ---- One block ----

        // Transformed, divided by its table, and written in zigzag order. Returns its first value, which the
        // next block of the same component is written as a difference from.
        private static int Block(Bits bits, float[] block, int[] table, int last, Code[] dc, Code[] ac)
        {
            Span<float> across = stackalloc float[64];
            Span<int> values = stackalloc int[64];
            for (int row = 0; row < 8; row++)
                for (int u = 0; u < 8; u++)
                {
                    float sum = 0;
                    for (int x = 0; x < 8; x++) sum += Cosines[u * 8 + x] * block[row * 8 + x];
                    across[row * 8 + u] = sum;
                }
            for (int v = 0; v < 8; v++)
                for (int u = 0; u < 8; u++)
                {
                    float sum = 0;
                    for (int row = 0; row < 8; row++) sum += Cosines[v * 8 + row] * across[row * 8 + u];
                    values[v * 8 + u] = (int)MathF.Round(sum / table[v * 8 + u]);
                }

            int first = values[0], difference = first - last;
            int size = Size(difference);
            bits.Write(dc[size]);
            if (size > 0) bits.Write(Amplitude(difference, size), size);
            int zeros = 0;
            for (int k = 1; k < 64; k++)
            {
                int value = values[Zigzag[k]];
                if (value == 0) { zeros++; continue; }
                for (; zeros > 15; zeros -= 16) bits.Write(ac[0xF0]);
                size = Size(value);
                bits.Write(ac[(zeros << 4) | size]);
                bits.Write(Amplitude(value, size), size);
                zeros = 0;
            }
            if (zeros > 0) bits.Write(ac[0x00]);
            return first;
        }

        private static int Size(int value)
        {
            int size = 0;
            for (value = Math.Abs(value); value > 0; value >>= 1) size++;
            return size;
        }

        // A negative value is written as its one's complement in as many bits as its size.
        private static int Amplitude(int value, int size) => value >= 0 ? value : value + (1 << size) - 1;

        // ---- The file around the blocks ----

        private static void Header(MemoryStream output, int width, int height, int components, int[] luma, int[] chroma)
        {
            output.Write([0xFF, 0xD8]);
            // JFIF, no density given.
            output.Write([0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
            Tables(output, 0, luma);
            if (components == 3) Tables(output, 1, chroma);
            int frame = 8 + components * 3;
            output.Write([0xFF, 0xC0, (byte)(frame >> 8), (byte)frame, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)components]);
            for (int c = 0; c < components; c++) output.Write([(byte)(c + 1), 0x11, (byte)(c == 0 ? 0 : 1)]);
            Huffman(output, 0x00, DcLumaBits, DcValues);
            Huffman(output, 0x10, AcLumaBits, AcLumaValues);
            if (components == 3)
            {
                Huffman(output, 0x01, DcChromaBits, DcValues);
                Huffman(output, 0x11, AcChromaBits, AcChromaValues);
            }
            int scan = 6 + components * 2;
            output.Write([0xFF, 0xDA, (byte)(scan >> 8), (byte)scan, (byte)components]);
            for (int c = 0; c < components; c++) output.Write([(byte)(c + 1), (byte)(c == 0 ? 0x00 : 0x11)]);
            output.Write([0, 63, 0]);
        }

        private static void Tables(MemoryStream output, int id, int[] table)
        {
            output.Write([0xFF, 0xDB, 0, 67, (byte)id]);
            for (int k = 0; k < 64; k++) output.WriteByte((byte)table[Zigzag[k]]);
        }

        private static void Huffman(MemoryStream output, int id, byte[] counts, byte[] values)
        {
            int length = 3 + 16 + values.Length;
            output.Write([0xFF, 0xC4, (byte)(length >> 8), (byte)length, (byte)id]);
            output.Write(counts);
            output.Write(values);
        }

        private static int[] Scaled(byte[] standard, int quality)
        {
            quality = Math.Clamp(quality, 1, 100);
            int scale = quality < 50 ? 5000 / quality : 200 - quality * 2;
            return [.. standard.Select(q => Math.Clamp((q * scale + 50) / 100, 1, 255))];
        }

        // Writes codes most significant bit first, with a zero after every 0xFF byte as the standard asks.
        private sealed class Bits(Stream output)
        {
            private int _buffer, _count;

            internal void Write(Code code) => Write(code.Bits, code.Length);

            internal void Write(int value, int length)
            {
                for (int bit = length - 1; bit >= 0; bit--)
                {
                    _buffer = (_buffer << 1) | ((value >> bit) & 1);
                    if (++_count < 8) continue;
                    Put();
                }
            }

            private void Put()
            {
                output.WriteByte((byte)_buffer);
                if (_buffer == 0xFF) output.WriteByte(0);
                (_buffer, _count) = (0, 0);
            }

            // The last byte is filled out with ones.
            internal void Flush()
            {
                if (_count == 0) return;
                _buffer = (_buffer << (8 - _count)) | ((1 << (8 - _count)) - 1);
                Put();
            }
        }

        private readonly record struct Code(int Bits, int Length);

        // The codes a table of counts by length and the values in that order gives.
        private static Code[] Codes(byte[] counts, byte[] values)
        {
            var codes = new Code[256];
            int code = 0, next = 0;
            for (int length = 1; length <= 16; length++)
            {
                for (int i = 0; i < counts[length - 1]; i++) codes[values[next++]] = new(code++, length);
                code <<= 1;
            }
            return codes;
        }

        // ---- The standard's tables ----

        private static readonly float[] Cosines = MakeCosines();

        private static float[] MakeCosines()
        {
            var table = new float[64];
            for (int u = 0; u < 8; u++)
                for (int x = 0; x < 8; x++)
                    table[u * 8 + x] = (float)((u == 0 ? Math.Sqrt(0.5) : 1) / 2 * Math.Cos((2 * x + 1) * u * Math.PI / 16));
            return table;
        }

        private static readonly int[] Zigzag =
        [
            0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
            35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
        ];

        private static readonly byte[] LumaTable =
        [
            16, 11, 10, 16, 24, 40, 51, 61, 12, 12, 14, 19, 26, 58, 60, 55, 14, 13, 16, 24, 40, 57, 69, 56, 14, 17, 22, 29, 51, 87, 80, 62,
            18, 22, 37, 56, 68, 109, 103, 77, 24, 35, 55, 64, 81, 104, 113, 92, 49, 64, 78, 87, 103, 121, 120, 101, 72, 92, 95, 98, 112, 100, 103, 99,
        ];

        private static readonly byte[] ChromaTable =
        [
            17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99, 99, 99,
            99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99,
        ];

        private static readonly byte[] DcLumaBits = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0];
        private static readonly byte[] DcChromaBits = [0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0];
        private static readonly byte[] DcValues = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

        private static readonly byte[] AcLumaBits = [0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7d];
        private static readonly byte[] AcLumaValues =
        [
            0x01, 0x02, 0x03, 0x00, 0x04, 0x11, 0x05, 0x12, 0x21, 0x31, 0x41, 0x06, 0x13, 0x51, 0x61, 0x07,
            0x22, 0x71, 0x14, 0x32, 0x81, 0x91, 0xa1, 0x08, 0x23, 0x42, 0xb1, 0xc1, 0x15, 0x52, 0xd1, 0xf0,
            0x24, 0x33, 0x62, 0x72, 0x82, 0x09, 0x0a, 0x16, 0x17, 0x18, 0x19, 0x1a, 0x25, 0x26, 0x27, 0x28,
            0x29, 0x2a, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3a, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49,
            0x4a, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5a, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69,
            0x6a, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7a, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89,
            0x8a, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9a, 0xa2, 0xa3, 0xa4, 0xa5, 0xa6, 0xa7,
            0xa8, 0xa9, 0xaa, 0xb2, 0xb3, 0xb4, 0xb5, 0xb6, 0xb7, 0xb8, 0xb9, 0xba, 0xc2, 0xc3, 0xc4, 0xc5,
            0xc6, 0xc7, 0xc8, 0xc9, 0xca, 0xd2, 0xd3, 0xd4, 0xd5, 0xd6, 0xd7, 0xd8, 0xd9, 0xda, 0xe1, 0xe2,
            0xe3, 0xe4, 0xe5, 0xe6, 0xe7, 0xe8, 0xe9, 0xea, 0xf1, 0xf2, 0xf3, 0xf4, 0xf5, 0xf6, 0xf7, 0xf8,
            0xf9, 0xfa,
        ];

        private static readonly byte[] AcChromaBits = [0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 0x77];
        private static readonly byte[] AcChromaValues =
        [
            0x00, 0x01, 0x02, 0x03, 0x11, 0x04, 0x05, 0x21, 0x31, 0x06, 0x12, 0x41, 0x51, 0x07, 0x61, 0x71,
            0x13, 0x22, 0x32, 0x81, 0x08, 0x14, 0x42, 0x91, 0xa1, 0xb1, 0xc1, 0x09, 0x23, 0x33, 0x52, 0xf0,
            0x15, 0x62, 0x72, 0xd1, 0x0a, 0x16, 0x24, 0x34, 0xe1, 0x25, 0xf1, 0x17, 0x18, 0x19, 0x1a, 0x26,
            0x27, 0x28, 0x29, 0x2a, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3a, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48,
            0x49, 0x4a, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5a, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68,
            0x69, 0x6a, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7a, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87,
            0x88, 0x89, 0x8a, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9a, 0xa2, 0xa3, 0xa4, 0xa5,
            0xa6, 0xa7, 0xa8, 0xa9, 0xaa, 0xb2, 0xb3, 0xb4, 0xb5, 0xb6, 0xb7, 0xb8, 0xb9, 0xba, 0xc2, 0xc3,
            0xc4, 0xc5, 0xc6, 0xc7, 0xc8, 0xc9, 0xca, 0xd2, 0xd3, 0xd4, 0xd5, 0xd6, 0xd7, 0xd8, 0xd9, 0xda,
            0xe2, 0xe3, 0xe4, 0xe5, 0xe6, 0xe7, 0xe8, 0xe9, 0xea, 0xf2, 0xf3, 0xf4, 0xf5, 0xf6, 0xf7, 0xf8,
            0xf9, 0xfa,
        ];

        private static readonly Code[] DcLuma = Codes(DcLumaBits, DcValues), DcChroma = Codes(DcChromaBits, DcValues);
        private static readonly Code[] AcLuma = Codes(AcLumaBits, AcLumaValues), AcChroma = Codes(AcChromaBits, AcChromaValues);
    }
}
