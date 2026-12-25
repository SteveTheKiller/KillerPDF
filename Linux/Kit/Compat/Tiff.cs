// Reads TIFF, the format of scanners and print shops, which Skia doesn't know and Windows' own decoder does.
using System.Buffers.Binary;
using System.IO.Compression;
using SkiaSharp;

namespace KillerFamily.Compat;

/// <summary>
/// The first picture of a TIFF file. It takes gray, palette, RGB and CMYK of 1 to 16 bits, in strips or tiles, stored plain or packed
/// with PackBits, LZW, Deflate, JPEG or one of the fax codings. A file can claim anything, so every size and place it names is held
/// against what is there, and one that can't be read gives null. A picture that was cut short shows as far as it goes.
/// </summary>
internal sealed class TiffReader
{
    /// <summary>The pixels as blue, green, red and alpha, not premultiplied, whether all of them are solid, and the file's color profile.</summary>
    internal sealed record Pixels(int Width, int Height, byte[] Bgra, bool Solid, byte[]? Profile);

    private const long MostPixels = 100_000_000;
    private readonly byte[] _file;
    private readonly bool _little;
    private readonly Dictionary<int, (int Type, int Count, int At)> _tags = [];

    internal static bool Is(ReadOnlySpan<byte> file) => file.Length > 8 && (file.StartsWith("II*\0"u8) || file.StartsWith("MM\0*"u8));

    /// <summary>The size the file states, or zeros when it states none.</summary>
    internal static (int Width, int Height) Size(byte[] file)
    {
        try { var read = new TiffReader(file); return (read.Number(256, 0), read.Number(257, 0)); }
        catch (Exception error) when (IsBroken(error)) { return (0, 0); }
    }

    /// <summary>Which way up the picture is stored, numbered as Exif does: 1 is upright.</summary>
    internal static int Way(byte[] file)
    {
        try { return new TiffReader(file).Number(274, 1); }
        catch (Exception error) when (IsBroken(error)) { return 1; }
    }

    internal static Pixels? Read(byte[] file)
    {
        try { return new TiffReader(file).Read(); }
        catch (Exception error) when (IsBroken(error)) { return null; }
    }

    // What a broken file makes go wrong, and what a sound one can hold that isn't read here.
    private static bool IsBroken(Exception error) =>
        error is IndexOutOfRangeException or ArgumentException or InvalidDataException or OverflowException or IOException or NotSupportedException;

    private TiffReader(byte[] file)
    {
        _file = file;
        _little = file[0] == 'I';
        long at = U32(4);
        int count = U16(at);
        for (int i = 0; i < count && at + 14 + i * 12L <= file.Length; i++)
        {
            long entry = at + 2 + i * 12L, values = U32(entry + 4);
            int type = U16(entry + 2);
            long bytes = values * Bytes(type), from = bytes <= 4 ? entry + 8 : U32(entry + 8);
            if (bytes > 0 && from + bytes <= file.Length) _tags[U16(entry)] = (type, (int)values, (int)from);
        }
    }

