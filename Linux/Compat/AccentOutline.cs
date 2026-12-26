using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace KillerFamily.Theming;

/// <summary>
/// The Linux half of AccentShadow. Avalonia takes no pixel shaders as effects, so the same rim is
/// the text's own outline, stroked in the rim color and laid behind it as the text's background.
/// </summary>
internal static class AccentShadow
{
    // These four match Controls/AccentShadow.cs, whose file also holds the Windows shader.
    private static readonly Color RimColor = Color.FromRgb(0x5A, 0x5A, 0x5A);
    private const double RimWidth = 1.0;
    private static readonly string[] AccentKeys = ["PrimaryBrush", "PrimaryHoverBrush", "PrimaryPressedBrush", "AccentLogo", "OutlineBtnBrush", "HeaderLineBrush", "SelectionAccent", "RadioAccent"];
    private static bool ThemeWantsOutline() => Application.Current?.TryFindResource("WordmarkAccentShadowOpacity") is double opacity && opacity > 0;
    private static bool Applies(IBrush? brush) => brush is ISolidColorBrush solid && ThemeWantsOutline()
        && AccentKeys.Any(key => Application.Current!.TryFindResource(key) is ISolidColorBrush accent && accent.Color == solid.Color);
    private static bool _initialized;

    private static bool _on;
    private static readonly HashSet<TextBlock> Pending = [];
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, IBrush> Rims = new();

    internal static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        TextBlock.ForegroundProperty.Changed.AddClassHandler<TextBlock>((text, _) => Queue(text));
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) => Queue(text));
        Avalonia.Visual.BoundsProperty.Changed.AddClassHandler<TextBlock>((text, _) => Queue(text));
        Refresh();
    }

    /// <summary>Call after a theme change.</summary>
    internal static void Refresh()
    {
        Bevel.RefreshAll();   // an ink theme keeps its letters flat
        bool was = _on;
        _on = ThemeWantsOutline();
        if (!_on && !was) return;
        foreach (var window in Application.Current?.Windows ?? [])
            foreach (var text in window.GetVisualDescendants().OfType<TextBlock>()) Add(text);
    }

    private static void Queue(TextBlock text) { if (_on) Add(text); }

    private static void Add(TextBlock text)
    {
        if (!Pending.Add(text) || Pending.Count > 1) return;
        Dispatcher.UIThread.Post(() =>
        {
            var now = Pending.ToArray();
            Pending.Clear();
            foreach (var one in now) Update(one);
        }, DispatcherPriority.Loaded);
    }

    private static void Update(TextBlock text)
    {
        bool ours = Rims.TryGetValue(text, out var rim) && ReferenceEquals(rim, text.Background);
        if (text.Background != null && !ours) return;
        if (text.Effect == null && Applies(text.Foreground) && Outline(text) is { } outline)
        {
            Rims.AddOrUpdate(text, outline);
            text.Background = outline;
        }
        else if (ours) { Rims.Remove(text); text.ClearValue(TextBlock.BackgroundProperty); }
    }

    private static DrawingBrush? Outline(TextBlock text)
    {
        if (text.Bounds.Width <= 0 || text.Bounds.Height <= 0) return null;
        var shapes = new GeometryGroup { FillRule = Avalonia.Media.FillRule.NonZero };
        double top = text.Padding.Top;
        foreach (var line in text.TextLayout.TextLines)
        {
            double left = text.Padding.Left + line.Start;
            foreach (var run in line.TextRuns)
            {
                if (run is not ShapedTextRun shaped) continue;
                var glyphs = shaped.GlyphRun.BuildGeometry();
                glyphs.Transform = new TranslateTransform(left, top);
                shapes.Children.Add(glyphs);
                left += shaped.Size.Width;
            }
            top += line.Height;
        }
        if (shapes.Children.Count == 0) return null;
        var size = new Avalonia.Rect(text.Bounds.Size);
        var pen = new Avalonia.Media.Pen(new Avalonia.Media.SolidColorBrush(RimColor), RimWidth * 2, lineJoin: Avalonia.Media.PenLineJoin.Round);
        var drawing = new Avalonia.Media.DrawingGroup
        {
            // The clear square keeps the drawing the size of the text, so nothing is stretched or moved.
            Children = { new Avalonia.Media.GeometryDrawing { Brush = Brushes.Transparent, Geometry = new RectangleGeometry(size) }, new Avalonia.Media.GeometryDrawing { Pen = pen, Geometry = shapes } },
        };
        return new DrawingBrush(drawing)
        {
            Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            SourceRect = new Avalonia.RelativeRect(size, Avalonia.RelativeUnit.Absolute),
        };
    }
}
