// Menus, popups and what the shared card code asks of the mouse and the keyboard.
using System.Windows;
using System.Windows.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace KillerFamily.Compat;

/// <summary>WPF's context menu: opened by IsOpen, placed against PlacementTarget, kept up by StaysOpen.</summary>
public class ContextMenu : Avalonia.Controls.ContextMenu, Avalonia.Rendering.ICustomHitTest
{
    /// <summary>A menu with a window of its own fills it, the see-through room for the shadow included, where a press would otherwise
    /// reach nothing. A menu drawn in the app's window leaves that room to what is under it.</summary>
    bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => _own != null && new Rect(Bounds.Size).Contains(point);
    private Avalonia.Controls.Primitives.PopupRoot? _own;
    /// <summary>The button this menu belongs to, where that is not the control it is placed against.</summary>
    internal Avalonia.Controls.Control? Opener { get; set; }
    /// <summary>What each menu is attached to. The pages of every tab share one, and it opens only on something that has it.</summary>
    /// Held weakly: the shared menu outlives every tab, and a closed tab's pages must not be kept alive by it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.ContextMenu, List<WeakReference<Avalonia.Controls.Control>>> Owners = new();
    private System.Windows.ResourceDictionary? _resources;
    static ContextMenu()
    {
        // The menu's place is worked out before its theme applies, so the halo's offset is the property's own default.
        HorizontalOffsetProperty.OverrideMetadata<ContextMenu>(new StyledPropertyMetadata<double>(-17, coerce: (menu, x) => ((ContextMenu)menu).Sideways(x)));
        VerticalOffsetProperty.OverrideDefaultValue<ContextMenu>(-13);
        FocusableProperty.OverrideDefaultValue<ContextMenu>(true);   // an open menu has the keyboard, as in WPF: Escape and the arrows are for it, not the page behind
        Avalonia.Controls.Control.ContextMenuProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((owner, change) =>
    {
        if (change.OldValue is Avalonia.Controls.ContextMenu old && Owners.TryGetValue(old, out var had))
            had.RemoveAll(held => !held.TryGetTarget(out var control) || ReferenceEquals(control, owner));
        if (change.NewValue is Avalonia.Controls.ContextMenu now)
        {
            var owners = Owners.GetOrCreateValue(now);
            owners.RemoveAll(held => !held.TryGetTarget(out _));
            owners.Add(new(owner));
        }
    });
    }
    /// <summary>Whether a menu fades in as it opens. Anim.Enabled sets it, and the menu's style looks for the class.</summary>
    public static bool Fades { get; set; } = true;
    /// <summary>Every menu on screen, the newest last.</summary>
    internal static readonly List<ContextMenu> OpenNow = [];
    public ContextMenu()
    {
        Avalonia.Media.TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);   // a menu is its own window: gray smoothing, as the main one has
        // A menu made in code has no theme of its own until it opens, and the card code reads its font before that.
        base.Opened += (s, e) => { OpenNow.Remove(this); OpenNow.Add(this); };
        base.Closed += (_, _) => OpenNow.Remove(this);
        Opening += (_, _) => BeforeOpening();   // a right-click opens it from Avalonia's side
        // An open menu is outside the window's tree, so a theme picked from it has to be passed on.
        void Pass(object? sender, ResourcesChangedEventArgs e) => (TopLevel.GetTopLevel(this) as Avalonia.LogicalTree.ILogical)?.NotifyResourcesChanged(e);
        base.Opened += (_, _) => ((IResourceHost)Avalonia.Application.Current!).ResourcesChanged += Pass;
        base.Closed += (_, _) => ((IResourceHost)Avalonia.Application.Current!).ResourcesChanged -= Pass;
        base.Opened += (s, e) => Opened?.Invoke(s!, e);
        base.Closed += (s, e) => Closed?.Invoke(s!, e);
        Closing += (_, e) => e.Cancel = StaysOpen && !_closing && (!Held || GetValue(KillerFamily.Controls.CardBuilder.IsEditingProperty) is true);
        // A row whose click rebuilds the menu is no longer in it when Avalonia looks for the menu to close.
        AddHandler(Avalonia.Controls.MenuItem.ClickEvent, (_, e) =>
        {
            if (e.Source is Avalonia.Controls.MenuItem { StaysOpenOnClick: false, ItemCount: 0, Parent: null } && !StaysOpen) IsOpen = false;
        }, handledEventsToo: true);
        base.Opened += (_, _) => { _own = TopLevel.GetTopLevel(this) as Avalonia.Controls.Primitives.PopupRoot; _own?.AddHandler(PointerPressedEvent, PressedBeside, RoutingStrategies.Tunnel); };
        base.Closed += (_, _) => { _own?.RemoveHandler(PointerPressedEvent, PressedBeside); _own = null; };
    }
    /// <summary>The room for the shadow around the card belongs to the menu's own window, which gets every press there, also one on
    /// a button that is seen through it. It is a press outside the menu: the menu closes, and another button under it is clicked.</summary>
    private void PressedBeside(object? sender, PointerPressedEventArgs e)
    {
        // Every menu's template begins with its card, whose margin is that room. The theme and language menus have a template of their own.
        if (sender is not Avalonia.Controls.Primitives.PopupRoot { ParentTopLevel: { } window } own
            || this.GetVisualChildren().OfType<Avalonia.Controls.Control>().FirstOrDefault() is not { } card
            || new Rect(card.Bounds.Size).Contains(e.GetPosition(card))) return;
        e.Handled = true;
        PixelPoint at = Avalonia.VisualExtensions.PointToScreen(own, e.GetPosition(own));
        var kind = e.GetCurrentPoint(own).Properties.PointerUpdateKind;
        var opener = Opener ?? OpensOn;
        Close();
        if (IsOpen) return;
        if (kind == PointerUpdateKind.RightButtonPressed)
        {
            // The button comes up over the window behind, which would open the menu again.
            void Up(object? s, PointerReleasedEventArgs up) { if (up.InitialPressMouseButton == Avalonia.Input.MouseButton.Right) up.Handled = true; Done(); }
            void Down(object? s, PointerPressedEventArgs down) => Done();
            void Done() { window.RemoveHandler(PointerReleasedEvent, Up); window.RemoveHandler(PointerPressedEvent, Down); }
            window.AddHandler(PointerReleasedEvent, Up, RoutingStrategies.Tunnel);
            window.AddHandler(PointerPressedEvent, Down, RoutingStrategies.Tunnel);
        }
        // The app runs through X11 on a Wayland desktop too, so where the windows are is always known.
        if (kind != PointerUpdateKind.LeftButtonPressed) return;
        var under = window.InputHitTest(Avalonia.VisualExtensions.PointToClient(window, at)) as Visual;
        if (under?.FindAncestorOfType<Avalonia.Controls.Button>(includeSelf: true) is { IsEffectivelyEnabled: true } button && button != opener && !button.IsVisualAncestorOf(opener))
            button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    }
    /// <summary>Closes every menu that hangs on this window, the newest first.</summary>
    internal static void CloseOn(TopLevel window) { foreach (var menu in OpenNow.ToArray().Reverse()) if (RootOf(menu) == window) menu.IsOpen = false; }
    /// <summary>The window a menu or popup hangs on, through any menus in between.</summary>
    internal static TopLevel? RootOf(Visual inside)
    {
        var top = TopLevel.GetTopLevel(inside);
        while (top is Avalonia.Controls.Primitives.PopupRoot root) top = root.ParentTopLevel;
        return top;
    }
    private bool _closing;
    /// <summary>In a card the arrow keys go to the nearest tile or button that way, which WPF does by itself.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && e.KeyModifiers == KeyModifiers.None && e.Source is Avalonia.Controls.Control from and not Avalonia.Controls.MenuItem and not Avalonia.Controls.TextBox and not RangeBase)
        {
            (int x, int y) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
            if ((x, y) != (0, 0) && Place(from) is { } at)
            {
                Avalonia.Controls.Control? best = null; double least = double.MaxValue;
                foreach (var stop in this.GetVisualDescendants().OfType<Avalonia.Controls.Control>())
                {
                    if (stop == from || stop is Avalonia.Controls.MenuItem || !stop.Focusable || !stop.IsEffectivelyEnabled || !stop.IsEffectivelyVisible || Place(stop) is not { } to) continue;
                    double ahead = x != 0 ? (to.Center.X - at.Center.X) * x : (to.Center.Y - at.Center.Y) * y;
                    double aside = x != 0 ? Math.Abs(to.Center.Y - at.Center.Y) : Math.Abs(to.Center.X - at.Center.X);
                    if (ahead < 2 || (x != 0 && aside > Math.Max(at.Height, to.Height) / 2)) continue;
                    if (ahead + aside * 2 < least) (best, least) = (stop, ahead + aside * 2);
                }
                if (best != null) { best.Focus(NavigationMethod.Directional); e.Handled = true; return; }
            }
        }
        base.OnKeyDown(e);
    }
    private Rect? Place(Avalonia.Controls.Control c) => Avalonia.VisualExtensions.TransformToVisual(c, this) is { } map ? new Rect(c.Bounds.Size).TransformToAABB(map) : null;
    protected override Type StyleKeyOverride => typeof(ContextMenu);
    /// <summary>A panel put straight into a menu gets this kit's row, whose theme the app sets, not Avalonia's blue one.</summary>
    protected override Avalonia.Controls.Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new MenuItem();
    public new event RoutedEventHandler? Opened;
    public new event RoutedEventHandler? Closed;
    public bool StaysOpen { get; set { field = value; Held = false; } }
    /// <summary>A card that holds the mouse gets the next click anywhere, and one outside closes it.</summary>
    internal bool Held { get; set; }
    public Rect PlacementRectangle { get => PlacementRect ?? default; set => PlacementRect = value; }
    public new System.Windows.ResourceDictionary Resources { get { if (_resources == null) base.Resources = _resources = []; return _resources; } }
    public static readonly AvaloniaProperty PlacementRectangleProperty = PlacementRectProperty;
    public new bool IsOpen
    {
        get => base.IsOpen;
        set
        {
            if (value == base.IsOpen) return;
            if (!value) { _closing = true; try { Close(); } finally { _closing = false; } return; }
            BeforeOpening();
            if (OpensOn is { } target) Open(target);
        }
    }
    private void BeforeOpening() { CoerceValue(HorizontalOffsetProperty); Classes.Set("still", !Fades); }
    /// <summary>What the menu opens on: the newest thing on screen it is attached to, or else its placement target.</summary>
    private Avalonia.Controls.Control? OpensOn
    {
        get
        {
            List<Avalonia.Controls.Control> owners = Owners.TryGetValue(this, out var held)
                ? [.. held.Select(h => h.TryGetTarget(out var control) ? control : null).OfType<Avalonia.Controls.Control>()] : [];
            return owners.Count > 0 ? owners.FindLast(o => TopLevel.GetTopLevel(o) != null) ?? owners[^1] : PlacementTarget;
        }
    }
    /// <summary>The offset as the window it opens on sees it. The menu itself is in no window before that.</summary>
    private double Sideways(double x) => CustomPlacement.Sideways(x, Placement, OpensOn);
    public new CustomPopupPlacementCallback? CustomPopupPlacementCallback { get; set { field = value; base.CustomPopupPlacementCallback = CustomPlacement.Wrap(value, () => PlacementTarget); } }
    public object? InputHitTest(Point at) => Avalonia.Input.InputExtensions.InputHitTest(this, at);
}

