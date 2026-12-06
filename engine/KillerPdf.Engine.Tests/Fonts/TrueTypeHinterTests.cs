using System.Buffers.Binary;
using System.Text;
using KillerPdf.Engine.Fonts;
using Xunit;

namespace KillerPdf.Engine.Tests.Fonts;

public sealed class TrueTypeHinterTests
{
    // PUSHW[1] 1, 16384; SHPIX: moves point 1 right by 256 pixels, which is 500 units at 512 ppem.
    private static readonly byte[] ShiftPointOne = [0xB9, 0x00, 0x01, 0x40, 0x00, 0x38];

    [Theory]
    [InlineData("ABCDEF+DFKai-SB", true)]
    [InlineData("DFKaiShu-SB-Estd-BF", true)]
    [InlineData("JHBOHJ+PMingLiU", true)]
    [InlineData("MingLiU-Identity-H", true)]
    [InlineData("ABCDEF+ArialMT", false)]
    [InlineData("EmbeddedFont", false)]
    [InlineData(null, false)]
    public void IsTricky_MatchesTheStrokeFontsWithOrWithoutASubsetPrefix(string? name, bool expected) =>
        Assert.Equal(expected, TrueTypeHinter.IsTricky(name));

    [Fact]
    public void Outline_RunsTheGlyphProgramForATrickyFont()
    {
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(BuildFont(ShiftPointOne));

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(font, "ABCDEF+DFKai-SB").Outline(0));

