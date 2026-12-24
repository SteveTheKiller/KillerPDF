using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A picture that shows 98SE's icons in the drawing made for the pixels it covers, starting on a whole one, so that no
    /// scaling stretches or smears it. It is asked for at its size before scaling, such as 16, and at 125% it draws the 20.
    /// Any other picture is drawn as usual, except that one larger than its place always shrinks smoothly. So a place can keep
    /// the hard edges that Windows' own small icons need, and still show a Killer icon, which is drawn large.
    /// </summary>
    public class PixelImage : Image
    {
        private string? _name;
        private (Rect Area, int Pixels) _drawn;

        /// <summary>Scrolling and a changed text size move an icon without asking it to draw itself again.</summary>
        public PixelImage() => LayoutUpdated += (_, _) => { if (_name != null && Spot() != _drawn) InvalidateVisual(); };

        protected override void OnRender(DrawingContext dc)
        {
            _name = PixelArt.NameOf(Source);
            _drawn = _name != null ? Spot() : default;
            if (_drawn.Pixels > 0 && PixelArt.Picture(_name!, _drawn.Pixels) is { } exact)
                // The empty guidelines keep SnapsToDevicePixels from moving its edges once more.
                Draw(dc, exact, _drawn.Area, BitmapScalingMode.NearestNeighbor, new GuidelineSet());
            else if (Source is BitmapSource large && large.PixelWidth > RenderSize.Width * VisualTreeHelper.GetDpi(this).DpiScaleX * 1.5)
                Draw(dc, large, new Rect(RenderSize), BitmapScalingMode.HighQuality, null);
            else base.OnRender(dc);
        }

        private static void Draw(DrawingContext dc, ImageSource picture, Rect area, BitmapScalingMode scaling, GuidelineSet? guides)
        {
            var icon = new DrawingGroup { GuidelineSet = guides };
            RenderOptions.SetBitmapScalingMode(icon, scaling);
            icon.Children.Add(new ImageDrawing(picture, area));
            dc.DrawDrawing(icon);
        }

        /// <summary>The whole pixels of the screen nearest to this picture's place, in its own units, and how many there are across.</summary>
        private (Rect Area, int Pixels) Spot()
        {
            Visual top = this;
            while (VisualTreeHelper.GetParent(top) is Visual above) top = above;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var place = TransformToAncestor(top).TransformBounds(new Rect(RenderSize));
            double wide = place.Width * scale, high = place.Height * scale;
            int pixels = (int)Math.Round(Math.Min(wide, high));
            if (pixels < 1) return default;
            double unit = RenderSize.Width / wide, x = place.X * scale, y = place.Y * scale;
            return (new Rect((Math.Round(x + (wide - pixels) / 2) - x) * unit, (Math.Round(y + (high - pixels) / 2) - y) * unit, pixels * unit, pixels * unit), pixels);
        }

        /// <summary>On a monitor with another scale the same place covers another number of pixels.</summary>
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            InvalidateVisual();
        }
    }
}
