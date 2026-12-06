using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// Issue #499: a scanned page, a scan drawn over its OCR text, becomes an image when redacted. The scan
// must stay in that image outside the redacted areas instead of leaving only the black boxes on white.
public sealed class PdfRedactionScannedPageTests
{
    [Theory]
    [InlineData("page", 64, 72)]
    [InlineData("page", 600, 200)]
    [InlineData("form", 64, 72)]
    [InlineData("inherited", 64, 72)]
    [InlineData("annotation", 64, 72)]
    [InlineData("indexed", 64, 72)]
    [InlineData("colorkey", 64, 72)]
    public void ScannedPageKeepsItsScanOutsideTheRedaction(string layout, int size, double dpi)
    {
        PdfDocument document = PdfDocument.Open(Scan(layout, size));
        PdfRenderedPage original = Render(document);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(original, 48, 12));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(original, 12, 48));

        double unit = size / 64.0;
        var region = new PdfRedactionRegion(0, new PdfContentBounds(4 * unit, 4 * unit, 24 * unit, 24 * unit));
        PdfContentRedactionResult result = PdfContentRedaction.Apply(document, [region],
            new PdfContentRedactionOptions { ApprovedRasterPages = [0], RasterDpi = dpi });
        Assert.True(result.Verification.Succeeded);

        PdfRenderedPage page = Render(PdfDocument.Open(result.Document));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(page, 48, 12));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(page, 30, 30));
    }

    private static PdfRenderedPage Render(PdfDocument document) => new PdfPageRenderer(document)
        .Render(0, new PdfRenderOptions(64, 64) { CacheResult = false });

    private static byte[] Pixel(PdfRenderedPage page, int x, int y)
        => page.Pixels.Span.Slice((y * 64 + x) * 4, 4).ToArray();

    // A square page: OCR text in render mode 3, then a 64 by 64 scan over the whole page with a black square
    // top right (kept) and one bottom left (redacted), drawn the way the layout names.
    private static byte[] Scan(string layout, int size)
    {
        bool[] black = new bool[64 * 64];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                black[y * 64 + x] = (x is >= 40 and < 56 && y is >= 4 and < 20) || (x is >= 8 and < 20 && y is >= 44 and < 56);

        string image;
        if (layout == "indexed" || layout == "colorkey")
        {
            byte[] samples = [.. black.Select(dark => layout == "indexed" ? (byte)(dark ? 0 : 1) : (byte)(dark ? 0 : 255))];
            string space = layout == "indexed" ? "[/Indexed /DeviceGray 1 <00FF>]" : "/DeviceGray";
            string mask = layout == "colorkey" ? "/Mask [5 5] " : string.Empty;
            image = $"<< /Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace {space} /BitsPerComponent 8 {mask}"
                + $"/Length {samples.Length} >>\nstream\n{Encoding.Latin1.GetString(samples)}\nendstream";
        }
        else
        {
            // Four bits a pixel, which the redaction cannot paint in place, so the page has to become an image.
            byte[] samples = new byte[32 * 64];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (byte)(((black[i * 2] ? 0 : 15) << 4) | (black[i * 2 + 1] ? 0 : 15));
            image = "<< /Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace /DeviceGray /BitsPerComponent 4 "
                + $"/Length {samples.Length} >>\nstream\n{Encoding.Latin1.GetString(samples)}\nendstream";
        }

        const string ocr = "BT 3 Tr /F1 10 Tf 8 10 Td (Secret) Tj ET\n";
        string draw = $"q {size} 0 0 {size} 0 0 cm /Im1 Do Q";
        string Stream(string content, string extra = "") => $"<< {extra}/Length {content.Length} >>\nstream\n{content}\nendstream";
        string resources = "<< /Font << /F1 4 0 R >> /XObject << /Im1 6 0 R >> >>";
        string box = $"/MediaBox [0 0 {size} {size}]";
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            layout == "inherited" ? $"<< /Type /Pages /Kids [3 0 R] /Count 1 {box} /Resources {resources} >>"
                : "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            layout switch
            {
                "inherited" => "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>",
                "form" => $"<< /Type /Page /Parent 2 0 R {box} /Resources << /Font << /F1 4 0 R >> /XObject << /Fm1 7 0 R >> >> /Contents 5 0 R >>",
                "annotation" => $"<< /Type /Page /Parent 2 0 R {box} /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [7 0 R] >>",
                _ => $"<< /Type /Page /Parent 2 0 R {box} /Resources {resources} /Contents 5 0 R >>"
            },
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            Stream(layout switch
            {
                "form" => ocr + "/Fm1 Do",
                "annotation" => ocr,
                _ => ocr + draw
            }),
            image
        };
        if (layout == "form")
            objects.Add(Stream(draw, $"/Type /XObject /Subtype /Form /BBox [0 0 {size} {size}] /Resources << /XObject << /Im1 6 0 R >> >> "));
        if (layout == "annotation")
        {
            objects.Add($"<< /Type /Annot /Subtype /Stamp /Rect [0 0 {size} {size}] /F 4 /AP << /N 8 0 R >> >>");
            objects.Add(Stream(draw, $"/Type /XObject /Subtype /Form /BBox [0 0 {size} {size}] /Resources << /XObject << /Im1 6 0 R >> >> "));
        }

        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        foreach (string value in objects)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer << /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
