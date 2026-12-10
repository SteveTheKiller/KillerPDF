namespace KillerPdf.Engine.Filters;

internal sealed record PdfCcittFaxOptions(
    int K, int Columns, int Rows, bool EndOfLine, bool EncodedByteAlign, bool BlackIs1,
    bool EndOfBlock = true);

internal static class PdfCcittFaxDecoder
{
    private static readonly CodeTable White = new(
        "00110101:0 000111:1 0111:2 1000:3 1011:4 1100:5 1110:6 1111:7 " +
        "10011:8 10100:9 00111:10 01000:11 001000:12 000011:13 110100:14 " +
        "110101:15 101010:16 101011:17 0100111:18 0001100:19 0001000:20 " +
        "0010111:21 0000011:22 0000100:23 0101000:24 0101011:25 0010011:26 " +
        "0100100:27 0011000:28 00000010:29 00000011:30 00011010:31 " +
        "00011011:32 00010010:33 00010011:34 00010100:35 00010101:36 " +
        "00010110:37 00010111:38 00101000:39 00101001:40 00101010:41 " +
        "00101011:42 00101100:43 00101101:44 00000100:45 00000101:46 " +
        "00001010:47 00001011:48 01010010:49 01010011:50 01010100:51 " +
        "01010101:52 00100100:53 00100101:54 01011000:55 01011001:56 " +
        "01011010:57 01011011:58 01001010:59 01001011:60 00110010:61 " +
        "00110011:62 00110100:63 " +
        "11011:64 10010:128 010111:192 0110111:256 00110110:320 " +
        "00110111:384 01100100:448 01100101:512 01101000:576 01100111:640 " +
        "011001100:704 011001101:768 011010010:832 011010011:896 " +
        "011010100:960 011010101:1024 011010110:1088 011010111:1152 " +
        "011011000:1216 011011001:1280 011011010:1344 011011011:1408 " +
        "010011000:1472 010011001:1536 010011010:1600 011000:1664 " +
        "010011011:1728 " + AdditionalMakeup);

    private static readonly CodeTable Black = new(
        "0000110111:0 010:1 11:2 10:3 011:4 0011:5 0010:6 00011:7 " +
        "000101:8 000100:9 0000100:10 0000101:11 0000111:12 00000100:13 " +
        "00000111:14 000011000:15 0000010111:16 0000011000:17 " +
        "0000001000:18 00001100111:19 00001101000:20 00001101100:21 " +
        "00000110111:22 00000101000:23 00000010111:24 00000011000:25 " +
        "000011001010:26 000011001011:27 000011001100:28 000011001101:29 " +
        "000001101000:30 000001101001:31 000001101010:32 000001101011:33 " +
        "000011010010:34 000011010011:35 000011010100:36 000011010101:37 " +
        "000011010110:38 000011010111:39 000001101100:40 000001101101:41 " +
        "000011011010:42 000011011011:43 000001010100:44 000001010101:45 " +
        "000001010110:46 000001010111:47 000001100100:48 000001100101:49 " +
        "000001010010:50 000001010011:51 000000100100:52 000000110111:53 " +
        "000000111000:54 000000100111:55 000000101000:56 000001011000:57 " +
        "000001011001:58 000000101011:59 000000101100:60 000001011010:61 " +
        "000001100110:62 000001100111:63 " +
        "0000001111:64 000011001000:128 000011001001:192 000001011011:256 " +
        "000000110011:320 000000110100:384 000000110101:448 " +
        "0000001101100:512 0000001101101:576 0000001001010:640 " +
        "0000001001011:704 0000001001100:768 0000001001101:832 " +
        "0000001110010:896 0000001110011:960 0000001110100:1024 " +
        "0000001110101:1088 0000001110110:1152 0000001110111:1216 " +
        "0000001010010:1280 0000001010011:1344 0000001010100:1408 " +
        "0000001010101:1472 0000001011010:1536 0000001011011:1600 " +
        "0000001100100:1664 0000001100101:1728 " + AdditionalMakeup);

