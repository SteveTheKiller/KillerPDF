using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using System.Text;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// Tables under a redaction (issue 576). The rules, frames and shaded rows of a table cross a marked column, and each
// one used to ask for the page to become an image although the column holds only text.
public sealed class PdfRedactionTableTests
{
    // The marked column runs from x 290 to 400 and from y 390 to 420, over the word SECRET.
    private static readonly PdfRedactionRegion Column = new(0, new PdfContentBounds(290, 390, 400, 420));
    private const string Word = "\n0 g BT /F1 12 Tf 300 400 Td (SECRET) Tj ET BT /F1 12 Tf 450 400 Td (KEPT) Tj ET";

    [Theory]
    [InlineData("1 w 50 405 m 560 405 l S")]
    [InlineData("1 w 340 100 m 340 700 l S")]
    [InlineData("1 w 50 405 m 560 405 l 50 500 m 100 500 l 100 550 l s")]
    [InlineData("0.9 g 1 w 50 395 510 14 re 50 500 m 100 500 l 100 550 l b")]
    [InlineData("0 w 280 400 m 410 400 l S")]
    [InlineData("0 w 280 395 m 410 395 l 410 500 l S")]
    [InlineData("2 w 2 J 50 405 m 560 405 l S")]
    [InlineData("[4 2] 0 d 1 w 50 405 m 560 405 l S")]
    [InlineData("1 w 50 395 510 14 re S")]
    [InlineData("1 w 350 300 200 200 re S")]
    [InlineData("0.9 g 1 w 50 395 510 14 re B")]
    [InlineData("50 405 510 0.7 re f")]
    [InlineData("0.9 g 50 395 510 14 re f")]
    [InlineData("0.9 g 0 0 350 792 re f")]
    [InlineData("0.9 g 350 0 262 792 re f")]
    // A web page saved as a PDF: a white background that starts where its text does, two points inside the mark.
    [InlineData("1 g 292 20 300 752 re f")]
    [InlineData("500 700 50 50 re 350 380 20 30 re f")]
    [InlineData("1 w 10 10 50 50 re 280 395 100 10 re S")]
    [InlineData("q 0 300 612 150 re W n 0.9 g 350 380 20 30 re f Q")]
    [InlineData("0.9 g 0 0 612 400 re f")]
    [InlineData("0.9 g 295 395 50 500 re f")]
    [InlineData("0.9 g 50 395 m 560 395 l 560 409 l 50 409 l h f")]
    [InlineData("10 10 50 50 re 280 395 200 10 re f")]
    [InlineData("10 10 m 60 10 l 60 60 l h 280 395 m 480 395 l 480 405 l 280 405 l h f")]
    [InlineData("q 50 395 510 14 re W n 0.9 g 50 395 510 14 re f Q")]
    [InlineData("q 0 1 -1 0 612 0 cm 0.9 g 395 50 14 510 re f 1 w 405 50 m 405 560 l S Q")]
    [InlineData("q 0.24 0 0 -0.24 0 792 cm 4 w 200 1612 m 2300 1612 l S Q")]
    public void StraightRulesAndShadedRowsAreCutAtTheMark(string drawing)
    {
        PdfDocument source = PdfDocument.Open(Page(drawing));
        Assert.Empty(Reasons(drawing));

        PdfContentRedactionResult result = PdfContentRedaction.Apply(source, [Column]);

        Assert.True(result.Verification.Succeeded);
        Assert.Equal(PdfRedactionPageMethod.Content, Assert.Single(result.Plan.Pages).Method);
        PdfDocument output = PdfDocument.Open(result.Document);
        string text = new PdfPageContentReader(output).Read(0).Text;
        Assert.DoesNotContain("SECRET", text, StringComparison.Ordinal);
        Assert.Contains("KEPT", text, StringComparison.Ordinal);
        AssertSameOutsideTheMark(source, output, drawing.Contains("] 0 d", StringComparison.Ordinal));
    }

    // Nothing of these is under the mark, only near it or around it.
    [Theory]
    [InlineData("3 w 404 300 m 404 500 l S")]
    [InlineData("3 w 100 424 m 500 424 l S")]
    [InlineData("3 w 404 300 100 200 re S")]
    [InlineData("2 w 0 0 612 792 re S")]
    [InlineData("0.9 g 2 w 0 0 612 792 re B")]
    [InlineData("0.9 g 2 w 0 0 612 792 re b*")]
    [InlineData("0 w 0 0 612 792 re S")]
    [InlineData("1 w 50 300 510 200 re s")]
    [InlineData("0.9 g 0 0 612 792 re 10 10 20 20 re f")]
    [InlineData("3 w 404 300 m 460 420 l S")]
    [InlineData("1 w 60 300 m 550 300 l 555 300 560 305 560 310 c 560 490 l 560 495 555 500 550 500 c 60 500 l 55 500 50 495 50 490 c 50 310 l 50 305 55 300 60 300 c h S")]
    [InlineData("0.95 g 60 300 m 550 300 l 555 300 560 305 560 310 c 560 490 l 560 495 555 500 550 500 c 60 500 l 55 500 50 495 50 490 c 50 310 l 50 305 55 300 60 300 c h f")]
    [InlineData("1 w 404 400 m 404 410 414 410 414 400 c S")]
    [InlineData("1 w 404 395 m 412 395 l 408 408 l h S")]
    [InlineData("1 w 404 380 m 440 430 l 380 500 l S")]
    [InlineData("0.9 g q 1 1 -1 1 306 -100 cm 0 0 500 500 re f Q")]
    [InlineData("4 w 280 380 m 300 384 320 390 420 380 c S")]
    public void DrawingsBesideOrAroundTheMarkStayAsTheyAre(string drawing)
    {
        PdfDocument source = PdfDocument.Open(Page(drawing));
        Assert.Empty(Reasons(drawing));

        PdfContentRedactionResult result = PdfContentRedaction.Apply(source, [Column]);

        Assert.True(result.Verification.Succeeded);
        Assert.Equal(0, Assert.Single(result.Plan.Pages).RemovedPaths);
        AssertSameOutsideTheMark(source, PdfDocument.Open(result.Document), false);
    }

