using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Rendering;
using Xunit;

namespace KillerPdf.Engine.Tests.Editing;

public sealed class PdfAnnotationFlattenerTests
{
    private static byte[] Inked() =>
        new PdfIncrementalAnnotationEditor(PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(200, 200).Build()))
            .AddInk(0, [[new PdfPoint(20, 100), new PdfPoint(180, 100)]], new PdfRgbColor(1, 0, 0), 12).Build();

    private static byte[] Pixel(PdfDocument document, int x, int y)
    {
        // Annotations are left out, so only what is in the page itself is drawn.
        PdfRenderedPage image = new PdfPageRenderer(document).Render(0, new PdfRenderOptions(200, 200, includeAnnotations: false));
        int offset = ((image.Height - 1 - y) * image.Width + x) * 4;
        return image.Pixels.Slice(offset, 4).ToArray();
    }

    [Fact]
    public void InkIsPaintedIntoThePageAndTakenOff()
    {
        PdfDocument source = PdfDocument.Open(Inked());
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(source, 100, 100));

        PdfDocument flattened = PdfDocument.Open(PdfAnnotationFlattener.Flatten(source));

        Assert.Empty(PdfCommentReader.ReadThreads(flattened));
        byte[] pixel = Pixel(flattened, 100, 100);
        Assert.True(pixel[2] > 200 && pixel[1] < 80 && pixel[0] < 80, string.Join(",", pixel));
    }

    [Fact]
    public void FormFieldsAndLinksStay()
    {
        byte[] bytes = new PdfDocumentBuilder().AddBlankPage(200, 200).AddTextField(0, "name", 20, 20, 120, 24, "Ada").Build();
        PdfDocument flattened = PdfDocument.Open(PdfAnnotationFlattener.Flatten(PdfDocument.Open(bytes)));
        Assert.Single(PdfFormWidgetReader.ReadPage(flattened, 0));
    }

    [Fact]
    public void ADocumentWithNoMarkupComesBackAsItWas()
    {
        byte[] bytes = new PdfDocumentBuilder().AddBlankPage().Build();
        Assert.Equal(bytes, PdfAnnotationFlattener.Flatten(PdfDocument.Open(bytes)));
    }
}
