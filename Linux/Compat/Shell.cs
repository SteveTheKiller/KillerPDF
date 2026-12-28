// What the window itself needs: mouse and key events, the window and grid members, property registration, animation.
using System.Windows;
using System.Windows.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace KillerFamily.Compat;

// ---- Events ----
/// <summary>The left side of "element.MouseEnter += handler" for an event Avalonia spells differently.</summary>
public sealed class EventHook<T>(AvaloniaObject element, string name, Func<Action<object, T>, Action> attach)
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, List<(string Name, Delegate Handler, Action Detach)>> Attached = new();
    public static EventHook<T> operator +(EventHook<T> hook, Action<object, T> handler) => hook.Add(handler);
    public static EventHook<T> operator -(EventHook<T> hook, Action<object, T> handler) => hook.Remove(handler);
    private EventHook<T> Add(Action<object, T> handler) { Attached.GetOrCreateValue(element).Add((name, handler, attach(handler))); return this; }
    internal static bool Has(AvaloniaObject element, string name) => Attached.TryGetValue(element, out var list) && list.Exists(x => x.Name == name);
    private EventHook<T> Remove(Action<object, T> handler)
    {
        var list = Attached.GetOrCreateValue(element);
        int at = list.FindIndex(x => x.Name == name && x.Handler.Equals(handler));
        if (at >= 0) { list[at].Detach(); list.RemoveAt(at); }
        return this;
    }
}

