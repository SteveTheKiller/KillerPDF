using System;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// A screenshot pasted into a PDF holds its text at screen resolution. Blown up past about one and a
// half times its own pixels, Tesseract reads it worse, so OCR renders such a page nearer its own size.
public class OcrRenderSizeTests
{
    private static PdfExtractedImage Image(double left, double bottom, double width, double height, int pixelWidth, int pixelHeight) =>
        new(new PdfContentBounds(left, bottom, left + width, bottom + height),
            PixelWidth: pixelWidth, PixelHeight: pixelHeight, RenderedWidth: width, RenderedHeight: height);

    [Fact]
    public void AScreenshotPageRendersAtOneAndAHalfTimesItsPixels() =>
        Assert.Equal((1200, 600), OcrRenderSize.For(600, 300, [Image(0, 0, 600, 300, 800, 400)], 2600));

    [Fact]
    public void AScreenshotPlacedOnATextPageSetsThePageResolution()
    {
        // 859 pixels across 540 points is about 115 dpi, so the page renders at about 172 dpi.
        var size = OcrRenderSize.For(612, 792, [Image(36, 428, 540, 252.1, 859, 401)], 2600);
        Assert.NotNull(size);
        Assert.InRange(Math.Max(size.Value.Width, size.Value.Height), 1880, 1900);
    }

    [Fact]
    public void AScanAt300DpiKeepsTheUsualOcrSize() =>
        Assert.Null(OcrRenderSize.For(612, 792, [Image(0, 0, 612, 792, 2550, 3300)], 2600));

    [Fact]
    public void ASmallLogoDoesNotLowerThePage() =>
        Assert.Null(OcrRenderSize.For(612, 792, [Image(36, 700, 100, 50, 100, 50)], 2600));

    [Fact]
    public void AVeryLowResolutionPictureStillRendersAt120Dpi() =>
        Assert.Equal((1020, 1320), OcrRenderSize.For(612, 792, [Image(0, 0, 612, 792, 510, 660)], 2600));

    [Fact]
    public void ThePageTheLargestImageCoversDecides() =>
        Assert.Equal((1200, 600), OcrRenderSize.For(600, 300,
            [Image(0, 250, 50, 50, 20, 20), Image(0, 0, 600, 300, 800, 400)], 2600));

    // A 96 dpi full-page background under a 300 dpi scanned insert of small print: sizing the page from the
    // background read 60 of 96 words (none at 5 pt), against 94 at the usual size. The sharper insert decides.
    [Fact]
    public void ASharperScanOnALowResolutionBackgroundKeepsItsDetail() =>
        Assert.Null(OcrRenderSize.For(612, 792,
            [Image(0, 0, 612, 792, 816, 1056), Image(54, 468, 360, 252, 1500, 1050)], 2600));

    [Fact]
    public void ASharperImageRaisesThePageOnlyAsFarAsItNeeds()
    {
        // A 96 dpi background and a 140 dpi insert: the page renders for the insert, at 210 dpi.
        var size = OcrRenderSize.For(612, 792,
            [Image(0, 0, 612, 792, 816, 1056), Image(54, 468, 360, 252, 700, 490)], 2600);
        Assert.NotNull(size);
        Assert.InRange(size.Value.Height, 2305, 2312);
    }

    [Fact]
    public void ASharpLogoDoesNotUndoTheScreenshotSize()
    {
        var size = OcrRenderSize.For(612, 792,
            [Image(36, 428, 540, 252.1, 859, 401), Image(36, 700, 100, 50, 1000, 500)], 2600);
        Assert.NotNull(size);
        Assert.InRange(Math.Max(size.Value.Width, size.Value.Height), 1880, 1900);
    }

    [Fact]
    public void APageWithNoImageKeepsTheUsualOcrSize() =>
        Assert.Null(OcrRenderSize.For(612, 792, [], 2600));
}
