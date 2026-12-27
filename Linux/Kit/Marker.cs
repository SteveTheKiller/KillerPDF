using Avalonia.Controls.Documents;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace KillerFamily.Theming;

/// <summary>
/// The Linux half of Marker: a heading on a highlighter stroke, with the outlines MarkerStroke works out for every
/// platform. The stroke is the text's own background, there while the theme names a MarkerBrush, which only Light does.
/// </summary>
public sealed class Marker : Avalonia.AvaloniaObject
{
    public static readonly Avalonia.AttachedProperty<bool> EnabledProperty = Avalonia.AvaloniaProperty.RegisterAttached<Marker, Avalonia.Controls.TextBlock, bool>("Enabled");
    public static bool GetEnabled(Avalonia.AvaloniaObject element) => element.GetValue(EnabledProperty);
    public static void SetEnabled(Avalonia.AvaloniaObject element, bool value) => element.SetValue(EnabledProperty, value);

    public static readonly Avalonia.AttachedProperty<bool> WordProperty = Avalonia.AvaloniaProperty.RegisterAttached<Marker, Avalonia.AvaloniaObject, bool>("Word");
    public static bool GetWord(Avalonia.AvaloniaObject element) => element.GetValue(WordProperty);
    public static void SetWord(Avalonia.AvaloniaObject element, bool value) => element.SetValue(WordProperty, value);

    public static readonly Avalonia.AttachedProperty<string?> KeyProperty = Avalonia.AvaloniaProperty.RegisterAttached<Marker, Avalonia.AvaloniaObject, string?>("Key");
    public static string? GetKey(Avalonia.AvaloniaObject element) => element.GetValue(KeyProperty);
    public static void SetKey(Avalonia.AvaloniaObject element, string? value) => element.SetValue(KeyProperty, value);

    private static readonly Avalonia.AttachedProperty<object?> InkProperty = Avalonia.AvaloniaProperty.RegisterAttached<Marker, Avalonia.Controls.TextBlock, object?>("Ink");

    private sealed class Stroke
    {
        internal Avalonia.Thickness Margin, Padding, OwnMargin, OwnPadding;
        internal bool Room, Queued;
        internal string Drawn = "";
        internal double[]? Look;
        internal IDisposable? Ink;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.TextBlock, Stroke> Strokes = [];

    static Marker()
    {
        EnabledProperty.Changed.AddClassHandler<Avalonia.Controls.TextBlock>((text, args) => Switch(text, args.NewValue is true));
        InkProperty.Changed.AddClassHandler<Avalonia.Controls.TextBlock>((text, _) => Queue(text));
        Avalonia.Controls.TextBlock.TextProperty.Changed.AddClassHandler<Avalonia.Controls.TextBlock>((text, _) => Queue(text));
        Avalonia.Visual.BoundsProperty.Changed.AddClassHandler<Avalonia.Controls.TextBlock>((text, _) => Queue(text));
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<Avalonia.Controls.TextBlock>((text, _) => Queue(text));
    }

    /// <summary>True while the theme writes its accents in ink.</summary>
    internal static bool ThemeHasInk() =>
        !System.Windows.SystemParameters.HighContrast && Application.Current?.TryFindResource("MarkerBrush") is Avalonia.Media.ISolidColorBrush;

    /// <summary>Puts an app's name on its stroke: "Killer" or "The", then the word in the accent.</summary>
    internal static void FindWordmark(Avalonia.Controls.TextBlock text)
    {
        if (GetEnabled(text)) return;
        var runs = Runs(text.Inlines).Take(2).ToList();
        if (runs.Count < 2 || runs[0].Text?.Trim() is not ("Killer" or "The") || string.IsNullOrWhiteSpace(runs[1].Text)) return;
        SetWord(runs[1], true);
        SetEnabled(text, true);
    }

    /// <summary>The thick line of ink under a link.</summary>
    internal static Avalonia.Media.TextDecorationCollection Line(Avalonia.Media.IBrush ink) =>
    [
        new Avalonia.Media.TextDecoration
        {
            Location = Avalonia.Media.TextDecorationLocation.Underline, Stroke = ink,
            StrokeThickness = 2, StrokeThicknessUnit = Avalonia.Media.TextDecorationUnit.Pixel,
            StrokeOffset = 1, StrokeOffsetUnit = Avalonia.Media.TextDecorationUnit.Pixel,
        },
    ];