public sealed class ToolTipEventArgs(CancelRoutedEventArgs e) { public bool Handled { get => e.Cancel; set => e.Cancel = value; } }
public static class Cursors
{
    public static Cursor Hand { get; } = new(StandardCursorType.Hand);
    public static Cursor Arrow { get; } = new(StandardCursorType.Arrow);
    public static Cursor SizeAll { get; } = new(StandardCursorType.SizeAll);
    public static Cursor SizeWE { get; } = new(StandardCursorType.SizeWestEast);
    public static Cursor IBeam { get; } = new(StandardCursorType.Ibeam);
    public static Cursor Wait { get; } = new(StandardCursorType.Wait);
    public static Cursor AppStarting { get; } = new(StandardCursorType.AppStarting);
    public static Cursor SizeNESW { get; } = new(StandardCursorType.BottomLeftCorner);
    public static Cursor SizeNWSE { get; } = new(StandardCursorType.BottomRightCorner);
    public static Cursor Cross { get; } = new(StandardCursorType.Cross);
    /// <summary>A Linux desktop's cursor theme has no pen.</summary>
    public static Cursor Pen => Cross;
    public static Cursor None { get; } = new(StandardCursorType.None);
    public static Cursor SizeNS { get; } = new(StandardCursorType.SizeNorthSouth);
}
public static class ShellExtensions
{
    internal static MouseButton? Changed(PointerEventArgs e) => e.GetCurrentPoint(null).Properties.PointerUpdateKind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => MouseButton.Left,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => MouseButton.Right,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => MouseButton.Middle,
        _ => null,
    };
    // The parts of the control's own look, such as the two halves of a slider's track, are the control itself.
    private static bool OnPartWithItsOwnUse(Visual? at, Interactive e)
    {
        for (; at != null && at != e; at = at.GetVisualParent())
            if (at is Avalonia.Controls.Button or Avalonia.Controls.TextBox or Avalonia.Controls.Primitives.ScrollBar or Avalonia.Controls.Slider or Avalonia.Controls.ComboBox
                && (at as StyledElement)?.TemplatedParent != e) return true;
        return false;
    }
    private static EventHook<MouseButtonEventArgs> Button(Interactive e, string name, bool down, MouseButton? button, RoutingStrategies route, int clicks = 0) => new(e, name, handler =>
    {
        void Pressed(object? s, PointerPressedEventArgs a)
        {
            if (Changed(a) is not { } b || (button ?? b) != b) return;
            if (clicks > 0 && (a.ClickCount != clicks || OnPartWithItsOwnUse(a.Source as Visual, e))) return;
            handler(s!, new(a, b, a.ClickCount));
        }
        void Released(object? s, PointerReleasedEventArgs a) { if (Changed(a) is { } b && (button ?? b) == b) handler(s!, new(a, b, 1)); }
        // A double click is told to a control even after the row under it has taken the press, as in WPF.
        if (down) { e.AddHandler(InputElement.PointerPressedEvent, Pressed, route, handledEventsToo: clicks > 0); return () => e.RemoveHandler(InputElement.PointerPressedEvent, Pressed); }
        e.AddHandler(InputElement.PointerReleasedEvent, Released, route); return () => e.RemoveHandler(InputElement.PointerReleasedEvent, Released);
    });
    private static EventHook<MouseEventArgs> Move<T>(Interactive e, string name, RoutedEvent<T> routed, RoutingStrategies route) where T : PointerEventArgs => new(e, name, handler =>
    {
        void On(object? s, T a) => handler(s!, new(a));
        e.AddHandler(routed, On, route); return () => e.RemoveHandler(routed, On);
    });

    extension(Avalonia.Controls.Control e)
    {
        public EventHook<MouseEventArgs> MouseEnter { get => Move(e, "enter", InputElement.PointerEnteredEvent, RoutingStrategies.Direct); set { } }
        public EventHook<MouseEventArgs> MouseLeave { get => Move(e, "leave", InputElement.PointerExitedEvent, RoutingStrategies.Direct); set { } }
        public EventHook<MouseEventArgs> MouseMove { get => Move(e, "move", InputElement.PointerMovedEvent, RoutingStrategies.Bubble); set { } }
        public EventHook<MouseEventArgs> PreviewMouseMove { get => Move(e, "pmove", InputElement.PointerMovedEvent, RoutingStrategies.Tunnel); set { } }
        public EventHook<MouseButtonEventArgs> MouseLeftButtonDown { get => Button(e, "ldown", true, MouseButton.Left, RoutingStrategies.Bubble); set { } }
        public EventHook<MouseButtonEventArgs> MouseLeftButtonUp { get => Button(e, "lup", false, MouseButton.Left, RoutingStrategies.Bubble); set { } }
        public EventHook<MouseButtonEventArgs> PreviewMouseLeftButtonDown { get => Button(e, "pldown", true, MouseButton.Left, RoutingStrategies.Tunnel); set { } }
        public EventHook<MouseButtonEventArgs> PreviewMouseLeftButtonUp { get => Button(e, "plup", false, MouseButton.Left, RoutingStrategies.Tunnel); set { } }
        public EventHook<MouseButtonEventArgs> PreviewMouseRightButtonDown { get => Button(e, "prdown", true, MouseButton.Right, RoutingStrategies.Tunnel); set { } }
        public EventHook<MouseButtonEventArgs> MouseDown { get => Button(e, "down", true, null, RoutingStrategies.Bubble); set { } }
        public EventHook<MouseButtonEventArgs> PreviewMouseDown { get => Button(e, "pdown", true, null, RoutingStrategies.Tunnel); set { } }
        public EventHook<MouseButtonEventArgs> PreviewMouseUp { get => Button(e, "pup", false, null, RoutingStrategies.Tunnel); set { } }
        public EventHook<MouseButtonEventArgs> MouseRightButtonUp { get => Button(e, "rup", false, MouseButton.Right, RoutingStrategies.Bubble); set { } }
        public EventHook<MouseButtonEventArgs> MouseRightButtonDown { get => Button(e, "rdown", true, MouseButton.Right, RoutingStrategies.Bubble); set { } }
        public EventHook<MouseWheelEventArgs> PreviewMouseWheel
        {
            get => new(e, "pwheel", handler =>
            {
                void On(object? s, PointerWheelEventArgs a) => handler(s!, new(a));
                e.AddHandler(InputElement.PointerWheelChangedEvent, On, RoutingStrategies.Tunnel); return () => e.RemoveHandler(InputElement.PointerWheelChangedEvent, On);
            });
            set { }
        }
        public EventHook<MouseButtonEventArgs> MouseDoubleClick { get => Button(e, "double", true, MouseButton.Left,RoutingStrategies.Bubble, clicks: 2); set { } }
        public EventHook<MouseWheelEventArgs> MouseWheel
        {
            get => new(e, "wheel", handler =>
            {
                void On(object? s, PointerWheelEventArgs a) => handler(s!, new(a));
                e.PointerWheelChanged += On; return () => e.PointerWheelChanged -= On;
            });
            set { }
        }
        public EventHook<KeyEventArgs> PreviewKeyDown
        {
            get => new(e, "pkey", handler =>
            {
                void On(object? s, KeyEventArgs a) { Keyboard.Modifiers = HeldKeys.With(a); handler(s!, a); }
                e.AddHandler(InputElement.KeyDownEvent, On, RoutingStrategies.Tunnel); return () => e.RemoveHandler(InputElement.KeyDownEvent, On);
            });
            set { }
        }
        public EventHook<ToolTipEventArgs> ToolTipOpening
        {
            get => new(e, "tip", handler =>
            {
                void On(object? s, CancelRoutedEventArgs a) => handler(s!, new(a));
                e.AddHandler(Avalonia.Controls.ToolTip.ToolTipOpeningEvent, On); return () => e.RemoveHandler(Avalonia.Controls.ToolTip.ToolTipOpeningEvent, On);
            });
            set { }
        }
        /// <summary>On the way down, so it comes before the menu opens.</summary>
        public EventHook<ContextMenuEventArgs> ContextMenuOpening
        {
            get => new(e, "menu", handler =>
            {
                // WPF raises this after the button's release, and not when something inside took that for a menu of its own. Here it comes first.
                void On(object? s, ContextRequestedEventArgs a)
                {
                    if (ContextMenu.OpenNow.Count > 0) { a.Handled = true; return; }   // the press opened its own
                    if (a.TryGetPosition(e, out _))
                        for (var at = a.Source as Visual; at != null && at != e; at = Avalonia.VisualTree.VisualExtensions.GetVisualParent(at))
                            if (EventHook<MouseButtonEventArgs>.Has(at, "rup")) return;
                    handler(s!, new(a));
                }
                e.AddHandler(InputElement.ContextRequestedEvent, On, RoutingStrategies.Tunnel); return () => e.RemoveHandler(InputElement.ContextRequestedEvent, On);
            });
            set { }
        }
        public EventHook<MouseEventArgs> LostMouseCapture
        {
            get => new(e, "lost", handler =>
            {
                void On(object? s, PointerCaptureLostEventArgs a) { if (PointerCapture.Last is { } last) handler(s!, new(last)); }
                e.PointerCaptureLost += On; return () => e.PointerCaptureLost -= On;
            });
            set { }
        }
        public EventHook<DependencyPropertyChangedEventArgs> IsVisibleChanged
        {
            get => new(e, "visible", handler =>
            {
                void On(object? s, AvaloniaPropertyChangedEventArgs a) { if (a.Property == Visual.IsVisibleProperty) handler(s!, new(a.Property, a.OldValue, a.NewValue)); }
                e.PropertyChanged += On; return () => e.PropertyChanged -= On;
            });
            set { }
        }
        public bool IsMouseCaptured => PointerCapture.Last?.Pointer.Captured == e;
        public bool CaptureMouse() { PointerCapture.Last?.Pointer.Capture(e); return true; }
        public void ReleaseMouseCapture() { if (PointerCapture.Last?.Pointer is { } p && p.Captured == e) p.Capture(null); }
        public Transform? LayoutTransform
        {
            get => e is Canvas c ? c.LayoutTransform : e is Grid g ? g.LayoutTransform : e is ScaledStack s ? s.LayoutTransform : e is Border { Child: ScaledBody b } ? b.LayoutTransform : (e as UserControl)?.LayoutTransform ?? (Transform?)QuarterTurn.Of(e) ?? new MatrixTransform(Matrix.Identity);
            set { if (e is Canvas c) c.LayoutTransform = value; else if (e is Grid g) g.LayoutTransform = value; else if (e is UserControl u) u.LayoutTransform = value; else if (e is ScaledStack s) s.LayoutTransform = value;
                else if (e is Border { Child: ScaledBody inside }) inside.LayoutTransform = value;
                else if (value is RotateTransform turn) QuarterTurn.Set(e, turn);
                else if (e is Avalonia.Controls.Shapes.Shape) { e.RenderTransformOrigin = RelativePoint.TopLeft; e.RenderTransform = value; } }   // a shape is only ever placed by its corner
        }
        public bool IsMouseOver => e.IsPointerOver;
        public object? ToolTip { get => Avalonia.Controls.ToolTip.GetTip(e); set => Avalonia.Controls.ToolTip.SetTip(e, value); }
        public Size RenderSize => e.Bounds.Size / e.LayoutScale;
        // Snapping to whole pixels is UseLayoutRounding's job here.
        public bool SnapsToDevicePixels { get => true; set { } }
    }
    public static void SetBinding(this Avalonia.Controls.Control target, AvaloniaProperty property, Binding binding) => BindingOperations.SetBinding(target, property, binding);
    extension(RoutedEventArgs e) { public object? OriginalSource => e.Source; }
    extension(StyledElement e) { public Style? Style { get => e.Theme; set => e.Theme = value as Avalonia.Styling.ControlTheme; } }
    extension(DataGrid grid) { public Avalonia.Styling.IStyle? ColumnHeaderStyle { get => grid.ColumnHeaderTheme; set => grid.ColumnHeaderTheme = value as Avalonia.Styling.ControlTheme; } }
    extension(TextRenderingMode) { public static TextRenderingMode Grayscale => TextRenderingMode.Antialias; public static TextRenderingMode ClearType => TextRenderingMode.SubpixelAntialias; }
    extension(Vector v) { public double LengthSquared => v.SquaredLength; }
    extension(TranslateTransform shift) { public bool IsFrozen => false; }
    extension(ItemsControl)
    {
        /// <summary>The list's own row around an element inside it.</summary>
        public static Avalonia.Controls.Control? ContainerFromElement(ItemsControl list, AvaloniaObject? inside)
        {
            for (var v = inside as Visual; v != null && v != list; v = v.GetVisualParent())
                if (v is Avalonia.Controls.Control c && list.IndexFromContainer(c) >= 0) return c;
            return null;
        }
    }
    public static bool Contains(this IResourceDictionary resources, object key) => resources.ContainsKey(key);
    public static object? FindName(this Avalonia.Controls.Templates.IControlTemplate _, string name, Avalonia.Controls.Control owner) =>
        owner.GetVisualDescendants().OfType<Avalonia.Controls.Control>().FirstOrDefault(c => c.Name == name || name == "PART_ScrollContentPresenter" && c is Avalonia.Controls.Presenters.ScrollContentPresenter);
    /// <summary>Hands a color set over a theme reference back to the reference, by asking the element's resources to speak again.</summary>
    public static void InvalidateProperty(this StyledElement element, AvaloniaProperty property) => element.Resources[property] = new object();
    public static bool IsDescendantOf(this Visual element, Visual ancestor) => ancestor.IsVisualAncestorOf(element);
    extension(VectorEventArgs e) { public double HorizontalChange => e.Vector.X; public double VerticalChange => e.Vector.Y; }
    extension(Panel)
    {
        public static void SetZIndex(Avalonia.Controls.Control e, int z) => e.ZIndex = z;
        public static int GetZIndex(Avalonia.Controls.Control e) => e.ZIndex;
    }
    extension(Transform) { public static Transform Identity => new MatrixTransform(Matrix.Identity); }
    extension(ToggleButton box)
    {
        public EventHook<RoutedEventArgs> Checked { get => Turned(box, "checked", true); set { } }
        public EventHook<RoutedEventArgs> Unchecked { get => Turned(box, "unchecked", false); set { } }
    }
    private static EventHook<RoutedEventArgs> Turned(ToggleButton box, string name, bool on) => new(box, name, handler =>
    {
        void On(object? s, RoutedEventArgs a)
        {
            if (box.IsChecked != on) return;
            if (on && box is Avalonia.Controls.RadioButton choice) ClearOthers(choice);
            if (box.IsChecked == on) handler(s!, a);
        }
        box.IsCheckedChanged += On; return () => box.IsCheckedChanged -= On;
    });
    /// <summary>WPF takes the old choice back before it says there is a new one, and handlers read the old one. The toolkit does it after.</summary>
    private static void ClearOthers(Avalonia.Controls.RadioButton choice)
    {
        IEnumerable<Avalonia.LogicalTree.ILogical> near = choice.GroupName is { Length: > 0 }
            ? Avalonia.LogicalTree.LogicalExtensions.GetLogicalAncestors(choice).LastOrDefault() is { } top ? Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(top) : []
            : choice.Parent is Avalonia.LogicalTree.ILogical parent ? parent.LogicalChildren : [];
        foreach (var other in near.OfType<Avalonia.Controls.RadioButton>().ToList())
            if (other != choice && other.IsChecked == true && (other.GroupName ?? "") == (choice.GroupName ?? "")) other.IsChecked = false;
    }
    extension(GeometryGroup group) { public int Count => group.Children.Count; }
    extension(Geometry geometry) { public Geometry Clone() => geometry; }
    /// <summary>WPF's composite-font tables; a family is only its name here.</summary>
    extension(FontFamily family) { public Uri? BaseUri => null; public IReadOnlyList<FontFamilyMap> FamilyMaps => []; }
    extension(RenderOptions) { public static void SetBitmapScalingMode(Visual e, BitmapScalingMode mode) => RenderOptions.SetBitmapInterpolationMode(e, mode == BitmapScalingMode.NearestNeighbor ? Avalonia.Media.Imaging.BitmapInterpolationMode.None : Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality); }
    extension(Avalonia.Media.Fonts.Tables.Cmap.CharacterToGlyphMap map) { public bool ContainsKey(int c) => map.ContainsGlyph(c); }
    public static void SetFocusedElement(this Avalonia.Input.IFocusManager? _, Visual scope, Avalonia.Input.IInputElement element) => element.Focus();
    extension(Rect rect) { public bool IsEmpty => rect.Width <= 0 && rect.Height <= 0; public static Rect Empty => default; public bool IntersectsWith(Rect other) => rect.Intersects(other); }
    extension(SelectionMode) { /// <summary>Plain click replaces, Ctrl adds, Shift ranges: what Avalonia calls Multiple.</summary>
        public static SelectionMode Extended => SelectionMode.Multiple; }
    extension(KeyEventArgs e) { public KeyboardDevice KeyboardDevice => KeyboardDevice.With(HeldKeys.With(e)); }
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "_owner")]
    private static extern ref ItemsControl Owner(Avalonia.Controls.Generators.ItemContainerGenerator generator);
    public static Avalonia.Controls.Control? ContainerFromIndex(this Avalonia.Controls.Generators.ItemContainerGenerator generator, int index) => Owner(generator).ContainerFromIndex(index);
    public static int IndexFromContainer(this Avalonia.Controls.Generators.ItemContainerGenerator generator, Avalonia.Controls.Control container) => Owner(generator).IndexFromContainer(container);
    public static object? ItemFromContainer(this Avalonia.Controls.Generators.ItemContainerGenerator generator, Avalonia.Controls.Control container) => Owner(generator).ItemFromContainer(container);
    extension(Matrix matrix) { public Point Transform(Point p) => matrix.Transform(p); public Rect TransformBounds(Rect r) => r.TransformToAABB(matrix); }
    extension(ScrollViewer viewer)
    {
        public double ScrollableHeight => Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height);
        public double ScrollableWidth => Math.Max(0, viewer.Extent.Width - viewer.Viewport.Width);
        public double VerticalOffset => viewer.Offset.Y;
        public double HorizontalOffset => viewer.Offset.X;
        public double ViewportHeight => viewer.Viewport.Height;
        public double ExtentHeight => viewer.Extent.Height;
        public Visibility ComputedHorizontalScrollBarVisibility =>
            viewer.GetVisualDescendants().OfType<ScrollBar>().FirstOrDefault(b => b.Orientation == Avalonia.Layout.Orientation.Horizontal) is { IsVisible: true } ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ComputedVerticalScrollBarVisibility =>
            viewer.GetVisualDescendants().OfType<ScrollBar>().FirstOrDefault(b => b.Orientation == Avalonia.Layout.Orientation.Vertical) is { IsVisible: true } ? Visibility.Visible : Visibility.Collapsed;
    }
    public static T GetAsFrozen<T>(this T value) where T : AvaloniaObject => value;
    public static void SetResourceReference(this Avalonia.Controls.Documents.Inline element, AvaloniaProperty property, object key) =>
        WpfExtensions.Follow(element, property, element.GetResourceObservable(key));
    public static object? ReadLocalValue(this AvaloniaObject element, AvaloniaProperty property) =>
        element.IsSet(property) ? element.GetValue(property) : AvaloniaProperty.UnsetValue;
    // Declared on Control, one step closer than Avalonia's own on Visual, so the shared files get WPF's answers.
    public static MatrixTransform TransformToVisual(this Avalonia.Controls.Control element, Visual to) =>
        new(Between(element, to) ?? throw new InvalidOperationException());
    // Avalonia (12.2.2) puts the two halves of the way in the wrong order when neither element holds the other, so a place
    // came out wrong between two parts with different places and a scale. Up to what holds both it is right.
    private static Matrix? Between(Visual from, Visual to) =>
        Avalonia.VisualTree.VisualExtensions.FindCommonVisualAncestor(from, to) is { } both
        && Avalonia.VisualExtensions.TransformToVisual(from, both) is { } up && Avalonia.VisualExtensions.TransformToVisual(to, both) is { } other
        && other.TryInvert(out Matrix down) ? up * down : null;
    public static MatrixTransform TransformToAncestor(this Visual element, Visual ancestor) =>
        new(Avalonia.VisualExtensions.TransformToVisual(element, ancestor) ?? throw new InvalidOperationException());
    public static MatrixTransform TransformToDescendant(this Visual element, Visual child) => element.TransformToAncestor(child);
    public static Point Transform(this Transform transform, Point point) => transform.Value.Transform(point);
    public static Rect TransformBounds(this Transform transform, Rect area) => area.TransformToAABB(transform.Value);
    public static Point TranslatePoint(this Avalonia.Controls.Control element, Point point, Visual to) => Between(element, to)?.Transform(point) ?? point;
}