/// <summary>Lets a shared file's WPF peer say what a menu row is: Avalonia's own peer carries the answer.</summary>
public abstract class PeeredMenuItem : Avalonia.Controls.MenuItem
{
    private protected abstract System.Windows.Automation.Peers.MenuItemAutomationPeer? WpfPeer();
    protected sealed override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => WpfPeer() is { } peer ? new Bridge(this, peer) : base.OnCreateAutomationPeer();
    private sealed class Bridge(Avalonia.Controls.MenuItem owner, System.Windows.Automation.Peers.MenuItemAutomationPeer peer) : Avalonia.Automation.Peers.ControlAutomationPeer(owner)
    {
        protected override Avalonia.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => (Avalonia.Automation.Peers.AutomationControlType)(int)peer.ControlType;
        protected override string GetClassNameCore() => peer.ClassName;
        protected override string? GetAcceleratorKeyCore() => peer.AcceleratorKey;
        protected override string? GetHelpTextCore() => peer.HelpText;
    }
}
public class MenuItem : PeeredMenuItem
{
    private protected override System.Windows.Automation.Peers.MenuItemAutomationPeer? WpfPeer() => OnCreateAutomationPeer() as System.Windows.Automation.Peers.MenuItemAutomationPeer;
    protected new virtual System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;
    public static readonly StyledProperty<string> InputGestureTextProperty = AvaloniaProperty.Register<MenuItem, string>(nameof(InputGestureText), "");
    protected override Type StyleKeyOverride => typeof(MenuItem);
    protected override Avalonia.Controls.Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new MenuItem();
    public string InputGestureText { get => GetValue(InputGestureTextProperty); set => SetValue(InputGestureTextProperty, value); }
    public static readonly AvaloniaProperty StyleProperty = ThemeProperty;
    protected void SetResourceReference(AvaloniaProperty property, object key) => WpfExtensions.SetResourceReference(this, property, key);
    public bool HasItems => ItemCount > 0;
    public bool IsSubmenuOpen { get => IsSubMenuOpen; set => IsSubMenuOpen = value; }
    public bool IsCheckable { get => ToggleType != MenuItemToggleType.None; set => ToggleType = value ? MenuItemToggleType.CheckBox : MenuItemToggleType.None; }
}

