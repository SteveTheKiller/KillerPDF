using System;
using System.Windows;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A small mark drawn on whole device pixels. Off 100% the app size or the display's scale puts it a fraction of a pixel to
    /// the side, a different one for every window size. A line drawn in the mark's own units came out one or two pixels thick
    /// then, or gray at its edges, whichever way it fell.
    /// </summary>
#if NET48 || WINDOWS
    public abstract class CrispMark : FrameworkElement
#else
    public abstract class CrispMark : DrawnElement
#endif
    {
        protected CrispMark()
        {
            // The mark can move without being drawn again, when the window or a pane beside it changes size, and it's drawn
            // before the zoom above it is in place.
            Loaded += (_, _) => { LayoutUpdated -= OnLayoutUpdated; LayoutUpdated += OnLayoutUpdated; };
            Unloaded += (_, _) => LayoutUpdated -= OnLayoutUpdated;
        }

        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            nameof(Fill), typeof(Brush), typeof(CrispMark),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush? Fill
        {
            get => (Brush?)GetValue(FillProperty);
            set => SetValue(FillProperty, value);
        }

        private (double X, double Y, double AcrossX, double AcrossY) _drawn;

        private void OnLayoutUpdated(object? sender, EventArgs e)
        {
            if (OnDevice() != _drawn) InvalidateVisual();
        }

        /// <summary>Where this stands in device pixels and how many of them one of its units takes, through every zoom above it.
        /// AcrossX is negative in a mirrored window.</summary>
        private (double X, double Y, double AcrossX, double AcrossY) OnDevice()
        {
            Visual root = this;
            while (VisualTreeHelper.GetParent(root) is Visual above) root = above;
            var dpi = VisualTreeHelper.GetDpi(this);
            var map = this.TransformToAncestor(root);
            Point from = map.Transform(new Point(0, 0)), to = map.Transform(new Point(1, 1));
            return (from.X * dpi.DpiScaleX, from.Y * dpi.DpiScaleY, (to.X - from.X) * dpi.DpiScaleX, (to.Y - from.Y) * dpi.DpiScaleY);
        }

        protected delegate void Bar(double left, double top, double wide, double high);

        /// <summary>Draws the mark around its middle. Every number is in device pixels.</summary>
        protected abstract void Draw(Bar bar, double middleX, double middleY, double scale);

        protected override void OnRender(DrawingContext dc)
        {
            _drawn = ReferenceEquals(VisualTreeHelper.GetParent(this), null) ? (0, 0, 1, 1) : OnDevice();
            var (x, y, across, down) = _drawn;
            if (Fill == null || !(Math.Abs(across) > 0) || !(Math.Abs(down) > 0)) return;
            Draw((left, top, wide, high) => dc.DrawRectangle(Fill, null, new Rect(
                    new Point((left - x) / across, (top - y) / down), new Point((left + wide - x) / across, (top + high - y) / down))),
                x + ActualWidth / 2 * across, y + ActualHeight / 2 * down, Math.Abs(across));
        }
    }

    /// <summary>The plus of the new tab button.</summary>
    public sealed class CrispPlus : CrispMark
    {
        private const double Arm = 11;   // both bars' length at 100%, where they are 1 thick

        protected override void Draw(Bar bar, double middleX, double middleY, double scale)
        {
            double length = Math.Round(Arm * scale), thick = Math.Max(1, Math.Round(scale)), beside = Math.Floor((length - thick) / 2);
            double left = Math.Round(middleX - length / 2), top = Math.Round(middleY - length / 2);
            bar(left, top + beside, length, thick);
            // In two pieces, so that a see-through color isn't laid over itself in the middle.
            bar(left + beside, top, thick, beside);
            bar(left + beside, top + beside + thick, thick, length - beside - thick);
        }
    }
}