public sealed class FontFamilyMap { public string Target => ""; public string Unicode => ""; public double Scale => 1; }
public sealed class ThicknessConverter { public object ConvertFromInvariantString(string text) => Thickness.Parse(text); }

/// <summary>WPF's LayoutTransform by quarter turns, for a control on a canvas: it keeps its own size and shows turned,
/// with the corner of what is shown where the canvas put it.</summary>
internal static class QuarterTurn
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Control, RotateTransform> Turns = new();
    internal static RotateTransform? Of(Avalonia.Controls.Control e) => Turns.TryGetValue(e, out var turn) ? turn : null;
    internal static void Set(Avalonia.Controls.Control e, RotateTransform turn)
    {
        if (!Turns.Remove(e)) e.SizeChanged += (_, a) => Place(e, a.NewSize);
        Turns.Add(e, turn);
        e.RenderTransformOrigin = RelativePoint.TopLeft;
        Place(e, e.Bounds.Size);
    }
    private static void Place(Avalonia.Controls.Control e, Size size)
    {
        if (Of(e) is not { } turn) return;
        var turned = Matrix.CreateRotation(turn.Angle * Math.PI / 180);
        var shown = new Rect(size).TransformToAABB(turned);
        e.RenderTransform = new MatrixTransform(turned * Matrix.CreateTranslation(-shown.X, -shown.Y));
    }
}