        IReadOnlyList<PdfGlyphPoint> points = Assert.Single(outline.Contours).Points;
        Assert.Equal(500, points[1].X, 0.5);
        Assert.Equal(500, points[1].Y, 0.5);
        Assert.Equal(500, points[2].X, 0.5);
        Assert.Equal(0, points[0].X, 0.5);
    }

    [Fact]
    public void Outline_LeavesOrdinaryFontsUnhinted()
    {
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(BuildFont(ShiftPointOne));

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(font, "ABCDEF+ArialMT").Outline(0));

        Assert.Equal(0, Assert.Single(outline.Contours).Points[1].X);
    }

    [Fact]
    public void Outline_KeepsTheMovesAGlyphProgramMadeBeforeItFaulted()
    {
        // The trailing POP underflows the empty stack.
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(BuildFont([.. ShiftPointOne, 0x21]));

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(font, "MingLiU").Outline(0));

        Assert.Equal(500, Assert.Single(outline.Contours).Points[1].X, 0.5);
    }

    [Fact]
    public void Outline_FallsBackToThePlainOutlineWhenTheFontProgramNeverEnds()
    {
        // PUSHW[0] -3; JMPR jumps back to the push forever.
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(
            BuildFont(ShiftPointOne, fontProgram: [0xB8, 0xFF, 0xFD, 0x1C]));

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(font, "DFKai-SB").Outline(0));

        Assert.Equal(0, Assert.Single(outline.Contours).Points[1].X);
    }

    [Fact]
    public void Outline_DrawsAGlyphWhoseProgramNeverEndsUnhinted()
    {
        // The glyph program shifts point 1, then loops: PUSHW[0] -3; JMPR.
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(BuildFont([.. ShiftPointOne, 0xB8, 0xFF, 0xFD, 0x1C]));
        var reader = new TrueTypeOutlineReader(font, "DFKai-SB");

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(reader.Outline(0));

        Assert.Equal(0, Assert.Single(outline.Contours).Points[1].X);
        Assert.Equal(new PdfGlyphBounds(0, 0, 500, 500), reader.Bounds(0));
    }

    [Fact]
    public void Bounds_ForATrickyFontSurroundTheHintedOutline()
    {
        // Point 1 moves from x 0 to x 500, then point 2 moves from x 500 to x 1000.
        byte[] program = [.. ShiftPointOne, 0xB9, 0x00, 0x02, 0x40, 0x00, 0x38];
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(BuildFont(program));

        PdfGlyphBounds bounds = Assert.IsType<PdfGlyphBounds>(new TrueTypeOutlineReader(font, "MingLiU").Bounds(0));

        Assert.Equal(1000, bounds.Right, 0.5);
        Assert.Equal(500, bounds.Top, 0.5);
    }

    [Fact]
    public void Outline_CallsFunctionsDefinedInTheFontProgram()
    {
        // fpgm: PUSHB 0; FDEF; PUSHW 1, 16384; SHPIX; ENDF. The glyph calls function 0.
        byte[] fontProgram = [0xB0, 0x00, 0x2C, .. ShiftPointOne, 0x2D];
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(BuildFont([0xB0, 0x00, 0x2B], fontProgram));

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(font, "PMingLiU").Outline(0));

        Assert.Equal(500, Assert.Single(outline.Contours).Points[1].X, 0.5);
    }

    [Theory]
    [InlineData(new byte[] { 0xB0, 0x00, 0x2C }, new byte[] { 0xB0, 0x00, 0x2B })] // FDEF 0, then CALL 0
    [InlineData(new byte[] { 0xB0, 0x92, 0x89 }, new byte[] { 0x92 })] // IDEF 0x92, then opcode 0x92
    public void Outline_KeepsADefinitionInAGlyphProgramOutOfLaterGlyphs(byte[] define, byte[] use)
    {
        // Glyph 0 defines a function or instruction that shifts point 1; glyph 1 uses it.
        byte[] data = BuildFont([SquareGlyph([.. define, .. ShiftPointOne, 0x2D]), SquareGlyph(use)]);
        var fresh = new TrueTypeOutlineReader(TrueTypeFont.LoadForExtraction(data), "DFKai-SB");
        var afterGlyphZero = new TrueTypeOutlineReader(TrueTypeFont.LoadForExtraction(data), "DFKai-SB");
        afterGlyphZero.Outline(0);

        PdfGlyphOutline expected = Assert.IsType<PdfGlyphOutline>(fresh.Outline(1));
        PdfGlyphOutline actual = Assert.IsType<PdfGlyphOutline>(afterGlyphZero.Outline(1));

        Assert.Equal(0, Assert.Single(expected.Contours).Points[1].X, 0.5);
        Assert.Equal(Assert.Single(expected.Contours).Points, Assert.Single(actual.Contours).Points);
    }

    [Fact]
    public void Outline_SharesOneInstructionBudgetAcrossACompoundGlyph()
    {
        // Function 1 is empty; function 0 calls it 1000 times. Glyph 0 calls function 0 600 times, about
        // 600,000 instructions, then shifts point 1. Two copies of it are more than one glyph's budget.
        byte[] fontProgram = [0xB0, 0x01, 0x2C, 0x2D, 0xB0, 0x00, 0x2C, 0xB8, 0x03, 0xE8, 0xB0, 0x01, 0x2A, 0x2D];
        byte[] slow = [0xB8, 0x02, 0x58, 0xB0, 0x00, 0x2A, .. ShiftPointOne];
        byte[] data = BuildFont([SquareGlyph(slow), CompoundGlyph(0, 2)], fontProgram);

        PdfGlyphOutline single = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(TrueTypeFont.LoadForExtraction(data), "DFKai-SB").Outline(0));
        PdfGlyphOutline compound = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(TrueTypeFont.LoadForExtraction(data), "DFKai-SB").Outline(1));

        Assert.Equal(500, Assert.Single(single.Contours).Points[1].X, 0.5);
        Assert.Equal(2, compound.Contours.Count);
        Assert.Equal(0, compound.Contours[0].Points[1].X);
    }

    [Fact]
    public void Outline_HintsEveryComponentOfAnOrdinaryCompoundGlyph()
    {
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(
            BuildFont([SquareGlyph(ShiftPointOne), CompoundGlyph(0, 3)]));

        PdfGlyphOutline compound = Assert.IsType<PdfGlyphOutline>(
            new TrueTypeOutlineReader(font, "DFKai-SB").Outline(1));

        Assert.Equal(3, compound.Contours.Count);
        Assert.All(compound.Contours, contour => Assert.Equal(500, contour.Points[1].X, 0.5));
    }

    // A chain of compound glyphs, each holding 16 copies of the next, ending in a square: depth levels of
    // fan-out visit 16^depth squares.
    private static byte[] FanOutFont(int depth) =>
        BuildFont([.. Enumerable.Range(0, depth).Select(level => CompoundGlyph(level + 1, 16)), SquareGlyph([])]);

    [Theory]
    [InlineData("ABCDEF+ArialMT")]
    [InlineData("DFKai-SB")]
    public void Outline_RefusesACompoundGlyphThatVisitsTooManyComponents(string name)
    {
        // 16^4 squares and the compounds above them are 69,904 components, past the 65,536 cap.
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(FanOutFont(4));

        Assert.ThrowsAny<FormatException>(() => new TrueTypeOutlineReader(font, name).Outline(0));
    }

    [Theory]
    [InlineData("ABCDEF+ArialMT")]
    [InlineData("DFKai-SB")]
    public async Task Outline_StopsADeepFanOutQuickly(string name)
    {
        // Eight levels would visit 16^8 squares without the cap.
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(FanOutFont(8));
        var reader = new TrueTypeOutlineReader(font, name);

        await Task.Run(() => Assert.ThrowsAny<FormatException>(() => reader.Outline(0)))
            .WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData("ABCDEF+ArialMT")]
    [InlineData("DFKai-SB")]
    public void Outline_DrawsACompoundGlyphBelowTheCap(string name)
    {
        // 16^3 squares: 4,368 components in all.
        TrueTypeFont font = TrueTypeFont.LoadForExtraction(FanOutFont(3));

        PdfGlyphOutline outline = Assert.IsType<PdfGlyphOutline>(new TrueTypeOutlineReader(font, name).Outline(0));

        Assert.Equal(4096, outline.Contours.Count);
        Assert.All(outline.Contours, contour => Assert.Equal(
            [(0d, 0d), (0d, 500d), (500d, 500d), (500d, 0d)], contour.Points.Select(point => (point.X, point.Y))));
    }

    // One 500-unit square glyph at 1000 units per em, with the given glyph and font programs.
    private static byte[] BuildFont(byte[] glyphProgram, byte[]? fontProgram = null) =>
        BuildFont([SquareGlyph(glyphProgram)], fontProgram);

    // A 500-unit square with the given glyph program.
    private static byte[] SquareGlyph(byte[] glyphProgram)
    {
        var glyph = new List<byte>();
        void Word(int value) { glyph.Add((byte)(value >> 8)); glyph.Add((byte)value); }
        Word(1); Word(0); Word(0); Word(500); Word(500);
        Word(3);
        Word(glyphProgram.Length);
        glyph.AddRange(glyphProgram);
        glyph.AddRange([0x01, 0x01, 0x01, 0x01]);
        foreach (int delta in new[] { 0, 0, 500, 0 }) Word(delta);
        foreach (int delta in new[] { 0, 500, 0, -500 }) Word(delta);
        if (glyph.Count % 2 != 0) glyph.Add(0);
        return [.. glyph];
    }

    // A compound glyph that places the given glyph at the origin the given number of times.
    private static byte[] CompoundGlyph(int child, int count)
    {
        var glyph = new List<byte>();
        void Word(int value) { glyph.Add((byte)(value >> 8)); glyph.Add((byte)value); }
        Word(-1); Word(0); Word(0); Word(500); Word(500);
        for (int index = 0; index < count; index++)
        {
            Word(index < count - 1 ? 0x0022 : 0x0002);
            Word(child);
            glyph.AddRange([0, 0]);
        }
        return [.. glyph];
    }

    // A font with the given glyphs, sharing one advance width, and the given font program.
    private static byte[] BuildFont(IReadOnlyList<byte[]> glyphs, byte[]? fontProgram = null)
    {
        byte[] glyf = [.. glyphs.SelectMany(glyph => glyph)];
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = Table(54, bytes => { U16(bytes, 18, 1000); U16(bytes, 40, 500); U16(bytes, 42, 500); U16(bytes, 50, 1); }),
            ["hhea"] = Table(36, bytes => { U16(bytes, 4, 800); U16(bytes, 6, unchecked((ushort)-200)); U16(bytes, 34, 1); }),
            ["hmtx"] = Table(4, bytes => U16(bytes, 0, 1000)),
            ["maxp"] = Table(32, bytes =>
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes, 0x00010000);
                U16(bytes, 4, glyphs.Count);
                U16(bytes, 16, 4);
                U16(bytes, 18, 4);
                U16(bytes, 20, 4);
                U16(bytes, 24, 16);
            }),
            ["loca"] = Table((glyphs.Count + 1) * 4, bytes =>
            {
                int offset = 0;
                for (int index = 0; index < glyphs.Count; index++)
                {
                    offset += glyphs[index].Length;
                    BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan((index + 1) * 4), (uint)offset);
                }
            }),
            ["glyf"] = glyf,
        };
        if (fontProgram is not null) tables["fpgm"] = fontProgram;

        int offset = 12 + tables.Count * 16;
        byte[] result = new byte[offset + tables.Values.Sum(table => (table.Length + 3) & ~3)];
        BinaryPrimitives.WriteUInt32BigEndian(result, 0x00010000);
        U16(result, 4, tables.Count);
        int record = 12;
        foreach ((string tag, byte[] table) in tables)
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(result, record);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(record + 8), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(record + 12), (uint)table.Length);
            table.CopyTo(result, offset);
            record += 16;
            offset += (table.Length + 3) & ~3;
        }
        return result;
    }

    private static byte[] Table(int length, Action<byte[]> fill)
    {
        byte[] bytes = new byte[length];
        fill(bytes);
        return bytes;
    }

    private static void U16(byte[] target, int offset, int value) =>
        BinaryPrimitives.WriteUInt16BigEndian(target.AsSpan(offset), (ushort)value);
}
