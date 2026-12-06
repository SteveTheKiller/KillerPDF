using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Rendering;
using System.Text;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// Remove-only clearing (#541): the content under an area goes, as with redaction, but no box is drawn and the
// document keeps its annotations and metadata, so a stamp can take the area's place.
public sealed class PdfContentRemoveOnlyTests
{
    private const string Helvetica = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";
    private static readonly PdfContentRedactionOptions RemoveOnly = new() { RemoveOnly = true, ClearDocumentMetadata = false };

    [Fact]
    public void OldFooterGoesWithoutABoxAndTheRestOfTheDocumentStays()
    {
        PdfDocument document = PdfDocument.Open(CreatePdf([
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [6 0 R] >>",
            Helvetica,
            Stream("BT /F1 14 Tf 72 700 Td (Body text stays) Tj ET BT /F1 12 Tf 290 30 Td (Page 7) Tj ET"),
            "<< /Type /Annot /Subtype /Link /Rect [280 20 340 45] /A << /S /URI /URI (https://kept.example) >> >>",
            "<< /Title (Quarterly report) >>"
        ], info: 7));

        PdfContentRedactionResult result = PdfContentRedaction.Apply(document,
            [new PdfRedactionRegion(0, new PdfContentBounds(250, 10, 370, 60))], RemoveOnly);

        Assert.True(result.Verification.Succeeded, result.Verification.ToText());
        PdfDocument output = PdfDocument.Open(result.Document);
        string letters = Letters(output, 0);
        Assert.Contains("Body text stays", letters);
        Assert.DoesNotContain("Page 7", letters);
        Assert.Single(PdfLinkReader.ReadPage(output, 0));
        Assert.True(output.Trailer.ContainsKey(new PdfName("Info"u8)));

        PdfRenderedPage page = new PdfPageRenderer(output).Render(0, new PdfRenderOptions(612, 792));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(page, 310, 792 - 35));
    }

    [Fact]
    public void ARedactionOfTheSameAreaStillDrawsItsBox()
    {
        PdfDocument document = PdfDocument.Open(CreatePdf([
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            Helvetica,
            Stream("BT /F1 12 Tf 290 30 Td (Page 7) Tj ET")
        ]));

        PdfContentRedactionResult result = PdfContentRedaction.Apply(document,
            [new PdfRedactionRegion(0, new PdfContentBounds(250, 10, 370, 60))]);

        PdfRenderedPage page = new PdfPageRenderer(PdfDocument.Open(result.Document)).Render(0, new PdfRenderOptions(612, 792));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(page, 310, 792 - 35));
    }

    [Fact]
    public void PartlyCoveredPictureTurnsToPaperUnderTheAreaAndKeepsTheRest()
    {
        // A 2 by 2 picture, 20 points square at (100, 100): red and green on top, blue and white below.
        PdfDocument document = PdfDocument.Open(CreatePdf([
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Resources << /XObject << /Im1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length 12 >>\nstream\n"
                + Encoding.Latin1.GetString([255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255]) + "\nendstream",
            Stream("q 20 0 0 20 100 100 cm /Im1 Do Q")
        ]));

        PdfContentRedactionResult result = PdfContentRedaction.Apply(document,
            [new PdfRedactionRegion(0, new PdfContentBounds(90, 90, 110, 130))], RemoveOnly);

        Assert.True(result.Verification.Succeeded, result.Verification.ToText());
        PdfRenderedPage page = new PdfPageRenderer(PdfDocument.Open(result.Document)).Render(0, new PdfRenderOptions(400, 400));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(page, 105, 400 - 115));
        byte[] green = Pixel(page, 115, 400 - 115);
        Assert.True(green[1] > 200 && green[0] < 60 && green[2] < 60, $"Expected green, got {string.Join(",", green)}.");
    }

    // A page cleared as an image used to bake a crossing annotation into its pixels and keep it live as well.
    [Fact]
    public void ARasterPageKeepsACrossingAnnotationLiveAndOutOfItsImage()
    {
        PdfDocument document = PdfDocument.Open(CreatePdf([
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [6 0 R] >>",
            Helvetica,
            Stream("BT /F1 14 Tf 72 700 Td (Body text stays) Tj ET BT /F1 12 Tf 290 30 Td (Page 7) Tj ET"),
            "<< /Type /Annot /Subtype /Square /Rect [200 20 300 50] /F 4 /AP << /N 7 0 R >> >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 30] /Length 24 >>\nstream\n1 0 0 rg 0 0 100 30 re f\nendstream"
        ]));

        PdfContentRedactionResult result = PdfContentRedaction.Apply(document,
            [new PdfRedactionRegion(0, new PdfContentBounds(250, 10, 370, 60))],
            RemoveOnly with { ApprovedRasterPages = [0], RasterDpi = 72 });

        Assert.True(result.Verification.Succeeded, result.Verification.ToText());
        PdfDocument output = PdfDocument.Open(result.Document);
        Assert.Contains(new PdfPageContentReader(output).Read(0).Images,
            image => image.ResourceName == PdfContentRedaction.RedactionImageName);
        var renderer = new PdfPageRenderer(output);
        PdfRenderedPage bare = renderer.Render(0, new PdfRenderOptions(612, 792, includeAnnotations: false) { CacheResult = false });
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(bare, 225, 792 - 35));
        PdfRenderedPage marked = renderer.Render(0, new PdfRenderOptions(612, 792) { CacheResult = false });
        byte[] red = Pixel(marked, 225, 792 - 35); // BGRA
        Assert.True(red[2] > 200 && red[1] < 60 && red[0] < 60, $"Expected red, got {string.Join(",", red)}.");
    }

    private static byte[] Pixel(PdfRenderedPage page, int x, int y) =>
        page.Pixels.Slice((y * page.Width + x) * 4, 4).ToArray();

    private static string Letters(PdfDocument document, int pageIndex) =>
        string.Concat(new PdfPageContentReader(document).Read(pageIndex).Letters.Select(letter => letter.Value));

    private static string Stream(string content) =>
        $"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream";

    private static byte[] CreatePdf(List<string> objects, int? info = null)
    {
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Count; index++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(pdf.ToString()));
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = Encoding.Latin1.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
        string infoEntry = info is int number ? $" /Info {number} 0 R" : string.Empty;
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R{infoEntry} >>\n")
            .Append($"startxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
