using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Services;

/// <summary>
/// Draws a page's unsaved edits over its thumbnail, so the page list shows what each page looks like before it is
/// saved. The edits are in editing-canvas units (<paramref name="canvas"/>); the thumbnail is the page's own
/// render, so everything is scaled from the canvas to it. Must run on the UI thread.
/// </summary>
internal static class ThumbnailOverlay
{
    /// <param name="picture">The decoded, turned bitmap of a placed picture or image signature, as the page shows
    /// it, or null when it has none.</param>
    internal static BitmapSource Compose(BitmapSource page, IReadOnlyList<PageAnnotation> items, Size canvas,
        Func<PlacedAnnotation, BitmapSource?> picture)
    {
        var shown = items.Where(item => item.IsVisible).ToList();
        if (shown.Count == 0 || canvas.Width <= 0 || canvas.Height <= 0) return page;
        for (int next = 0; next < shown.Count;)
        {
            int first = next;
            if (!Multiplies(shown[first]))
            {
                while (next < shown.Count && !Multiplies(shown[next])) next++;
                page = Layer(page, page, shown.GetRange(first, next - first), canvas, picture);
                continue;
            }
            // Marks that stay clear of each other are multiplied together; one that overlaps another comes after it.
            var taken = new List<Rect>();
            for (; next < shown.Count && Multiplies(shown[next]); next++)
            {
                Rect area = Area(shown[next]);
                if (taken.Any(other => area.IntersectsWith(other))) break;
                taken.Add(area);
            }
            page = Multiply(page, Layer(page, null, shown.GetRange(first, next - first), canvas, picture));
        }
        return page;
    }

    private static bool Multiplies(PageAnnotation item) =>
        item is HighlightAnnotation highlight && PdfBurn.IsHighlighterMark(highlight)
        || item is InkAnnotation ink && PdfBurn.IsHighlighterStroke(ink);

    private static Rect Area(PageAnnotation item)
    {
        if (item is HighlightAnnotation highlight) return highlight.DrawRect();
        var ink = (InkAnnotation)item;
        if (ink.Points.Count == 0) return new Rect();
        double reach = Math.Max(1, ink.StrokeWidth) / 2;
        double left = ink.Points.Min(point => point.X) - reach, top = ink.Points.Min(point => point.Y) - reach;
        return new Rect(left, top, ink.Points.Max(point => point.X) + reach - left, ink.Points.Max(point => point.Y) + reach - top);
    }

    // The items drawn at the page's size, over a picture or over nothing.
    private static BitmapSource Layer(BitmapSource page, BitmapSource? under, List<PageAnnotation> items, Size canvas,
        Func<PlacedAnnotation, BitmapSource?> picture)
    {
        int width = page.PixelWidth, height = page.PixelHeight;
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
        {
            if (under is not null) context.DrawImage(under, new Rect(0, 0, width, height));
            context.PushTransform(new ScaleTransform(width / canvas.Width, height / canvas.Height));
            foreach (PageAnnotation item in items) Draw(context, item, picture);
            context.Pop();
        }
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    // Highlighter marks take their color to the paper and leave the text dark, as on the page and in the saved copy.
    private static BitmapSource Multiply(BitmapSource page, BitmapSource marks)
    {
        int width = page.PixelWidth, height = page.PixelHeight, stride = width * 4;
        byte[] under = new byte[stride * height], over = new byte[stride * height];
        new FormatConvertedBitmap(page, PixelFormats.Pbgra32, null, 0).CopyPixels(under, stride, 0);
        marks.CopyPixels(over, stride, 0);
        for (int pixel = 0; pixel < under.Length; pixel += 4)
        {
            int alpha = over[pixel + 3];
            if (alpha == 0) continue;
            for (int channel = pixel; channel < pixel + 3; channel++)
                under[channel] = (byte)((under[channel] * (255 - alpha + over[channel]) + 127) / 255);
        }
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, under, stride);
        result.Freeze();
        return result;
    }

