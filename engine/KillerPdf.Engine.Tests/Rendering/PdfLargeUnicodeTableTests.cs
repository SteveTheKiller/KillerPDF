using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPdf.Engine.Tests.Rendering;

/// <summary>Issue 583: Aspose.Words writes a font's whole Unicode table as one block of thousands of entries. The table was
/// refused, the embedded font went with it, and the words were drawn as other letters in Helvetica.</summary>
public sealed class PdfLargeUnicodeTableTests
{
    private const string Words = "\u0110\u1EA2NG \u1EE6Y";
    private const string Ignored = "An unreadable ToUnicode map was ignored; embedded font mappings were used.";
    private const string Start = "/CIDInit /ProcSet findresource begin\n11 dict begin\nbegincmap\n/CMapName /Adobe-Identity-UCS def\n"
        + "/CMapType 2 def\n1 begincodespacerange\n<0000><FFFF>\nendcodespacerange\n";
    private const string End = "endcmap\nCMapName currentdict /CMap defineresource pop\nend end";
    private static readonly byte[] Program = ReadProgram();
    private static readonly TrueTypeFont Face = TrueTypeFont.LoadForExtraction(Program);

    [Theory]
    [InlineData(100)]
    [InlineData(2049)]
    [InlineData(3578)]
    public void APageWithALargeUnicodeTableIsDrawnInItsOwnFont(int entries)
    {
        PdfRenderedPage expected = Render(null);
        PdfDocument document = Create(Table(entries, "beginbfchar"));
        PdfRenderedPage actual = Render(document);

        Assert.Contains(expected.Pixels.ToArray(), pixel => pixel != 255);
        Assert.Empty(actual.Diagnostics);
        Assert.Equal(expected.Pixels.ToArray(), actual.Pixels.ToArray());
    }

    [Theory]
    [InlineData("endbfchar")]                                  // an end without a start
    [InlineData("1 beginbfchar <0001> ) endbfchar")]           // not readable at all
    [InlineData("1 beginbfchar <0001> <0041>")]                // cut off
    [InlineData("99999999 beginbfchar <0001> <0041> endbfchar")]    public void APageWithAnUnreadableUnicodeTableIsDrawnInItsOwnFont(string block)
    {
        PdfRenderedPage actual = Render(Create(Encoding.ASCII.GetBytes(Start + block + "\n" + End)));

        Assert.Equal(Render(null).Pixels.ToArray(), actual.Pixels.ToArray());
        Assert.Contains(Ignored, actual.Diagnostics);
    }

    [Theory]
    [InlineData("beginbfchar", 2049)]
    [InlineData("beginbfchar", 65536)]
    [InlineData("beginbfrange", 1366)]
    [InlineData("beginbfrange", 65536)]
    public void ABlockMayHoldAsManyEntriesAsTheMap(string kind, int entries)
    {
        byte[] source = Table(entries, kind);
        foreach (PdfToUnicodeMap map in new[] { PdfToUnicodeMap.Parse(source), PdfToUnicodeMap.ParseWithCompatibilityRecovery(source) })
            Assert.Equal("A", Assert.Single(map.Decode([(byte)((entries - 1) >> 8), (byte)(entries - 1)])).Text);
    }

    // The bound protects against broken and hostile files, whatever count the block claims.
    [Theory]
    [InlineData("beginbfchar", "65537")]
    [InlineData("beginbfchar", "1")]
    [InlineData("beginbfrange", "1")]
    public void ABlockWithMoreEntriesThanTheMapIsRefused(string kind, string count)
    {
        byte[] source = Table(65537, kind, count);
        Assert.ThrowsAny<FormatException>(() => PdfToUnicodeMap.Parse(source));
        Assert.ThrowsAny<FormatException>(() => PdfToUnicodeMap.ParseWithCompatibilityRecovery(source));
    }

    [Theory]
    [InlineData("cidchar", 2049)]
    [InlineData("cidchar", 3578)]
    [InlineData("cidrange", 1366)]
    public void AnEncodingBlockMayHoldAsManyEntriesAsTheMap(string kind, int entries)
    {
        var text = new StringBuilder("1 begincodespacerange <0000> <FFFF> endcodespacerange\n").Append(entries).Append(" begin").Append(kind).Append('\n');
        for (int code = 0; code < entries; code++)
            text.Append($"<{code:X4}> ").Append(kind == "cidrange" ? $"<{code:X4}> " : "").Append(code == entries - 1 ? 7 : 1).Append('\n');
        text.Append("end").Append(kind);
        PdfDictionary font = Font(null, new PdfStream(D(), Encoding.ASCII.GetBytes(text.ToString())),
            ("W", new PdfArray([new PdfInteger(7), new PdfArray([new PdfInteger(777)])])));

        PdfExtractionFont read = PdfFontResourceReader.Read(PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build()), font);