// ---- Containers ----
/// <summary>A grid with WPF's LayoutTransform: its content is laid out in the scaled-down space and drawn back up.</summary>
public class Grid : Avalonia.Controls.Grid
{
    protected double ActualWidth => Bounds.Width / Scale;
    protected double ActualHeight => Bounds.Height / Scale;
    protected void SetBinding(AvaloniaProperty property, Binding binding) => BindingOperations.SetBinding(this, property, binding);
    private Transform? _scale;
    public Transform? LayoutTransform
    {
        get => _scale;
        set
        {
            if (_scale != null) _scale.Changed -= Rescaled;
            _scale = value;
            if (value != null) value.Changed += Rescaled;   // the viewer zooms by changing the transform it already has
            RenderTransformOrigin = RelativePoint.TopLeft;
            if (_shift != null) RenderTransform = value == null ? _shift : new TransformGroup { Children = { value, _shift } };
            else RenderTransform = value;
            InvalidateMeasure();
        }
    }
    private void Rescaled(object? sender, EventArgs e)
    {
        InvalidateMeasure();
        foreach (var picture in this.GetVisualDescendants().OfType<Image>()) picture.InvalidateVisual();   // its filter depends on the scale
    }
    private TranslateTransform? _shift;
    /// <summary>The RenderTransform the XAML gave this grid, in screen pixels, kept beside the layout scale.</summary>
    internal TranslateTransform Shift => _shift ??= RenderTransform as TranslateTransform ?? new();
    internal double Scale => _scale is ScaleTransform { ScaleX: > 0 } s ? s.ScaleX : 1;
    protected override Size MeasureOverride(Size available) => base.MeasureOverride(available / Scale) * Scale;
    protected override Size ArrangeOverride(Size final) { base.ArrangeOverride(final / Scale); return final; }
}

