using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerPDF.Controls
{
    /// <summary>
    /// The face of 98SE's title bar buttons: the gray, the raised edge and the mark, drawn on whole pixels at whatever size
    /// the display's scale and the app size make together. So every line of a mark is as thick as the next one, and nothing
    /// is a stretched small drawing. The button templates in Controls.xaml carry it, and it shows only in 98SE.
    /// </summary>
    /// <remarks>
    /// It finds the mark in the button's content: E921 minimize, E922 maximize, E923 restore, E8BB close, as a text or as a
    /// TextBlock anywhere in it. Then it hides the content and draws the mark. Other content, such as a lock, stays on the
    /// face. To grow a title bar, scale its parts by TitleTabs.BarScale. The face works out the rest.
    /// </remarks>
    public sealed class RetroCaptionFace : BorderBase
    {
        public static readonly DependencyProperty IsSunkenProperty = DependencyProperty.Register(
            nameof(IsSunken), typeof(bool), typeof(RetroCaptionFace), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        /// <summary>The button is held down.</summary>
        public bool IsSunken { get => GetValue(IsSunkenProperty) is true; set => SetValue(IsSunkenProperty, value); }

        /// <summary>The template belongs to a close button, whatever its content is.</summary>
        public bool IsClose { get; set; }

        private (double X, double Y, double Unit, char Mark) _drawn;

        // The button moves with the window's width, and Maximize turns into Restore, without this being laid out again.
        public RetroCaptionFace() => LayoutUpdated += OnLayoutUpdated;

        private void OnLayoutUpdated(object? sender, EventArgs e)
        {
            // Every theme but 98SE takes this out of the button, and then the content has to come back.
            bool here = this.Visibility == Visibility.Visible && RenderSize.Width > 0;
            ShowContent(!here || Mark == NoMark);
            if (here && !At().Equals(_drawn)) InvalidateVisual();
        }

        private const char NoMark = '\0';
        private char Mark => IsClose ? '\uE8BB' : Find((TemplatedParent as ContentControl)?.Content);

        private static char Find(object? content)
        {
            string? text = content as string ?? (content as TextBlock)?.Text;
            if (text is { Length: 1 } && text[0] is '\uE921' or '\uE922' or '\uE923' or '\uE8BB') return text[0];
            if (content is Panel panel)
                foreach (var child in panel.Children)
                    if (Find(child) is var found && found != NoMark) return found;
            return NoMark;
        }

        /// <summary>The button's own content beside this in the template. A drawn mark takes its place.</summary>
        private void ShowContent(bool show)
        {
            if (VisualTreeHelper.GetParent(this) is not Panel panel) return;
            foreach (var child in panel.Children)
                if (child is ContentPresenter content && content.Opacity != (show ? 1 : 0)) content.Opacity = show ? 1 : 0;
        }

        /// <summary>Where the face starts on the screen, in pixels, how many of them one of its units is, and its mark.</summary>
        private (double X, double Y, double Unit, char Mark) At()
        {
            Visual root = this;
            while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            GeneralTransform toRoot = TransformToVisual(root);
            Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
            // From right to left the button is mirrored, and its left edge is the one on the right.
            double way = across.X < corner.X ? -1 : 1;
            return (Math.Round(corner.X * dpi * way, 3), Math.Round(corner.Y * dpi, 3), Math.Round((across.X - corner.X) * way * dpi, 5), Mark);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            DrawingContext dc = drawingContext;
            _drawn = At();
            var (x, y, unit, mark) = _drawn;
            if (!(unit > 0)) return;
            double left = Math.Round(x), top = Math.Round(y);
            int width = (int)(Math.Round(x + RenderSize.Width * unit) - left), height = (int)(Math.Round(y + RenderSize.Height * unit) - top);
            int line = RetroCaption.Line(unit);
            if (width < 4 * line || height < 4 * line) return;
#if NET48 || WINDOWS
            dc.PushGuidelineSet(NoGuides);
#endif
            void Px(Brush? b, int l, int t, int r, int e)
            {
                if (b != null && r > l && e > t) dc.DrawRectangle(b, null, new Rect((left + l - x) / unit, (top + t - y) / unit, (r - l) / unit, (e - t) / unit));
            }
            Brush? Named(string key) => TryFindResource(key) as Brush;
            Brush? light = Named("BevelLightBrush"), inner = Named("BevelInnerLightBrush"), shade = Named("BevelDarkBrush"), dark = Named("BevelOuterDarkBrush");
            if (IsSunken) (light, inner, shade, dark) = (dark, shade, inner, light);

            Px(Background, 0, 0, width, height);
            Px(light, 0, 0, width, line);
            Px(light, 0, 0, line, height);
            Px(shade, width - 2 * line, line, width - line, height - line);
            Px(shade, line, height - 2 * line, width - line, height - line);
            Px(inner, line, line, width - line, 2 * line);
            Px(inner, line, line, 2 * line, height - line);
            Px(dark, width - line, 0, width, height);
            Px(dark, 0, height - line, width, height);
            foreach (var (l, t, r, b) in RetroCaption.Mark(mark, width, height, unit)) Px(BorderBrush, l, t, r, b);
#if NET48 || WINDOWS
            dc.Pop();
#endif
        }

#if NET48 || WINDOWS
        private static readonly GuidelineSet NoGuides = (GuidelineSet)new GuidelineSet().GetAsFrozen();
#endif
    }

    /// <summary>The marks as rectangles in the button's pixels. Everything is a whole number of lines: a line is 1 pixel
    /// below 200%, 2 from there and 3 from 300%, and a mark's thick parts are two lines. In between only the shapes grow,
    /// as Windows 98 draws a larger button. A line that came in early, at 150%, made the small button's X a blot.</summary>
    public static class RetroCaption
    {
        private static int Whole(double value) => (int)Math.Floor(value + 0.501);
        private static int Full(double value) => (int)Math.Floor(value + 0.001);

        public static int Line(double unit) => Math.Max(1, Full(unit));

        /// <param name="unit">Pixels for one unit, the display's scale and the app size together. At 1 the button is 20 by 18, or
        /// taller in a caption with tabs (TitleTabs.ClassicButton), and then the marks are larger with it. The lines aren't.</param>
        public static IReadOnlyList<(int Left, int Top, int Right, int Bottom)> Mark(char mark, int width, int height, double unit)
        {
            int line = Line(unit);
            if (height > 18 * unit + 1) unit = height / 18.0;
            // A length at 100% in lines at this size, never a larger part of the button than it was.
            int Lines(double at100) => Math.Max(1, Full(at100 * unit / line));
            // Counted in lines too, so at 200% every mark stands where it does at 100%.
            int Middle(int size, int mine) => (size / line - mine) / 2 * line;
            var parts = new List<(int, int, int, int)>();
            int x = 0, y = 0;
            void Add(int l, int t, int r, int b) => parts.Add((x + l * line, y + t * line, x + r * line, y + b * line));
            // The bar over a window is two lines thick, and one where the button has no room for more.
            int bar = 2;
            void Box(int l, int t, int r, int b)
            {
                Add(l, t, r, t + bar);
                Add(l, t + bar, l + 1, b);
                Add(r - 1, t + bar, r, b);
                Add(l + 1, b - 1, r - 1, b);
            }
            // Windows 98's own button is 16 by 14 and has smaller marks. An app can keep it in a low title bar.
            bool small = height < 15.5 * unit;
            // Minimize, maximize and restore stand on one line, 4 above the button's foot, or 3. The edge over them stays clear.
            int foot = height - Whole((small ? 3 : 4) * unit);
            int w = Lines(small ? 9 : 11), h = Math.Min(Lines(small ? 9 : 10), (foot - 2 * line) / line);
            switch (mark)
            {
                case '\uE921':
                    w = Lines(small ? 6 : 8);
                    (x, y) = (Middle(width, w), foot - 2 * line);
                    Add(0, 0, w, 2);
                    break;
                case '\uE922':
                    (x, y) = (Middle(width, w), foot - h * line);
                    Box(0, 0, w, h);
                    break;
                case '\uE923':
                    // Two windows, the front one 3 lines lower. The one behind shows only where the front one leaves it.
                    if (h < 7) bar = 1;
                    int off = h < 7 ? 2 : Math.Max(3, Lines(3)), right = w - off, low = h - off;
                    (x, y) = (Middle(width, w), foot - h * line);
                    Add(off, 0, w, bar);
                    Add(off, bar, off + 1, off);
                    Add(w - 1, bar, w, low);
                    Add(right, low - 1, w - 1, low);
                    Box(0, off, right, h);
                    break;
                case '\uE8BB':
                    int half = (Lines(small ? 8 : 10) - 2) / 2;
                    (w, h) = (2 * half + 2, 2 * half + 1);
                    (x, y) = (Middle(width, w), Middle(height - line, h));
                    for (int row = 0; row < h; row++)
                    {
                        int from = Math.Min(row, h - 1 - row);
                        Add(from, row, from + 2, row + 1);
                        if (from < half) Add(w - 2 - from, row, w - from, row + 1);
                    }
                    break;
            }
            return parts;
        }
    }
}