    private static void Switch(Avalonia.Controls.TextBlock text, bool on)
    {
        if (Strokes.TryGetValue(text, out var old))
        {
            Clear(text, old);
            old.Ink?.Dispose();
            Strokes.Remove(text);
        }
        if (!on) return;
        var stroke = new Stroke();
        Strokes.Add(text, stroke);
        stroke.Ink = text.Bind(InkProperty, text.GetResourceObservable("MarkerBrush"));
        Queue(text);
    }

    private static void Queue(Avalonia.Controls.TextBlock text)
    {
        if (!Strokes.TryGetValue(text, out var stroke) || stroke.Queued) return;
        stroke.Queued = true;
        Dispatcher.UIThread.Post(() => { stroke.Queued = false; if (GetEnabled(text)) Update(text, stroke); }, DispatcherPriority.Loaded);
    }

    private static void Clear(Avalonia.Controls.TextBlock text, Stroke stroke)
    {
        if (stroke.Room)
        {
            // Whatever the page set in the meantime stays.
            if (text.Margin == stroke.Margin) text.SetCurrentValue(Avalonia.Layout.Layoutable.MarginProperty, stroke.OwnMargin);
            if (text.Padding == stroke.Padding) text.SetCurrentValue(Avalonia.Controls.TextBlock.PaddingProperty, stroke.OwnPadding);
            text.ClearValue(Avalonia.Controls.TextBlock.BackgroundProperty);
        }
        stroke.Room = false;
        stroke.Drawn = "";
        stroke.Look = null;
    }