    // Where a bar or a line ended under the mark is not left in the file.
    [Theory]
    [InlineData("0.5 g 50 395 283 14 re f", "333")]
    [InlineData("1 w 50 405 m 333 405 l S", "333")]
    public void TheHiddenEndOfABarIsGone(string drawing, string end)
    {
        PdfContentRedactionResult result = PdfContentRedaction.Apply(PdfDocument.Open(Page(drawing)), [Column]);

        Assert.All(new PdfPageContentReader(PdfDocument.Open(result.Document)).Read(0).Paths,
            path => Assert.NotEqual(double.Parse(end, System.Globalization.CultureInfo.InvariantCulture), path.BoundingBox.Right, 3));
    }

    // Artwork still can't be taken apart, and neither can a shape whose hidden edge would stay behind as a clip, or a
    // thick line whose other half shows beside the mark.
    [Theory]
    [InlineData("20 w 50 385 m 560 385 l S")]
    [InlineData("4 w 280 380 m 300 400 320 400 420 380 c S")]
    [InlineData("0 j 2 w 10 M 420 407.5 m 402 405 l 420 402.5 l S")]
    [InlineData("0.9 g 280 300 m 480 300 l 480 500 l f")]
    [InlineData("0 w 280 200 m 350 400 l 500 200 l S")]
    [InlineData("280 395 m 480 395 l 480 405 l h f")]
    [InlineData("1 w 280 395 m 300 450 350 380 480 405 c S")]
    [InlineData("0.9 g q 0 0 350 792 re W n 0 0 612 792 re f Q")]
    [InlineData("0.9 g q 1 1 -1 1 345 405 cm 0 0 500 500 re f Q")]
    public void AShapeThatCannotBeCutStillAsks(string drawing) => Assert.Equal(["Vector"], Reasons(drawing));

    // Clearing an area has no box to cover a hole in a shaded row, so it keeps matching the color around it.
    [Fact]
    public void ClearingAnAreaDoesNotCutAShadedRow()
    {
        PdfContentRedactionPlan plan = PdfContentRedaction.Analyze(
            PdfDocument.Open(Page("0.9 g 50 395 510 14 re f")), [Column], removeOnly: true);

        Assert.Equal(["Vector"], Assert.Single(plan.Pages).RasterReasons);
    }

    private static string[] Reasons(string drawing) =>
        [.. Assert.Single(PdfContentRedaction.Analyze(PdfDocument.Open(Page(drawing)), [Column]).Pages).RasterReasons];

    private static void AssertSameOutsideTheMark(PdfDocument before, PdfDocument after, bool dashed)
    {
        const int scale = 2;
        PdfRenderedPage first = new PdfPageRenderer(before).Render(0, new PdfRenderOptions(612 * scale, 792 * scale));
        PdfRenderedPage second = new PdfPageRenderer(after).Render(0, new PdfRenderOptions(612 * scale, 792 * scale));
        int different = 0;
        for (int y = 0; y < 792 * scale; y++)
            for (int x = 0; x < 612 * scale; x++)
            {
                double px = x / (double)scale, py = 792 - y / (double)scale;
                // One point around the mark belongs to its soft edge and to a cut line's cap.
                if (px > 288 && px < 402 && py > 388 && py < 422) continue;
                // A dash pattern starts again after a cut.
                if (dashed && px >= 400) continue;
                int at = (y * 612 * scale + x) * 4;
                if (Enumerable.Range(0, 3).Any(channel => Math.Abs(first.Pixels.Span[at + channel] - second.Pixels.Span[at + channel]) > 8)) different++;
            }
        Assert.Equal(0, different);
    }

    private static byte[] Page(string drawing)
    {
        string content = drawing + Word;
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"
        ];
        var output = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(output.Length);
            output.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }
        int start = output.Length;
        output.Append("xref\n0 6\n0000000000 65535 f \n");
        foreach (int offset in offsets) output.Append(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        output.Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n").Append(start).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(output.ToString());
    }
}