    private const string AdditionalMakeup =
        "00000001000:1792 00000001100:1856 00000001101:1920 " +
        "000000010010:1984 000000010011:2048 000000010100:2112 " +
        "000000010101:2176 000000010110:2240 000000010111:2304 " +
        "000000011100:2368 000000011101:2432 000000011110:2496 " +
        "000000011111:2560";

    internal static byte[] Decode(
        ReadOnlySpan<byte> encoded, PdfCcittFaxOptions options, int maximumDecodedBytes,
        bool compatibilityRecovery = false)
    {
        if (options.Columns <= 0 || options.Rows <= 0)
            throw new PdfFilterException("CCITT dimensions must be positive.");
        int stride;
        int length;
        try
        {
            stride = checked(options.Columns + 7) / 8;
            length = checked(stride * options.Rows);
        }
        catch (OverflowException ex)
        {
            throw new PdfFilterException("CCITT dimensions exceed the supported range.", ex);
        }
        if (length > maximumDecodedBytes)
            throw new PdfFilterException("Decoded stream exceeds the configured safety limit.");

        byte white = options.BlackIs1 ? (byte)0 : (byte)255;
        var output = new byte[length];
        if (white != 0) Array.Fill(output, white);
        var bits = new BitReader(encoded);
        IReadOnlyList<int> reference = [options.Columns];
        for (int row = 0; row < options.Rows; row++)
        {
            try
            {
                if (options.EncodedByteAlign) bits.Align();
                if (compatibilityRecovery && row > 0 && options.EndOfBlock && options.K <= 0
                    && bits.IsEndOfBlock(options.K < 0 ? 2 : 6))
                    return output;
                if (options.EndOfLine) bits.ReadEndOfLine();
                // EndOfLine only says whether the codes are required: the filter accepts them anyway, and
                // scanners write them into Group 3 images that leave the flag off (#499).
                else if (options.K >= 0) bits.TrySkipEndOfLine();
                bool oneDimensional = options.K == 0 || options.K > 0 && bits.Read() != 0;
                reference = oneDimensional
                    ? DecodeOneDimensional(ref bits, output, row * stride, options)
                    : DecodeTwoDimensional(ref bits, output, row * stride, options, reference);
            }
            catch (PdfFilterException) when (compatibilityRecovery && row > 0 && bits.Truncated)
            {
                output.AsSpan(row * stride, stride).Fill(white);
                return output;
            }
        }
        return output;
    }

    private static List<int> DecodeOneDimensional(
        ref BitReader bits, Span<byte> output, int rowOffset, PdfCcittFaxOptions options)
    {
        var changes = new List<int>();
        int column = 0;
        bool black = false;
        while (column < options.Columns)
        {
            int run = ReadRun(ref bits, black ? Black : White,
                options.Columns - column);
            if (black) PaintBlack(output, rowOffset, column, run, options.BlackIs1);
            column += run;
            changes.Add(column);
            black = !black;
        }
        return changes;
    }

