using System.Buffers.Binary;

namespace KillerPdf.Engine.Fonts;

/// <summary>
/// Runs a TrueType font's own bytecode (fpgm, prep and the glyph programs) the way FreeType's
/// classic v35 interpreter does, and returns the grid-fitted outline in 1000-unit em space.
/// Only the "tricky" fonts get this: DynaLab's Kai and Ming faces (DFKai-SB, MingLiU and their
/// relatives) store each character as loose strokes and move them into place with instructions,
/// so the raw glyf points come out scrambled. Ordinary fonts keep their unhinted outlines.
/// </summary>
/// <remarks>
/// The programs come from untrusted PDFs, so every stack, storage, CVT, zone, jump and call
/// access is checked and each program and glyph has an instruction budget. A fault in the font or prep program
/// turns hinting off for the face; a fault in a glyph program keeps the points as they stand,
/// as FreeType does when it is not pedantic.
/// </remarks>
internal sealed class TrueTypeHinter
{
    /// <summary>The pixel size the programs run at. Large enough that grid rounding is invisible.</summary>
    internal const int Ppem = 512;

    // Substrings of the family or PostScript names FreeType treats as tricky (ttobjs.c).
    private static readonly string[] TrickyNames =
    [
        "cpop", "DFGirl-W6-WIN-BF", "DFGothic-EB", "DFGyoSho-Lt", "DFHei", "DFHSGothic-W5",
        "DFHSMincho-W3", "DFHSMincho-W7", "DFKaiSho-SB", "DFKaiShu", "DFKai-SB", "DFMing", "DLC",
        "HuaTianKaiTi", "HuaTianSongTi", "Ming(for ISO10646)", "MingLiU", "MingMedium", "PMingLiU",
        "MingLi43",
    ];

    private const byte OnCurve = 0x01;
    private const byte TouchX = 0x08;
    private const byte TouchY = 0x10;
    // One budget each for fpgm and prep, and one for a whole glyph, shared by all its components.
    private const int MaxInstructions = 1_000_000;
    private const int MaxCallDepth = 64;

    private readonly TrueTypeFont _font;
    private readonly TrueTypeOutlineReader _reader;
    private readonly int _scale; // font units to 26.6 pixels, 16.16
    private readonly int _ascender;
    private readonly int _descender;
    private readonly int _horizontalMetricCount;
    private readonly int _hmtx;
    private readonly int _hmtxLength;

    private readonly int[] _cvtUnits;
    private int[] _cvt = [];
    private int[] _storage = [];
    private int[] _stack = [];
    private int _sp;
    private readonly Dictionary<int, Definition> _functions = [];
    private readonly Dictionary<int, Definition> _instructionDefinitions = [];
    private Zone _twilight = new(0, []);
    private Zone _glyph = new(0, []);
    private Zone _zp0 = null!, _zp1 = null!, _zp2 = null!;
    private GraphicsState _gs;
    private GraphicsState _defaultState;
    private int _orusScale;
    private int _fdotp;
    private long _budget;
    private bool _inPrep;
    // Set after prep: FDEF and IDEF belong to fpgm and prep, and a glyph program that uses them faults,
    // as in FreeType, so one glyph cannot change how later glyphs run.
    private bool _definitionsSealed;
    // Set once a glyph program runs out of instructions; the rest of the face then draws
    // unhinted, so a looping program cannot spend the whole budget again on every glyph.
    private bool _exhausted;
    // Components and points the current glyph's compound tree has used, against the reader's caps.
    private int _components;
    private long _points;

    private byte[] _code = [];
    private int _ip;
    private int _next;
    private byte _opcode;
    private readonly Stack<Frame> _calls = new();

    // State after the prep program, restored before every glyph so a glyph's outline never
    // depends on which glyphs were drawn before it.
    private int[] _cvtAfterPrep = [];
    private int[] _storageAfterPrep = [];
    private Zone _twilightAfterPrep = new(0, []);

    private sealed record Definition(byte[] Code, int Start);

    private sealed record Frame(byte[] ReturnCode, int ReturnIp, Definition Definition)
    {
        internal int Count { get; set; }
    }

    private sealed class Zone
    {
        internal Zone(int count, int[] ends)
        {
            Count = count;
            OrgX = new int[count]; OrgY = new int[count];
            CurX = new int[count]; CurY = new int[count];
            OrusX = new int[count]; OrusY = new int[count];
            Tags = new byte[count];
            Ends = ends;
        }

        internal int Count { get; }
        internal int[] OrgX { get; }
        internal int[] OrgY { get; }
        internal int[] CurX { get; }
        internal int[] CurY { get; }
        internal int[] OrusX { get; }
        internal int[] OrusY { get; }
        internal byte[] Tags { get; }
        internal int[] Ends { get; }

        internal Zone Clone()
        {
            var copy = new Zone(Count, Ends);
            OrgX.CopyTo(copy.OrgX, 0); OrgY.CopyTo(copy.OrgY, 0);
            CurX.CopyTo(copy.CurX, 0); CurY.CopyTo(copy.CurY, 0);
            OrusX.CopyTo(copy.OrusX, 0); OrusY.CopyTo(copy.OrusY, 0);
            Tags.CopyTo(copy.Tags, 0);
            return copy;
        }
    }

    private enum RoundState { HalfGrid, Grid, DoubleGrid, DownToGrid, UpToGrid, Off, Super, Super45 }

    private struct GraphicsState
    {
        internal int PvX, PvY, FvX, FvY, DvX, DvY;
        internal int Rp0, Rp1, Rp2;
        internal int Gep0, Gep1, Gep2;
        internal int Loop;
        internal int MinimumDistance;
        internal RoundState Round;
        internal int Period, Phase, Threshold;
        internal bool AutoFlip;
        internal int ControlValueCutIn, SingleWidthCutIn, SingleWidthValue;
        internal int DeltaBase, DeltaShift;
        internal int InstructControl;

        internal static GraphicsState Default => new()
        {
            PvX = 0x4000, FvX = 0x4000, DvX = 0x4000,
            Gep0 = 1, Gep1 = 1, Gep2 = 1,
            Loop = 1, MinimumDistance = 64, Round = RoundState.Grid,
            Period = 64, Threshold = 63,
            AutoFlip = true, ControlValueCutIn = 68,
            DeltaBase = 9, DeltaShift = 3,
        };
    }

    private sealed class HintingFault(string message) : Exception(message);

    private sealed class HintedGlyph
    {
        internal List<int> X { get; } = [];
        internal List<int> Y { get; } = [];
        internal List<byte> Tags { get; } = [];
        internal List<int> Ends { get; } = [];
        internal int[] PhantomX { get; } = new int[4];
        internal int[] PhantomY { get; } = new int[4];
    }