    private static void Draw(DrawingContext context, PageAnnotation item, Func<PlacedAnnotation, BitmapSource?> picture)
    {
        switch (item)
        {
            case HighlightAnnotation highlight:   // covers too
                var color = new SolidColorBrush(highlight.GetColor());
                if (PdfBurn.HighlightEraseGeometry(highlight) is { } left) context.DrawGeometry(color, null, left);
                else context.DrawRectangle(color, null, highlight.DrawRect());
                break;

            case InkAnnotation ink when ink.Points.Count > 1:
                var line = new StreamGeometry();
                using (StreamGeometryContext stroke = line.Open())
                {
                    stroke.BeginFigure(ink.Points[0], ink.HasFill, ink.HasFill);
                    stroke.PolyLineTo(ink.Points.Skip(1).ToList(), true, true);
                }
                context.DrawGeometry(ink.HasFill ? new SolidColorBrush(ink.GetFillColor()) : null,
                    new Pen(new SolidColorBrush(ink.GetColor()), Math.Max(1, ink.StrokeWidth))
                    {
                        StartLineCap = ink.SquareEnds ? PenLineCap.Square : PenLineCap.Round,
                        EndLineCap = ink.SquareEnds ? PenLineCap.Square : PenLineCap.Round,
                        LineJoin = ink.SquareEnds ? PenLineJoin.Miter : PenLineJoin.Round,
                        MiterLimit = InkAnnotation.SquareMiterLimitWpf,
                    },
                    line);
                break;

            case MeasurementAnnotation measure when measure.IsVisibleOnScreen && measure.Points.Count > 1:
                var pen = new Pen(new SolidColorBrush(measure.GetColor()), Math.Max(1, measure.StrokeWidth));
                for (int i = 1; i < measure.Points.Count; i++) context.DrawLine(pen, measure.Points[i - 1], measure.Points[i]);
                if (measure.Closed) context.DrawLine(pen, measure.Points[^1], measure.Points[0]);
                break;

            case TextAnnotation text:
                DrawText(context, text);
                break;

            case PlacedAnnotation placed:
                var box = new Rect(placed.Position, new Size(placed.SourceWidth * placed.Scale, placed.SourceHeight * placed.Scale));
                if (picture(placed) is { } image) context.DrawImage(image, box);
                else if (placed is SignatureAnnotation { Strokes.Count: > 0 } signature)
                {
                    var ink2 = new Pen(Brushes.Black, Math.Max(1, signature.StrokeWidth * signature.Scale));
                    foreach (var path in signature.Strokes)
                        for (int i = 1; i < path.Count; i++)
                            context.DrawLine(ink2, Place(path[i - 1], signature), Place(path[i], signature));
                }
                break;
        }
    }

    private static Point Place(Point source, PlacedAnnotation placed) =>
        new(placed.Position.X + source.X * placed.Scale, placed.Position.Y + source.Y * placed.Scale);

    // A text box's fill and its words, turned as the box is. At thumbnail size this is enough to show the box
    // sits there; the exact line breaks of the editor are not needed.
    private static void DrawText(DrawingContext context, TextAnnotation text)
    {
        Size footprint = text.FootprintSize;
        var center = new Point(text.Position.X + footprint.Width / 2, text.Position.Y + footprint.Height / 2);
        context.PushTransform(new RotateTransform(TextTurn.Normalize(text.Rotation), center.X, center.Y));
        var box = new Rect(center.X - text.Width / 2, center.Y - text.Height / 2, text.Width, text.Height);
        if (text.HasFill) context.DrawRectangle(new SolidColorBrush(text.GetFill()), null, box);
        if (!string.IsNullOrEmpty(text.Content))
        {
            var face = new Typeface(new FontFamily(text.FontName),
                text.Italic ? FontStyles.Italic : FontStyles.Normal,
                text.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            var formatted = new FormattedText(text.Content, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                face, Math.Max(1, text.FontSize), new SolidColorBrush(text.GetColor()), 1)
            { MaxTextWidth = Math.Max(1, text.Width), MaxTextHeight = Math.Max(1, text.Height) };
            context.DrawText(formatted, box.TopLeft);
        }
        context.Pop();
    }
}