    private static IReadOnlyList<int> DecodeTwoDimensional(
        ref BitReader bits, Span<byte> output, int rowOffset, PdfCcittFaxOptions options,
        IReadOnlyList<int> reference)
    {
        var referenceLine = new List<int>(reference);
        if (referenceLine.Count == 0 || referenceLine[^1] != options.Columns)
            referenceLine.Add(options.Columns);
        referenceLine.Add(options.Columns);
        var codingLine = new List<int> { 0 };
        int codingPosition = 0;
        int referencePosition = 0;
        bool black = false;
        while (codingLine[codingPosition] < options.Columns)
        {
            TwoDimensionalMode mode = ReadTwoDimensionalMode(ref bits);
            if (mode.Kind == TwoDimensionalModeKind.Pass)
            {
                Add(referenceLine[referencePosition + 1], black, allowBackward: false);
                if (referenceLine[referencePosition + 1] < options.Columns)
                    referencePosition += 2;
                continue;
            }
            if (mode.Kind == TwoDimensionalModeKind.Horizontal)
            {
                int first = ReadRun(ref bits, black ? Black : White, options.Columns);
                Add(codingLine[codingPosition] + first, black, allowBackward: false);
                int second = ReadRun(ref bits, black ? White : Black, options.Columns);
                Add(codingLine[codingPosition] + second, !black, allowBackward: false);
                while (referenceLine[referencePosition] <= codingLine[codingPosition]
                    && referenceLine[referencePosition] < options.Columns)
                    referencePosition += 2;
                continue;
            }

            Add(referenceLine[referencePosition] + mode.Delta, black,
                allowBackward: mode.Delta < 0);
            black = !black;
            if (codingLine[codingPosition] < options.Columns)
            {
                referencePosition = mode.Delta < 0 && referencePosition > 0
                    ? referencePosition - 1 : referencePosition + 1;
                while (referenceLine[referencePosition] <= codingLine[codingPosition]
                    && referenceLine[referencePosition] < options.Columns)
                    referencePosition += 2;
            }
        }
        for (int index = 1; index <= codingPosition; index += 2)
            PaintBlack(output, rowOffset, codingLine[index - 1],
                codingLine[index] - codingLine[index - 1], options.BlackIs1);
        return [.. codingLine.Take(codingPosition + 1)];

        void Add(int position, bool paintsBlack, bool allowBackward)
        {
            position = Math.Clamp(position, 0, options.Columns);
            if (position > codingLine[codingPosition])
            {
                if (((codingPosition & 1) != 0) ^ paintsBlack)
                {
                    codingPosition++;
                    if (codingPosition == codingLine.Count) codingLine.Add(position);
                }
                codingLine[codingPosition] = position;
            }
            else if (allowBackward && position < codingLine[codingPosition])
            {
                while (codingPosition > 0 && position < codingLine[codingPosition - 1])
                    codingPosition--;
                codingLine[codingPosition] = position;
            }
        }
    }

    private static TwoDimensionalMode ReadTwoDimensionalMode(ref BitReader bits)
    {
        if (bits.Read() != 0) return new(TwoDimensionalModeKind.Vertical, 0);
        if (bits.Read() != 0)
            return new(TwoDimensionalModeKind.Vertical, bits.Read() == 0 ? -1 : 1);
        if (bits.Read() != 0) return new(TwoDimensionalModeKind.Horizontal, 0);
        if (bits.Read() != 0) return new(TwoDimensionalModeKind.Pass, 0);
        if (bits.Read() != 0)
            return new(TwoDimensionalModeKind.Vertical, bits.Read() == 0 ? -2 : 2);
        if (bits.Read() != 0)
            return new(TwoDimensionalModeKind.Vertical, bits.Read() == 0 ? -3 : 3);
        if (bits.Read() != 0)
            throw new PdfFilterException("CCITT extension modes are not supported.");
        throw new PdfFilterException("CCITT data contains an invalid two-dimensional mode.");
    }

    private enum TwoDimensionalModeKind { Pass, Horizontal, Vertical }

    private readonly record struct TwoDimensionalMode(
        TwoDimensionalModeKind Kind, int Delta);

    private static int ReadRun(ref BitReader bits, CodeTable table, int maximum)
    {
        long total = 0;
        while (true)
        {
            int run = table.Read(ref bits);
            total += run;
            if (run < 64) return (int)Math.Min(total, maximum);
        }
    }

    private static void PaintBlack(
        Span<byte> output, int rowOffset, int start, int length, bool blackIs1)
    {
        if (length <= 0) return;
        int end = start + length;
        while (start < end && (start & 7) != 0)
        {
            int index = rowOffset + start / 8;
            byte mask = (byte)(1 << (7 - start % 8));
            if (blackIs1) output[index] |= mask;
            else output[index] &= (byte)~mask;
            start++;
        }
        int wholeBytes = (end - start) / 8;
        output.Slice(rowOffset + start / 8, wholeBytes).Fill(blackIs1 ? (byte)255 : (byte)0);
        start += wholeBytes * 8;
        if (start < end)
        {
            int index = rowOffset + start / 8;
            byte mask = (byte)(255 << (8 - (end - start)));
            if (blackIs1) output[index] |= mask;
            else output[index] &= (byte)~mask;
        }
    }

