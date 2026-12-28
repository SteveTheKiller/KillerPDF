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
    /// <summary>A line of the footer that is drawn on whole pixels of the screen at every app size.</summary>
    public abstract class FooterLine : BorderBase
    {
        private (double X, double Y, double Unit, bool Mirrored) _drawn;

        private protected FooterLine()
        {
            IsHitTestVisible = false;
            // The line moves with the window's width without being laid out again.
            LayoutUpdated += (_, _) => { if (RenderSize.Width > 0 && !At().Equals(_drawn)) InvalidateVisual(); };
        }

        /// <summary>Where it starts on the screen, in pixels, and how many of them one of its units is.</summary>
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
            if (!(_drawn.Unit > 0)) return;
#if NET48 || WINDOWS
            // The edges are on whole pixels already, and WPF's own rounding would move them.
            drawingContext.PushGuidelineSet(NoGuides);
#endif
            Draw(drawingContext, _drawn.X, _drawn.Y, _drawn.Unit, _drawn.Mirrored);
#if NET48 || WINDOWS
            drawingContext.Pop();
#endif
        }

        private protected abstract void Draw(DrawingContext to, double x, double y, double unit, bool mirrored);

#if NET48 || WINDOWS
        private static readonly GuidelineSet NoGuides = (GuidelineSet)new GuidelineSet().GetAsFrozen();
#endif
    }

    /// <summary>
    /// The edge of one of 98SE's sunken footer cells: dark at the top and the left, white at the foot and the right. It lies over
    /// what is in the cell, and draws nothing in the other themes. FooterCorner has its own.
    /// </summary>
    public sealed class FooterSunken : FooterLine
    {
        public FooterSunken()
        {
            // The brushes are only kept here. Draw takes them, so a theme change draws it again.
            this.SetResourceReference(BackgroundProperty, "FooterBevelDarkBrush");
            this.SetResourceReference(BorderBrushProperty, "FooterBevelLightBrush");
        }

        private protected override void Draw(DrawingContext to, double x, double y, double unit, bool mirrored)
        {
            if (TryFindResource("FooterCellLightThickness") is not Thickness { Left: > 0 }) return;
            // As thick as a border of 1 on this screen. The app size makes it thicker only from 200%, as 98SE's other lines.
            double display = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double line = Math.Max(1, Math.Round(display)) * Math.Max(1, Math.Floor(unit / display + 0.001)), left = Math.Round(x), top = Math.Round(y),
                right = Math.Round(x + RenderSize.Width * unit), foot = Math.Round(y + RenderSize.Height * unit);
            if (right - left < line || foot - top < line) return;
            void Edge(Brush? brush, double fromX, double fromY, double toX, double toY) =>
                to.DrawRectangle(brush, null, new Rect((fromX - x) / unit, (fromY - y) / unit, (toX - fromX) / unit, (toY - fromY) / unit));
            Edge(Background, left, top, left + line, foot);
            Edge(Background, left, top, right, top + line);
            Edge(BorderBrush, right - line, top, right, foot);
            Edge(BorderBrush, left, foot - line, right, foot);
        }
    }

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
    public sealed class FooterDivider : FooterLine
    {
        /// <summary>Space between the line and the text on each side.</summary>
        public const double Gap = 8;

        /// <summary>How strong the footer's text color is in the line.</summary>
        public const double Strength = 0.4;

        /// <summary>The item this line comes and goes with, such as the portable link.</summary>
        public FrameworkElement? Beside { get; set; }

        public FooterDivider()
        {
            Width = 1;
            Height = 14;
            Margin = new Thickness(Gap, 0, Gap, 0);
            VerticalAlignment = VerticalAlignment.Center;
            // The brushes are only kept here. Draw takes them, so a theme change draws it again.
            this.SetResourceReference(BackgroundProperty, "TextFooter");
            this.SetResourceReference(BorderBrushProperty, "FooterBevelLightBrush");
            LayoutUpdated += (_, _) => { if (Beside != null && this.Visibility != Beside.Visibility) this.Visibility = Beside.Visibility; };
        }

        private protected override void Draw(DrawingContext to, double x, double y, double unit, bool mirrored)
        {
            double left = Math.Round(x), top = Math.Round(y), line = Math.Max(1, Math.Floor(unit + 0.001)), tall = Math.Round(RenderSize.Height * unit);
            void Line(Brush? brush, double from) =>
                to.DrawRectangle(brush, null, new Rect((left + from - x) / unit, (top - y) / unit, line / unit, tall / unit));
            // Only 98SE's footer has sunken cells.
            if (TryFindResource("FooterCellLightThickness") is Thickness { Left: > 0 })
            {
                // Lit from the upper left in every language, so the light line stays on the right.
                Line(TryFindResource("FooterBevelDarkBrush") as Brush, mirrored ? line : 0);
                Line(BorderBrush, mirrored ? 0 : line);
            }
            else
            {
                to.PushOpacity(Strength);
                Line(Background, 0);
                to.Pop();
            }
        }
    }
}