/// <summary>What a border with a LayoutTransform holds. Avalonia's Border cannot scale itself, so its content does; a height it was given is the caller's to scale.
/// wpf2ava.py puts it in the borders that scale: swapping it in later would take their content out of the window for a moment.</summary>
public sealed class ScaledBody : Grid;

/// <summary>A stack panel with WPF's LayoutTransform.</summary>
public class ScaledStack : StackPanel
{
    protected override Type StyleKeyOverride => typeof(StackPanel);
    internal double Scale { get; private set; } = 1;
    public Transform? LayoutTransform
    {
        get; set
        {
            field = value;
            double scale = value is ScaleTransform { ScaleX: > 0 } s ? s.ScaleX : 1;
            if (scale == Scale) return;   // the rail asks again on every size change
            Scale = scale;
            RenderTransformOrigin = RelativePoint.TopLeft;
            RenderTransform = scale == 1 ? null : value;
            InvalidateMeasure();
        }
    }
    protected override Size MeasureOverride(Size available) => base.MeasureOverride(available / Scale) * Scale;
    protected override Size ArrangeOverride(Size final) { base.ArrangeOverride(final / Scale); return final; }
}

/// <summary>WPF's Border, for classes that draw their own: Avalonia's is sealed against that.</summary>
public class DrawnBorder : PeeredDecorator, Avalonia.Rendering.ICustomHitTest
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<DrawnBorder>();
    public static readonly StyledProperty<IBrush?> BorderBrushProperty = Border.BorderBrushProperty.AddOwner<DrawnBorder>();
    public static readonly StyledProperty<Thickness> BorderThicknessProperty = Border.BorderThicknessProperty.AddOwner<DrawnBorder>();
    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner<DrawnBorder>();
    static DrawnBorder()
    {
        AffectsRender<DrawnBorder>(BackgroundProperty, BorderBrushProperty, BorderThicknessProperty, CornerRadiusProperty);
        AffectsMeasure<DrawnBorder>(BorderThicknessProperty);
    }
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? BorderBrush { get => GetValue(BorderBrushProperty); set => SetValue(BorderBrushProperty, value); }
    public Thickness BorderThickness { get => GetValue(BorderThicknessProperty); set => SetValue(BorderThicknessProperty, value); }
    public CornerRadius CornerRadius { get => GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    private protected override System.Windows.Automation.Peers.FrameworkElementAutomationPeer? WpfPeer() => OnCreateAutomationPeer() as System.Windows.Automation.Peers.FrameworkElementAutomationPeer;
    protected new virtual System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;
    protected double ActualWidth => Bounds.Width;
    protected double ActualHeight => Bounds.Height;
    protected Size RenderSize => Bounds.Size;
    protected object? TryFindResource(object key) => WpfExtensions.TryFindResource(this, key);
    protected MatrixTransform TransformToVisual(Visual to) => ShellExtensions.TransformToVisual(this, to);
    protected void SetValue(DependencyPropertyKey key, object? value) => SetValue(key.DependencyProperty, value);
    protected override Size MeasureOverride(Size available) => LayoutHelper.MeasureChild(Child, available, Padding, BorderThickness);
    protected override Size ArrangeOverride(Size final) => LayoutHelper.ArrangeChild(Child, final, Padding, BorderThickness);
    public sealed override void Render(Avalonia.Media.DrawingContext context) => OnRender(context);
    protected virtual void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        OnPropertyChanged(new DependencyPropertyChangedEventArgs(change.Property, change.OldValue, change.NewValue));
    }
    protected object? ReadLocalValue(AvaloniaProperty property) => ShellExtensions.ReadLocalValue(this, property);
    protected Point TranslatePoint(Point point, Visual to) => ShellExtensions.TranslatePoint(this, point, to);
    protected Style? FocusVisualStyle { set => Wpf.SetNoRing(this, value is null); }
    protected bool SnapsToDevicePixels { set { } }
    /// <summary>Avalonia asks about points outside the border too, and a yes there puts it over whatever lies beside it.</summary>
    protected virtual HitTestResult? HitTestCore(PointHitTestParameters at) => new Rect(RenderSize).Contains(at.HitPoint) ? new(this) : null;
    bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => HitTestCore(new(point)) != null;
    protected virtual void OnRender(DrawingContext dc)
    {
        Thickness b = BorderThickness; var all = new Rect(RenderSize); CornerRadius r = CornerRadius;
        if (r != default && b.IsUniform)
        {
            // One stroke around, its radius down the middle of it, as WPF's Border draws round corners.
            if (Background != null) dc.DrawRounded(Background, null, Round(all.Deflate(b), -b.Left / 2));
            if (BorderBrush != null && b.Left > 0) dc.DrawRounded(null, new Pen(BorderBrush, b.Left), Round(all.Deflate(b.Left / 2), 0));
            return;
        }
        all = OnWholeRows(all, _rowsAt = ToDevice());
        RoundedRect Round(Rect area, double by) => new(area, Math.Max(0, r.TopLeft + by), Math.Max(0, r.TopRight + by), Math.Max(0, r.BottomRight + by), Math.Max(0, r.BottomLeft + by));
        if (Background != null) dc.DrawRectangle(Background, null, all.Deflate(b));
        if (BorderBrush == null) return;
        if (b.Left > 0) dc.DrawRectangle(BorderBrush, null, new Rect(0, all.Y, b.Left, all.Height));
        if (b.Right > 0) dc.DrawRectangle(BorderBrush, null, new Rect(all.Width - b.Right, all.Y, b.Right, all.Height));
        if (b.Top > 0) dc.DrawRectangle(BorderBrush, null, new Rect(0, all.Y, all.Width, b.Top));
        if (b.Bottom > 0) dc.DrawRectangle(BorderBrush, null, new Rect(0, all.Bottom - b.Bottom, all.Width, b.Bottom));
    }

    // SnapsToDevicePixels, for the rows. Off 100% a tab ended partway down a pixel row, and what lies under it showed
    // through there as a faint line. The scale can change without this being laid out again, so each pass looks.
    private Matrix _rowsAt = Matrix.Identity;
    public DrawnBorder() => LayoutUpdated += (_, _) => { if (CornerRadius == default && ToDevice() is var now && (now.M22 != _rowsAt.M22 || now.M32 != _rowsAt.M32)) InvalidateVisual(); };
    private Matrix ToDevice() => TopLevel.GetTopLevel(this) is { } top && Avalonia.VisualExtensions.TransformToVisual(this, top) is { } map
        ? map * Matrix.CreateScale(top.RenderScaling, top.RenderScaling) : Matrix.Identity;
    private static Rect OnWholeRows(Rect area, Matrix to)
    {
        if (to.M12 != 0 || to.M21 != 0 || to.M22 == 0) return area;
        double Row(double y) => (Math.Floor(y * to.M22 + to.M32 + 0.5) - to.M32) / to.M22;
        double top = Row(area.Top), bottom = Row(area.Bottom);
        return bottom > top ? new(area.X, top, area.Width, bottom - top) : area;
    }
}

