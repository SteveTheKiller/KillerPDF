using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A picture that shows a Killer icon in the drawing made for the pixels it covers (PixelArt.cs), starting on a whole one, so
    /// that no scaling stretches or smears it. It is asked for at its size before scaling, such as 16, and at 125% it draws the
    /// 20. Any other picture is drawn as usual, except that one larger than its place always shrinks smoothly. So a place can
    /// keep the hard edges that Windows' own small icons need, and still show a picture that is drawn large.
    /// </summary>
    public class PixelImage : Image
    {
        private string? _name;
        private (Rect Area, int Pixels) _drawn;

        // Changed where it is when the icon moves. Asking WPF to draw the control again would lay out the whole window for it,
        // once for each icon in a list that scrolls. The empty guidelines keep SnapsToDevicePixels from moving its edges.
        private readonly DrawingGroup _icon = new() { GuidelineSet = new GuidelineSet() };

        /// <summary>Scrolling and a changed text size move an icon without asking it to draw itself again.</summary>
        public PixelImage() => LayoutUpdated += (_, _) => { if (_name != null && Spot() is var spot && spot != _drawn) Place(_name, spot); };

        protected override void OnRender(DrawingContext dc)
        {
            _name = PixelArt.NameOf(Source);
            if (_name != null)
            {
                Place(_name, Spot());
                dc.DrawDrawing(_icon);
            }
            else if (Source is BitmapSource large && large.PixelWidth > RenderSize.Width * VisualTreeHelper.GetDpi(this).DpiScaleX * 1.5)
            {
                var shrunk = new DrawingGroup { Children = { new ImageDrawing(large, new Rect(RenderSize)) } };
                RenderOptions.SetBitmapScalingMode(shrunk, BitmapScalingMode.HighQuality);
                dc.DrawDrawing(shrunk);
            }
            else base.OnRender(dc);
        }

        private void Place(string name, (Rect Area, int Pixels) spot)
        {
            _drawn = spot;
            _icon.Children.Clear();
            if (spot.Pixels == 0 || PixelArt.Picture(name, spot.Pixels) is not BitmapSource icon) return;
            RenderOptions.SetBitmapScalingMode(_icon, icon.PixelWidth == spot.Pixels ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            _icon.Children.Add(new ImageDrawing(icon, spot.Area));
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
