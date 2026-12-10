using System.Buffers;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EngineRenderOptions = KillerPdf.Engine.Rendering.PdfRenderOptions;

namespace KillerPDF.Services;

/// <summary>Where one page lands on a printed sheet and how large its print raster is.</summary>
internal static class PrintPagePlacement
{
    internal const int FitToPage = 0;
    internal const int ActualSize = 1;
    internal const int CustomScale = 2;
    internal const int ShrinkOversized = 3;

    /// <summary>A page's printed size on the sheet in DIPs, after any quarter turn.</summary>
    internal readonly record struct Placement(double Width, double Height, bool Rotated = false);

    /// <summary>The printed size of a page in an area of the sheet under one scale mode.</summary>
    internal static Placement Place(double pageWidth, double pageHeight, double areaWidth, double areaHeight,
        int scaleMode, double customPercent, bool autoRotate)
    {
        if (!Valid(pageWidth, pageHeight)) return new Placement(Math.Max(1, areaWidth), Math.Max(1, areaHeight));
        // Fit to page turns a landscape page on a portrait sheet, or the reverse, a quarter turn so
        // it fills the sheet (#482). The other scale modes keep the page as it is.
        bool rotated = autoRotate && scaleMode == FitToPage && pageWidth != pageHeight
            && areaWidth != areaHeight && (pageWidth > pageHeight) != (areaWidth > areaHeight);
        if (rotated) (pageWidth, pageHeight) = (pageHeight, pageWidth);
        double fit = Math.Min(Math.Max(1, areaWidth) / pageWidth, Math.Max(1, areaHeight) / pageHeight);
        double scale = scaleMode switch
        {
            ActualSize => 1,
            CustomScale => customPercent / 100.0,
            ShrinkOversized => Math.Min(1, fit),
            _ => fit
        };
        return new Placement(pageWidth * scale, pageHeight * scale, rotated);
    }

    /// <summary>The pixel box a page renders into for printing at a resolution (#481): the size it
    /// prints on the sheet, never above the page's own size at that resolution, and within the
    /// engine's render limit.</summary>
    internal static (int Width, int Height) RasterBox(double pageWidth, double pageHeight, Placement placement, double dpi)
    {
        double pixelsPerDip = dpi / 96.0;
        if (!Valid(pageWidth, pageHeight))
            return WithinRenderLimit(Pixels(placement.Width * pixelsPerDip), Pixels(placement.Height * pixelsPerDip));
        // A turned page prints with its width along the sheet's height.
        var (printedWidth, printedHeight) = placement.Rotated
            ? (placement.Height, placement.Width) : (placement.Width, placement.Height);
        double scale = Math.Min(1, Math.Min(printedWidth / pageWidth, printedHeight / pageHeight));
        return WithinRenderLimit(Pixels(pageWidth * scale * pixelsPerDip), Pixels(pageHeight * scale * pixelsPerDip));
    }

    /// <summary>A pixel size reduced, keeping its shape, until it fits the engine's render limit.</summary>
    internal static (int Width, int Height) WithinRenderLimit(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        double pixelLimit = EngineRenderOptions.MaximumPixelBytes / 4.0;
        double shrink = Math.Min(1, Math.Min(Math.Sqrt(pixelLimit / ((double)width * height)),
            (double)EngineRenderOptions.MaximumDimension / Math.Max(width, height)));
        if (shrink >= 1) return (width, height);
        int limitedWidth = Math.Max(1, (int)(width * shrink));
        int limitedHeight = Math.Max(1, (int)(height * shrink));
        // Floating point can leave the product one row over the limit.
        while ((long)limitedWidth * limitedHeight * 4 > EngineRenderOptions.MaximumPixelBytes) limitedHeight--;
        return (Math.Min(limitedWidth, EngineRenderOptions.MaximumDimension),
            Math.Min(limitedHeight, EngineRenderOptions.MaximumDimension));
    }

    private static int Pixels(double value) =>
        double.IsFinite(value) ? (int)Math.Clamp(value, 1, int.MaxValue) : 1;

    /// <summary>Renders a page for printing at the size it prints on the sheet. A print job passes
    /// requireComplete: false and names incomplete pages through IncompletePageLog.</summary>
    internal static PdfRenderedPage Render(PdfPageRenderSession session, int pageIndex,
        double pageWidth, double pageHeight, Placement placement, double dpi, bool requireComplete,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (width, height) = RasterBox(pageWidth, pageHeight, placement, dpi);
        PdfRenderedPage page = session.RenderFittedPage(pageIndex, width, height, includeFormFields: true,
            cancellationToken);
        if (requireComplete) page.RequireComplete(pageIndex);
        return page;
    }

    /// <summary>A page raster given the quarter turn its placement calls for: counterclockwise, the
    /// direction of a printer's landscape output, so the preview and the job turn it alike.</summary>
    internal static BitmapSource Turn(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        // An unfrozen page raster made on another thread is read on that thread (#492). A frozen bitmap
        // belongs to no thread and always passes CheckAccess.
        return source.CheckAccess() ? Turned(source) : source.Dispatcher.Invoke(() => Turned(source));
    }

    // The turn is a new frozen bitmap holding the turned pixels. A TransformedBitmap over the page would
    // check its source when frozen, and a page decoded and frozen on another thread fails that check on
    // its decoder, which still belongs to that thread (#563).
    private static BitmapSource Turned(BitmapSource source)
    {
        // A 32-bit page keeps its format, so an opaque Bgr32 page stays opaque (#557).
        BitmapSource page = source.Format == PixelFormats.Bgr32 || source.Format == PixelFormats.Bgra32
            || source.Format == PixelFormats.Pbgra32
            ? source : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = page.PixelWidth, height = page.PixelHeight;
        var result = new WriteableBitmap(height, width, page.DpiY, page.DpiX, page.Format, null);
        // A print page runs past 100 MB, so its rows are read a band at a time and written straight into
        // the turned bitmap instead of through whole-page copies.
        int bandRows = Math.Clamp(256 * 1024 / width, 1, height);
        int[] band = ArrayPool<int>.Shared.Rent(bandRows * width);
        result.Lock();
        try
        {
            unsafe
            {
                int* turned = (int*)result.BackBuffer;
                int stride = result.BackBufferStride / 4;
                for (int top = 0; top < height; top += bandRows)
                {
                    int rows = Math.Min(bandRows, height - top);
                    page.CopyPixels(new Int32Rect(0, top, width, rows), band, width * 4, 0);
                    // Counterclockwise: pixel (x, y) lands at (y, width - 1 - x) in a bitmap height wide.
                    for (int row = 0; row < rows; row++)
                    {
                        int y = top + row, from = row * width;
                        for (int x = 0; x < width; x++) turned[(width - 1 - x) * stride + y] = band[from + x];
                    }
                }
            }
            result.AddDirtyRect(new Int32Rect(0, 0, height, width));
        }
        finally
        {
            result.Unlock();
            ArrayPool<int>.Shared.Return(band);
        }
        result.Freeze();
        return result;
    }

    private static bool Valid(double width, double height) =>
        double.IsFinite(width) && double.IsFinite(height) && width > 0 && height > 0;
}