/// <summary>The window members the shared files call without a receiver, which extensions cannot supply.</summary>
public class Window : Avalonia.Controls.Window
{
    protected override Type StyleKeyOverride => typeof(Avalonia.Controls.Window);
    public static readonly AvaloniaProperty ToolTipProperty = Avalonia.Controls.ToolTip.TipProperty;
    public static readonly AvaloniaProperty StyleProperty = ThemeProperty;
    /// <summary>Never null, as in WPF.</summary>
    public new string Title { get => base.Title ?? ""; set => base.Title = value; }
    // WPF's modal window: the call returns when the window has closed, and it says how.
    public new Window? Owner { get => field ?? base.Owner as Window; set; }
    public bool? DialogResult { get; set { field = value; if (_modal) Close(); } }
    private bool _modal;
    public bool? ShowDialog()
    {
        Avalonia.Controls.Window? owner = Owner is { IsVisible: true } set ? set : (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows.LastOrDefault(w => w.IsActive && w != this);
        if (owner == null && WindowStartupLocation == WindowStartupLocation.CenterOwner) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var frame = new Avalonia.Threading.DispatcherFrame();
        Closed += (_, _) => frame.Continue = false;
        _modal = true;
        // The button whose click opens this still has the mouse, and would take the first click here too.
        PointerCapture.Last?.Pointer.Capture(null);
        if (owner != null) _ = ShowDialog(owner); else Show();
        Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
        _modal = false;
        return DialogResult ?? false;
    }
    public EventHook<KeyEventArgs> PreviewKeyDown { get => ((Avalonia.Controls.Control)this).PreviewKeyDown; set { } }
    public EventHook<KeyEventArgs> PreviewKeyUp { get => ((Avalonia.Controls.Control)this).PreviewKeyUp; set { } }
    /// <summary>Keys on their way down to the focused control.</summary>
    protected virtual void OnPreviewKeyDown(KeyEventArgs e) { }
    public Window()
    {
        // Gray smoothing, as on Windows. Left to itself X11 colors the edges of the letters.
        Avalonia.Media.TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);
        AddHandler(KeyDownEvent, (_, e) => { Keyboard.Modifiers = HeldKeys.With(e); OnPreviewKeyDown(e); }, RoutingStrategies.Tunnel);
        PositionChanged += (_, _) => KeepNormalBounds();
        Opened += (_, _) => FitScreen();
    }
    /// <summary>A size saved on a bigger screen is cut down to the work area of the screen the window opened on, as
    /// Windows does it. Both are in the app's units, so a scaled screen is measured the same way as the window.</summary>
    private void FitScreen()
    {
        if (SizeToContent != SizeToContent.Manual || (Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } screen) return;
        var room = screen.WorkingArea.ToRect(screen.Scaling);
        if (Width > room.Width) Width = Math.Max(MinWidth, room.Width);
        if (Height > room.Height) Height = Math.Max(MinHeight, room.Height);
    }
    protected void DragEdge(WindowEdge edge) { if (PointerCapture.Last is PointerPressedEventArgs press) BeginResizeDrag(edge, press); }
    public void DragMove() { if (PointerCapture.Last is PointerPressedEventArgs press) BeginMoveDrag(press); }
    public object FindResource(object key) => TryFindResource(key) ?? throw new KeyNotFoundException(key.ToString());
    public event EventHandler? SourceInitialized { add => Opened += value; remove => Opened -= value; }
    public event EventHandler? DpiChanged { add => ScalingChanged += value; remove => ScalingChanged -= value; }
    public double ActualWidth => Bounds.Width;
    public double ActualHeight => Bounds.Height;
    public double Left { get => Position.X; set => Position = new((int)value, Position.Y); }
    public double Top { get => Position.Y; set => Position = new(Position.X, (int)value); }
    /// <summary>Where the window is when it is not maximized, minimized or full screen. Avalonia writes the maximized size
    /// into Width and Height, so the normal one is kept here.</summary>
    public Rect RestoreBounds => WindowState == WindowState.Normal ? BoundsNow : _normalBounds ?? BoundsNow;
    private Rect BoundsNow => new(Left, Top, Width, Height);
    private Rect? _normalBounds;
    private void KeepNormalBounds()
    {
        if (WindowState != WindowState.Normal) return;
        if (!IsVisible) { _normalBounds = BoundsNow; return; }
        // A desktop can report the size of a window it maximizes just before it says that it did.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (WindowState == WindowState.Normal) _normalBounds = BoundsNow; }, Avalonia.Threading.DispatcherPriority.Background);
    }
    public IEnumerable<Avalonia.Controls.Window> OwnedWindowList => OwnedWindows;
    public object? TryFindResource(object key) => WpfExtensions.TryFindResource(this, key);
    public object? FindName(string name) => WpfExtensions.FindName(this, name);
    protected virtual void OnClosing(System.ComponentModel.CancelEventArgs e) { }
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        OnClosing((System.ComponentModel.CancelEventArgs)e);
        base.OnClosing(e);
        if (e.Cancel) return;
        CloseWhatHangsOnIt();
        LeaveKeyboard();
    }
    /// <summary>Leaves the keyboard with the window that has it. A window in which nothing was ever focused takes the focus
    /// from the whole app as it closes, so a text box in another window loses its selection and what is typed next.</summary>
    private void LeaveKeyboard()
    {
        if (FocusManager?.GetFocusedElement() is Avalonia.Controls.Control focused && GetTopLevel(focused) != this) FocusManager.Focus(focused);
    }
    /// <summary>Closes the window's menus, popups and tooltips. Wayland wants them gone before the window goes, and labwc
    /// ends the whole session over one left open. Closing and Hide do it by themselves.</summary>
    internal void CloseWhatHangsOnIt() { KillerFamily.Compat.ContextMenu.CloseOn(this); Popup.CloseOn(this); OpenTips.CloseOn(this); }
    public override void Hide() { CloseWhatHangsOnIt(); base.Hide(); }
    static Window()
    {
        OpenTips.Watch(); KillerFamily.Windowing.CutOut.Watch();
        // Tooltips and drop-down lists are windows of their own, which Avalonia makes. Gray smoothing for them too.
        IsVisibleProperty.Changed.AddClassHandler<Avalonia.Controls.Primitives.PopupRoot>((root, _) =>
            Avalonia.Media.TextOptions.SetTextRenderingMode(root, TextRenderingMode.Antialias));
    }
    protected virtual void OnStateChanged(EventArgs e) { }
    protected virtual void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        OnPropertyChanged(new DependencyPropertyChangedEventArgs(change.Property, change.OldValue, change.NewValue));
        if (change.Property == WidthProperty || change.Property == HeightProperty) KeepNormalBounds();
        if (change.Property != WindowStateProperty) return;
        if (!IsVisible && change.OldValue is WindowState.Normal) _normalBounds = BoundsNow;   // restored maximized, before it is shown
        KeepNormalBounds();
        OnStateChanged(EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
    public event EventHandler? StateChanged;
    // A window drawn by the app itself: no system frame, and the card's corners and shadow over whatever is behind.
    public WindowStyle WindowStyle { get => WindowDecorations == WindowDecorations.None ? WindowStyle.None : WindowStyle.SingleBorderWindow; set => WindowDecorations = value == WindowStyle.None ? WindowDecorations.None : WindowDecorations.Full; }
    public bool AllowsTransparency { get => TransparencyLevelHint.Contains(WindowTransparencyLevel.Transparent); set => TransparencyLevelHint = value ? [WindowTransparencyLevel.Transparent] : [WindowTransparencyLevel.None]; }
    public ResizeMode ResizeMode { get => CanResize ? ResizeMode.CanResize : ResizeMode.NoResize; set => CanResize = value == ResizeMode.CanResize; }
}
/// <summary>The tooltips on screen, so a window can put its own away before it goes.</summary>
internal static class OpenTips
{
    private static readonly List<Avalonia.Controls.Control> Shown = [];
    internal static void Watch()
    {
        Avalonia.Controls.ToolTip.IsOpenProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((owner, change) =>
        {
            Shown.Remove(owner);
            if (change.NewValue is true) Shown.Add(owner);
        });
        // The pointer was resting when the window hid, and the tip's delay runs on: it would open with no window under it.
        Avalonia.Controls.ToolTip.ToolTipOpeningEvent.AddClassHandler<Avalonia.Controls.Control>((owner, opening) =>
        {
            if (TopLevel.GetTopLevel(owner) is { IsVisible: false }) opening.Cancel = true;
        });
        // The mouse goes through a tip, as on Windows. Else a row under the tip of the row above it takes no click under Wayland.
        Avalonia.Controls.Primitives.Popup.ChildProperty.Changed.AddClassHandler<Avalonia.Controls.Primitives.Popup>((popup, change) =>
        {
            if (change.NewValue is Avalonia.Controls.ToolTip) popup.IsHitTestVisible = false;
        });
    }
    internal static void CloseOn(TopLevel window)
    {
        foreach (var owner in Shown.ToArray())
            if (ContextMenu.RootOf(owner) == window) Avalonia.Controls.ToolTip.SetIsOpen(owner, false);
    }
}
public enum WindowStyle { None, SingleBorderWindow }
public enum ResizeMode { NoResize, CanMinimize, CanResize, CanResizeWithGrip }

