using System.Windows.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace KillerPDF.Controls;
using Control = Avalonia.Controls.Control;   // the program's own Control is WPF's, which has a template

/// <summary>
/// A pane's document area with the active tool's options bar, docked above the page or floating over its top edge.
/// Controls/ToolOptionsDock.cs has the rules and says why; this is the same bar for Avalonia's own layout. The
/// document is added once and stays, because taking it out and back would rebuild the page view.
/// </summary>
public sealed class ToolOptionsDock : Panel
{
    public const double InactiveOpacity = 0.55, FloatingGap = 8, MinimizedHeight = 10, FloatingCornerRadius = 6, MinimizedCornerRadius = 3, GripWidth = 12;
    public const int TopCornerInset = 4;

    private Control? _document;
    private Border? _bar, _strip, _grip;
    private TopCorners? _corners;
    private (Border Bar, Thickness Border, CornerRadius Corners, Thickness Padding)? _plainChrome;
    private bool _dimmed, _floating, _minimized, _sealsTop;
    private double? _centerFraction;
    private double _cornerRadius = FloatingCornerRadius;
    private (double From, double To)? _openSpan;
    private (double PointerX, double BarLeft)? _drag;

    /// <summary>The user slid or minimized the floating bar, so the choice can be kept.</summary>
    public event EventHandler? FloatingStateChanged;
    public event EventHandler? TopSealChanged;

