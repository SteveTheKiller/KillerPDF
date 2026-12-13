using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Parsing;
using KillerPdf.Engine.Rendering;
using System.Text;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

public sealed class PdfTextMoverTests
{
    // Kerned pieces, a bold word in another color and a size change, so anything that writes the line
    // again instead of moving it shows up as a different picture.
    private const string MixedLine =
        "BT /F1 14 Tf 0.3 Tc 72 700 Td [(T) 120 (otal ) -300 (A) 90 (V)] TJ 0 0 1 rg /F2 14 Tf (bold) Tj " +
        "0 g /F1 9 Tf 4 Ts ( up) Tj 0 Ts /F1 14 Tf 0 Tc 0 -40 Td (Next line) Tj ET";

    [Fact]
    public void AMovedLineIsTheSamePictureSomewhereElse()
    {
        PdfDocument document = PdfDocument.Open(Page(MixedLine));
        var region = new PdfContentBounds(70, 692, 220, 718);

        PdfTextMoveResult result = PdfTextMover.Move(document, new PdfTextMove(0, region, 100, -300));

        PdfDocument output = PdfDocument.Open(result.Document);
        Assert.Equal(15, result.MovedGlyphs);
        int[] before = Pixels(document, 60, 685, 260, 725), after = Pixels(output, 160, 385, 360, 425);
        Assert.Contains(before, pixel => pixel != before[0]);
        Assert.Equal(before, after);
        Assert.Single(Pixels(output, 60, 685, 260, 725).Distinct());
        Assert.Equal(Pixels(document, 60, 640, 260, 680), Pixels(output, 60, 640, 260, 680));
    }

    // Word gives each table cell a clip and browsers give each piece of a line one, tagged or not.
    [Theory]
    [InlineData("q 70 690 90 20 re W n /P << /MCID 4 >> BDC BT /F1 12 Tf 72 700 Td (Clipped) Tj ET EMC Q")]
    [InlineData("q 70 690 30 20 re W* n BT /F1 12 Tf 72 700 Td (Clip) Tj ET Q q 88 710 60 -20 re W* n BT /F1 12 Tf 90 700 Td (ped) Tj ET Q")]
    [InlineData("q 70 690 m 160 690 l 160 710 l 70 710 l h W n BT /F1 12 Tf 72 700 Td (Clipped) Tj ET Q")]
    [InlineData("q 0 0 400 780 re W n q 70 690 90 20 re W n 2 0 0 2 0 0 cm BT /F1 6 Tf 36 350 Td (Clipped) Tj ET Q Q")]
    public void TextLeavesTheClipItWasDrawnIn(string content)
    {
        PdfDocument document = PdfDocument.Open(Page(content));

        PdfDocument output = Moved(document, new PdfContentBounds(70, 692, 160, 712), 200, -300);

        Assert.Equal(Pixels(document, 60, 685, 170, 715), Pixels(output, 260, 385, 370, 415));
        Assert.Single(Pixels(output, 60, 685, 170, 715).Distinct());
        Assert.Equal(Mcids(document), Mcids(output));
    }

    // The clip only opens over the moved text, so what it was hiding elsewhere stays hidden.
    [Fact]
    public void OpeningAClipShowsNothingElseItWasHiding()
    {
        PdfDocument document = PdfDocument.Open(Page(
            "q 70 690 90 20 re W n 1 0 0 rg 0 500 600 20 re f 0 g BT /F1 12 Tf 72 700 Td (Clipped) Tj ET Q"));
        var region = new PdfContentBounds(70, 692, 160, 712);

        PdfDocument output = Moved(document, region, 200, -300);

        Assert.Single(Pixels(output, 0, 480, 600, 540).Distinct());
        Assert.Throws<NotSupportedException>(() => Moved(document, region, 0, -190));
    }

    [Theory]
    [InlineData("q 70 690 m 160 690 l 115 760 l h W n BT /F1 12 Tf 72 700 Td (Clipped) Tj ET Q")]
    [InlineData("BT /F1 12 Tf 72 700 Td (Clipped) Tj ET 1 g 60 380 400 40 re f")]
    public void TextThatWouldEndUpHiddenIsLeftAlone(string content)
    {
        PdfDocument document = PdfDocument.Open(Page(content));

        Assert.Throws<NotSupportedException>(() => Moved(document, new PdfContentBounds(70, 692, 160, 712), 100, -300));
    }

