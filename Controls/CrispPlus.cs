using System;
using System.Windows;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The plus of the new tab button, two bars on whole device pixels. Off 100% the app size is a zoom that puts the button a
    /// fraction of a pixel to the side, a different one for every window size. A bar drawn in the button's own units came out
    /// one or two pixels thick then, whichever way it fell.
    /// </summary>
#if NET48 || WINDOWS
    public sealed class CrispPlus : FrameworkElement
#else
    public sealed class CrispPlus : DrawnElement
#endif
    {
        private const double Arm = 11;   // both bars' length at 100%, where they are 1 thick

        public CrispPlus()
        {
            // The button can move without being drawn again, when the window or a pane beside it changes size, and it's drawn
            // before the zoom above it is in place.
            Loaded += (_, _) => { LayoutUpdated -= OnLayoutUpdated; LayoutUpdated += OnLayoutUpdated; };
            Unloaded += (_, _) => LayoutUpdated -= OnLayoutUpdated;
        }

        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            nameof(Fill), typeof(Brush), typeof(CrispPlus),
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

        protected override void OnRender(DrawingContext dc)
        {
            _drawn = ReferenceEquals(VisualTreeHelper.GetParent(this), null) ? (0, 0, 1, 1) : OnDevice();
            var (x, y, across, down) = _drawn;
            if (Fill == null || !(Math.Abs(across) > 0) || !(Math.Abs(down) > 0)) return;
            double scale = Math.Abs(across);
            double length = Math.Round(Arm * scale), thick = Math.Max(1, Math.Round(scale)), beside = Math.Floor((length - thick) / 2);
            double left = Math.Round(x + ActualWidth / 2 * across - length / 2), top = Math.Round(y + ActualHeight / 2 * down - length / 2);
            void Bar(double atX, double atY, double wide, double high) => dc.DrawRectangle(Fill, null, new Rect(
                new Point((atX - x) / across, (atY - y) / down), new Point((atX + wide - x) / across, (atY + high - y) / down)));
            Bar(left, top + beside, length, thick);
            // In two pieces, so that a see-through color isn't laid over itself in the middle.
            Bar(left + beside, top, thick, beside);
            Bar(left + beside, top + beside + thick, thick, length - beside - thick);
        }
    }
}