    private sealed class CodeTable
    {
        private readonly Dictionary<(int Length, int Code), int> _codes = [];
        private readonly int _maximumLength;
        private readonly int[] _prefixes;

        internal CodeTable(string specification)
        {
            foreach (string entry in specification.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split(':');
                int code = 0;
                foreach (char bit in parts[0]) code = code << 1 | bit - '0';
                _codes.Add((parts[0].Length, code), int.Parse(parts[1]));
                _maximumLength = Math.Max(_maximumLength, parts[0].Length);
            }
            _prefixes = new int[1 << _maximumLength];
            foreach (var entry in _codes)
            {
                int suffixBits = _maximumLength - entry.Key.Length;
                _prefixes.AsSpan(entry.Key.Code << suffixBits, 1 << suffixBits)
                    .Fill(entry.Value << 4 | entry.Key.Length);
            }
        }

        internal int Read(ref BitReader bits)
        {
            if (bits.TryPeek(_maximumLength, out int prefix))
            {
                int entry = _prefixes[prefix];
                if (entry != 0)
                {
                    bits.Skip(entry & 15);
                    return entry >> 4;
                }
            }
            int code = 0;
            for (int length = 1; length <= _maximumLength; length++)
            {
                code = code << 1 | bits.Read();
                if (_codes.TryGetValue((length, code), out int run)) return run;
            }
            throw new PdfFilterException("CCITT data contains an invalid run code.");
        }
    }

    private ref struct BitReader
    {
        private readonly ReadOnlySpan<byte> _source;
        private int _position;
        internal bool Truncated { get; private set; }

        internal BitReader(ReadOnlySpan<byte> source) => _source = source;

        internal readonly bool IsEndOfBlock(int endOfLineCount)
        {
            BitReader probe = this;
            for (int index = 0; index < endOfLineCount; index++)
            {
                if (!probe.TryPeek(12, out int value) || value != 1) return false;
                probe.Skip(12);
            }
            return true;
        }

        internal readonly bool TryPeek(int count, out int value)
        {
            value = 0;
            if ((long)_position + count > (long)_source.Length * 8) return false;
            int index = _position / 8;
            int window = _source[index] << 16;
            if (index + 1 < _source.Length) window |= _source[index + 1] << 8;
            if (index + 2 < _source.Length) window |= _source[index + 2];
            value = window >> (24 - count - (_position & 7)) & ((1 << count) - 1);
            return true;
        }

        internal void Skip(int count) => _position += count;

        internal int Read()
        {
            if (_position >= _source.Length * 8)
            {
                Truncated = true;
                throw new PdfFilterException("CCITT data is truncated.");
            }
            int bit = _source[_position / 8] >> (7 - _position % 8) & 1;
            _position++;
            return bit;
        }

        internal void Align() => _position = checked((_position + 7) / 8 * 8);

        // An end-of-line code is eleven zeros or more, counting fill, and a one. No run code starts with
        // more than seven zeros, so a row that begins with fewer is left as it is.
        internal void TrySkipEndOfLine()
        {
            BitReader probe = this;
            int zeros = 0;
            while (probe.TryPeek(1, out int bit) && bit == 0)
            {
                probe.Skip(1);
                zeros++;
            }
            if (zeros < 11 || !probe.TryPeek(1, out _)) return;
            probe.Skip(1);
            this = probe;
        }

        internal void ReadEndOfLine()
        {
            int zeros = 0;
            while (Read() == 0) zeros++;
            if (zeros < 11)
                throw new PdfFilterException("A CCITT scan line has no valid end-of-line code.");
        }
    }
}