    public ToolOptionsDock()
    {
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, (_, e) => { if (_drag is { } drag && ReferenceEquals(e.Pointer.Captured, this)) SlideTo(drag.BarLeft + e.GetPosition(this).X - drag.PointerX); }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel);
        AddHandler(PointerCaptureLostEvent, (_, e) => { if (ReferenceEquals(e.Source, this)) _drag = null; });
    }

    [Avalonia.Metadata.Content]
    public Control? Document
    {
        get => _document;
        set { if (_document != null) Children.Remove(_document); _document = value; if (value != null) Children.Add(value); }
    }

    /// <summary>The options bar of the pane's tool, or null for a tool without one.</summary>
    public Border? Bar
    {
        get => _bar;
        set
        {
            if (ReferenceEquals(_bar, value)) return;
            // A rebuilt row keeps the keyboard on the control that had it, found by its id.
            string? held = _bar is { IsKeyboardFocusWithin: true } && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control at ? Avalonia.Automation.AutomationProperties.GetAutomationId(at) : null;
            if (_bar != null) { _bar.Clip = null; (_bar as ToolOptionsBar)?.Retire(); Children.Remove(_bar); }
            _bar = value;
            if (value != null) { value.Opacity = _dimmed ? InactiveOpacity : 1; Children.Insert(0, value); }
            Sync();
            if (value != null && !string.IsNullOrEmpty(held)) Dispatcher.UIThread.Post(() => value.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == held)?.Focus(), DispatcherPriority.Input);
        }
    }

    /// <summary>The pane that does not have focus while the window is split.</summary>
    public bool Dimmed
    {
        get => _dimmed;
        set
        {
            _dimmed = value;
            if (_bar != null) _bar.Opacity = value ? InactiveOpacity : 1;
            if (_corners != null) _corners.Opacity = value ? InactiveOpacity : 1;
        }
    }

    /// <summary>The pane's tab strip sits on its top edge, so a floating bar under the active tab needs its own top corners.</summary>
    public bool SealsTop { get => _sealsTop; set { if (_sealsTop == value) return; _sealsTop = value; Sync(); } }
    internal (double From, double To)? OpenSpan { get => _openSpan; set { if (_openSpan == value) return; _openSpan = value; InvalidateArrange(); } }
    internal (double From, double To)? TopSeal { get; private set; }

    /// <summary>The bar floats over the top edge of the document, so choosing a tool never moves the page.</summary>
    public bool Floating { get => _floating; set { if (_floating == value) return; _floating = value; Sync(); } }
    public bool Minimized { get => _floating && _minimized; set { if (_minimized == value) return; _minimized = value; Sync(); } }
    /// <summary>Where a slid bar's center sits, as a share of the area's width. Null keeps it against the right edge.</summary>
    public double? CenterFraction { get => _centerFraction; set { _centerFraction = value is double f ? Math.Clamp(f, 0, 1) : null; InvalidateArrange(); } }
    /// <summary>The bottom corners of a floating bar: 0 for a square theme such as 98SE.</summary>
    public double CornerRadius { get => _cornerRadius; set { if (_cornerRadius == value) return; _cornerRadius = value; Sync(); } }

    private bool ShowsStrip => _bar != null && Minimized;
    private bool ShowsGrip => _floating && _bar != null && !Minimized;
    private bool ShowsCorners => _floating && _bar != null && _sealsTop && _cornerRadius > 0;
    private double StripRadius => _cornerRadius <= 0 ? 0 : MinimizedCornerRadius;

    internal void ToggleMinimized()
    {
        if (!_floating) return;
        Minimized = !_minimized;
        FloatingStateChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void SlideTo(double left)
    {
        double area = Bounds.Width, width = BarWidth(area);
        if (!_floating || _bar is null || area <= 0) return;
        CenterFraction = (Math.Clamp(left, 0, Math.Max(0, area - width)) + width / 2) / area;
    }

    private double BarWidth(double area) => _bar is null ? 0 : Math.Min(_bar.DesiredSize.Width, area);

    private double FloatingLeft(double area)
    {
        double width = BarWidth(area), max = Math.Max(0, area - width);
        return _centerFraction is double f ? Math.Clamp(f * area - width / 2, 0, max) : Math.Max(0, max - FloatingGap);
    }

    // Floating, the bar hangs like a tab: side and bottom borders, rounded bottom corners and room for the grip.
    // Docked, it gets its own chrome back.
    private void Sync()
    {
        if (_plainChrome is { } plain && (!_floating || !ReferenceEquals(plain.Bar, _bar)))
        {
            (plain.Bar.BorderThickness, plain.Bar.CornerRadius, plain.Bar.Padding, plain.Bar.Clip) = (plain.Border, plain.Corners, plain.Padding, null);
            _plainChrome = null;
        }
        if (_floating && _bar is { } bar && _plainChrome is null)
        {
            _plainChrome = (bar, bar.BorderThickness, bar.CornerRadius, bar.Padding);
            bar.BorderThickness = new(1, 0, 1, 1);
            bar.Padding = new(bar.Padding.Left + GripWidth, bar.Padding.Top, bar.Padding.Right, bar.Padding.Bottom);
        }
        if (_bar != null)
        {
            _bar.ZIndex = _floating ? 1 : 0;
            // Minimized, the bar's controls are out of sight, so they are kept out of the Tab order as well.
            if (_bar.Child is { } content) { content.Opacity = ShowsStrip ? 0 : 1; content.IsHitTestVisible = !ShowsStrip; content.IsEnabled = !ShowsStrip; }
            if (!ShowsStrip) _bar.Clip = null;
        }
        Show(ref _strip, ShowsStrip, () => new Border { Child = Dots(6, Orientation.Horizontal, new(2, 0)), IsHitTestVisible = false });
        // Lifted a pixel: centered exactly, the dots read low against the labels' text.
        Show(ref _grip, ShowsGrip, () => new Border { Child = Dots(3, Orientation.Vertical, new(0, 1.5), new(0, 0, 0, 2)), Background = Brushes.Transparent, Cursor = Cursors.Hand });
        Show(ref _corners, ShowsCorners, () =>
        {
            var corners = new TopCorners { IsHitTestVisible = false, Opacity = _dimmed ? InactiveOpacity : 1 };
            corners.SetResourceReference(TopCorners.EdgeProperty, "PaneBorderBrush");
            return corners;
        });
        InvalidateMeasure();
        InvalidateArrange();
    }

    private void Show<T>(ref T? part, bool shown, Func<T> create) where T : Avalonia.Controls.Control
    {
        if (shown && part is null) { part = create(); part.ZIndex = 2; Children.Add(part); }
        if (part != null) part.IsVisible = shown;
    }

    private static StackPanel Dots(int count, Orientation way, Thickness gap, Thickness margin = default)
    {
        var dots = new StackPanel { Orientation = way, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = margin, IsHitTestVisible = false };
        for (int i = 0; i < count; i++)
        {
            var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 3, Height = 3, Margin = gap };
            dot.SetResourceReference(Shape.FillProperty, "MutedTextBrush");
            dots.Children.Add(dot);
        }
        return dots;
    }

    // Empty bar space, the grip or the strip starts a drag. A press on a swatch, slider, box or button belongs to
    // that control, and one in a bar's menu belongs to the menu.
    private bool IsHandle(object? source)
    {
        if (!_floating) return false;
        for (var d = source as Visual; d != null && !ReferenceEquals(d, this); d = d.GetVisualParent() ?? (d as StyledElement)?.Parent as Visual)
        {
            if (ReferenceEquals(d, _grip)) return ShowsGrip;
            if (ReferenceEquals(d, _bar)) return true;
            if (d is Popup or PopupRoot or OverlayPopupHost or Avalonia.Controls.Button or RangeBase or SelectingItemsControl or Avalonia.Controls.TextBox or Thumb) return false;
        }
        return false;
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !IsHandle(e.Source)) return;
        e.Handled = true;
        if (e.ClickCount == 2) { _drag = null; ToggleMinimized(); return; }
        e.Pointer.Capture(this);
        _drag = (e.GetPosition(this).X, FloatingLeft(Bounds.Width));
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_drag is not { } drag) return;
        double moved = e.GetPosition(this).X - drag.PointerX;
        if (moved != 0) SlideTo(drag.BarLeft + moved);
        _drag = null;
        e.Pointer.Capture(null);
        if (moved != 0) FloatingStateChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override Size MeasureOverride(Size available)
    {
        double bar = 0;
        if (_bar != null) { _bar.Measure(new(available.Width, double.PositiveInfinity)); bar = _bar.DesiredSize.Height; }
        if (ShowsStrip) _strip!.Measure(new(available.Width, MinimizedHeight));
        if (ShowsGrip) _grip!.Measure(new(GripWidth, bar));
        if (ShowsCorners) _corners!.Measure(new(available.Width, TopCornerInset));
        if (_floating) bar = 0;   // a floating bar takes no room from the document
        _document?.Measure(new(available.Width, double.IsInfinity(available.Height) ? available.Height : Math.Max(0, available.Height - bar)));
        return new(double.IsInfinity(available.Width) ? Math.Max(_bar?.DesiredSize.Width ?? 0, _document?.DesiredSize.Width ?? 0) : available.Width,
            double.IsInfinity(available.Height) ? bar + (_document?.DesiredSize.Height ?? 0) : available.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double height = _bar?.DesiredSize.Height ?? 0;
        if (!_floating || _bar is null)
        {
            SetTopSeal(null);
            _bar?.Arrange(new(0, 0, final.Width, height));
            _document?.Arrange(new(0, height, final.Width, Math.Max(0, final.Height - height)));
            return final;
        }
        _document?.Arrange(new(final));
        double left = FloatingLeft(final.Width), width = BarWidth(final.Width), right = left + width;
        // Against a side of the pane, the pane's own border is the bar's edge and the corner there goes square.
        bool flushLeft = left < 0.5, flushRight = right > final.Width - 0.5;
        var sides = new Thickness(flushLeft ? 0 : 1, 0, flushRight ? 0 : 1, 1);
        CornerRadius Round(double radius) => new(0, 0, flushRight ? 0 : radius, flushLeft ? 0 : radius);
        _bar.BorderThickness = sides;
        _bar.CornerRadius = Round(_cornerRadius);
        bool UnderOpen(double x) => _openSpan is { } open && x >= open.From && x <= open.To;
        bool arcLeft = ShowsCorners && !flushLeft && UnderOpen(left), arcRight = ShowsCorners && !flushRight && UnderOpen(right);
        double shown = ShowsStrip ? MinimizedHeight : height;
        _bar.Clip = arcLeft || arcRight || ShowsStrip ? Outline(width, shown, ShowsStrip ? Round(StripRadius) : default, arcLeft, arcRight) : null;
        _bar.Arrange(new(left, 0, width, height));
        if (ShowsStrip)
        {
            (_strip!.BorderBrush, _strip.BorderThickness, _strip.CornerRadius) = (_bar.BorderBrush, sides, Round(StripRadius));
            _strip.Clip = arcLeft || arcRight ? Outline(width, shown, default, arcLeft, arcRight) : null;
            _strip.Arrange(new(left, 0, width, MinimizedHeight));
        }
        if (ShowsGrip) _grip!.Arrange(new(left + 1, 0, GripWidth, Math.Max(0, height - 1)));
        if (ShowsCorners)
        {
            _corners!.SetSides(arcLeft, arcRight);
            _corners.Arrange(new(left, 0, width, TopCornerInset));
        }
        SetTopSeal(_sealsTop ? (left + (arcLeft ? TopCornerInset : 0), right - (arcRight ? TopCornerInset : 0)) : null);
        return final;
    }

    private void SetTopSeal((double From, double To)? seal)
    {
        if (TopSeal == seal) return;
        TopSeal = seal;
        TopSealChanged?.Invoke(this, EventArgs.Empty);
    }

    // The bar's outline: stepped top corners where its edge is drawn pixel by pixel, rounded bottom ones.
    private static Avalonia.Media.StreamGeometry Outline(double w, double h, CornerRadius bottom, bool stepLeft, bool stepRight)
    {
        var shape = new Avalonia.Media.StreamGeometry();
        using var draw = shape.Open();
        draw.BeginFigure(new(stepLeft ? 2 : 0, 0), isFilled: true);
        if (stepRight) foreach (var p in new Point[] { new(w - 2, 0), new(w - 2, 1), new(w - 1, 1), new(w - 1, 3), new(w, 3) }) draw.LineTo(p);
        else draw.LineTo(new(w, 0));
        double r = bottom.BottomRight, l = bottom.BottomLeft;
        draw.LineTo(new(w, h - r));
        if (r > 0) draw.ArcTo(new(w - r, h), new(r, r), 0, false, SweepDirection.Clockwise);
        draw.LineTo(new(l, h));
        if (l > 0) draw.ArcTo(new(0, h - l), new(l, l), 0, false, SweepDirection.Clockwise);
        if (stepLeft) foreach (var p in new Point[] { new(0, 3), new(1, 3), new(1, 1), new(2, 1) }) draw.LineTo(p);
        draw.EndFigure(isClosed: true);
        return shape;
    }

    /// <summary>The rounded top corners under the active tab, pixel by pixel in the pane border's color.</summary>
    private sealed class TopCorners : Control
    {
        public static readonly StyledProperty<IBrush?> EdgeProperty = AvaloniaProperty.Register<TopCorners, IBrush?>("Edge");
        static TopCorners() => AffectsRender<TopCorners>(EdgeProperty);
        private bool _left, _right;

        public void SetSides(bool left, bool right)
        {
            if (_left == left && _right == right) return;
            (_left, _right) = (left, right);
            InvalidateVisual();
        }

        public override void Render(Avalonia.Media.DrawingContext dc)
        {
            double w = Math.Round(Bounds.Width);
            if (GetValue(EdgeProperty) is not { } edge || w < 2 * TopCornerInset + 2) return;
            void Px(double x, double y, double wide = 1) => dc.DrawRectangle(edge, null, new Rect(x, y, wide, 1));
            if (_left) { Px(2, 0, 2); Px(1, 1); Px(1, 2); }
            if (_right) { Px(w - 4, 0, 2); Px(w - 2, 1); Px(w - 2, 2); }
        }
    }
}