/// <summary>WPF's popup: closed by a click outside only when StaysOpen is off.</summary>
public class Popup : Avalonia.Controls.Primitives.Popup
{
    static Popup() => HorizontalOffsetProperty.OverrideMetadata<Popup>(new StyledPropertyMetadata<double>(coerce: (popup, x) => CustomPlacement.Sideways(x, ((Popup)popup).Placement, (Popup)popup)));
    public Popup()
    {
        // WPF's Relative measures from the target's top left corner. Near the screen's edge the compositor mirrors it to the other side.
        PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
        PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
        Opened += (_, _) =>
        {
            if (Child is not { } child) return;
            if (TopLevel.GetTopLevel(child) is { } top) Avalonia.Media.TextOptions.SetTextRenderingMode(top, TextRenderingMode.Antialias);
            // A choice field sits on a page drawn at the zoom. Its list keeps readable text, and is as wide as the field looks.
            if (TemplatedParent is Avalonia.Controls.ComboBox box && TopLevel.GetTopLevel(box) is { } window && Avalonia.VisualExtensions.TransformToVisual(box, window) is { } map && Math.Abs(map.M11) is var zoom && (_fitted || Math.Abs(zoom - 1) > 0.001))
            {
                child.MinWidth = box.Bounds.Width * zoom;
                _fitted = true;
            }
        };
        Opened += (_, _) => { OpenNow.Remove(this); OpenNow.Add(this); };
        Closed += (_, _) =>
        {
            OpenNow.Remove(this);
            // Avalonia's drop-down closes its list on a pick and expects the list to tell it.
            if (TemplatedParent is Avalonia.Controls.ComboBox box) box.SetCurrentValue(Avalonia.Controls.ComboBox.IsDropDownOpenProperty, false);
        };
    }
    private static readonly List<Popup> OpenNow = [];
    internal static void CloseOn(TopLevel window)
    {
        foreach (var popup in OpenNow.ToArray().Reverse())
        {
            if (popup.Child is not { } child || KillerFamily.Compat.ContextMenu.RootOf(child) != window) continue;
            // A drop-down closes its own list. Closed behind its back, it would still think the list is open, and the next click would do nothing.
            if (popup.TemplatedParent is Avalonia.Controls.ComboBox box) box.IsDropDownOpen = false;
            else popup.IsOpen = false;
        }
    }
    /// <summary>A popup made in code belongs to no window, so it has no colors or theme: it joins the one it opens on.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == IsOpenProperty && IsOpen)
        {
            if (Parent == null && PlacementTarget is { } target) ((Avalonia.Controls.ISetLogicalParent)this).SetParent(target);
            CoerceValue(HorizontalOffsetProperty);
        }
        base.OnPropertyChanged(change);
    }
    private bool _fitted;
    public bool AllowsTransparency { get => true; set { } }
    public bool StaysOpen { get => !IsLightDismissEnabled; set => IsLightDismissEnabled = !value; }
    public new CustomPopupPlacementCallback? CustomPopupPlacementCallback { get; set { field = value; base.CustomPopupPlacementCallback = CustomPlacement.Wrap(value, () => PlacementTarget); } }
}