    /// <summary>True when the name belongs to a font that needs its instructions to draw at all.</summary>
    internal static bool IsTricky(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.Length > 7 && name[6] == '+') name = name[7..];
        foreach (string tricky in TrickyNames)
            if (name.Contains(tricky, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Runs the font and prep programs, or returns null when the face cannot be hinted.</summary>
    internal static TrueTypeHinter? TryCreate(TrueTypeFont font, TrueTypeOutlineReader reader)
    {
        try
        {
            var hinter = new TrueTypeHinter(font, reader);
            return hinter.Prepare() ? hinter : null;
        }
        catch (Exception exception) when (exception is HintingFault or IndexOutOfRangeException
            or ArgumentException or OverflowException or FormatException)
        {
            return null;
        }
    }

    private TrueTypeHinter(TrueTypeFont font, TrueTypeOutlineReader reader)
    {
        _font = font;
        _reader = reader;
        _scale = (int)(((long)Ppem * 64 << 16) / font.UnitsPerEm);
        var data = font.FontData.Span;
        if (font.TryGetTableRange("hhea", out int hhea, out int hheaLength) && hheaLength >= 36)
        {
            _ascender = BinaryPrimitives.ReadInt16BigEndian(data[(hhea + 4)..]);
            _descender = BinaryPrimitives.ReadInt16BigEndian(data[(hhea + 6)..]);
            _horizontalMetricCount = BinaryPrimitives.ReadUInt16BigEndian(data[(hhea + 34)..]);
        }
        if (font.TryGetTableRange("hmtx", out int hmtx, out int hmtxLength)) { _hmtx = hmtx; _hmtxLength = hmtxLength; }
        if (font.TryGetTableRange("cvt ", out int cvt, out int cvtLength))
        {
            _cvtUnits = new int[cvtLength / 2];
            for (int index = 0; index < _cvtUnits.Length; index++)
                _cvtUnits[index] = BinaryPrimitives.ReadInt16BigEndian(data[(cvt + index * 2)..]);
        }
        else _cvtUnits = [];
    }

    private byte[] Table(string tag) =>
        _font.TryGetTableRange(tag, out int offset, out int length)
            ? _font.FontData.Span.Slice(offset, length).ToArray() : [];

    private bool Prepare()
    {
        var data = _font.FontData.Span;
        int storage = 0, twilight = 0, stack = 0;
        if (_font.TryGetTableRange("maxp", out int maxp, out int maxpLength) && maxpLength >= 32)
        {
            twilight = BinaryPrimitives.ReadUInt16BigEndian(data[(maxp + 16)..]);
            storage = BinaryPrimitives.ReadUInt16BigEndian(data[(maxp + 18)..]);
            stack = BinaryPrimitives.ReadUInt16BigEndian(data[(maxp + 24)..]);
        }
        // Broken fonts understate their limits; FreeType adds the same slack.
        _stack = new int[stack + 32];
        _storage = new int[storage];
        _twilight = new Zone(twilight + 4, []);
        _cvt = new int[_cvtUnits.Length];
        for (int index = 0; index < _cvt.Length; index++) _cvt[index] = MulFix(_cvtUnits[index], _scale);
        _orusScale = _scale;

        _gs = GraphicsState.Default;
        _glyph = new Zone(0, []);
        _zp0 = _zp1 = _zp2 = _glyph;
        ComputeFunctions();
        _budget = MaxInstructions;
        Run(Table("fpgm"));

        _gs = GraphicsState.Default;
        _zp0 = _zp1 = _zp2 = _glyph;
        ComputeFunctions();
        _inPrep = true;
        _budget = MaxInstructions;
        try { Run(Table("prep")); }
        finally { _inPrep = false; }
        _definitionsSealed = true;

        // The MS rasterizer keeps none of these from the prep program.
        _gs.PvX = _gs.FvX = _gs.DvX = 0x4000;
        _gs.PvY = _gs.FvY = _gs.DvY = 0;
        _gs.Rp0 = _gs.Rp1 = _gs.Rp2 = 0;
        _gs.Gep0 = _gs.Gep1 = _gs.Gep2 = 1;
        _gs.Loop = 1;
        _defaultState = _gs;
        _cvtAfterPrep = (int[])_cvt.Clone();
        _storageAfterPrep = (int[])_storage.Clone();
        _twilightAfterPrep = _twilight.Clone();
        return (_defaultState.InstructControl & 1) == 0;
    }

    /// <summary>The grid-fitted outline of a glyph, or null to fall back to the plain outline.</summary>
    internal PdfGlyphOutline? Outline(ushort glyph)
    {
        if (_exhausted) return null;
        try
        {
            _cvt = (int[])_cvtAfterPrep.Clone();
            _storage = (int[])_storageAfterPrep.Clone();
            _twilight = _twilightAfterPrep.Clone();
            _budget = MaxInstructions;
            _components = 0;
            _points = 0;
            HintedGlyph? hinted = Load(glyph, 0);
            if (hinted is null || _exhausted) return null;
            double toEm = 1000d / (Ppem * 64d);
            int originX = hinted.PhantomX[0];
            var contours = new PdfGlyphContour[hinted.Ends.Count];
            int start = 0;
            for (int contour = 0; contour < contours.Length; contour++)
            {
                int end = hinted.Ends[contour];
                var points = new PdfGlyphPoint[end - start + 1];
                for (int point = start; point <= end; point++)
                    points[point - start] = new PdfGlyphPoint((hinted.X[point] - originX) * toEm,
                        hinted.Y[point] * toEm, (hinted.Tags[point] & OnCurve) != 0);
                contours[contour] = new PdfGlyphContour(Array.AsReadOnly(points));
                start = end + 1;
            }
            return new PdfGlyphOutline(Array.AsReadOnly(contours));
        }
        catch (Exception exception) when (exception is HintingFault or IndexOutOfRangeException
            or ArgumentException or OverflowException or FormatException
            or TrueTypeOutlineReader.GlyphRecursionException)
        {
            return null;
        }
    }

    private (int Advance, int SideBearing) HorizontalMetrics(ushort glyph)
    {
        var data = _font.FontData.Span;
        if (_hmtx == 0 || _horizontalMetricCount == 0) return (0, 0);
        int count = _horizontalMetricCount;
        int advanceIndex = Math.Min(glyph, count - 1);
        if (advanceIndex * 4 + 4 > _hmtxLength) return (0, 0);
        int advance = BinaryPrimitives.ReadUInt16BigEndian(data[(_hmtx + advanceIndex * 4)..]);
        int bearingOffset = glyph < count ? glyph * 4 + 2 : count * 4 + (glyph - count) * 2;
        int bearing = bearingOffset + 2 <= _hmtxLength
            ? BinaryPrimitives.ReadInt16BigEndian(data[(_hmtx + bearingOffset)..]) : 0;
        return (advance, bearing);
    }

    private void SetPhantoms(Zone zone, int first, ushort glyph, int xMin)
    {
        var (advance, bearing) = HorizontalMetrics(glyph);
        int[] unitsX = [xMin - bearing, xMin - bearing + advance, 0, 0];
        int[] unitsY = [0, 0, _ascender, _descender];
        for (int index = 0; index < 4; index++)
        {
            zone.OrusX[first + index] = unitsX[index];
            zone.OrusY[first + index] = unitsY[index];
            zone.CurX[first + index] = zone.OrgX[first + index] = MulFix(unitsX[index], _scale);
            zone.CurY[first + index] = zone.OrgY[first + index] = MulFix(unitsY[index], _scale);
        }
    }

    private HintedGlyph? Load(ushort glyph, int depth)
    {
        if (depth > 32) throw new TrueTypeOutlineReader.GlyphRecursionException();
        // Once the budget is spent the glyph falls back, so the remaining components are not walked.
        if (_exhausted) throw new HintingFault("The glyph ran too many instructions.");
        if (!_reader.TryGlyphRange(glyph, out ReadOnlySpan<byte> data)) return null;
        var result = new HintedGlyph();
        if (data.Length == 0)
        {
            var empty = new Zone(4, []);
            SetPhantoms(empty, 0, glyph, 0);
            for (int index = 0; index < 4; index++)
            {
                result.PhantomX[index] = RoundPixel(empty.CurX[index]);
                result.PhantomY[index] = RoundPixel(empty.CurY[index]);
            }
            return result;
        }
        int contourCount = BinaryPrimitives.ReadInt16BigEndian(data);
        int xMin = BinaryPrimitives.ReadInt16BigEndian(data[2..]);
        return contourCount < 0
            ? LoadCompound(glyph, data, xMin, depth, result)
            : LoadSimple(glyph, data, contourCount, xMin, result);
    }

    private HintedGlyph LoadSimple(ushort glyph, ReadOnlySpan<byte> data, int contourCount, int xMin,
        HintedGlyph result)
    {
        if (contourCount > 4_096 || data.Length < 10 + contourCount * 2 + 2)
            throw new FormatException("A TrueType simple glyph is invalid.");
        int position = 10;
        var ends = new int[contourCount];
        for (int contour = 0; contour < contourCount; contour++)
        {
            ends[contour] = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            if (contour > 0 && ends[contour] <= ends[contour - 1])
                throw new FormatException("TrueType contour endpoints are invalid.");
            position += 2;
        }
        int pointCount = contourCount == 0 ? 0 : ends[^1] + 1;
        int instructionLength = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
        position += 2;
        if (instructionLength > data.Length - position)
            throw new FormatException("TrueType glyph instructions are truncated.");
        byte[] instructions = data.Slice(position, instructionLength).ToArray();
        position += instructionLength;
        var flags = new byte[pointCount];
        for (int point = 0; point < pointCount;)
        {
            byte flag = data[position++];
            int repeat = 1;
            if ((flag & 0x08) != 0) repeat += data[position++];
            if (repeat > pointCount - point)
                throw new FormatException("A TrueType glyph flag repeat is invalid.");
            Array.Fill(flags, flag, point, repeat);
            point += repeat;
        }
        var zone = new Zone(pointCount + 4, ends);
        ReadCoordinates(data, ref position, zone.OrusX, flags, pointCount, 0x02, 0x10);
        ReadCoordinates(data, ref position, zone.OrusY, flags, pointCount, 0x04, 0x20);
        for (int point = 0; point < pointCount; point++)
        {
            zone.Tags[point] = (byte)(flags[point] & OnCurve);
            zone.CurX[point] = zone.OrgX[point] = MulFix(zone.OrusX[point], _scale);
            zone.CurY[point] = zone.OrgY[point] = MulFix(zone.OrusY[point], _scale);
        }
        SetPhantoms(zone, pointCount, glyph, xMin);
        Hint(zone, instructions, _scale);
        Collect(zone, pointCount, result);
        return result;
    }

    private static void Collect(Zone zone, int pointCount, HintedGlyph result)
    {
        for (int point = 0; point < pointCount; point++)
        {
            result.X.Add(zone.CurX[point]);
            result.Y.Add(zone.CurY[point]);
            result.Tags.Add((byte)(zone.Tags[point] & OnCurve));
        }
        result.Ends.AddRange(zone.Ends);
        for (int index = 0; index < 4; index++)
        {
            result.PhantomX[index] = zone.CurX[pointCount + index];
            result.PhantomY[index] = zone.CurY[pointCount + index];
        }
    }

    private HintedGlyph LoadCompound(ushort glyph, ReadOnlySpan<byte> data, int xMin, int depth,
        HintedGlyph result)
    {
        const int ArgumentsAreWords = 0x0001, ArgumentsAreCoordinates = 0x0002, RoundToGrid = 0x0004;
        const int HasScale = 0x0008, MoreComponents = 0x0020, HasXYScale = 0x0040, HasMatrix = 0x0080;
        const int HasInstructions = 0x0100, UseMyMetrics = 0x0200, ScaledOffset = 0x0800;
        var compound = new Zone(4, []);
        SetPhantoms(compound, 0, glyph, xMin);
        for (int index = 0; index < 4; index++)
        {
            result.PhantomX[index] = compound.CurX[index];
            result.PhantomY[index] = compound.CurY[index];
        }
        int position = 10, components = 0, flags;
        do
        {
            if (++components > 4_096 || position + 4 > data.Length)
                throw new FormatException("A compound TrueType glyph is invalid.");
            flags = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            ushort child = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            position += 4;
            int first, second;
            bool coordinates = (flags & ArgumentsAreCoordinates) != 0;
            if ((flags & ArgumentsAreWords) != 0)
            {
                first = coordinates ? BinaryPrimitives.ReadInt16BigEndian(data[position..])
                    : BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
                second = coordinates ? BinaryPrimitives.ReadInt16BigEndian(data[(position + 2)..])
                    : BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
                position += 4;
            }
            else
            {
                first = coordinates ? (sbyte)data[position] : data[position];
                second = coordinates ? (sbyte)data[position + 1] : data[position + 1];
                position += 2;
            }
            double a = 1, b = 0, c = 0, d = 1;
            if ((flags & HasScale) != 0) a = d = F2Dot14(data, ref position);
            else if ((flags & HasXYScale) != 0) { a = F2Dot14(data, ref position); d = F2Dot14(data, ref position); }
            else if ((flags & HasMatrix) != 0)
            {
                a = F2Dot14(data, ref position); b = F2Dot14(data, ref position);
                c = F2Dot14(data, ref position); d = F2Dot14(data, ref position);
            }
            if (++_components > TrueTypeOutlineReader.MaxComponentsPerGlyph)
                throw new TrueTypeOutlineReader.GlyphTooLargeException();
            HintedGlyph part = Load(child, depth + 1) ?? new HintedGlyph();
            _points += part.X.Count;
            if (_points > TrueTypeOutlineReader.MaxPointsPerGlyph)
                throw new TrueTypeOutlineReader.GlyphTooLargeException();
            bool transformed = a != 1 || b != 0 || c != 0 || d != 1;
            int baseCount = result.X.Count;
            for (int point = 0; point < part.X.Count; point++)
            {
                int x = part.X[point], y = part.Y[point];
                if (transformed)
                    (x, y) = ((int)Math.Round(a * x + c * y), (int)Math.Round(b * x + d * y));
                result.X.Add(x);
                result.Y.Add(y);
                result.Tags.Add(part.Tags[point]);
            }
            int offsetX, offsetY;
            if (coordinates)
            {
                double unitsX = first, unitsY = second;
                if ((flags & ScaledOffset) != 0)
                    (unitsX, unitsY) = (a * unitsX + c * unitsY, b * unitsX + d * unitsY);
                offsetX = MulFix((int)Math.Round(unitsX), _scale);
                offsetY = MulFix((int)Math.Round(unitsY), _scale);
                if ((flags & RoundToGrid) != 0) { offsetX = RoundPixel(offsetX); offsetY = RoundPixel(offsetY); }
            }
            else
            {
                int parent = first, own = baseCount + second;
                if (parent >= baseCount || own >= result.X.Count)
                    throw new FormatException("Compound TrueType glyph point matching is invalid.");
                offsetX = result.X[parent] - result.X[own];
                offsetY = result.Y[parent] - result.Y[own];
            }
            for (int point = baseCount; point < result.X.Count; point++)
            {
                result.X[point] += offsetX;
                result.Y[point] += offsetY;
            }
            foreach (int end in part.Ends) result.Ends.Add(end + baseCount);
            if ((flags & UseMyMetrics) != 0)
            {
                Array.Copy(part.PhantomX, result.PhantomX, 4);
                Array.Copy(part.PhantomY, result.PhantomY, 4);
            }
        }
        while ((flags & MoreComponents) != 0);

        byte[] instructions = [];
        if ((flags & HasInstructions) != 0 && position + 2 <= data.Length)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            if (length <= data.Length - position - 2)
                instructions = data.Slice(position + 2, length).ToArray();
        }
        int count = result.X.Count;
        if (instructions.Length == 0)
        {
            for (int index = 0; index < 4; index++)
            {
                result.PhantomX[index] = RoundPixel(result.PhantomX[index]);
                result.PhantomY[index] = RoundPixel(result.PhantomY[index]);
            }
            return result;
        }
        // The compound's own program works on the already hinted components.
        var zone = new Zone(count + 4, [.. result.Ends]);
        for (int point = 0; point < count; point++)
        {
            zone.CurX[point] = result.X[point];
            zone.CurY[point] = result.Y[point];
            zone.Tags[point] = result.Tags[point];
        }
        for (int index = 0; index < 4; index++)
        {
            zone.CurX[count + index] = result.PhantomX[index];
            zone.CurY[count + index] = result.PhantomY[index];
        }
        Array.Copy(zone.CurX, zone.OrusX, zone.Count);
        Array.Copy(zone.CurY, zone.OrusY, zone.Count);
        Array.Copy(zone.CurX, zone.OrgX, zone.Count);
        Array.Copy(zone.CurY, zone.OrgY, zone.Count);
        Hint(zone, instructions, 0x10000);
        var hinted = new HintedGlyph();
        Collect(zone, count, hinted);
        return hinted;
    }

    private void Hint(Zone zone, byte[] instructions, int orusScale)
    {
        int n = zone.Count;
        zone.CurX[n - 4] = RoundPixel(zone.CurX[n - 4]);
        zone.CurX[n - 3] = RoundPixel(zone.CurX[n - 3]);
        zone.CurY[n - 2] = RoundPixel(zone.CurY[n - 2]);
        zone.CurY[n - 1] = RoundPixel(zone.CurY[n - 1]);
        if (instructions.Length == 0 || (_defaultState.InstructControl & 1) != 0) return;
        _gs = (_defaultState.InstructControl & 2) != 0 ? GraphicsState.Default : _defaultState;
        _glyph = zone;
        _zp0 = _zp1 = _zp2 = zone;
        _orusScale = orusScale;
        ComputeFunctions();
        try { Run(instructions); }
        catch (HintingFault)
        {
            // Keep what the program did before it faulted, unless it never finished.
            if (_budget < 0) _exhausted = true;
        }
    }

    private static double F2Dot14(ReadOnlySpan<byte> data, ref int position)
    {
        if (position + 2 > data.Length)
            throw new FormatException("A compound TrueType glyph transform is truncated.");
        double value = BinaryPrimitives.ReadInt16BigEndian(data[position..]) / 16384d;
        position += 2;
        return value;
    }

    private static void ReadCoordinates(ReadOnlySpan<byte> data, ref int position, int[] coordinates,
        byte[] flags, int count, byte shortMask, byte sameMask)
    {
        int current = 0;
        for (int point = 0; point < count; point++)
        {
            byte flag = flags[point];
            int delta;
            if ((flag & shortMask) != 0)
            {
                int magnitude = data[position++];
                delta = (flag & sameMask) != 0 ? magnitude : -magnitude;
            }
            else if ((flag & sameMask) != 0) delta = 0;
            else
            {
                delta = BinaryPrimitives.ReadInt16BigEndian(data[position..]);
                position += 2;
            }
            current = checked(current + delta);
            coordinates[point] = current;
        }
    }

    // ------------------------------------------------------------------------------------------
    // Fixed-point helpers, matching FreeType's rounding.
    // ------------------------------------------------------------------------------------------

    private static int Clamp(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    private static int MulDiv(long a, long b, long c)
    {
        int sign = 1;
        if (a < 0) { a = -a; sign = -sign; }
        if (b < 0) { b = -b; sign = -sign; }
        if (c < 0) { c = -c; sign = -sign; }
        if (c == 0) return sign * int.MaxValue;
        Int128 value = ((Int128)a * b + (c >> 1)) / c;
        return Clamp((long)Int128.Clamp(value, long.MinValue, long.MaxValue) * sign);
    }

    private static int MulDivNoRound(long a, long b, long c)
    {
        int sign = 1;
        if (a < 0) { a = -a; sign = -sign; }
        if (b < 0) { b = -b; sign = -sign; }
        if (c < 0) { c = -c; sign = -sign; }
        if (c == 0) return sign * int.MaxValue;
        Int128 value = (Int128)a * b / c;
        return Clamp((long)Int128.Clamp(value, long.MinValue, long.MaxValue) * sign);
    }

    private static int MulFix(long a, long b)
    {
        int sign = (a < 0) ^ (b < 0) ? -1 : 1;
        long value = (Math.Abs(a) * Math.Abs(b) + 0x8000) >> 16;
        return Clamp(value * sign);
    }

    private static int MulFix14(long a, long b)
    {
        int sign = (a < 0) ^ (b < 0) ? -1 : 1;
        long value = (Math.Abs(a) * Math.Abs(b) + 0x2000) >> 14;
        return Clamp(value * sign);
    }

    private static int DotFix14(long ax, long ay, long bx, long by)
    {
        long m = ax * bx + ay * by;
        return Clamp((m + 0x2000 + (m >> 63)) >> 14);
    }

    private static int RoundPixel(int value) => (int)((value + 32L) & ~63L);

    private int Project(long dx, long dy) => DotFix14(dx, dy, _gs.PvX, _gs.PvY);

    private int DualProject(long dx, long dy) => DotFix14(dx, dy, _gs.DvX, _gs.DvY);

    private void ComputeFunctions()
    {
        _fdotp = (int)(((long)_gs.PvX * _gs.FvX + (long)_gs.PvY * _gs.FvY) >> 14);
        if (Math.Abs(_fdotp) < 0x400) _fdotp = 0x4000;
    }

    private static void Normalize(long x, long y, out int resultX, out int resultY, int keepX, int keepY)
    {
        if (x == 0 && y == 0) { resultX = keepX; resultY = keepY; return; }
        double length = Math.Sqrt((double)x * x + (double)y * y);
        resultX = (int)Math.Round(x * 16384d / length);
        resultY = (int)Math.Round(y * 16384d / length);
    }

    private int Round(long distance) => Round(distance, _gs.Round);

    private int Round(long distance, RoundState state)
    {
        long value;
        switch (state)
        {
            case RoundState.HalfGrid:
                if (distance >= 0) { value = (distance & ~63L) + 32; if (value < 0) value = 32; }
                else { value = -(((-distance) & ~63L) + 32); if (value > 0) value = -32; }
                break;
            case RoundState.Grid:
                if (distance >= 0) { value = (distance + 32) & ~63L; if (value < 0) value = 0; }
                else { value = -((-distance + 32) & ~63L); if (value > 0) value = 0; }
                break;
            case RoundState.DoubleGrid:
                if (distance >= 0) { value = (distance + 16) & ~31L; if (value < 0) value = 0; }
                else { value = -((-distance + 16) & ~31L); if (value > 0) value = 0; }
                break;
            case RoundState.DownToGrid:
                if (distance >= 0) { value = distance & ~63L; if (value < 0) value = 0; }
                else { value = -((-distance) & ~63L); if (value > 0) value = 0; }
                break;
            case RoundState.UpToGrid:
                if (distance >= 0) { value = (distance + 63) & ~63L; if (value < 0) value = 0; }
                else { value = -((-distance + 63) & ~63L); if (value > 0) value = 0; }
                break;
            case RoundState.Super:
                if (distance >= 0)
                {
                    value = ((distance - _gs.Phase + _gs.Threshold) & -(long)_gs.Period) + _gs.Phase;
                    if (value < 0) value = _gs.Phase;
                }
                else
                {
                    value = -((_gs.Phase - distance + _gs.Threshold) & -(long)_gs.Period) - _gs.Phase;
                    if (value > 0) value = -_gs.Phase;
                }
                break;
            case RoundState.Super45:
                if (distance >= 0)
                {
                    value = (distance - _gs.Phase + _gs.Threshold) / _gs.Period * _gs.Period + _gs.Phase;
                    if (value < 0) value = _gs.Phase;
                }
                else
                {
                    value = -((_gs.Phase - distance + _gs.Threshold) / _gs.Period * _gs.Period) - _gs.Phase;
                    if (value > 0) value = -_gs.Phase;
                }
                break;
            default:
                value = distance;
                break;
        }
        return Clamp(value);
    }

    private void SetSuperRound(int gridPeriod, int selector)
    {
        int period = (selector & 0xC0) switch { 0 => gridPeriod / 2, 0x80 => gridPeriod * 2, _ => gridPeriod };
        int phase = (selector & 0x30) switch { 0 => 0, 0x10 => period / 4, 0x20 => period / 2, _ => period * 3 / 4 };
        int threshold = (selector & 0x0F) == 0 ? period - 1 : ((selector & 0x0F) - 4) * period / 8;
        _gs.Period = Math.Max(1, period >> 8);
        _gs.Phase = phase >> 8;
        _gs.Threshold = threshold >> 8;
    }

    // ------------------------------------------------------------------------------------------
    // Point moves.
    // ------------------------------------------------------------------------------------------

    private void Move(Zone zone, int point, long distance)
    {
        if (_gs.FvX != 0)
        {
            zone.CurX[point] = Clamp(zone.CurX[point] + (long)MulDiv(distance, _gs.FvX, _fdotp));
            zone.Tags[point] |= TouchX;
        }
        if (_gs.FvY != 0)
        {
            zone.CurY[point] = Clamp(zone.CurY[point] + (long)MulDiv(distance, _gs.FvY, _fdotp));
            zone.Tags[point] |= TouchY;
        }
    }

    private void MoveOriginal(Zone zone, int point, long distance)
    {
        if (_gs.FvX != 0) zone.OrgX[point] = Clamp(zone.OrgX[point] + (long)MulDiv(distance, _gs.FvX, _fdotp));
        if (_gs.FvY != 0) zone.OrgY[point] = Clamp(zone.OrgY[point] + (long)MulDiv(distance, _gs.FvY, _fdotp));
    }

    private void MoveZp2(int point, int dx, int dy, bool touch)
    {
        if (_gs.FvX != 0)
        {
            _zp2.CurX[point] = Clamp(_zp2.CurX[point] + (long)dx);
            if (touch) _zp2.Tags[point] |= TouchX;
        }
        if (_gs.FvY != 0)
        {
            _zp2.CurY[point] = Clamp(_zp2.CurY[point] + (long)dy);
            if (touch) _zp2.Tags[point] |= TouchY;
        }
    }

    private static bool InZone(Zone zone, int point) => (uint)point < (uint)zone.Count;

    // Unscaled distance between two points' original positions, as a 26.6 value.
    private int OriginalDistance(Zone a, int pa, Zone b, int pb, bool twilight)
    {
        if (twilight) return DualProject((long)a.OrgX[pa] - b.OrgX[pb], (long)a.OrgY[pa] - b.OrgY[pb]);
        return DualProject(MulFix((long)a.OrusX[pa] - b.OrusX[pb], _orusScale),
            MulFix((long)a.OrusY[pa] - b.OrusY[pb], _orusScale));
    }

    private Zone ZoneFor(int number) => number switch
    {
        0 => _twilight,
        1 => _glyph,
        _ => throw new HintingFault("A zone pointer is out of range."),
    };

    // ------------------------------------------------------------------------------------------
    // The interpreter.
    // ------------------------------------------------------------------------------------------

    private int Pop()
    {
        if (_sp <= 0) throw new HintingFault("The instruction stack underflowed.");
        return _stack[--_sp];
    }

    private void Push(int value)
    {
        if (_sp >= _stack.Length) throw new HintingFault("The instruction stack overflowed.");
        _stack[_sp++] = value;
    }

    private static int InstructionLength(byte[] code, int ip)
    {
        byte op = code[ip];
        int length = op switch
        {
            0x40 => ip + 1 < code.Length ? 2 + code[ip + 1] : -1,
            0x41 => ip + 1 < code.Length ? 2 + 2 * code[ip + 1] : -1,
            >= 0xB0 and <= 0xB7 => 1 + (op - 0xAF),
            >= 0xB8 and <= 0xBF => 1 + 2 * (op - 0xB7),
            _ => 1,
        };
        if (length < 0 || ip + length > code.Length) throw new HintingFault("An instruction is truncated.");
        return length;
    }

    private void Run(byte[] code)
    {
        _code = code;
        _ip = 0;
        _sp = 0;
        _calls.Clear();
        while (true)
        {
            if (_ip >= _code.Length)
            {
                if (_calls.Count == 0) return;
                throw new HintingFault("A function ran past the end of its program.");
            }
            if (--_budget < 0) throw new HintingFault("The program ran too many instructions.");
            _opcode = _code[_ip];
            _next = _ip + InstructionLength(_code, _ip);
            Execute(_opcode);
            if ((uint)_next > (uint)_code.Length) throw new HintingFault("A jump left the program.");
            _ip = _next;
        }
    }

    private void Jump(int offset)
    {
        if (offset == 0 && _sp == 0) throw new HintingFault("A jump goes nowhere.");
        _next = _ip + offset;
        if (_next < 0) throw new HintingFault("A jump left the program.");
    }

    private void SkipConditional(bool stopAtElse)
    {
        int depth = 1;
        int ip = _next;
        while (ip < _code.Length)
        {
            byte op = _code[ip];
            int length = InstructionLength(_code, ip);
            if (op == 0x58) depth++;
            else if (op == 0x1B && depth == 1 && stopAtElse) { _next = ip + length; return; }
            else if (op == 0x59 && --depth == 0) { _next = ip + length; return; }
            ip += length;
        }
        throw new HintingFault("An IF has no matching EIF.");
    }

    private Definition Define()
    {
        int start = _next;
        int ip = start;
        while (ip < _code.Length)
        {
            byte op = _code[ip];
            int length = InstructionLength(_code, ip);
            if (op is 0x2C or 0x89) throw new HintingFault("Definitions cannot nest.");
            if (op == 0x2D) { _next = ip + length; return new Definition(_code, start); }
            ip += length;
        }
        throw new HintingFault("A definition has no ENDF.");
    }

    private void Call(Definition definition, int count)
    {
        if (count <= 0) return;
        if (_calls.Count >= MaxCallDepth) throw new HintingFault("Calls nest too deeply.");
        _calls.Push(new Frame(_code, _next, definition) { Count = count });
        _code = definition.Code;
        _next = definition.Start;
    }

    private int Ppem2 => Ppem;

    private void Execute(byte op)
    {
        switch (op)
        {
            case 0x00: case 0x01: // SVTCA
            {
                int x = (op & 1) << 14, y = x ^ 0x4000;
                _gs.PvX = _gs.FvX = _gs.DvX = x;
                _gs.PvY = _gs.FvY = _gs.DvY = y;
                ComputeFunctions();
                break;
            }
            case 0x02: case 0x03: // SPVTCA
            {
                int x = (op & 1) << 14, y = x ^ 0x4000;
                _gs.PvX = _gs.DvX = x;
                _gs.PvY = _gs.DvY = y;
                ComputeFunctions();
                break;
            }
            case 0x04: case 0x05: // SFVTCA
            {
                int x = (op & 1) << 14, y = x ^ 0x4000;
                _gs.FvX = x;
                _gs.FvY = y;
                ComputeFunctions();
                break;
            }
            case 0x06: case 0x07: case 0x08: case 0x09: // SPVTL, SFVTL
            {
                int p2 = Pop(), p1 = Pop();
                if (!InZone(_zp1, p1) || !InZone(_zp2, p2)) break;
                long a = (long)_zp1.CurX[p1] - _zp2.CurX[p2];
                long b = (long)_zp1.CurY[p1] - _zp2.CurY[p2];
                bool perpendicular = (op & 1) != 0;
                if (a == 0 && b == 0) { a = 0x4000; perpendicular = false; }
                if (perpendicular) (a, b) = (-b, a);
                if (op < 0x08)
                {
                    Normalize(a, b, out _gs.PvX, out _gs.PvY, _gs.PvX, _gs.PvY);
                    _gs.DvX = _gs.PvX; _gs.DvY = _gs.PvY;
                }
                else Normalize(a, b, out _gs.FvX, out _gs.FvY, _gs.FvX, _gs.FvY);
                ComputeFunctions();
                break;
            }
            case 0x0A: case 0x0B: // SPVFS, SFVFS
            {
                short y = (short)Pop(), x = (short)Pop();
                if (op == 0x0A)
                {
                    Normalize(x, y, out _gs.PvX, out _gs.PvY, _gs.PvX, _gs.PvY);
                    _gs.DvX = _gs.PvX; _gs.DvY = _gs.PvY;
                }
                else Normalize(x, y, out _gs.FvX, out _gs.FvY, _gs.FvX, _gs.FvY);
                ComputeFunctions();
                break;
            }
            case 0x0C: Push(_gs.PvX); Push(_gs.PvY); break; // GPV
            case 0x0D: Push(_gs.FvX); Push(_gs.FvY); break; // GFV
            case 0x0E: _gs.FvX = _gs.PvX; _gs.FvY = _gs.PvY; ComputeFunctions(); break; // SFVTPV
            case 0x0F: Isect(); break;
            case 0x10: _gs.Rp0 = Pop(); break;
            case 0x11: _gs.Rp1 = Pop(); break;
            case 0x12: _gs.Rp2 = Pop(); break;
            case 0x13: { int zone = Pop(); _zp0 = ZoneFor(zone); _gs.Gep0 = zone; break; }
            case 0x14: { int zone = Pop(); _zp1 = ZoneFor(zone); _gs.Gep1 = zone; break; }
            case 0x15: { int zone = Pop(); _zp2 = ZoneFor(zone); _gs.Gep2 = zone; break; }
            case 0x16: // SZPS
            {
                int zone = Pop();
                _zp0 = _zp1 = _zp2 = ZoneFor(zone);
                _gs.Gep0 = _gs.Gep1 = _gs.Gep2 = zone;
                break;
            }
            case 0x17: // SLOOP
            {
                int count = Pop();
                if (count < 0) throw new HintingFault("A loop count is negative.");
                _gs.Loop = Math.Min(count, 0xFFFF);
                break;
            }
            case 0x18: _gs.Round = RoundState.Grid; break;
            case 0x19: _gs.Round = RoundState.HalfGrid; break;
            case 0x1A: _gs.MinimumDistance = Pop(); break;
            case 0x1B: SkipConditional(stopAtElse: false); break; // ELSE reached from the true branch
            case 0x1C: Jump(Pop()); break; // JMPR
            case 0x1D: _gs.ControlValueCutIn = Pop(); break;
            case 0x1E: _gs.SingleWidthCutIn = Pop(); break;
            case 0x1F: _gs.SingleWidthValue = MulFix(Pop(), _scale); break;
            case 0x20: { int value = Pop(); Push(value); Push(value); break; } // DUP
            case 0x21: Pop(); break; // POP
            case 0x22: _sp = 0; break; // CLEAR
            case 0x23: { int b = Pop(), a = Pop(); Push(b); Push(a); break; } // SWAP
            case 0x24: Push(_sp); break; // DEPTH
            case 0x25: // CINDEX
            {
                int index = Pop();
                Push(index > 0 && index <= _sp ? _stack[_sp - index] : 0);
                break;
            }
            case 0x26: // MINDEX
            {
                int index = Pop();
                if (index <= 0 || index > _sp) throw new HintingFault("MINDEX is out of range.");
                int value = _stack[_sp - index];
                Array.Copy(_stack, _sp - index + 1, _stack, _sp - index, index - 1);
                _stack[_sp - 1] = value;
                break;
            }
            case 0x27: // ALIGNPTS
            {
                int p2 = Pop(), p1 = Pop();
                if (!InZone(_zp1, p1) || !InZone(_zp0, p2)) break;
                int distance = Project((long)_zp0.CurX[p2] - _zp1.CurX[p1], (long)_zp0.CurY[p2] - _zp1.CurY[p1]) / 2;
                Move(_zp1, p1, distance);
                Move(_zp0, p2, -distance);
                break;
            }
            case 0x29: // UTP
            {
                int point = Pop();
                if (!InZone(_zp0, point)) break;
                byte mask = 0xFF;
                if (_gs.FvX != 0) mask &= unchecked((byte)~TouchX);
                if (_gs.FvY != 0) mask &= unchecked((byte)~TouchY);
                _zp0.Tags[point] &= mask;
                break;
            }
            case 0x2A: // LOOPCALL
            {
                int function = Pop(), count = Pop();
                if (!_functions.TryGetValue(function, out Definition? definition))
                    throw new HintingFault("LOOPCALL names an undefined function.");
                Call(definition, count);
                break;
            }
            case 0x2B: // CALL
            {
                int function = Pop();
                if (!_functions.TryGetValue(function, out Definition? definition))
                    throw new HintingFault("CALL names an undefined function.");
                Call(definition, 1);
                break;
            }
            case 0x2C: // FDEF
            {
                int function = Pop();
                if (_definitionsSealed) throw new HintingFault("FDEF outside the font and prep programs.");
                if (_functions.Count >= 65_536 && !_functions.ContainsKey(function))
                    throw new HintingFault("Too many functions.");
                _functions[function] = Define();
                break;
            }
            case 0x2D: // ENDF
            {
                if (_calls.Count == 0) throw new HintingFault("ENDF outside a function.");
                Frame frame = _calls.Peek();
                if (--frame.Count > 0) _next = frame.Definition.Start;
                else
                {
                    _calls.Pop();
                    _code = frame.ReturnCode;
                    _next = frame.ReturnIp;
                }
                break;
            }
            case 0x2E: case 0x2F: // MDAP
            {
                int point = Pop();
                if (!InZone(_zp0, point)) break;
                int distance = 0;
                if ((op & 1) != 0)
                {
                    int current = Project(_zp0.CurX[point], _zp0.CurY[point]);
                    distance = Round(current) - current;
                }
                Move(_zp0, point, distance);
                _gs.Rp0 = _gs.Rp1 = point;
                break;
            }
            case 0x30: case 0x31: Iup(x: (op & 1) != 0); break;
            case 0x32: case 0x33: Shp(); break;
            case 0x34: case 0x35: Shc(); break;
            case 0x36: case 0x37: Shz(); break;
            case 0x38: Shpix(); break;
            case 0x39: Ip(); break;
            case 0x3A: case 0x3B: Msirp(); break;
            case 0x3C: Alignrp(); break;
            case 0x3D: _gs.Round = RoundState.DoubleGrid; break;
            case 0x3E: case 0x3F: Miap(); break;
            case 0x40: // NPUSHB
            {
                int count = _code[_ip + 1];
                for (int index = 0; index < count; index++) Push(_code[_ip + 2 + index]);
                break;
            }
            case 0x41: // NPUSHW
            {
                int count = _code[_ip + 1];
                for (int index = 0; index < count; index++)
                    Push((short)(_code[_ip + 2 + index * 2] << 8 | _code[_ip + 3 + index * 2]));
                break;
            }
            case 0x42: // WS
            {
                int value = Pop(), index = Pop();
                if ((uint)index < (uint)_storage.Length) _storage[index] = value;
                break;
            }
            case 0x43: // RS
            {
                int index = Pop();
                Push((uint)index < (uint)_storage.Length ? _storage[index] : 0);
                break;
            }
            case 0x44: // WCVTP
            {
                int value = Pop(), index = Pop();
                if ((uint)index < (uint)_cvt.Length) _cvt[index] = value;
                break;
            }
            case 0x45: // RCVT
            {
                int index = Pop();
                Push((uint)index < (uint)_cvt.Length ? _cvt[index] : 0);
                break;
            }
            case 0x46: case 0x47: // GC
            {
                int point = Pop();
                if (!InZone(_zp2, point)) { Push(0); break; }
                Push((op & 1) != 0 ? DualProject(_zp2.OrgX[point], _zp2.OrgY[point])
                    : Project(_zp2.CurX[point], _zp2.CurY[point]));
                break;
            }
            case 0x48: // SCFS
            {
                int value = Pop(), point = Pop();
                if (!InZone(_zp2, point)) break;
                int current = Project(_zp2.CurX[point], _zp2.CurY[point]);
                Move(_zp2, point, (long)value - current);
                if (_gs.Gep2 == 0)
                {
                    _zp2.OrgX[point] = _zp2.CurX[point];
                    _zp2.OrgY[point] = _zp2.CurY[point];
                }
                break;
            }
            case 0x49: case 0x4A: // MD
            {
                int k = Pop(), l = Pop();
                if (!InZone(_zp0, l) || !InZone(_zp1, k)) { Push(0); break; }
                if ((op & 1) != 0)
                    Push(Project((long)_zp0.CurX[l] - _zp1.CurX[k], (long)_zp0.CurY[l] - _zp1.CurY[k]));
                else
                    Push(OriginalDistance(_zp0, l, _zp1, k, _gs.Gep0 == 0 || _gs.Gep1 == 0));
                break;
            }
            case 0x4B: Push(Ppem2); break; // MPPEM
            case 0x4C: Push(Ppem2); break; // MPS: FreeType returns the ppem too
            case 0x4D: _gs.AutoFlip = true; break;
            case 0x4E: _gs.AutoFlip = false; break;
            case 0x4F: Pop(); break; // DEBUG
            case 0x50: { int b = Pop(), a = Pop(); Push(a < b ? 1 : 0); break; }
            case 0x51: { int b = Pop(), a = Pop(); Push(a <= b ? 1 : 0); break; }
            case 0x52: { int b = Pop(), a = Pop(); Push(a > b ? 1 : 0); break; }
            case 0x53: { int b = Pop(), a = Pop(); Push(a >= b ? 1 : 0); break; }
            case 0x54: { int b = Pop(), a = Pop(); Push(a == b ? 1 : 0); break; }
            case 0x55: { int b = Pop(), a = Pop(); Push(a != b ? 1 : 0); break; }
            case 0x56: Push((Round(Pop()) & 127) == 64 ? 1 : 0); break; // ODD
            case 0x57: Push((Round(Pop()) & 127) == 0 ? 1 : 0); break; // EVEN
            case 0x58: if (Pop() == 0) SkipConditional(stopAtElse: true); break; // IF
            case 0x59: break; // EIF
            case 0x5A: { int b = Pop(), a = Pop(); Push(a != 0 && b != 0 ? 1 : 0); break; }
            case 0x5B: { int b = Pop(), a = Pop(); Push(a != 0 || b != 0 ? 1 : 0); break; }
            case 0x5C: Push(Pop() == 0 ? 1 : 0); break;
            case 0x5D: case 0x71: case 0x72: DeltaPoint(op); break;
            case 0x5E: _gs.DeltaBase = Pop(); break;
            case 0x5F: // SDS
            {
                int shift = Pop();
                if (shift is < 0 or > 6) throw new HintingFault("SDS is out of range.");
                _gs.DeltaShift = shift;
                break;
            }
            case 0x60: { int b = Pop(), a = Pop(); Push(unchecked(a + b)); break; }
            case 0x61: { int b = Pop(), a = Pop(); Push(unchecked(a - b)); break; }
            case 0x62: // DIV
            {
                int b = Pop(), a = Pop();
                if (b == 0) throw new HintingFault("Division by zero.");
                Push(MulDivNoRound(a, 64, b));
                break;
            }
            case 0x63: { int b = Pop(), a = Pop(); Push(MulDiv(a, b, 64)); break; } // MUL
            case 0x64: { int a = Pop(); Push(a == int.MinValue ? int.MaxValue : Math.Abs(a)); break; }
            case 0x65: { int a = Pop(); Push(unchecked(-a)); break; }
            case 0x66: Push(Pop() & ~63); break; // FLOOR
            case 0x67: Push(Clamp((Pop() + 63L) & ~63L)); break; // CEILING
            case 0x68: case 0x69: case 0x6A: case 0x6B: Push(Round(Pop())); break; // ROUND
            case 0x6C: case 0x6D: case 0x6E: case 0x6F: break; // NROUND leaves the value as it is
            case 0x70: // WCVTF
            {
                int value = Pop(), index = Pop();
                if ((uint)index < (uint)_cvt.Length) _cvt[index] = MulFix(value, _scale);
                break;
            }
            case 0x73: case 0x74: case 0x75: DeltaCvt(op); break;
            case 0x76: SetSuperRound(0x4000, Pop()); _gs.Round = RoundState.Super; break;
            case 0x77: SetSuperRound(0x2D41, Pop()); _gs.Round = RoundState.Super45; break;
            case 0x78: { int condition = Pop(), offset = Pop(); if (condition != 0) Jump(offset); break; } // JROT
            case 0x79: { int condition = Pop(), offset = Pop(); if (condition == 0) Jump(offset); break; } // JROF
            case 0x7A: _gs.Round = RoundState.Off; break;
            case 0x7C: _gs.Round = RoundState.UpToGrid; break;
            case 0x7D: _gs.Round = RoundState.DownToGrid; break;
            case 0x7E: case 0x7F: Pop(); break; // SANGW, AA
            case 0x80: // FLIPPT
            {
                for (; _gs.Loop > 0; _gs.Loop--)
                {
                    int point = Pop();
                    if (InZone(_glyph, point)) _glyph.Tags[point] ^= OnCurve;
                }
                _gs.Loop = 1;
                break;
            }
            case 0x81: case 0x82: // FLIPRGON, FLIPRGOFF
            {
                int high = Pop(), low = Pop();
                if (!InZone(_glyph, high) || !InZone(_glyph, low)) break;
                for (int point = low; point <= high; point++)
                    _glyph.Tags[point] = op == 0x81 ? (byte)(_glyph.Tags[point] | OnCurve)
                        : (byte)(_glyph.Tags[point] & ~OnCurve);
                break;
            }
            case 0x85: Pop(); break; // SCANCTRL
            case 0x86: case 0x87: Sdpvtl(op); break;
            case 0x88: // GETINFO
            {
                int selector = Pop();
                int result = 0;
                if ((selector & 1) != 0) result = 35;
                if ((selector & 32) != 0) result |= 1 << 12;
                Push(result);
                break;
            }
            case 0x89: // IDEF
            {
                int opcode = Pop();
                if (_definitionsSealed) throw new HintingFault("IDEF outside the font and prep programs.");
                _instructionDefinitions[opcode & 0xFF] = Define();
                break;
            }
            case 0x8A: // ROLL
            {
                int c = Pop(), b = Pop(), a = Pop();
                Push(b); Push(c); Push(a);
                break;
            }
            case 0x8B: { int b = Pop(), a = Pop(); Push(Math.Max(a, b)); break; }
            case 0x8C: { int b = Pop(), a = Pop(); Push(Math.Min(a, b)); break; }
            case 0x8D: Pop(); break; // SCANTYPE
            case 0x8E: // INSTCTRL
            {
                int selector = Pop(), value = Pop();
                if (!_inPrep) break;
                if (selector is < 1 or > 3) throw new HintingFault("INSTCTRL selector is out of range.");
                int bit = 1 << (selector - 1);
                _gs.InstructControl = (_gs.InstructControl & ~bit) | (value != 0 ? bit : 0);
                break;
            }
            case >= 0xB0 and <= 0xB7: // PUSHB
                for (int index = 0; index <= op - 0xB0; index++) Push(_code[_ip + 1 + index]);
                break;
            case >= 0xB8 and <= 0xBF: // PUSHW
                for (int index = 0; index <= op - 0xB8; index++)
                    Push((short)(_code[_ip + 1 + index * 2] << 8 | _code[_ip + 2 + index * 2]));
                break;
            case >= 0xC0 and <= 0xDF: Mdrp(op); break;
            case >= 0xE0: Mirp(op); break;
            default:
                if (_instructionDefinitions.TryGetValue(op, out Definition? defined)) Call(defined, 1);
                else throw new HintingFault($"Opcode 0x{op:X2} is not defined.");
                break;
        }
    }

    private void Isect()
    {
        int b1 = Pop(), b0 = Pop(), a1 = Pop(), a0 = Pop(), point = Pop();
        if (!InZone(_zp2, point) || !InZone(_zp1, a0) || !InZone(_zp1, a1)
            || !InZone(_zp0, b0) || !InZone(_zp0, b1)) return;
        long dbx = (long)_zp0.CurX[b1] - _zp0.CurX[b0], dby = (long)_zp0.CurY[b1] - _zp0.CurY[b0];
        long dax = (long)_zp1.CurX[a1] - _zp1.CurX[a0], day = (long)_zp1.CurY[a1] - _zp1.CurY[a0];
        long dx = (long)_zp0.CurX[b0] - _zp1.CurX[a0], dy = (long)_zp0.CurY[b0] - _zp1.CurY[a0];
        long discriminant = (long)MulDiv(dax, -dby, 0x40) + MulDiv(day, dbx, 0x40);
        long dot = (long)MulDiv(dax, dbx, 0x40) + MulDiv(day, dby, 0x40);
        if (19 * Math.Abs(discriminant) > Math.Abs(dot))
        {
            long value = (long)MulDiv(dx, -dby, 0x40) + MulDiv(dy, dbx, 0x40);
            _zp2.CurX[point] = Clamp(_zp1.CurX[a0] + (long)MulDiv(value, dax, discriminant));
            _zp2.CurY[point] = Clamp(_zp1.CurY[a0] + (long)MulDiv(value, day, discriminant));
        }
        else
        {
            _zp2.CurX[point] = Clamp(((long)_zp1.CurX[a0] + _zp1.CurX[a1] + _zp0.CurX[b0] + _zp0.CurX[b1]) / 4);
            _zp2.CurY[point] = Clamp(((long)_zp1.CurY[a0] + _zp1.CurY[a1] + _zp0.CurY[b0] + _zp0.CurY[b1]) / 4);
        }
        _zp2.Tags[point] |= TouchX | TouchY;
    }

    private void Sdpvtl(byte op)
    {
        int p1 = Pop(), p2 = Pop();
        if (!InZone(_zp1, p2) || !InZone(_zp2, p1)) return;
        bool perpendicular = (op & 1) != 0;
        long a = (long)_zp1.OrgX[p2] - _zp2.OrgX[p1], b = (long)_zp1.OrgY[p2] - _zp2.OrgY[p1];
        bool rotate = perpendicular;
        if (a == 0 && b == 0) { a = 0x4000; rotate = false; }
        if (rotate) (a, b) = (-b, a);
        Normalize(a, b, out _gs.DvX, out _gs.DvY, _gs.DvX, _gs.DvY);
        a = (long)_zp1.CurX[p2] - _zp2.CurX[p1];
        b = (long)_zp1.CurY[p2] - _zp2.CurY[p1];
        rotate = perpendicular;
        if (a == 0 && b == 0) { a = 0x4000; rotate = false; }
        if (rotate) (a, b) = (-b, a);
        Normalize(a, b, out _gs.PvX, out _gs.PvY, _gs.PvX, _gs.PvY);
        ComputeFunctions();
    }

    private bool PointDisplacement(out int dx, out int dy, out Zone zone, out int reference)
    {
        if ((_opcode & 1) != 0) { zone = _zp0; reference = _gs.Rp1; }
        else { zone = _zp1; reference = _gs.Rp2; }
        dx = dy = 0;
        if (!InZone(zone, reference)) return false;
        int distance = Project((long)zone.CurX[reference] - zone.OrgX[reference],
            (long)zone.CurY[reference] - zone.OrgY[reference]);
        dx = MulDiv(distance, _gs.FvX, _fdotp);
        dy = MulDiv(distance, _gs.FvY, _fdotp);
        return true;
    }

    private void Shp()
    {
        bool valid = PointDisplacement(out int dx, out int dy, out _, out _);
        for (; _gs.Loop > 0; _gs.Loop--)
        {
            int point = Pop();
            if (valid && InZone(_zp2, point)) MoveZp2(point, dx, dy, touch: true);
        }
        _gs.Loop = 1;
    }

    private void Shc()
    {
        int contour = Pop();
        if (!PointDisplacement(out int dx, out int dy, out Zone zone, out int reference)) return;
        int[] ends = _zp2.Ends;
        if ((uint)contour >= (uint)ends.Length) return;
        int start = contour == 0 ? 0 : ends[contour - 1] + 1;
        int limit = Math.Min(ends[contour] + 1, _zp2.Count);
        for (int point = start; point < limit; point++)
            if (!ReferenceEquals(zone, _zp2) || point != reference) MoveZp2(point, dx, dy, touch: true);
    }

    private void Shz()
    {
        int zoneNumber = Pop();
        if ((uint)zoneNumber > 1) throw new HintingFault("SHZ zone is out of range.");
        if (!PointDisplacement(out int dx, out int dy, out Zone zone, out int reference)) return;
        int limit = _gs.Gep2 == 0 ? _zp2.Count
            : _zp2.Ends.Length > 0 ? Math.Min(_zp2.Ends[^1] + 1, _zp2.Count) : 0;
        for (int point = 0; point < limit; point++)
            if (!ReferenceEquals(zone, _zp2) || point != reference) MoveZp2(point, dx, dy, touch: false);
    }

    private void Shpix()
    {
        int amount = Pop();
        int dx = MulFix14(amount, _gs.FvX), dy = MulFix14(amount, _gs.FvY);
        for (; _gs.Loop > 0; _gs.Loop--)
        {
            int point = Pop();
            if (InZone(_zp2, point)) MoveZp2(point, dx, dy, touch: true);
        }
        _gs.Loop = 1;
    }

    private void Ip()
    {
        bool twilight = _gs.Gep0 == 0 || _gs.Gep1 == 0 || _gs.Gep2 == 0;
        int rp1 = _gs.Rp1, rp2 = _gs.Rp2;
        bool references = InZone(_zp0, rp1) && InZone(_zp1, rp2);
        int oldRange = 0, currentRange = 0;
        if (references)
        {
            oldRange = OriginalDistance(_zp1, rp2, _zp0, rp1, twilight);
            currentRange = Project((long)_zp1.CurX[rp2] - _zp0.CurX[rp1], (long)_zp1.CurY[rp2] - _zp0.CurY[rp1]);
        }
        for (; _gs.Loop > 0; _gs.Loop--)
        {
            int point = Pop();
            if (!references || !InZone(_zp2, point)) continue;
            int original = OriginalDistance(_zp2, point, _zp0, rp1, twilight);
            int current = Project((long)_zp2.CurX[point] - _zp0.CurX[rp1], (long)_zp2.CurY[point] - _zp0.CurY[rp1]);
            int wanted = original == 0 ? 0 : oldRange != 0 ? MulDiv(original, currentRange, oldRange) : original;
            Move(_zp2, point, (long)wanted - current);
        }
        _gs.Loop = 1;
    }

    private void Msirp()
    {
        int distance = Pop(), point = Pop();
        if (!InZone(_zp1, point) || !InZone(_zp0, _gs.Rp0)) return;
        if (_gs.Gep1 == 0)
        {
            _zp1.OrgX[point] = _zp0.OrgX[_gs.Rp0];
            _zp1.OrgY[point] = _zp0.OrgY[_gs.Rp0];
            MoveOriginal(_zp1, point, distance);
            _zp1.CurX[point] = _zp1.OrgX[point];
            _zp1.CurY[point] = _zp1.OrgY[point];
        }
        int current = Project((long)_zp1.CurX[point] - _zp0.CurX[_gs.Rp0], (long)_zp1.CurY[point] - _zp0.CurY[_gs.Rp0]);
        Move(_zp1, point, (long)distance - current);
        _gs.Rp1 = _gs.Rp0;
        _gs.Rp2 = point;
        if ((_opcode & 1) != 0) _gs.Rp0 = point;
    }

    private void Alignrp()
    {
        for (; _gs.Loop > 0; _gs.Loop--)
        {
            int point = Pop();
            if (!InZone(_zp1, point) || !InZone(_zp0, _gs.Rp0)) continue;
            int distance = Project((long)_zp1.CurX[point] - _zp0.CurX[_gs.Rp0], (long)_zp1.CurY[point] - _zp0.CurY[_gs.Rp0]);
            Move(_zp1, point, -(long)distance);
        }
        _gs.Loop = 1;
    }

    private void Miap()
    {
        int entry = Pop(), point = Pop();
        if (!InZone(_zp0, point) || (uint)entry >= (uint)_cvt.Length) return;
        int distance = _cvt[entry];
        if (_gs.Gep0 == 0)
        {
            _zp0.OrgX[point] = MulFix14(distance, _gs.FvX);
            _zp0.OrgY[point] = MulFix14(distance, _gs.FvY);
            _zp0.CurX[point] = _zp0.OrgX[point];
            _zp0.CurY[point] = _zp0.OrgY[point];
        }
        int original = Project(_zp0.CurX[point], _zp0.CurY[point]);
        if ((_opcode & 1) != 0)
        {
            if (Math.Abs((long)distance - original) > _gs.ControlValueCutIn) distance = original;
            distance = Round(distance);
        }
        Move(_zp0, point, (long)distance - original);
        _gs.Rp0 = _gs.Rp1 = point;
    }

    private void Mdrp(byte op)
    {
        int point = Pop();
        if (!InZone(_zp1, point) || !InZone(_zp0, _gs.Rp0)) return;
        int original = OriginalDistance(_zp1, point, _zp0, _gs.Rp0, _gs.Gep0 == 0 || _gs.Gep1 == 0);
        if (Math.Abs((long)original - _gs.SingleWidthValue) < _gs.SingleWidthCutIn)
            original = original >= 0 ? _gs.SingleWidthValue : -_gs.SingleWidthValue;
        int distance = (op & 4) != 0 ? Round(original) : original;
        if ((op & 8) != 0)
        {
            if (original >= 0) { if (distance < _gs.MinimumDistance) distance = _gs.MinimumDistance; }
            else if (distance > -_gs.MinimumDistance) distance = -_gs.MinimumDistance;
        }
        int current = Project((long)_zp1.CurX[point] - _zp0.CurX[_gs.Rp0], (long)_zp1.CurY[point] - _zp0.CurY[_gs.Rp0]);
        Move(_zp1, point, (long)distance - current);
        _gs.Rp1 = _gs.Rp0;
        _gs.Rp2 = point;
        if ((op & 16) != 0) _gs.Rp0 = point;
    }

    private void Mirp(byte op)
    {
        int entry = Pop(), point = Pop();
        if (!InZone(_zp1, point) || !InZone(_zp0, _gs.Rp0)) return;
        int cvtDistance = entry == -1 ? 0 : (uint)entry < (uint)_cvt.Length ? _cvt[entry] : 0;
        if (Math.Abs((long)cvtDistance - _gs.SingleWidthValue) < _gs.SingleWidthCutIn)
            cvtDistance = cvtDistance >= 0 ? _gs.SingleWidthValue : -_gs.SingleWidthValue;
        int rp0 = _gs.Rp0;
        if (_gs.Gep1 == 0)
        {
            _zp1.OrgX[point] = Clamp(_zp0.OrgX[rp0] + (long)MulFix14(cvtDistance, _gs.FvX));
            _zp1.OrgY[point] = Clamp(_zp0.OrgY[rp0] + (long)MulFix14(cvtDistance, _gs.FvY));
            _zp1.CurX[point] = _zp1.OrgX[point];
            _zp1.CurY[point] = _zp1.OrgY[point];
        }
        int original = DualProject((long)_zp1.OrgX[point] - _zp0.OrgX[rp0], (long)_zp1.OrgY[point] - _zp0.OrgY[rp0]);
        int current = Project((long)_zp1.CurX[point] - _zp0.CurX[rp0], (long)_zp1.CurY[point] - _zp0.CurY[rp0]);
        if (_gs.AutoFlip && (original ^ cvtDistance) < 0) cvtDistance = -cvtDistance;
        int distance;
        if ((op & 4) != 0)
        {
            if (_gs.Gep0 == _gs.Gep1 && Math.Abs((long)cvtDistance - original) > _gs.ControlValueCutIn)
                cvtDistance = original;
            distance = Round(cvtDistance);
        }
        else distance = cvtDistance;
        if ((op & 8) != 0)
        {
            if (original >= 0) { if (distance < _gs.MinimumDistance) distance = _gs.MinimumDistance; }
            else if (distance > -_gs.MinimumDistance) distance = -_gs.MinimumDistance;
        }
        Move(_zp1, point, (long)distance - current);
        _gs.Rp1 = rp0;
        if ((op & 16) != 0) _gs.Rp0 = point;
        _gs.Rp2 = point;
    }

    private void DeltaPoint(byte op)
    {
        int count = Pop();
        for (int index = 0; index < count; index++)
        {
            int point = Pop(), argument = Pop();
            if (!InZone(_zp0, point)) continue;
            int ppem = ((argument & 0xF0) >> 4) + _gs.DeltaBase + (op == 0x71 ? 16 : op == 0x72 ? 32 : 0);
            if (ppem != Ppem2) continue;
            int step = (argument & 0xF) - 8;
            if (step >= 0) step++;
            Move(_zp0, point, (long)step * (1 << (6 - _gs.DeltaShift)));
        }
    }

    private void DeltaCvt(byte op)
    {
        int count = Pop();
        for (int index = 0; index < count; index++)
        {
            int entry = Pop(), argument = Pop();
            if ((uint)entry >= (uint)_cvt.Length) continue;
            int ppem = ((argument & 0xF0) >> 4) + _gs.DeltaBase + (op == 0x74 ? 16 : op == 0x75 ? 32 : 0);
            if (ppem != Ppem2) continue;
            int step = (argument & 0xF) - 8;
            if (step >= 0) step++;
            _cvt[entry] = Clamp(_cvt[entry] + (long)step * (1 << (6 - _gs.DeltaShift)));
        }
    }

    private void Iup(bool x)
    {
        Zone zone = _glyph;
        if (zone.Ends.Length == 0) return;
        byte mask = x ? TouchX : TouchY;
        int[] org = x ? zone.OrgX : zone.OrgY;
        int[] cur = x ? zone.CurX : zone.CurY;
        int[] orus = x ? zone.OrusX : zone.OrusY;
        int point = 0;
        foreach (int contourEnd in zone.Ends)
        {
            int end = Math.Min(contourEnd, zone.Count - 1);
            int first = point;
            while (point <= end && (zone.Tags[point] & mask) == 0) point++;
            if (point <= end)
            {
                int firstTouched = point, touched = point;
                point++;
                while (point <= end)
                {
                    if ((zone.Tags[point] & mask) != 0)
                    {
                        Interpolate(org, cur, orus, touched + 1, point - 1, touched, point);
                        touched = point;
                    }
                    point++;
                }
                if (touched == firstTouched)
                {
                    int delta = cur[touched] - org[touched];
                    for (int index = first; index <= end; index++)
                        if (index != touched) cur[index] = Clamp((long)cur[index] + delta);
                }
                else
                {
                    Interpolate(org, cur, orus, touched + 1, end, touched, firstTouched);
                    if (firstTouched > first) Interpolate(org, cur, orus, first, firstTouched - 1, touched, firstTouched);
                }
            }
            point = end + 1;
        }
    }

    private static void Interpolate(int[] org, int[] cur, int[] orus, int p1, int p2, int ref1, int ref2)
    {
        if (p1 > p2) return;
        int orus1 = orus[ref1], orus2 = orus[ref2];
        if (orus1 > orus2) { (orus1, orus2) = (orus2, orus1); (ref1, ref2) = (ref2, ref1); }
        int org1 = org[ref1], org2 = org[ref2], cur1 = cur[ref1], cur2 = cur[ref2];
        long delta1 = (long)cur1 - org1, delta2 = (long)cur2 - org2;
        bool trivial = cur1 == cur2 || orus1 == orus2;
        long scale = trivial ? 0 : ((long)(cur2 - cur1) << 16) / (orus2 - orus1);
        for (int index = p1; index <= p2; index++)
        {
            long value = org[index];
            if (value <= org1) value += delta1;
            else if (value >= org2) value += delta2;
            else value = trivial ? cur1 : cur1 + MulFix((long)orus[index] - orus1, scale);
            cur[index] = Clamp(value);
        }
    }
}