    [Theory]
    [InlineData("BT 3 Tr /F1 12 Tf 72 700 Td (Scanned) Tj ET")]
    [InlineData("BT 7 Tr /F1 12 Tf 72 700 Td (Scanned) Tj ET")]
    [InlineData("0 0 10 10 re f")]
    public void TextNobodyCanSeeIsNotMoved(string content)
    {
        PdfDocument document = PdfDocument.Open(Page(content));

        Assert.Throws<NotSupportedException>(() => Moved(document, new PdfContentBounds(70, 692, 160, 712), 10, 10));
    }

    [Fact]
    public void TextStaysOnThePage()
    {
        PdfDocument document = PdfDocument.Open(Page("BT /F1 12 Tf 72 700 Td (Edge) Tj ET"));

        Assert.Throws<NotSupportedException>(() => Moved(document, new PdfContentBounds(70, 692, 160, 712), -100, 0));
        Assert.Throws<NotSupportedException>(() => Moved(document, new PdfContentBounds(70, 692, 160, 712), 0, 200));
    }

    // A drawing over the text already let it show, and a highlight does not hide what it marks.
    [Theory]
    [InlineData("BT /F1 12 Tf 72 700 Td (Marked) Tj ET /GS1 gs 1 1 0 rg 60 600 200 120 re f")]
    [InlineData("BT /F1 12 Tf 72 700 Td (Ruled) Tj ET 60 650 300 0.5 re f")]
    public void AMarkerOrAThinRuleDoesNotStopAMove(string content)
    {
        PdfDocument document = PdfDocument.Open(Page(content));

        Assert.Contains("ed", Text(Moved(document, new PdfContentBounds(70, 692, 160, 712), 0, -50)));
    }

    [Theory]
    [InlineData("BT /F1 12 Tf 72 700 Td (Under) Tj ET 72 698 30 0.7 re f 60 660 300 0.7 re f")]
    [InlineData("0.7 w BT /F1 12 Tf 72 700 Td (Under) Tj ET 72 698 m 102 698 l S 60 660 300 0.7 re f")]
    [InlineData("BT /F1 12 Tf 72 700 Td (Struck) Tj ET 72 703.5 30 0.7 re f 60 660 300 0.7 re f")]
    [InlineData("q 70 690 90 20 re W n BT /F1 12 Tf 72 700 Td (Under) Tj ET 72 698 30 0.7 re f Q 60 660 300 0.7 re f")]
    // The rule starts where the first letter's spacing does, which is further from its ink in a larger size.
    [InlineData("BT /F1 14 Tf 72 700 Td (Under) Tj ET 72 697.5 38 0.8 re f 60 660 300 0.7 re f")]
    [InlineData("BT /F1 24 Tf 72 696 Td (Under) Tj ET 72 692.5 65 1 re f 60 660 300 0.7 re f")]
    public void AnUnderlineGoesWithItsTextAndATableRuleStays(string content)
    {
        PdfDocument document = PdfDocument.Open(Page(content));

        PdfDocument output = Moved(document, new PdfContentBounds(70, 692, 160, 712), 100, -300);

        Assert.Equal(Pixels(document, 60, 685, 170, 715), Pixels(output, 160, 385, 270, 415));
        Assert.Single(Pixels(output, 60, 685, 170, 715).Distinct());
        Assert.Equal(Pixels(document, 50, 650, 400, 670), Pixels(output, 50, 650, 400, 670));
    }

    [Fact]
    public void ASecondColumnOnTheSameRowStays()
    {
        PdfDocument document = PdfDocument.Open(Page("BT /F1 12 Tf 72 700 Td [(Left) -20000 (Right)] TJ ET"));

        PdfDocument output = Moved(document, new PdfContentBounds(70, 692, 100, 712), 0, -300);

        Assert.Equal(Pixels(document, 70, 685, 110, 715), Pixels(output, 70, 385, 110, 415));
        Assert.Equal(Pixels(document, 200, 685, 450, 715), Pixels(output, 200, 685, 450, 715));
    }

    [Fact]
    public void ReadingOrderTagsAndReplacementTextAreKept()
    {
        PdfDocument document = PdfDocument.Open(Page(
            "/Span << /MCID 7 /ActualText (Spoken) >> BDC BT /F1 12 Tf 72 700 Td (First) Tj ET EMC " +
            "BT /F1 12 Tf 72 600 Td (Second) Tj ET"));

        PdfDocument output = Moved(document, new PdfContentBounds(70, 692, 160, 712), 0, -300);

        Assert.Equal(Text(document), Text(output));
        Assert.Equal(Mcids(document), Mcids(output));
        Assert.Contains(new PdfPageContentReader(output).ReadInstructions(0), instruction => instruction.Operator == "BDC"
            && Encoding.Latin1.GetString(PdfContentStreamWriter.Write([instruction])).Contains("Spoken", StringComparison.Ordinal));
    }

