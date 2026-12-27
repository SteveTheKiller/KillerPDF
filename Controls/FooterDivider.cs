using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerFamily.Controls
{
    /// <summary>
    /// The thin line between two texts of the footer, such as the version and the copyright: one pixel up to 200%, 14 px tall
    /// and 8 px from the text on each side. It is the footer's own text color, dimmed, because the card and pane edge colors
    /// each vanish on some theme's footer. In 98SE it is Windows 98's etched line, a dark one and a light one.
    /// </summary>
    /// <remarks>
    /// FooterCorner has its dividers already. A footer of the app's own puts one between two items, with no margin on the side of
    /// either text. For an item that comes and goes, the app sets <see cref="Beside"/> to it in code. A binding to its Visibility
    /// does nothing on Linux.
    /// </remarks>
    public sealed class FooterDivider : BorderBase
    {
        /// <summary>Space between the line and the text on each side.</summary>
        public const double Gap = 8;

        /// <summary>How strong the footer's text color is in the line.</summary>
        public const double Strength = 0.4;

        /// <summary>The item this line comes and goes with, such as the portable link.</summary>
        public FrameworkElement? Beside { get; set; }

        private (double X, double Y, double Unit, bool Mirrored) _drawn;

        public FooterDivider()
        {
            Width = 1;
            Height = 14;
            Margin = new Thickness(Gap, 0, Gap, 0);
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            // The brushes are only kept here. OnRender draws with them, so a theme change draws it again.
            this.SetResourceReference(BackgroundProperty, "TextFooter");
            this.SetResourceReference(BorderBrushProperty, "FooterBevelLightBrush");
            // The line moves with the window's width without being laid out again.
            LayoutUpdated += (_, _) =>
            {
                if (Beside != null && this.Visibility != Beside.Visibility) this.Visibility = Beside.Visibility;
                else if (RenderSize.Width > 0 && !At().Equals(_drawn)) InvalidateVisual();
            };
        }

        /// <summary>Where the line starts on the screen, in pixels, and how many of them one of its units is.</summary>
        private (double X, double Y, double Unit, bool Mirrored) At()
        {
            Visual root = this;
            while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            GeneralTransform toRoot = TransformToVisual(root);
            Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
            double way = across.X < corner.X ? -1 : 1;
            return (Math.Round(corner.X * dpi * way, 3), Math.Round(corner.Y * dpi, 3), Math.Round((across.X - corner.X) * way * dpi, 5), way < 0);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            _drawn = At();
            var (x, y, unit, mirrored) = _drawn;
            if (!(unit > 0)) return;
            double left = Math.Round(x), top = Math.Round(y), line = Math.Max(1, Math.Floor(unit + 0.001)), tall = Math.Round(RenderSize.Height * unit);
            void Line(Brush? brush, double from) =>
                drawingContext.DrawRectangle(brush, null, new Rect((left + from - x) / unit, (top - y) / unit, line / unit, tall / unit));
#if NET48 || WINDOWS
            // The edges are on whole pixels already, and WPF's own rounding would move them.
            drawingContext.PushGuidelineSet(NoGuides);
#endif
            // Only 98SE's footer has sunken cells.
            if (TryFindResource("FooterCellLightThickness") is Thickness { Left: > 0 })
            {
                // Lit from the upper left in every language, so the light line stays on the right.
                Line(TryFindResource("FooterBevelDarkBrush") as Brush, mirrored ? line : 0);
                Line(BorderBrush, mirrored ? 0 : line);
            }
            else
            {
                drawingContext.PushOpacity(Strength);
                Line(Background, 0);
                drawingContext.Pop();
            }
#if NET48 || WINDOWS
            drawingContext.Pop();
#endif
        }

#if NET48 || WINDOWS
        private static readonly GuidelineSet NoGuides = (GuidelineSet)new GuidelineSet().GetAsFrozen();
#endif
    }
}