public enum PopupPrimaryAxis { None, Horizontal, Vertical }
/// <summary>A place worked out by the app: the popup's top-left from the target's, in device pixels.</summary>
public readonly record struct CustomPopupPlacement(Point Point, PopupPrimaryAxis PrimaryAxis);
public delegate CustomPopupPlacement[] CustomPopupPlacementCallback(Size popupSize, Size targetSize, Point offset);
internal static class CustomPlacement
{
    /// <summary>In a right-to-left window Avalonia opens a popup from the opposite corner but adds the offset as it is, so it is turned around
    /// here. A place the app works out itself is final.</summary>
    internal static double Sideways(double x, Avalonia.Controls.PlacementMode placement, Avalonia.Controls.Control? on) =>
        placement != Avalonia.Controls.PlacementMode.Custom && on?.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft ? -x : x;
    internal static Avalonia.Controls.Primitives.PopupPositioning.CustomPopupPlacementCallback? Wrap(CustomPopupPlacementCallback? place, Func<Avalonia.Controls.Control?> target) => place == null ? null : at =>
    {
        // A right-click hands Avalonia the exact element under the pointer; the app's placement is about its own target.
        if (target() is { } own && TopLevel.GetTopLevel(own) is { } top && Avalonia.VisualExtensions.TransformToVisual(own, top) is { } map)
            at.AnchorRectangle = new Rect(own.Bounds.Size).TransformToAABB(map);
        double scale = TopLevel.GetTopLevel(at.Target)?.RenderScaling ?? 1;
        var answer = place(at.PopupSize * scale, at.AnchorRectangle.Size * scale, at.Offset * scale);
        if (answer.Length == 0) return;
        at.Anchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
        // Avalonia turns both around in a right-to-left window. WPF turns only the corner: the popup still goes to the right of that place.
        at.Gravity = at.Target.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft
            ? Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomLeft : Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
        at.ConstraintAdjustment = Avalonia.Controls.Primitives.PopupPositioning.PopupPositionerConstraintAdjustment.None;
        at.Offset = answer[0].Point / scale;
    };
}

