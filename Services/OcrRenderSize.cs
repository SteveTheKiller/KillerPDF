using KillerPdf.Engine.Documents;

namespace KillerPDF.Services
{
    // A screenshot holds its text at screen resolution, often 96 dpi. Rendered at the usual OCR size
    // it is blown up three times or more, its letters go soft and blocky, and Tesseract misreads
    // whole columns of a pasted spreadsheet. About one and a half times its own pixels reads best.
    internal static class OcrRenderSize
    {
        private const double ImageScale = 1.5;
        private const double MinimumDpi = 120;
        // Below this share of the page an image is a logo or an icon, and says nothing about the text.
        private const double MinimumCoverage = 0.2;
        // A smaller image can still hold text: a scanned receipt or form placed on a background. Above this
        // share, a sharper image keeps the page from rendering below what it needs.
        private const double DetailCoverage = 0.05;

        /// <summary>The size to OCR a page at when its largest image would otherwise be blown up past
        /// one and a half times its own pixels, or null for the usual OCR size. The page is
        /// <paramref name="pageWidth"/> by <paramref name="pageHeight"/> points as shown.</summary>
        internal static (int Width, int Height)? For(double pageWidth, double pageHeight,
            IEnumerable<PdfExtractedImage> images, int maximum)
        {
            if (pageWidth <= 0 || pageHeight <= 0) return null;
            PdfExtractedImage? largest = images
                .Where(image => image.BoundingBox.Width > 0 && image.BoundingBox.Height > 0)
                .MaxBy(image => image.BoundingBox.Width * image.BoundingBox.Height);
            if (largest is null
                || largest.BoundingBox.Width * largest.BoundingBox.Height < MinimumCoverage * pageWidth * pageHeight)
                return null;
            double imageDpi = Dpi(largest);
            if (imageDpi <= 0) return null;
            // A low-resolution background under a sharp scanned insert: the insert's small print needs its own
            // detail, so the sharpest text-sized image sets the floor (none at 5 pt when the background decided).
            double pageArea = pageWidth * pageHeight;
            imageDpi = images
                .Where(image => image.BoundingBox.Width * image.BoundingBox.Height >= DetailCoverage * pageArea)
                .Select(Dpi)
                .Append(imageDpi)
                .Max();
            double scale = Math.Max(MinimumDpi, imageDpi * ImageScale) / 72;
            if (Math.Max(pageWidth, pageHeight) * scale >= maximum) return null;
            // Truncated as every other render of the page is, so the page is scaled the same both ways.
            return (Math.Max(1, (int)(pageWidth * scale + 1e-9)), Math.Max(1, (int)(pageHeight * scale + 1e-9)));
        }

        private static double Dpi(PdfExtractedImage image) => Math.Max(image.HorizontalDpi ?? 0, image.VerticalDpi ?? 0);
    }
}
