using System.Windows.Media;

namespace KillerPDF
{
    internal enum StampKind { PageNumber, Watermark }

    // The full configuration produced/edited by the Stamp window. One spec can drive page numbers,
    // a watermark, or both, each over its own page range. A spec is the unit that gets re-opened when
    // the user double-clicks a placed stamp, so it carries everything needed to recreate the stamps.
    internal sealed class StampSpec
    {
        // ---- Page numbers ----
        public bool   NumbersEnabled;
        public int    StartNumber = 1;
        public string Format      = "{n}";    // {n} = this page's number, {N} = total
        public int    NumPosH     = 1;         // 0 left, 1 center, 2 right
        public int    NumPosV     = 2;         // 0 top, 1 middle, 2 bottom
        public double NumFontPt   = 12;
        public Color  NumColor    = Colors.Black;
        public string NumRange    = "";        // "" = all pages; else "1-3,5"
        public bool   NumMirror   = false;     // flip left/right each page so numbers sit on the outer edge
        public double NumCustomX  = 0.5;       // used when NumPosH == -1 (Custom): center as a fraction of page
        public double NumCustomY  = 0.92;

        // ---- Watermark ----
        public bool    WmEnabled;
        public bool    WmIsImage;              // false = text, true = image
        // Localized default (falls back to DRAFT); resolved at model construction on the UI thread.
        public string  WmText    = System.Windows.Application.Current?.TryFindResource("Str_Stamp_DefaultText") as string ?? "DRAFT";
        public string  WmFont    = "Segoe UI";
        public double  WmFontPt  = 64;
        public Color   WmColor   = Color.FromRgb(0x88, 0x88, 0x88);
        public double  WmOpacity = 0.25;       // 0..1
        public double  WmAngle   = 45;         // degrees, counter-clockwise
        public int     WmPosH    = 1;          // 0 left, 1 center, 2 right
        public int     WmPosV    = 1;          // 0 top, 1 middle, 2 bottom
        public string? WmImagePath;            // source image when WmIsImage
        public double  WmScale   = 1.0;        // multiplier on the natural placement size
        public string  WmRange   = "";         // "" = all pages
        public double  WmCustomX = 0.5;        // used when WmPosH == -1 (Custom): center as a fraction of page
        public double  WmCustomY = 0.5;

        // ---- Remove content in area (#541) ----
        // Clears what the pages already draw in one rectangle, such as old page numbers, a logo or a footer,
        // before the page numbers and watermark go on. It runs once, on the Apply that turns it on: the content
        // is gone from the file then, and Undo brings it back. The area is in fractions of the page as shown.
        public bool   ClrEnabled = false;
        public int    ClrPosH    = 1;          // 0 left, 1 center, 2 right, -1 custom
        public int    ClrPosV    = 2;          // 0 top, 1 middle, 2 bottom
        public double ClrWidth   = 0.3;
        public double ClrHeight  = 0.06;
        public double ClrCustomX = 0.5;        // used when ClrPosH == -1 (Custom): center as a fraction of page
        public double ClrCustomY = 0.95;
        public string ClrRange   = "";         // "" = all pages

        public StampSpec Clone() => (StampSpec)MemberwiseClone();
    }

    // Where the Remove content area sits, shared by the Stamp preview and Apply so both clear the same place.
    // Presets sit inside the same margins the stamps use (5% of the width, 4% of the height); Custom centers the
    // area where it was dragged. The result is in fractions of the page as shown, kept on the page.
    internal static class StampClearArea
    {
        public static System.Windows.Rect Fractions(StampSpec spec)
        {
            double w = Math.Clamp(spec.ClrWidth, 0.01, 1), h = Math.Clamp(spec.ClrHeight, 0.01, 1);
            double x, y;
            if (spec.ClrPosH < 0)
            {
                x = spec.ClrCustomX - w / 2;
                y = spec.ClrCustomY - h / 2;
            }
            else
            {
                const double mx = 0.05, my = 0.04;
                x = spec.ClrPosH == 0 ? mx : spec.ClrPosH == 2 ? 1 - w - mx : (1 - w) / 2;
                y = spec.ClrPosV == 0 ? my : spec.ClrPosV == 1 ? (1 - h) / 2 : 1 - h - my;
            }
            x = Math.Clamp(x, 0, 1 - w);
            y = Math.Clamp(y, 0, 1 - h);
            return new System.Windows.Rect(x, y, w, h);
        }

        // The area on one page, in the unrotated, crop-relative points redaction uses. The fractions are of the
        // page as shown, so a page turned by a quarter puts the same corner of the screen under the area.
        public static KillerPdf.Engine.Documents.PdfContentBounds PageBounds(System.Windows.Rect fractions,
            double pageWidth, double pageHeight, int rotation)
        {
            var (left, bottom, right, top) = Services.RedactionGeometry.CanvasToPage(fractions, pageWidth, pageHeight, 1, 1, rotation);
            return new KillerPdf.Engine.Documents.PdfContentBounds(left, bottom, right, top);
        }
    }

    // The one size rule for an image watermark, shared by the dialog preview, the on-page stamp and
    // the saved output so all three agree (#478). At Scale 1 the image is its own size from its DPI
    // (missing or implausible DPI counts as 96, as image import does), capped at the page width, and
    // Scale multiplies that. Returns PDF points.
    internal static class WatermarkImageSize
    {
        public static (double Width, double Height) Points(int pixelWidth, int pixelHeight,
            double dpiX, double dpiY, double pageWidthPoints, double scale)
        {
            if (!double.IsFinite(dpiX) || dpiX is < 24 or > 4800) dpiX = 96;
            if (!double.IsFinite(dpiY) || dpiY is < 24 or > 4800) dpiY = 96;
            double width = Math.Max(1, pixelWidth) * 72.0 / dpiX;
            double height = Math.Max(1, pixelHeight) * 72.0 / dpiY;
            if (pageWidthPoints > 0 && width > pageWidthPoints)
            {
                height *= pageWidthPoints / width;
                width = pageWidthPoints;
            }
            return (width * scale, height * scale);
        }
    }

    // A single placed stamp on one page. It points back at the spec that created it so a double-click
    // on the page can re-open the Stamp window with the original settings. The concrete text/position is
    // derived from Spec + page geometry at render/burn time, so nothing here needs the resolved layout.
    internal sealed class StampInstance
    {
        public required int       PageIndex { get; init; }
        public required StampKind Kind      { get; init; }
        public required StampSpec Spec      { get; init; }
    }
}
