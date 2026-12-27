#nullable enable
#if NET48 || WINDOWS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace KillerFamily.Theming
{
    /// <summary>
    /// A heading on a highlighter stroke. Set Marker.Enabled on a TextBlock: the stroke is there while the theme names a
    /// MarkerBrush, which only Light does, and nothing changes in any other theme or in High Contrast. A wordmark
    /// needs nothing set: Bevel finds it by its first word. Marker.Word marks the run a stroke stands behind by hand.
    /// </summary>
    public static class Marker
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(Marker), new PropertyMetadata(false, OnEnabledChanged));
        public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

        public static readonly DependencyProperty WordProperty = DependencyProperty.RegisterAttached(
            "Word", typeof(bool), typeof(Marker), new PropertyMetadata(false));
        public static bool GetWord(DependencyObject element) => (bool)element.GetValue(WordProperty);
        public static void SetWord(DependencyObject element, bool value) => element.SetValue(WordProperty, value);

        public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
            "Key", typeof(string), typeof(Marker), new PropertyMetadata(null));
        public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);
        public static void SetKey(DependencyObject element, string? value) => element.SetValue(KeyProperty, value);

        // The theme's ink and the words, watched so a change of either draws the stroke again.
        private static readonly DependencyProperty InkProperty = DependencyProperty.RegisterAttached(
            "Ink", typeof(object), typeof(Marker), new PropertyMetadata(null, (d, _) => Update((TextBlock)d)));
        private static readonly DependencyProperty WordsProperty = DependencyProperty.RegisterAttached(
            "Words", typeof(string), typeof(Marker), new PropertyMetadata(null, (d, _) => Update((TextBlock)d)));
        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
            "State", typeof(Stroke), typeof(Marker), new PropertyMetadata(null));

        private sealed class Stroke
        {
            internal Thickness Room;
            internal string Drawn = "";
            internal double[]? Look;
            internal bool Busy;
        }

        // Every heading with a stroke, so one can see which looks its neighbors have.
        private static readonly List<WeakReference<TextBlock>> Live = new List<WeakReference<TextBlock>>();

        /// <summary>True while the theme writes its accents in ink.</summary>
        internal static bool ThemeHasInk() =>
            !SystemParameters.HighContrast && Application.Current?.TryFindResource("MarkerBrush") is SolidColorBrush;

        /// <summary>Puts an app's name on its stroke: "Killer" or "The", then the word in the accent.</summary>
        internal static void FindWordmark(TextBlock text)
        {
            if (GetEnabled(text)) return;
            var runs = Runs(text.Inlines).Take(2).ToList();
            if (runs.Count < 2 || !(runs[0].Text.Trim() is "Killer" or "The") || runs[1].Text.Trim().Length == 0) return;
            SetWord(runs[1], true);
            SetEnabled(text, true);
        }

        /// <summary>The thick line of ink under a link.</summary>
        internal static TextDecorationCollection Line(Brush ink)
        {
            var line = new TextDecorationCollection
            {
                new TextDecoration(TextDecorationLocation.Underline, new Pen(ink, 2), 1, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel),
            };
            line.Freeze();
            return line;
        }

        private static void OnEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            if (!(element is TextBlock text)) return;
            text.Loaded -= Changed;
            text.SizeChanged -= Changed;
            Live.RemoveAll(w => !w.TryGetTarget(out var t) || ReferenceEquals(t, text));
            if (args.NewValue is true)
            {
                text.SetValue(StateProperty, new Stroke());
                Live.Add(new WeakReference<TextBlock>(text));
                text.Loaded += Changed;
                text.SizeChanged += Changed;
                text.SetBinding(WordsProperty, new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self });
                text.SetResourceReference(InkProperty, "MarkerBrush");
                return;
            }
            Clear(text);
            text.ClearValue(StateProperty);
            text.ClearValue(InkProperty);
            BindingOperations.ClearBinding(text, WordsProperty);
        }

        private static void Changed(object sender, RoutedEventArgs args) => Update((TextBlock)sender);

        private static void Clear(TextBlock text)
        {
            if (!(text.GetValue(StateProperty) is Stroke stroke) || stroke.Drawn.Length == 0) return;
            stroke.Drawn = "";
            stroke.Room = default;
            stroke.Look = null;
            text.ClearValue(TextBlock.BackgroundProperty);
            // The page's own values come back; SetCurrentValue never replaced them.
            text.InvalidateProperty(FrameworkElement.MarginProperty);
            text.InvalidateProperty(TextBlock.PaddingProperty);
        }

        private static void Update(TextBlock text)
        {
            if (!(text.GetValue(StateProperty) is Stroke stroke) || stroke.Busy) return;
            stroke.Busy = true;
            try
            {
                if (SystemParameters.HighContrast || !(text.GetValue(InkProperty) is SolidColorBrush ink)) Clear(text);
                else if (text.IsLoaded && text.ActualWidth > 0) Draw(text, stroke, ink.Color);
            }
            finally { stroke.Busy = false; }
        }

        private static void Draw(TextBlock text, Stroke stroke, Color ink)
        {
            // A wordmark's stroke lies behind its marked word and the end of the word before it.
            var word = Runs(text.Inlines).FirstOrDefault(GetWord);
            double size = word?.FontSize ?? text.FontSize;
            double fray = MarkerStroke.Fray(size);
            var reach = MarkerStroke.Reach(word == null ? size * 1.25 : size * 0.95, fray);
            // A wordmark reads from the left everywhere, and a right-to-left box counts from its right edge.
            bool turned = word != null && text.FlowDirection == FlowDirection.RightToLeft;
            double past = Math.Ceiling(MarkerStroke.WordPast(size));
            var room = word == null ? new Thickness(reach.Left, reach.Edge, reach.Right, reach.Edge)
                : new Thickness(turned ? past : 0, reach.Edge, turned ? 0 : past, reach.Edge);
            if (stroke.Room != room)
            {
                // Room for the stroke inside the text's own box, taken back from the space around it, so no word moves.
                Clear(text);
                Thickness margin = text.Margin, padding = text.Padding;
                text.SetCurrentValue(FrameworkElement.MarginProperty, new Thickness(margin.Left - room.Left, margin.Top - room.Top, margin.Right - room.Right, margin.Bottom - room.Bottom));
                text.SetCurrentValue(TextBlock.PaddingProperty, new Thickness(padding.Left + room.Left, padding.Top + room.Top, padding.Right + room.Right, padding.Bottom + room.Bottom));
                stroke.Room = room;
                stroke.Drawn = "?";
                text.UpdateLayout();
            }
            var lines = Lines(text, size);
            string? name = GetKey(text) ?? (word == null ? null : Wordmark(text));
            string words = name ?? text.Text;
            string drawn = words + "|" + ink + "|" + text.RenderSize + "|" + string.Join("|", lines);
            if (lines.Count == 0 || drawn == stroke.Drawn) return;
            stroke.Drawn = drawn;
            var pieces = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var pen = pieces.Open())
                for (int i = 0; i < lines.Count; i++)
                {
                    string key = i == 0 ? words : words + " " + i;
                    if (name == null)
                    {
                        key = MarkerStroke.Pick(key, i > 0 && stroke.Look is { } first ? new List<double[]> { first } : Above(text));
                        if (i == 0) stroke.Look = MarkerStroke.Look(key);
                    }
                    Rect line = lines[i];
                    double x = turned ? line.Right : line.X - room.Left, way = turned ? -1 : 1, y = line.Y - room.Top;
                    double high = line.Height + room.Top + room.Bottom;
                    foreach (double[] p in word == null ? MarkerStroke.Shapes(line.Width + room.Left + room.Right, high, key, fray)
                        : MarkerStroke.Wordmark(line.Width, high, size, key))
                    {
                        pen.BeginFigure(new Point(x + way * p[0], y + p[1]), true, true);
                        for (int k = 2; k < p.Length; k += 2) pen.LineTo(new Point(x + way * p[k], y + p[k + 1]), false, false);
                    }
                }
            var all = new Rect(text.RenderSize);
            var drawing = new DrawingGroup();
            // The clear face keeps the drawing the size of the text, so nothing is stretched or moved.
            drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(all)));
            drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(ink), null, pieces));
            var brush = new DrawingBrush(drawing) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, ViewportUnits = BrushMappingMode.Absolute, Viewport = all };
            brush.Freeze();
            text.Background = brush;
        }

        /// <summary>The app's name up to the end of its marked word, so one app has one stroke everywhere.</summary>
        private static string Wordmark(TextBlock text)
        {
            string name = "";
            foreach (var run in Runs(text.Inlines))
            {
                name += run.Text;
                if (GetWord(run)) break;
            }
            return name;
        }

        /// <summary>The looks of the headings above this one in the same window, nearest last.</summary>
        private static List<double[]> Above(TextBlock text)
        {
            var root = PresentationSource.FromVisual(text)?.RootVisual;
            if (root == null) return new List<double[]>();
            double own = Top(text, root);
            var found = new List<(double Y, double[] Look)>();
            foreach (var weak in Live)
                if (weak.TryGetTarget(out var other) && !ReferenceEquals(other, text) && other.IsVisible
                    && other.GetValue(StateProperty) is Stroke { Look: { } look } && root.IsAncestorOf(other))
                {
                    double y = Top(other, root);
                    if (y < own) found.Add((y, look));
                }
            return found.OrderBy(f => f.Y).Skip(Math.Max(0, found.Count - 7)).Select(f => f.Look).ToList();
        }

        private static double Top(Visual text, Visual root) => text.TransformToAncestor(root).Transform(new Point()).Y;

        private static IEnumerable<Run> Runs(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline is Run run) yield return run;
                else if (inline is Span span) foreach (var inner in Runs(span.Inlines)) yield return inner;
            }
        }

        /// <summary>Where the words stand, one box a line, as high as a line of the interface font at that size.</summary>
        private static List<Rect> Lines(TextBlock text, double size)
        {
            var lines = new List<Rect>();
            var runs = Runs(text.Inlines).ToList();
            if (runs.FirstOrDefault(GetWord) is Run word)
            {
                // Measured as a whole: the last letter of a link has no place of its own to ask for.
                Rect start = word.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (start.IsEmpty) return lines;
                var letters = new FormattedText(word.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(word.FontFamily, word.FontStyle, word.FontWeight, word.FontStretch), word.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(text).PixelsPerDip);
                double tall = Math.Min(start.Height, size * 0.85);
                double wide = letters.WidthIncludingTrailingWhitespace;
                lines.Add(new Rect(text.FlowDirection == FlowDirection.RightToLeft ? start.X - wide : start.X, start.Y + (start.Height - tall) / 2, wide, tall));
                return lines;
            }
            foreach (var run in runs)
                for (int i = 0; i < run.Text.Length; i++)
                {
                    if (char.IsWhiteSpace(run.Text[i])) continue;
                    Rect a = run.ContentStart.GetPositionAtOffset(i).GetCharacterRect(LogicalDirection.Forward);
                    Rect b = run.ContentStart.GetPositionAtOffset(i + 1).GetCharacterRect(LogicalDirection.Backward);
                    if (a.IsEmpty || b.IsEmpty) continue;
                    a.Union(b);
                    double high = Math.Min(a.Height, size * 1.3);
                    a = new Rect(a.X, a.Y + (a.Height - high) / 2, a.Width, high);
                    if (lines.Count > 0 && Math.Abs(lines[lines.Count - 1].Y - a.Y) < high / 2)
                        lines[lines.Count - 1] = Rect.Union(lines[lines.Count - 1], a);
                    else lines.Add(a);
                }
            double right = text.RenderSize.Width - text.Padding.Right;
            return lines.Select(l => new Rect(l.X, l.Y, Math.Max(1, Math.Min(l.Right, right) - l.X), l.Height)).ToList();
        }
    }

    /// <summary>
    /// A stroke that lies behind something else, for a title whose own box is measured, such as a tab's. It is as wide as
    /// the title that comes after it in the same panel, at most as wide as its space, and its margin says how far it
    /// reaches past the words.
    /// </summary>
    public sealed class MarkerBack : FrameworkElement
    {
        public static readonly DependencyProperty WordsProperty = DependencyProperty.Register(
            nameof(Words), typeof(string), typeof(MarkerBack), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
        public string Words { get => (string)GetValue(WordsProperty); set => SetValue(WordsProperty, value); }

        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
            nameof(Ink), typeof(Brush), typeof(MarkerBack), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush? Ink { get => (Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }

        public MarkerBack()
        {
            IsHitTestVisible = false;
            SetResourceReference(InkProperty, "MarkerBrush");
        }

        /// <summary>A short name in a wide tab gets a short stroke. The four units are room for the right end's strands.</summary>
        private double Wide()
        {
            if (!(VisualTreeHelper.GetParent(this) is Panel panel)) return ActualWidth;
            int next = panel.Children.IndexOf(this) + 1;
            return next == 0 || next >= panel.Children.Count ? ActualWidth
                : Math.Min(ActualWidth, Math.Max(24, panel.Children[next].DesiredSize.Width - Margin.Left - Margin.Right + 4));
        }

        protected override void OnRender(DrawingContext context)
        {
            if (SystemParameters.HighContrast || !(Ink is SolidColorBrush ink) || ActualWidth < 24 || string.IsNullOrEmpty(Words)) return;
            var pieces = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var pen = pieces.Open())
                foreach (double[] p in MarkerStroke.Behind(Wide(), ActualHeight, Words))
                {
                    pen.BeginFigure(new Point(p[0], p[1]), true, true);
                    for (int k = 2; k < p.Length; k += 2) pen.LineTo(new Point(p[k], p[k + 1]), false, false);
                }
            context.DrawGeometry(ink, null, pieces);
        }
    }
}
#endif