// ---- Property registration ----
public readonly record struct DependencyPropertyChangedEventArgs(AvaloniaProperty Property, object? OldValue, object? NewValue);
[Flags] public enum FrameworkPropertyMetadataOptions { None = 0, AffectsMeasure = 1, AffectsArrange = 2, AffectsRender = 4, Inherits = 8, AffectsParentMeasure = 16 }
public class PropertyMetadata(object? value, Action<AvaloniaObject, DependencyPropertyChangedEventArgs>? changed = null)
{
    internal object? Default => value;
    internal Action<AvaloniaObject, DependencyPropertyChangedEventArgs>? Changed => changed;
    internal virtual FrameworkPropertyMetadataOptions Options => FrameworkPropertyMetadataOptions.None;
}
public sealed class FrameworkPropertyMetadata(object? value, FrameworkPropertyMetadataOptions options, Action<AvaloniaObject, DependencyPropertyChangedEventArgs>? changed = null) : PropertyMetadata(value, changed)
{
    public FrameworkPropertyMetadata(object? value, Action<AvaloniaObject, DependencyPropertyChangedEventArgs>? changed = null) : this(value, FrameworkPropertyMetadataOptions.None, changed) { }
    internal override FrameworkPropertyMetadataOptions Options => options;
}
public sealed record DependencyPropertyKey(AvaloniaProperty DependencyProperty);
public static class PropertyRegistration
{
    private sealed class Owner : AvaloniaObject;
    /// <summary>Values are held as objects: building a typed property from a Type needs code generation a native build has not got.
    /// A property may only be made once, so call this from a static field only.</summary>
    private static readonly Func<string, object?, bool, Avalonia.Data.BindingMode, Func<object?, bool>?, Func<AvaloniaObject, object?, object?>?, AvaloniaProperty> New =
        AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, object?>;
    private static AvaloniaProperty Make(string name, Type owner, PropertyMetadata? meta)
    {
        var property = New(owner.Name + "_" + name, meta?.Default, meta?.Options.HasFlag(FrameworkPropertyMetadataOptions.Inherits) == true,
            Avalonia.Data.BindingMode.OneWay, null, null);
        property.Changed.AddClassHandler<AvaloniaObject>((e, c) =>
        {
            meta?.Changed?.Invoke(e, new(property, c.OldValue, c.NewValue));
            if (e is not Avalonia.Layout.Layoutable view || meta == null) return;
            if (meta.Options.HasFlag(FrameworkPropertyMetadataOptions.AffectsMeasure)) view.InvalidateMeasure();
            if (meta.Options.HasFlag(FrameworkPropertyMetadataOptions.AffectsParentMeasure)) (view.Parent as Avalonia.Layout.Layoutable)?.InvalidateMeasure();
            if (meta.Options.HasFlag(FrameworkPropertyMetadataOptions.AffectsArrange)) view.InvalidateArrange();
            if (meta.Options.HasFlag(FrameworkPropertyMetadataOptions.AffectsRender)) view.InvalidateVisual();
        });
        return property;
    }
    extension(AvaloniaProperty)
    {
        public static AvaloniaProperty Register(string name, Type type, Type owner, PropertyMetadata? meta = null) => Make(name, owner, meta);
        public static AvaloniaProperty RegisterAttached(string name, Type type, Type owner, PropertyMetadata? meta = null)
        {
            var property = Make(name, owner, meta);
            // A style can't compare a value held as an object, so the drop-down's style looks for this class (wpf2ava.py).
            if (name == "OpensUp") property.Changed.AddClassHandler<StyledElement>((e, c) => e.Classes.Set("opens-up", c.NewValue is true));
            return property;
        }
        public static DependencyPropertyKey RegisterReadOnly(string name, Type type, Type owner, PropertyMetadata? meta = null) => new(Make(name, owner, meta));
    }
    public static void SetValue(this AvaloniaObject element, DependencyPropertyKey key, object? value) => element.SetValue(key.DependencyProperty, value);
}