        Assert.Equal(777, read.GetWidth((uint)entries - 1));
    }

    /// <summary>One block of entries. The glyphs of the page's words get their letters and the last entry gets an A.</summary>
    private static byte[] Table(int entries, string kind, string? count = null)
    {
        var letters = Words.Distinct().ToDictionary(letter => (int)Face.GetGlyphId(letter), letter => letter);
        var text = new StringBuilder(Start).Append(count ?? entries.ToString()).Append(' ').Append(kind).Append('\n');
        for (int code = 0; code < entries; code++)
        {
            char letter = code == entries - 1 ? 'A' : letters.GetValueOrDefault(code, (char)(0x20 + code % 95));
            text.Append($"<{code & 0xFFFF:X4}>").Append(kind == "beginbfrange" ? $"<{code & 0xFFFF:X4}>" : "").Append($"<{(int)letter:X4}>\n");
        }
        return Encoding.ASCII.GetBytes(text.Append("end").Append(kind.AsSpan(5)).Append('\n').Append(End).ToString());
    }

    private static PdfRenderedPage Render(PdfDocument? document) =>
        new PdfPageRenderer(document ?? Create(null)).Render(0, new PdfRenderOptions(360, 120));

    private static PdfDocument Create(byte[]? table)
    {
        string glyphs = string.Concat(Words.Select(letter => Face.GetGlyphId(letter).ToString("X4")));
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddPage(180, 60, Encoding.ASCII.GetBytes($"BT /F0 24 Tf 10 20 Td <{glyphs}> Tj ET")).Build());
        PdfPageTreeEntry page = PdfPageTree.Read(source).Pages[0];
        var update = new PdfIncrementalUpdateBuilder(source);
        PdfObject program = update.AddObject(new PdfStream(D(("Length1", new PdfInteger(Program.Length))), Program));
        PdfObject? unicode = table is null ? null : update.AddObject(new PdfStream(D(), table));
        PdfDictionary descriptor = D(("Type", N("FontDescriptor")), ("FontName", N("LiberationSerif")),
            ("Flags", new PdfInteger(4)), ("FontFile2", program));
        PdfDictionary resources = D(("Font", D(("F0", Font(unicode, N("Identity-H"), ("FontDescriptor", descriptor))))));
        PdfDictionary changed = new(page.Dictionary.Where(entry => !entry.Key.Equals(N("Resources")))
            .Append(new KeyValuePair<PdfName, PdfObject>(N("Resources"), resources)));
        return PdfDocument.OpenWithCompatibilityRecovery(update.ReplaceObject(page.Reference.ObjectNumber, changed).Build());
    }

    private static PdfDictionary Font(PdfObject? unicode, PdfObject encoding, params (string Name, PdfObject Value)[] descendant)
    {
        (string, PdfObject)[] own = [("Type", N("Font")), ("Subtype", N("CIDFontType2")), ("BaseFont", N("LiberationSerif")), ("CIDToGIDMap", N("Identity"))];
        (string, PdfObject)[] font = [("Type", N("Font")), ("Subtype", N("Type0")), ("BaseFont", N("LiberationSerif")), ("Encoding", encoding),
            ("DescendantFonts", new PdfArray([D([.. own, .. descendant])]))];
        return D(unicode is null ? font : [.. font, ("ToUnicode", unicode)]);
    }

    private static byte[] ReadProgram()
    {
        using Stream stream = typeof(PdfFontResourceReader).Assembly.GetManifestResourceStream("KillerPdf.Engine.Fonts.LiberationSerif-Regular.ttf")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static PdfName N(string value) => new(Encoding.ASCII.GetBytes(value));
    private static PdfDictionary D(params (string Name, PdfObject Value)[] values) =>
        new(values.Select(value => new KeyValuePair<PdfName, PdfObject>(N(value.Name), value.Value)));
}