// ---- Routed mouse events named in code: element.AddHandler(UIElement.PreviewMouseDownEvent, handler, true) ----
public sealed record MouseRoute(string Name, bool Tunnel, bool LeftOnly = false);
public static class MouseRoutes
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Interactive, List<(MouseRoute Route, Delegate Handler, Action Attach, Action Detach)>> Hooked = new();
    extension(Avalonia.Controls.Control)
    {
        public static MouseRoute PreviewMouseDownEvent => new("down", true);
        public static MouseRoute PreviewMouseUpEvent => new("up", true);
        public static MouseRoute PreviewMouseLeftButtonDownEvent => new("down", true, true);
        public static MouseRoute PreviewMouseLeftButtonUpEvent => new("up", true, true);
        public static AvaloniaProperty IsMouseOverProperty => InputElement.IsPointerOverProperty;
        public static RoutedEvent LostKeyboardFocusEvent => InputElement.LostFocusEvent;
        public static MouseRoute PreviewMouseMoveEvent => new("move", true);
        public static MouseRoute PreviewMouseWheelEvent => new("wheel", true);
        public static MouseRoute MouseWheelEvent => new("wheel", false);
        public static MouseRoute MouseLeftButtonUpEvent => new("up", false, true);
        public static MouseRoute MouseLeftButtonDownEvent => new("down", false, true);
        public static AvaloniaProperty StyleProperty => StyledElement.ThemeProperty;
        public static AvaloniaProperty ToolTipProperty => Avalonia.Controls.ToolTip.TipProperty;
        public static AvaloniaProperty OpacityProperty => Visual.OpacityProperty;
        public static AvaloniaProperty HorizontalAlignmentProperty => Avalonia.Layout.Layoutable.HorizontalAlignmentProperty;
        public static AvaloniaProperty VerticalAlignmentProperty => Avalonia.Layout.Layoutable.VerticalAlignmentProperty;
    }
    public static void AddHandler(this Interactive e, MouseRoute route, Delegate handler, bool handledToo = false)
    {
        var way = route.Tunnel ? RoutingStrategies.Tunnel : RoutingStrategies.Bubble;
        Action attach, detach;
        switch (route.Name)
        {
            case "down": { void On(object? s, PointerPressedEventArgs a) { if (ShellExtensions.Changed(a) is { } b && (!route.LeftOnly || b == System.Windows.Input.MouseButton.Left)) { ((MouseButtonEventHandler)handler)(s!, new(a, b, a.ClickCount)); if (route.Tunnel && a.Handled && s is Avalonia.Controls.Control { IsVisible: true } surface && TopLevel.GetTopLevel(surface) != null) a.Pointer.Capture(surface); } }   // it goes on seeing the pointer, even when the pressed element is rebuilt
                attach = () => e.AddHandler(InputElement.PointerPressedEvent, On, way, handledToo); detach = () => e.RemoveHandler(InputElement.PointerPressedEvent, On); break; }
            case "up": { void On(object? s, PointerReleasedEventArgs a) { if (ShellExtensions.Changed(a) is { } b && (!route.LeftOnly || b == System.Windows.Input.MouseButton.Left)) ((MouseButtonEventHandler)handler)(s!, new(a, b, 1)); }
                attach = () => e.AddHandler(InputElement.PointerReleasedEvent, On, way, handledToo); detach = () => e.RemoveHandler(InputElement.PointerReleasedEvent, On); break; }
            case "move": { void On(object? s, PointerEventArgs a) => ((MouseEventHandler)handler)(s!, new(a));
                attach = () => e.AddHandler(InputElement.PointerMovedEvent, On, way, handledToo); detach = () => e.RemoveHandler(InputElement.PointerMovedEvent, On); break; }
            default: { void On(object? s, PointerWheelEventArgs a) => ((MouseWheelEventHandler)handler)(s!, new(a));
                attach = () => e.AddHandler(InputElement.PointerWheelChangedEvent, On, way, handledToo); detach = () => e.RemoveHandler(InputElement.PointerWheelChangedEvent, On); break; }
        }
        var hooked = Hooked.GetOrCreateValue(e);
        // WPF runs an element's handlers in the order they were added. Avalonia runs tunneling ones newest first, so the earlier ones go back on after this one.
        var earlier = route.Tunnel ? hooked.FindAll(x => x.Route == route) : [];
        foreach (var x in earlier) x.Detach();
        attach();
        foreach (var x in Enumerable.Reverse(earlier)) x.Attach();
        hooked.Add((route, handler, attach, detach));
    }
    public static void AddHandler(this Interactive e, RoutedEvent routed, Delegate handler, bool handledToo) => e.AddHandler(routed, handler, RoutingStrategies.Direct | RoutingStrategies.Bubble, handledToo);
    public static void RemoveHandler(this Interactive e, MouseRoute route, Delegate handler)
    {
        if (!Hooked.TryGetValue(e, out var list)) return;
        int at = list.FindIndex(x => x.Route == route && x.Handler.Equals(handler));
        if (at >= 0) { list[at].Detach(); list.RemoveAt(at); }
    }
}