    // Fractions and the like say nothing the pixels need.
    private static int Bytes(int type) => type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 => 4, _ => 0 };
    private int U16(long at) => _little ? BinaryPrimitives.ReadUInt16LittleEndian(_file.AsSpan(checked((int)at))) : BinaryPrimitives.ReadUInt16BigEndian(_file.AsSpan(checked((int)at)));
    private long U32(long at) => _little ? BinaryPrimitives.ReadUInt32LittleEndian(_file.AsSpan(checked((int)at))) : BinaryPrimitives.ReadUInt32BigEndian(_file.AsSpan(checked((int)at)));
    private long[] Numbers(int tag)
    {
        if (!_tags.TryGetValue(tag, out var e)) return [];
        var values = new long[e.Count];
        int size = Bytes(e.Type);
        for (int i = 0; i < values.Length; i++) values[i] = size == 1 ? _file[e.At + i] : size == 2 ? U16(e.At + i * 2L) : U32(e.At + i * 4L);
        return values;
    }
    private int Number(int tag, int without) => Numbers(tag) is [var first, ..] ? checked((int)first) : without;

    private Pixels Read()
    {
        int width = Number(256, 0), height = Number(257, 0), samples = Number(277, 1), bits = Number(258, 1), packing = Number(259, 1), kind = Number(262, 0);
        if (width < 1 || height < 1 || (long)width * height > MostPixels) throw new InvalidDataException();
        if (bits is not (1 or 2 or 4 or 8 or 16) || samples is < 1 or > 5 || Array.Exists(Numbers(258), b => b != bits) || Array.Exists(Numbers(339), f => f is not (1 or 4)))
            throw new NotSupportedException();   // more than CMYK and alpha, colors of different depths, and numbers with a sign or a fraction
        bool tiled = _tags.ContainsKey(322), apart = samples > 1 && Number(284, 1) == 2;   // apart: a plane for each color
        // A strip of 4294967295 rows is a scanner's way to say that the whole picture is one.
        int across = tiled ? Number(322, 0) : width, down = tiled ? Number(323, 0) : Numbers(278) is [> 0 and var rowsEach, ..] ? (int)Math.Min(height, rowsEach) : height;
        if (across < 1 || down < 1 || (long)across * down > MostPixels) throw new InvalidDataException();
        int inRow = (int)((width + (long)across - 1) / across), blocks = checked(inRow * (int)((height + (long)down - 1) / down)), planes = apart ? samples : 1;
        long[] starts = Numbers(tiled ? 324 : 273), lengths = Numbers(tiled ? 325 : 279);
        if (lengths.Length == 0 && starts.Length == 1) lengths = [_file.Length];
        if (starts.Length == 0 || lengths.Length < starts.Length || apart && starts.Length < (long)blocks * planes) throw new InvalidDataException();

        bool jpeg = packing == 7, solid = true;
        var colors = jpeg ? null : new Colors(kind, bits, samples, Numbers(320), Number(338, 0));
        if (jpeg && (apart || bits != 8 || kind is not (0 or 1 or 2 or 6))) throw new NotSupportedException();
        int each = apart ? 1 : samples, stride = (int)Math.Min(int.MaxValue, checked((long)across * each * bits + 7) / 8);
        var plain = new byte[jpeg ? 0 : checked(stride * down)];
        var line = new int[jpeg ? 0 : checked(across * samples)];
        // The planes of a block are read one after the other, so all but the last wait here.
        var waiting = apart ? new byte[checked(plain.Length * planes)] : plain;
        var bgra = new byte[width * height * 4];
        bool any = false;
        for (int block = 0; block < Math.Min(blocks, starts.Length / planes); block++)
        {
            int left = block % inRow * across, top = block / inRow * down, rows = Math.Min(down, height - top), columns = Math.Min(across, width - left);
            if (jpeg) { any |= Jpeg(Part(starts[block], lengths[block]), kind == 2, across, down, bgra.AsSpan((top * width + left) * 4), width * 4, columns, rows); continue; }
            for (int plane = 0; plane < planes; plane++)
            {
                var room = waiting.AsSpan(plane * plain.Length, plain.Length);
                room.Clear();
                any |= Unpack(Part(starts[block + plane * blocks], lengths[block + plane * blocks]), packing, room[..(stride * (tiled ? down : rows))], across, stride, bits * each) > 0;
                if (Number(317, 1) is var predictor and not 1) Unpredict(room, predictor, stride, each, bits);
            }
            for (int y = 0; y < rows; y++)
            {
                for (int plane = 0; plane < planes; plane++)
                    Levels(waiting.AsSpan(plane * plain.Length + y * stride, stride), bits, kind == 3, line, plane, planes);
                solid &= colors!.Write(line, bgra.AsSpan(((top + y) * width + left) * 4, columns * 4));
            }
        }
        if (!any) throw new InvalidDataException();
        byte[]? profile = kind is 2 or 6 && _tags.TryGetValue(34675, out var icc) && Bytes(icc.Type) == 1 ? _file.AsSpan(icc.At, icc.Count).ToArray() : null;
        return new(width, height, bgra, solid, profile);
    }

    /// <summary>A block's bytes, or as many of them as the file has.</summary>
    private ReadOnlySpan<byte> Part(long start, long length) => start >= _file.Length ? default : _file.AsSpan((int)start, (int)Math.Min(length, _file.Length - start));

    /// <summary>One row's samples as numbers: whole ones when they point into a palette, and otherwise from 0 to 255.</summary>
    private void Levels(ReadOnlySpan<byte> row, int bits, bool whole, int[] line, int from, int step)
    {
        int most = (1 << bits) - 1;
        for (int i = 0, to = from; to < line.Length; i++, to += step)
        {
            int value = bits switch
            {
                8 => row[i],
                16 => _little ? row[i * 2] | row[i * 2 + 1] << 8 : row[i * 2] << 8 | row[i * 2 + 1],
                _ => row[(int)((long)i * bits >> 3)] >> (8 - bits - (int)((long)i * bits & 7)) & most,
            };
            line[to] = whole || bits == 8 ? value : bits == 16 ? value >> 8 : value * 255 / most;
        }
    }

    /// <summary>Unpacks a block into its room and says how many bytes that gave.</summary>
    private int Unpack(ReadOnlySpan<byte> data, int packing, Span<byte> room, int across, int stride, int depth)
    {
        if (Number(266, 1) == 2)   // the bits of each byte run the other way
        {
            byte[] turned = data.ToArray();
            for (int i = 0; i < turned.Length; i++) turned[i] = (byte)(((turned[i] * 0x80200802UL) & 0x0884422110UL) * 0x0101010101UL >> 32);
            data = turned;
        }
        switch (packing)
        {
            case 1:
                data = data[..Math.Min(data.Length, room.Length)];
                data.CopyTo(room);
                return data.Length;
            case 2 or 3 or 4 when depth == 1: return Fax.Read(data, room, across, stride, packing, packing == 3 && (Number(292, 0) & 1) != 0);
            case 5: return Lzw(data, room);
            case 8 or 32946: return Inflate(data, room);
            case 32773: return PackBits(data, room);
            default: throw new NotSupportedException();
        }
    }

    private static int PackBits(ReadOnlySpan<byte> packed, Span<byte> room)
    {
        int written = 0;
        for (int i = 0; i < packed.Length && written < room.Length;)
        {
            int n = (sbyte)packed[i++];
            if (n >= 0)
            {
                int copy = Math.Min(Math.Min(n + 1, packed.Length - i), room.Length - written);
                packed.Slice(i, copy).CopyTo(room[written..]);
                written += copy;
                i += n + 1;
            }
            else if (n != -128 && i < packed.Length)
            {
                int copy = Math.Min(1 - n, room.Length - written);
                room.Slice(written, copy).Fill(packed[i++]);
                written += copy;
            }
        }
        return written;
    }

    private static int Inflate(ReadOnlySpan<byte> packed, Span<byte> room)
    {
        using var inflate = new ZLibStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress);
        int written = 0;
        try { for (int got; written < room.Length && (got = inflate.Read(room[written..])) > 0;) written += got; }
        catch (InvalidDataException) when (written > 0) { }   // damaged further on
        return written;
    }

    /// <summary>TIFF's LZW: codes of 9 to 12 bits, the highest bit first, one bit wider a code early. An entry is an earlier one and a byte.</summary>
    private static int Lzw(ReadOnlySpan<byte> packed, Span<byte> room)
    {
        var before = new short[4096];
        var last = new byte[4096];
        var length = new short[4096];
        for (int i = 0; i < 256; i++) (last[i], length[i]) = ((byte)i, 1);
        int next = 258, bits = 9, previous = -1, written = 0, at = 0, have = 0;
        uint held = 0;
        while (written < room.Length)
        {
            while (have < bits)
            {
                if (at == packed.Length) return written;
                held = held << 8 | packed[at++];
                have += 8;
            }
            have -= bits;
            int code = (int)(held >> have) & ((1 << bits) - 1);
            if (code == 257) break;
            if (code == 256) { (next, bits, previous) = (258, 9, -1); continue; }
            bool known = code < next;
            if (!known && (code != next || previous < 0)) return written;   // damaged
            // An entry that is only being made is the one before it with its own first byte added.
            int from = known ? code : previous, size = length[from], end = written + size;
            for (int to = end - 1; to >= written; to--, from = before[from])
            {
                if (to < room.Length) room[to] = last[from];
                if (to == written) break;
            }
            byte first = last[from];
            if (!known && end < room.Length) room[end] = first;
            if (previous >= 0 && next < 4096)
            {
                (before[next], last[next], length[next]) = ((short)previous, first, (short)(length[previous] + 1));
                next++;
            }
            written = Math.Min(room.Length, known ? end : end + 1);
            previous = code;
            bits = next >= 2047 ? 12 : next >= 1023 ? 11 : next >= 511 ? 10 : 9;
        }
        return written;
    }

    /// <summary>Each sample was stored as its difference from the one to its left.</summary>
    private void Unpredict(Span<byte> room, int predictor, int stride, int each, int bits)
    {
        if (predictor != 2 || bits is not (8 or 16)) throw new NotSupportedException();
        for (; room.Length >= stride; room = room[stride..])
        {
            var row = room[..stride];
            if (bits == 8) { for (int i = each; i < row.Length; i++) row[i] += row[i - each]; continue; }
            for (int i = each * 2; i + 1 < row.Length; i += 2)
                if (_little) BinaryPrimitives.WriteUInt16LittleEndian(row[i..], (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(row[i..]) + BinaryPrimitives.ReadUInt16LittleEndian(row[(i - each * 2)..])));
                else BinaryPrimitives.WriteUInt16BigEndian(row[i..], (ushort)(BinaryPrimitives.ReadUInt16BigEndian(row[i..]) + BinaryPrimitives.ReadUInt16BigEndian(row[(i - each * 2)..])));
        }
    }

    /// <summary>A block is a JPEG of its own that shares the file's tables.</summary>
    private bool Jpeg(ReadOnlySpan<byte> block, bool rgb, int across, int down, Span<byte> to, int stride, int columns, int rows)
    {
        if (block.Length < 4) return false;
        ReadOnlySpan<byte> tables = _tags.TryGetValue(347, out var e) && e.Count > 4 && Bytes(e.Type) == 1 ? _file.AsSpan(e.At + 2, e.Count - 4) : default;
        // Three colors with no note are taken for YCbCr. This note says that they are RGB.
        ReadOnlySpan<byte> note = rgb ? [0xFF, 0xEE, 0, 14, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, 0] : default;
        byte[] whole = [0xFF, 0xD8, .. note, .. tables, .. block[2..]];
        using var data = SKData.CreateCopy(whole);
        using var codec = SKCodec.Create(data);
        // It has a size of its own too, which may be rounded up to whole squares of 16 and no more.
        if (codec == null || codec.Info.Width > across + 15L || codec.Info.Height > down + 15L) return false;
        using var colors = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        if (codec.GetPixels(colors.Info, colors.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return false;
        for (int y = 0; y < Math.Min(colors.Height, rows); y++)
            colors.GetPixelSpan().Slice(y * colors.RowBytes, Math.Min(colors.Width, columns) * 4).CopyTo(to[(y * stride)..]);
        return true;
    }

    /// <summary>Turns samples into colors.</summary>
    private sealed class Colors
    {
        private readonly int _kind, _samples, _colors, _alpha = -1;
        private readonly bool _multiplied;
        private readonly byte[] _palette = [];

        internal Colors(int kind, int bits, int samples, long[] palette, int extra)
        {
            (_kind, _samples, _colors) = (kind, samples, 1 << bits);
            int needed = kind switch { 0 or 1 or 3 => 1, 2 => 3, 5 => 4, _ => throw new NotSupportedException() };
            if (samples < needed || kind == 3 && palette.Length < 3 << bits) throw new InvalidDataException();
            // What comes after the colors is how clear the pixel is only when the file says so.
            if (samples > needed && extra is 1 or 2) (_alpha, _multiplied) = (needed, extra == 1);
            if (kind != 3) return;
            // A palette's colors have 16 bits. Some old programs wrote them in 8.
            int shift = Array.Exists(palette, v => v > 255) ? 8 : 0;
            _palette = Array.ConvertAll(palette, v => (byte)(v >> shift));
        }

        /// <summary>One row, as many pixels as there is room for. False when one of them is see-through.</summary>
        internal bool Write(ReadOnlySpan<int> line, Span<byte> to)
        {
            bool solid = true;
            for (; to.Length >= 4; to = to[4..], line = line[_samples..])
            {
                int r, g, b, a = 255;
                switch (_kind)
                {
                    case 0: r = g = b = 255 - line[0]; break;
                    case 1: r = g = b = line[0]; break;
                    case 3: (r, g, b) = (_palette[line[0]], _palette[_colors + line[0]], _palette[2 * _colors + line[0]]); break;
                    case 5:
                        int light = 255 - line[3];
                        (r, g, b) = ((255 - line[0]) * light / 255, (255 - line[1]) * light / 255, (255 - line[2]) * light / 255);
                        break;
                    default: (r, g, b) = (line[0], line[1], line[2]); break;
                }
                if (_alpha > 0 && (a = line[_alpha]) < 255)
                {
                    solid = false;
                    if (_multiplied && a > 0) (r, g, b) = (Math.Min(255, r * 255 / a), Math.Min(255, g * 255 / a), Math.Min(255, b * 255 / a));
                }
                (to[0], to[1], to[2], to[3]) = ((byte)b, (byte)g, (byte)r, (byte)a);
            }
            return solid;
        }
    }

    /// <summary>
    /// The codings of fax machines, for pages of black and white. A row is a list of the places where it changes color, white first. A row
    /// in one dimension gives the lengths of its runs, and one in two gives how far its changes moved from those of the row above.
    /// </summary>
    private static class Fax
    {
        private const string Long = "00000001000:1792 00000001100:1856 00000001101:1920 000000010010:1984 000000010011:2048 000000010100:2112 000000010101:2176 "
            + "000000010110:2240 000000010111:2304 000000011100:2368 000000011101:2432 000000011110:2496 000000011111:2560";
        private static readonly short[] White = Table(
            "00110101:0 000111:1 0111:2 1000:3 1011:4 1100:5 1110:6 1111:7 10011:8 10100:9 00111:10 01000:11 001000:12 000011:13 110100:14 110101:15 "
            + "101010:16 101011:17 0100111:18 0001100:19 0001000:20 0010111:21 0000011:22 0000100:23 0101000:24 0101011:25 0010011:26 0100100:27 0011000:28 "
            + "00000010:29 00000011:30 00011010:31 00011011:32 00010010:33 00010011:34 00010100:35 00010101:36 00010110:37 00010111:38 00101000:39 00101001:40 "
            + "00101010:41 00101011:42 00101100:43 00101101:44 00000100:45 00000101:46 00001010:47 00001011:48 01010010:49 01010011:50 01010100:51 01010101:52 "
            + "00100100:53 00100101:54 01011000:55 01011001:56 01011010:57 01011011:58 01001010:59 01001011:60 00110010:61 00110011:62 00110100:63 "
            + "11011:64 10010:128 010111:192 0110111:256 00110110:320 00110111:384 01100100:448 01100101:512 01101000:576 01100111:640 011001100:704 "
            + "011001101:768 011010010:832 011010011:896 011010100:960 011010101:1024 011010110:1088 011010111:1152 011011000:1216 011011001:1280 "
            + "011011010:1344 011011011:1408 010011000:1472 010011001:1536 010011010:1600 011000:1664 010011011:1728 " + Long);
        private static readonly short[] Black = Table(
            "0000110111:0 010:1 11:2 10:3 011:4 0011:5 0010:6 00011:7 000101:8 000100:9 0000100:10 0000101:11 0000111:12 00000100:13 00000111:14 "
            + "000011000:15 0000010111:16 0000011000:17 0000001000:18 00001100111:19 00001101000:20 00001101100:21 00000110111:22 00000101000:23 "
            + "00000010111:24 00000011000:25 000011001010:26 000011001011:27 000011001100:28 000011001101:29 000001101000:30 000001101001:31 "
            + "000001101010:32 000001101011:33 000011010010:34 000011010011:35 000011010100:36 000011010101:37 000011010110:38 000011010111:39 "
            + "000001101100:40 000001101101:41 000011011010:42 000011011011:43 000001010100:44 000001010101:45 000001010110:46 000001010111:47 "
            + "000001100100:48 000001100101:49 000001010010:50 000001010011:51 000000100100:52 000000110111:53 000000111000:54 000000100111:55 "
            + "000000101000:56 000001011000:57 000001011001:58 000000101011:59 000000101100:60 000001011010:61 000001100110:62 000001100111:63 "
            + "0000001111:64 000011001000:128 000011001001:192 000001011011:256 000000110011:320 000000110100:384 000000110101:448 0000001101100:512 "
            + "0000001101101:576 0000001001010:640 0000001001011:704 0000001001100:768 0000001001101:832 0000001110010:896 0000001110011:960 "
            + "0000001110100:1024 0000001110101:1088 0000001110110:1152 0000001110111:1216 0000001010010:1280 0000001010011:1344 0000001010100:1408 "
            + "0000001010101:1472 0000001011010:1536 0000001011011:1600 0000001100100:1664 0000001100101:1728 " + Long);
        private const int Longest = 13;

        /// <summary>For each 13 bits that can come next, the run they start with. It has the code's length in its low four bits, and runs past
        /// 63 are counted in steps of 64 from there. Zero is no code.</summary>
        private static short[] Table(string codes)
        {
            var table = new short[1 << Longest];
            foreach (string entry in codes.Split(' '))
            {
                int colon = entry.IndexOf(':'), run = int.Parse(entry.AsSpan(colon + 1), System.Globalization.CultureInfo.InvariantCulture);
                int free = Longest - colon, code = Convert.ToInt32(entry[..colon], 2);
                table.AsSpan(code << free, 1 << free).Fill((short)((run < 64 ? run : 63 + run / 64) << 4 | colon));
            }
            return table;
        }

        /// <summary>Paints the page's black runs as ones and says how many bytes of it there are. It stops at the first row that is damaged.</summary>
        internal static int Read(ReadOnlySpan<byte> packed, Span<byte> room, int width, int stride, int coding, bool mixed)
        {
            var bits = new Bits(packed);
            int[] above = new int[width + 5], row = new int[width + 5];
            Array.Fill(above, width);   // the row before the first is white
            for (int at = 0; at + stride <= room.Length; at += stride)
            {
                if (coding == 2) bits.Align();
                else if (coding == 3) bits.SkipLineEnd();
                bool runs = coding == 2 || coding == 3 && (!mixed || bits.Take(1) == 1);
                int count = runs ? Along(ref bits, row, width) : Across(ref bits, row, above, width);
                if (count < 0) return at;
                Array.Fill(row, width, count, 4);
                for (int i = 0; i < count; i += 2) Paint(room.Slice(at, stride), row[i], row[i + 1]);
                (above, row) = (row, above);
            }
            return room.Length;
        }

        private static int Along(ref Bits bits, int[] row, int width)
        {
            int count = 0;
            bool black = false;
            for (int at = 0; at < width; black = !black)
            {
                int run = Run(ref bits, black);
                if (run < 0) return -1;
                at = Math.Min(width, at + run);
                Change(row, ref count, at, width);
            }
            return count;
        }

        private static int Across(ref Bits bits, int[] row, int[] above, int width)
        {
            int at = -1, count = 0, i = 0;   // at: before the first pixel, so a change above it counts too
            bool black = false;
            while (at < width)
            {
                // The next change above to the other color. Those to black are the even ones.
                i = Math.Max(0, i - 2);
                if ((i & 1) != (black ? 1 : 0)) i++;
                while (above[i] <= at && above[i] < width) i += 2;
                int mode = bits.Peek(7), moved;
                if (mode is >= 8 and < 16) { bits.Take(4); at = above[i + 1]; continue; }   // the run above ends before this one does
                if (mode is >= 16 and < 32)
                {
                    bits.Take(3);
                    int one = Run(ref bits, black), two = Run(ref bits, !black);
                    if (one < 0 || two < 0) return -1;
                    int middle = Math.Min(width, Math.Max(at, 0) + one);
                    at = Math.Min(width, middle + two);
                    Change(row, ref count, middle, width);
                    Change(row, ref count, at, width);
                    continue;
                }
                (int length, moved) = mode switch { >= 64 => (1, 0), >= 48 => (3, 1), >= 32 => (3, -1), 6 or 7 => (6, 2), 4 or 5 => (6, -2), 3 => (7, 3), 2 => (7, -3), _ => (0, 0) };
                if (length == 0) return -1;
                bits.Take(length);
                at = Math.Clamp(above[i] + moved, Math.Max(at, 0), width);
                Change(row, ref count, at, width);
                black = !black;
            }
            return count;
        }

        // Two changes in one place are none.
        private static void Change(int[] row, ref int count, int at, int width)
        {
            if (at >= width) return;
            if (count > 0 && row[count - 1] == at) count--;
            else row[count++] = at;
        }

        private static int Run(ref Bits bits, bool black)
        {
            for (int total = 0; ;)
            {
                int entry = (black ? Black : White)[bits.Peek(Longest)], run = entry >> 4;
                if (entry == 0) return -1;
                bits.Take(entry & 15);
                if (run < 64) return total + run;
                total = Math.Min(total + (run - 63) * 64, int.MaxValue / 2);
            }
        }

        private static void Paint(Span<byte> row, int from, int to)
        {
            for (; from < to && (from & 7) != 0; from++) row[from >> 3] |= (byte)(128 >> (from & 7));
            if (to - from >= 8) row[(from >> 3)..(to >> 3)].Fill(255);
            for (from = Math.Max(from, to & ~7); from < to; from++) row[from >> 3] |= (byte)(128 >> (from & 7));
        }

        /// <summary>The page's bits, the highest of each byte first. After the last one there are only zeros, which are no code.</summary>
        private ref struct Bits(ReadOnlySpan<byte> packed)
        {
            private readonly ReadOnlySpan<byte> _packed = packed;
            private long _at;

            internal readonly int Peek(int count)
            {
                long index = _at >> 3;
                int window = 0;
                for (int i = 0; i < 3; i++) window = window << 8 | (index + i < _packed.Length ? _packed[(int)(index + i)] : 0);
                return window >> (24 - count - (int)(_at & 7)) & ((1 << count) - 1);
            }

            internal int Take(int count)
            {
                int bits = Peek(count);
                _at += count;
                return bits;
            }

            internal void Align() => _at = (_at + 7) & ~7L;

            /// <summary>The end of a line is eleven zeros or more and a one. No run starts with that many, so without one nothing is skipped.</summary>
            internal void SkipLineEnd()
            {
                long at = _at, end = _packed.Length * 8L;
                while (at < end && (_packed[(int)(at >> 3)] >> (7 - (int)(at & 7)) & 1) == 0) at++;
                if (at - _at >= 11 && at < end) _at = at + 1;
            }
        }
    }
}