    [Fact]
    public void AGroupedLineMovesOnlyWhereItWasGrabbed()
    {
        PdfDocument document = PdfDocument.Open(Page("q 1 0 0 1 0 0 cm /X1 Do Q q 1 0 0 1 0 -200 cm /X1 Do Q",
            Stream("BT /F1 12 Tf 72 700 Td (Grouped) Tj ET",
                "/Type /XObject /Subtype /Form /BBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >>")));

        PdfDocument output = Moved(document, new PdfContentBounds(70, 692, 160, 712), 200, 0);

        Assert.Equal(Pixels(document, 60, 685, 170, 715), Pixels(output, 260, 685, 370, 715));
        Assert.Single(Pixels(output, 60, 685, 170, 715).Distinct());
        Assert.Equal(Pixels(document, 60, 485, 170, 515), Pixels(output, 60, 485, 170, 515));
    }

    // The distance is in page points, whatever space the text is drawn in.
    [Fact]
    public void TurnedAndScaledTextGoesWhereItIsDropped()
    {
        PdfDocument document = PdfDocument.Open(Page(
            "q 0 2 -2 0 300 100 cm BT 0.5 0 0 0.5 10 10 Tm /F1 12 Tf (Turned) Tj ET Q"));
        var region = new PdfContentBounds(260, 110, 300, 180);

        PdfDocument output = Moved(document, region, 150, 250);

        Assert.Equal(Pixels(document, 260, 110, 300, 180), Pixels(output, 410, 360, 450, 430));
        Assert.Single(Pixels(output, 260, 110, 300, 180).Distinct());
    }

    [Fact]
    public void AWholeAreaMovesEveryLineInIt()
    {
        PdfDocument document = PdfDocument.Open(Page(
            "BT /F1 12 Tf 14 TL 72 700 Td (One) Tj (Two) ' 1 0.2 (Three) \" 0 Tc 0 Tw T* T* (Other) Tj ET"));

        PdfDocument output = PdfDocument.Open(PdfTextMover.Move(document,
            new PdfTextMove(0, new PdfContentBounds(70, 664, 160, 712), 100, -300) { WholeArea = true }).Document);

        Assert.Equal(Pixels(document, 60, 664, 170, 715), Pixels(output, 160, 364, 270, 415));
        Assert.Single(Pixels(output, 60, 664, 170, 715).Distinct());
        Assert.Equal(Pixels(document, 60, 630, 170, 660), Pixels(output, 60, 630, 170, 660));
    }

    private static PdfDocument Moved(PdfDocument document, PdfContentBounds region, double x, double y) =>
        PdfDocument.Open(PdfTextMover.Move(document, new PdfTextMove(0, region, x, y)).Document);

    private static string Text(PdfDocument document) =>
        string.Concat(new PdfPageContentReader(document).Read(0).Letters.Select(letter => letter.Value));

    private static int?[] Mcids(PdfDocument document) =>
        [.. new PdfPageContentReader(document).Read(0).Letters.Select(letter => letter.MarkedContentId)];

    internal static int[] Pixels(PdfDocument document, int left, int bottom, int right, int top)
    {
        const int Scale = 2;
        PdfRenderedPage page = new PdfPageRenderer(document).Render(0, new PdfRenderOptions(612 * Scale, 792 * Scale));
        ReadOnlySpan<byte> pixels = page.Pixels.Span;
        var result = new List<int>();
        for (int y = page.Height - top * Scale; y < page.Height - bottom * Scale; y++)
            for (int x = left * Scale; x < right * Scale; x++)
                result.Add(BitConverter.ToInt32(pixels.Slice((y * page.Width + x) * 4, 4)));
        return [.. result];
    }

    private static byte[] Page(string content, params string[] more) => CreatePdf([
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> " +
            "/XObject << /X1 7 0 R >> /ExtGState << /GS1 << /BM /Multiply >> >> >> /Contents 6 0 R >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Times-Bold /Encoding /WinAnsiEncoding >>",
        Stream(content),
        .. more
    ]);

    private static string Stream(string content, string entries = "") =>
        $"<< {entries} /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream";

    private static byte[] CreatePdf(List<string> objects)
    {
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Count; index++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