public static class MenuExtensions
{
    extension(ItemsControl)
    {
        public static ItemsControl? ItemsControlFromItemContainer(AvaloniaObject item) => (item as StyledElement)?.Parent as ItemsControl;
    }
    extension(UIElement e)
    {
        public bool IsAncestorOf(AvaloniaObject? inside)
        {
            // The visual tree only, as in WPF: a popup's content is not inside the element that opened it.
            for (var at = inside as Visual; at != null; at = at.GetVisualParent()) if (at == e) return true;
            return false;
        }
        public string Uid { get => e.GetValue(UidProperty); set => e.SetValue(UidProperty, value); }
        public bool IsKeyboardFocused => e.IsFocused;
        // With the fraction, as in WPF. The toolkit's own answer is whole pixels, which puts a sharp page picture between two of them.
        public Point PointToScreen(Point at)
        {
            if (TopLevel.GetTopLevel(e) is { } top && Avalonia.VisualExtensions.TransformToVisual(e, top) is { } m)
            {
                var corner = Avalonia.VisualExtensions.PointToScreen(top, default);
                var inside = at.Transform(m) * top.RenderScaling;
                return new(corner.X + inside.X, corner.Y + inside.Y);
            }
            var p = Avalonia.VisualExtensions.PointToScreen(e, at);
            return new(p.X, p.Y);
        }
        public Point PointFromScreen(Point at)
        {
            if (TopLevel.GetTopLevel(e) is { } top && Avalonia.VisualExtensions.TransformToVisual(top, e) is { } m)
            {
                var corner = Avalonia.VisualExtensions.PointToScreen(top, default);
                return new Point((at.X - corner.X) / top.RenderScaling, (at.Y - corner.Y) / top.RenderScaling).Transform(m);
            }
            return Avalonia.VisualExtensions.PointToClient(e, new PixelPoint((int)Math.Round(at.X), (int)Math.Round(at.Y)));
        }
        public Style? FocusVisualStyle { get => null; set => Wpf.SetNoRing(e, value is null); }
        public EventHook<DependencyPropertyChangedEventArgs> IsEnabledChanged
        {
            get => new(e, "enabled", handler =>
            {
                void On(object? s, AvaloniaPropertyChangedEventArgs a) { if (a.Property == InputElement.IsEffectivelyEnabledProperty) handler(s!, new(a.Property, a.OldValue, a.NewValue)); }
                e.PropertyChanged += On; return () => e.PropertyChanged -= On;
            });
            set { }
        }
    }
    private sealed class Owner : AvaloniaObject;
    private static readonly AttachedProperty<string> UidProperty = AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, string>("Uid", "");
    extension(ScrollViewer viewer)
    {
        public double ViewportWidth => viewer.Viewport.Width;
        public double ExtentWidth => viewer.Extent.Width;
        // WPF scrolls after the next layout, so a place that only exists at the new zoom is laid out first here.
        public void ScrollToVerticalOffset(double y)
        {
            if (y > viewer.ScrollableHeight) viewer.UpdateLayout();
            viewer.Offset = new(viewer.Offset.X, Math.Clamp(y, 0, viewer.ScrollableHeight));
        }
        public void ScrollToHorizontalOffset(double x)
        {
            if (x > viewer.ScrollableWidth) viewer.UpdateLayout();
            viewer.Offset = new(Math.Clamp(x, 0, viewer.ScrollableWidth), viewer.Offset.Y);
        }
        public void ScrollToLeftEnd() => viewer.Offset = new(0, viewer.Offset.Y);
    }
}