    private static void Update(Avalonia.Controls.TextBlock text, Stroke stroke)
    {
        if (System.Windows.SystemParameters.HighContrast || text.GetValue(InkProperty) is not Avalonia.Media.ISolidColorBrush ink) { Clear(text, stroke); return; }
        if (!text.IsLoaded || text.Bounds.Width <= 0) return;

        // A wordmark's stroke lies behind its marked word and the end of the word before it.
        var runs = Runs(text.Inlines).ToList();
        var word = runs.FirstOrDefault(GetWord);
        // A link is a text of its own here, so a wordmark that is one carries the stroke itself.
        if (word == null && (text.Inlines ?? []).OfType<InlineUIContainer>().Select(c => c.Child).OfType<Avalonia.Controls.TextBlock>()
            .FirstOrDefault(t => Runs(t.Inlines).Any(GetWord)) is { } link) { SetEnabled(link, true); return; }
        double size = word?.FontSize ?? text.FontSize, fray = MarkerStroke.Fray(size);
        var reach = MarkerStroke.Reach(size * (word == null ? 1.25 : 0.95), fray);
        double before = word == null ? reach.Left : 0, after = word == null ? reach.Right : Math.Ceiling(MarkerStroke.WordPast(size)), edge = reach.Edge;
        // Text isn't mirrored in a right-to-left window, only the space around it is.
        // A wordmark reads from the left everywhere.
        bool rtl = text.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft, back = rtl && word == null;
        var own = stroke.Room && text.Margin == stroke.Margin ? stroke.OwnMargin : text.Margin;
        var inner = stroke.Room && text.Padding == stroke.Padding ? stroke.OwnPadding : text.Padding;
        var margin = new Avalonia.Thickness(own.Left - (rtl && !back ? after : before), own.Top - edge, own.Right - (rtl && !back ? before : after), own.Bottom - edge);
        var padding = new Avalonia.Thickness(inner.Left + (back ? after : before), inner.Top + edge, inner.Right + (back ? before : after), inner.Bottom + edge);
        if (!stroke.Room || text.Margin != margin || text.Padding != padding)
        {
            // Room for the stroke inside the text's own box, taken back from the space around it, so no word moves.
            (stroke.Room, stroke.OwnMargin, stroke.OwnPadding, stroke.Margin, stroke.Padding) = (true, own, inner, margin, padding);
            text.SetCurrentValue(Avalonia.Layout.Layoutable.MarginProperty, margin);
            text.SetCurrentValue(Avalonia.Controls.TextBlock.PaddingProperty, padding);
            text.UpdateLayout();
        }

        var lines = Lines(text, runs, word, size);
        string words = GetKey(text) ?? (word == null ? Words(text, runs) : Wordmark(runs));
        bool named = GetKey(text) != null || word != null;
        string drawn = words + "|" + ink.Color + "|" + text.Bounds.Size + "|" + string.Join("|", lines);
        if (lines.Count == 0 || drawn == stroke.Drawn) return;
        stroke.Drawn = drawn;
        var pieces = new Avalonia.Media.StreamGeometry();
        using (var pen = pieces.Open())
        {
            pen.SetFillRule(Avalonia.Media.FillRule.NonZero);
            for (int i = 0; i < lines.Count; i++)
            {
                string key = i == 0 ? words : words + " " + i;
                if (!named)
                {
                    key = MarkerStroke.Pick(key, i > 0 && stroke.Look is { } first ? [first] : Above(text));
                    if (i == 0) stroke.Look = MarkerStroke.Look(key);
                }
                var line = lines[i];
                double w = line.Width + before + after, x = line.X - (back ? after : before), y = line.Y - edge;
                Avalonia.Point At(double px, double py) => new(x + (back ? w - px : px), y + py);
                foreach (double[] p in word == null ? MarkerStroke.Shapes(w, line.Height + 2 * edge, key, fray)
                    : MarkerStroke.Wordmark(line.Width, line.Height + 2 * edge, size, key))
                {
                    pen.BeginFigure(At(p[0], p[1]), true);
                    for (int k = 2; k < p.Length; k += 2) pen.LineTo(At(p[k], p[k + 1]));
                    pen.EndFigure(true);
                }
            }
        }
        var all = new Avalonia.Rect(text.Bounds.Size);
        var drawing = new Avalonia.Media.DrawingGroup
        {
            // The clear face keeps the drawing the size of the text, so nothing is stretched or moved.
            Children =
            {
                new Avalonia.Media.GeometryDrawing { Brush = Avalonia.Media.Brushes.Transparent, Geometry = new Avalonia.Media.RectangleGeometry(all) },
                new Avalonia.Media.GeometryDrawing { Brush = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(ink.Color), Geometry = pieces },
            },
        };
        var place = new Avalonia.RelativeRect(all, Avalonia.RelativeUnit.Absolute);
        text.Background = new Avalonia.Media.DrawingBrush(drawing) { Stretch = Avalonia.Media.Stretch.None, SourceRect = place, DestinationRect = place };
    }

    /// <summary>The looks of the headings above this one in the same window, nearest last.</summary>
    private static List<double[]> Above(Avalonia.Controls.TextBlock text)
    {
        if (TopLevel.GetTopLevel(text) is not Avalonia.Visual root) return [];
        double own = Top(text, root);
        var found = new List<(double Y, double[] Look)>();
        foreach (var (other, stroke) in Strokes)
            if (!ReferenceEquals(other, text) && stroke.Look is { } look && other.IsEffectivelyVisible && ReferenceEquals(TopLevel.GetTopLevel(other), root))
            {
                double y = Top(other, root);
                if (y < own) found.Add((y, look));
            }
        return found.OrderBy(f => f.Y).Select(f => f.Look).TakeLast(7).ToList();
    }

    private static double Top(Avalonia.Visual text, Avalonia.Visual root) => text.TranslatePoint(default, root)?.Y ?? 0;

    private static IEnumerable<Avalonia.Controls.Documents.Run> Runs(IEnumerable<Avalonia.Controls.Documents.Inline>? inlines)
    {
        foreach (var inline in inlines ?? [])
        {
            if (inline is Avalonia.Controls.Documents.Run run) yield return run;
            else if (inline is Span span) foreach (var inner in Runs(span.Inlines)) yield return inner;
        }
    }

    private static string Words(Avalonia.Controls.TextBlock text, List<Avalonia.Controls.Documents.Run> runs) =>
        runs.Count == 0 ? text.Text ?? "" : string.Concat(runs.Select(r => r.Text));