// ---- Shapes ----
public static class FillRule { public const Avalonia.Media.FillRule Nonzero = Avalonia.Media.FillRule.NonZero, EvenOdd = Avalonia.Media.FillRule.EvenOdd; }
public sealed class EllipseGeometry : Avalonia.Media.EllipseGeometry
{ public EllipseGeometry(Point center, double rx, double ry) { Center = center; RadiusX = rx; RadiusY = ry; } }

public sealed record HitTestResult(Visual VisualHit);
public sealed record PointHitTestParameters(Point HitPoint);

// ---- Routed events of the app's own ----
public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);
public static class RoutingStrategy { public const RoutingStrategies Bubble = RoutingStrategies.Bubble, Tunnel = RoutingStrategies.Tunnel; }
public static class EventManager
{ public static RoutedEvent RegisterRoutedEvent(string name, RoutingStrategies route, Type handler, Type owner) => new RoutedEvent<RoutedEventArgs>(name, route, owner); }
public static class RoutedEventExtensions
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<RoutedEventHandler, EventHandler<RoutedEventArgs>>> Wrapped = new();
    public static void AddHandler(this Interactive e, RoutedEvent routed, RoutedEventHandler handler)
    {
        EventHandler<RoutedEventArgs> run = (s, a) => handler(s!, a);
        Wrapped.GetOrCreateValue(e)[handler] = run;
        e.AddHandler(routed, (Delegate)run);
    }
    public static void RemoveHandler(this Interactive e, RoutedEvent routed, RoutedEventHandler handler)
    { if (Wrapped.TryGetValue(e, out var map) && map.Remove(handler, out var run)) e.RemoveHandler(routed, (Delegate)run); }
}

public static class PointerCapture
{
    internal static PointerEventArgs? Last { get; private set; }
    internal static PointerEventArgs Remember(PointerEventArgs e) => Last = e;
}
public sealed record CompositionTarget(Matrix TransformToDevice)
{
    public Matrix TransformFromDevice => TransformToDevice.Invert();
    private static readonly Avalonia.Threading.DispatcherTimer Frames = new(TimeSpan.FromMilliseconds(16), Avalonia.Threading.DispatcherPriority.Render, (_, _) => _rendering?.Invoke(null, EventArgs.Empty));
    private static EventHandler? _rendering;
    public static event EventHandler? Rendering { add { _rendering += value; Frames.Start(); } remove { _rendering -= value; if (_rendering == null) Frames.Stop(); } }
}
public class PresentationSource(Visual root, CompositionTarget target)
{
    public Visual RootVisual => root;
    public CompositionTarget CompositionTarget => target;
    public static PresentationSource? FromVisual(Visual visual) =>
        TopLevel.GetTopLevel(visual) is { } top ? new PresentationSource(top, new(Matrix.CreateScale(top.RenderScaling, top.RenderScaling))) : null;
}
public enum TextFormattingMode { Ideal, Display }
/// <summary>Text here is always laid out the way WPF calls Ideal, so the formatting mode is kept and read back only.</summary>
public static class TextOptions
{
    private sealed class Owner : AvaloniaObject;
    public static readonly AvaloniaProperty TextFormattingModeProperty = AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, TextFormattingMode>("TextFormattingMode", TextFormattingMode.Display, true);
    private static readonly AttachedProperty<TextRenderingMode> Rendering = AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, TextRenderingMode>("TextRenderingMode");
    public static AvaloniaProperty TextRenderingModeProperty => Rendering;
    static TextOptions() => Rendering.Changed.AddClassHandler<Visual>((e, c) => Avalonia.Media.TextOptions.SetTextRenderingMode(e, c.GetNewValue<TextRenderingMode>()));
    public static void SetTextFormattingMode(AvaloniaObject e, TextFormattingMode mode) => e.SetValue(TextFormattingModeProperty, mode);
    public static TextFormattingMode GetTextFormattingMode(AvaloniaObject e) => (TextFormattingMode)e.GetValue(TextFormattingModeProperty)!;
    public static void SetTextRenderingMode(Visual e, TextRenderingMode mode) => e.SetValue(Rendering, mode);
    public static TextRenderingMode GetTextRenderingMode(Visual e) => e.GetValue(Rendering);
}
public static class ToolTipService
{
    public static readonly AvaloniaProperty IsEnabledProperty = Avalonia.Controls.ToolTip.ServiceEnabledProperty;
    public static void SetShowOnDisabled(Avalonia.Controls.Control e, bool on) => Avalonia.Controls.ToolTip.SetShowOnDisabled(e, on);
    public static void SetIsEnabled(Avalonia.Controls.Control e, bool on) => Avalonia.Controls.ToolTip.SetServiceEnabled(e, on);
}
public sealed class RoutedPropertyChangedEventArgs<T>(T old, T now) : RoutedEventArgs { public T OldValue => old; public T NewValue => now; }
public sealed class ContextMenuEventArgs(ContextRequestedEventArgs e) { /// <summary>Minus one when the keyboard asked, as in WPF.</summary>
    public double CursorLeft => e.TryGetPosition(null, out var at) ? at.X : -1; public double CursorTop => e.TryGetPosition(null, out var at) ? at.Y : -1; public object? OriginalSource => e.Source; public object? Source => (e.Source as Visual)?.FindAncestorOfType<DataGrid>(true) ?? e.Source; public bool Handled { get => e.Handled; set => e.Handled = value; } }