    /// <summary>The app's name up to the end of its marked word, so one app has one stroke everywhere.</summary>
    private static string Wordmark(List<Avalonia.Controls.Documents.Run> runs) =>
        string.Concat(runs.Take(runs.FindIndex(GetWord) + 1).Select(r => r.Text));

    /// <summary>Where the words stand, one box a line, as high as a line of the interface font at that size.</summary>
    private static List<Avalonia.Rect> Lines(Avalonia.Controls.TextBlock text, List<Avalonia.Controls.Documents.Run> runs, Avalonia.Controls.Documents.Run? word, double size)
    {
        string all = Words(text, runs);
        int start = 0, length = all.Length;
        if (word != null)
        {
            start = runs.TakeWhile(r => !ReferenceEquals(r, word)).Sum(r => r.Text?.Length ?? 0);
            length = word.Text?.Length ?? 0;
        }
        else
        {
            start = all.Length - all.TrimStart().Length;
            length = all.Trim().Length;
        }
        var lines = new List<Avalonia.Rect>();
        if (length == 0) return lines;
        foreach (var part in text.TextLayout.HitTestTextRange(start, length))
        {
            if (part.Width <= 0) continue;
            double high = Math.Min(part.Height, size * (word == null ? 1.3 : 0.85));
            var box = new Avalonia.Rect(part.X + text.Padding.Left, part.Y + text.Padding.Top + (part.Height - high) / 2, part.Width, high);
            if (lines.Count > 0 && Math.Abs(lines[^1].Y - box.Y) < high / 2) lines[^1] = lines[^1].Union(box);
            else lines.Add(box);
        }
        double right = text.Bounds.Width - text.Padding.Right;
        return lines.Select(l => l.WithWidth(Math.Max(1, Math.Min(l.Right, right) - l.X))).ToList();
    }
}

/// <summary>A stroke that lies behind something else, for a title whose own box is measured, such as a tab's.</summary>
public sealed class MarkerBack : Avalonia.Controls.Control
{
    public static readonly Avalonia.StyledProperty<string?> WordsProperty = Avalonia.AvaloniaProperty.Register<MarkerBack, string?>(nameof(Words));
    public string? Words { get => GetValue(WordsProperty); set => SetValue(WordsProperty, value); }

    public static readonly Avalonia.StyledProperty<object?> InkProperty = Avalonia.AvaloniaProperty.Register<MarkerBack, object?>(nameof(Ink));
    public object? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }

    static MarkerBack() => AffectsRender<MarkerBack>(WordsProperty, InkProperty);

    public MarkerBack()
    {
        IsHitTestVisible = false;
        Bind(InkProperty, this.GetResourceObservable("MarkerBrush"));
    }

    /// <summary>As wide as the title that comes after it in the same panel, at most as wide as its space, so a short name in
    /// a wide tab gets a short stroke. The four units are room for the right end's strands.</summary>
    private double Wide()
    {
        if (this.GetVisualParent() is not Avalonia.Controls.Panel panel) return Bounds.Width;
        int next = panel.Children.IndexOf(this) + 1;
        return next == 0 || next >= panel.Children.Count ? Bounds.Width
            : Math.Min(Bounds.Width, Math.Max(24, panel.Children[next].DesiredSize.Width - Margin.Left - Margin.Right + 4));
    }

    public override void Render(Avalonia.Media.DrawingContext context)
    {
        if (System.Windows.SystemParameters.HighContrast || Ink is not Avalonia.Media.ISolidColorBrush ink || Bounds.Width < 24 || Words is not { Length: > 0 } words) return;
        var pieces = new Avalonia.Media.StreamGeometry();
        using (var pen = pieces.Open())
        {
            pen.SetFillRule(Avalonia.Media.FillRule.NonZero);
            foreach (double[] p in MarkerStroke.Behind(Wide(), Bounds.Height, words))
            {
                pen.BeginFigure(new Avalonia.Point(p[0], p[1]), true);
                for (int k = 2; k < p.Length; k += 2) pen.LineTo(new Avalonia.Point(p[k], p[k + 1]));
                pen.EndFigure(true);
            }
        }
        context.DrawGeometry(ink, null, pieces);
    }
}
