// Shapes, screen reader peers for drawn cards, and the pointer override the map's drags use.
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace System.Windows.Shapes
{
    public class Line : Avalonia.Controls.Shapes.Line
    {
        public double X1 { get => StartPoint.X; set => StartPoint = new(value, StartPoint.Y); }
        public double Y1 { get => StartPoint.Y; set => StartPoint = new(StartPoint.X, value); }
        public double X2 { get => EndPoint.X; set => EndPoint = new(value, EndPoint.Y); }
        public double Y2 { get => EndPoint.Y; set => EndPoint = new(EndPoint.X, value); }
    }
    public class Path : Avalonia.Controls.Shapes.Path;
    public class Rectangle : Avalonia.Controls.Shapes.Rectangle;
    public class Ellipse : Avalonia.Controls.Shapes.Ellipse;
}
namespace System.Windows.Automation.Provider
{
    public interface IRawElementProviderSimple;
    public enum ToggleState { Off, On, Indeterminate }
    public interface IToggleProvider { ToggleState ToggleState { get; } void Toggle(); }
    public interface ISelectionItemProvider
    {
        bool IsSelected { get; }
        IRawElementProviderSimple? SelectionContainer { get; }
        void Select();
        void AddToSelection();
        void RemoveFromSelection();
    }
}
namespace System.Windows.Automation.Peers
{
    public enum PatternInterface { SelectionItem, Invoke, Toggle, Text, Value, Scroll }
    public class FrameworkElementAutomationPeer(Avalonia.Controls.Control owner) : UIElementAutomationPeer
    {
        protected Avalonia.Controls.Control Owner => owner;
        internal AutomationControlType ControlType => GetAutomationControlTypeCore();
        internal string ClassName => GetClassNameCore();
        internal string Name => GetNameCore();
        internal bool Focusable => IsKeyboardFocusableCore();
        protected virtual AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected virtual string GetClassNameCore() => owner.GetType().Name;
        protected virtual string GetNameCore() => Avalonia.Automation.AutomationProperties.GetName(owner) ?? "";
        protected virtual bool IsKeyboardFocusableCore() => owner.Focusable;
        public virtual object? GetPattern(PatternInterface pattern) => null;
        /// <summary>Avalonia's own peer has to announce a change, and the bridge reads the state again when asked.</summary>
        protected void RaisePropertyChangedEvent(object property, object before, object after)
        {
            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(owner);
            if (ReferenceEquals(property, TogglePatternIdentifiers.ToggleStateProperty))
                peer.RaisePropertyChangedEvent(Avalonia.Automation.TogglePatternIdentifiers.ToggleStateProperty, Toggle(before), Toggle(after));
            else if (ReferenceEquals(property, SelectionItemPatternIdentifiers.IsSelectedProperty))
                peer.RaisePropertyChangedEvent(Avalonia.Automation.SelectionItemPatternIdentifiers.IsSelectedProperty, before, after);

            static object Toggle(object state) => state is System.Windows.Automation.Provider.ToggleState toggle
                ? toggle switch
                {
                    System.Windows.Automation.Provider.ToggleState.On => Avalonia.Automation.Provider.ToggleState.On,
                    System.Windows.Automation.Provider.ToggleState.Indeterminate => Avalonia.Automation.Provider.ToggleState.Indeterminate,
                    _ => Avalonia.Automation.Provider.ToggleState.Off
                }
                : state;
        }
    }
}
namespace KillerFamily.Compat
{
    /// <summary>Carries a shared file's WPF peer to Avalonia's side.</summary>
    internal class PeerBridge(Avalonia.Controls.Control owner, FrameworkElementAutomationPeer peer) : Avalonia.Automation.Peers.ControlAutomationPeer(owner)
    {
        protected override Avalonia.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => (Avalonia.Automation.Peers.AutomationControlType)(int)peer.ControlType;
        protected override string GetClassNameCore() => peer.ClassName;
        protected override string? GetNameCore() => peer.Name;
        protected override bool IsKeyboardFocusableCore() => peer.Focusable;
        internal static Avalonia.Automation.Peers.AutomationPeer For(Avalonia.Controls.Control owner, FrameworkElementAutomationPeer peer) =>
            peer.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider item ? new Selectable(owner, peer, item)
            : peer.GetPattern(PatternInterface.Toggle) is IToggleProvider toggle ? new Checkable(owner, peer, toggle)
            : peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider press ? new Pressable(owner, peer, press) : new PeerBridge(owner, peer);
        // A button a screen reader can press, such as one in a form.
        private sealed class Pressable(Avalonia.Controls.Control owner, FrameworkElementAutomationPeer peer, IInvokeProvider press) : PeerBridge(owner, peer), IInvokeProvider
        {
            public void Invoke() => press.Invoke();
        }
        private sealed class Selectable(Avalonia.Controls.Control owner, FrameworkElementAutomationPeer peer, ISelectionItemProvider item) : PeerBridge(owner, peer), Avalonia.Automation.Provider.ISelectionItemProvider
        {
            public bool IsSelected => item.IsSelected;
            public Avalonia.Automation.Provider.ISelectionProvider? SelectionContainer => null;
            public void Select() => item.Select();
            public void AddToSelection() => item.AddToSelection();
            public void RemoveFromSelection() => item.RemoveFromSelection();
        }
        internal sealed class Checkable(Avalonia.Controls.Control owner, FrameworkElementAutomationPeer peer, IToggleProvider item) : PeerBridge(owner, peer), Avalonia.Automation.Provider.IToggleProvider
        {
            public Avalonia.Automation.Provider.ToggleState ToggleState => (Avalonia.Automation.Provider.ToggleState)(int)item.ToggleState;
            public void Toggle() => item.Toggle();
        }
    }
    public abstract class PeeredDecorator : Decorator
    {
        private protected abstract FrameworkElementAutomationPeer? WpfPeer();
        protected sealed override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => WpfPeer() is { } peer ? PeerBridge.For(this, peer) : base.OnCreateAutomationPeer();
    }
    /// <summary>Whether a scroll viewer has more past one of its edges.</summary>
    public sealed class ScrollEdge : Avalonia.Data.Converters.IMultiValueConverter
    {
        public static ScrollEdge Instance { get; } = new();
        public object Convert(IList<object?> values, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            values is [Vector at, Vector end, ..] && (parameter as string) switch { "Top" => at.Y > 0.5, "Bottom" => end.Y - at.Y > 0.5, "Left" => at.X > 0.5, _ => end.X - at.X > 0.5 };
    }
    public static class KeyboardNavigation
    {
        private sealed class Owner : AvaloniaObject;
        public static void SetIsTabStop(Avalonia.Controls.Control e, bool on) => e.IsTabStop = on;
        public static bool GetIsTabStop(Avalonia.Controls.Control e) => e.IsTabStop;
        public static AvaloniaProperty TabNavigationProperty => Avalonia.Input.KeyboardNavigation.TabNavigationProperty;
        // Kept and read back only: Avalonia has neither a Ctrl+Tab order nor arrow keys that stay inside a part.
        public static readonly AvaloniaProperty ControlTabNavigationProperty = AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, KeyboardNavigationMode>("ControlTabNavigation"), DirectionalNavigationProperty = AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, KeyboardNavigationMode>("DirectionalNavigation");
        public static void SetTabNavigation(Avalonia.Controls.Control e, KeyboardNavigationMode mode) => Avalonia.Input.KeyboardNavigation.SetTabNavigation(e, mode);
        public static void SetControlTabNavigation(Avalonia.Controls.Control e, KeyboardNavigationMode mode) => e.SetValue(ControlTabNavigationProperty, mode);
        public static void SetDirectionalNavigation(Avalonia.Controls.Control e, KeyboardNavigationMode mode) => e.SetValue(DirectionalNavigationProperty, mode);
    }
    /// <summary>WPF's app-wide cursor: here it goes on whatever has the pointer, which is all a drag needs.</summary>
    internal static class CursorOverride
    {
        private static InputElement? _on;
        private static Avalonia.Input.Cursor? _was;
        internal static void Set(Cursor? cursor)
        {
            if (_on != null) { _on.Cursor = _was; _on = null; }
            if (cursor == null || PointerCapture.Last is not { } last || (last.Pointer.Captured ?? last.Source) is not InputElement element) return;
            (_on, _was) = (element, element.Cursor);
            element.Cursor = cursor;
        }
    }
    public static class ShapeExtensions
    {
        extension(Avalonia.Application app)
        {
            public EventHook<EventArgs> Deactivated
            {
                get => new(app, "deactivated", handler =>
                {
                    // Left once no window of the app is active. Going from one of them to another passes through none, so it is asked after that.
                    var watch = WindowBase.IsActiveProperty.Changed.AddClassHandler<Avalonia.Controls.Window>((window, e) =>
                    {
                        if (e.NewValue is false) Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        {
                            if (!app.Windows.OfType<Avalonia.Controls.Window>().Any(w => w.IsActive)) handler(window, EventArgs.Empty);
                        });
                    });
                    return watch.Dispose;
                });
                set { }
            }
        }
        // Inside a control, the bare name ContextMenu is its own property rather than the type.
        extension(Avalonia.Controls.ContextMenu menu) { public AvaloniaProperty PlacementRectangleProperty => Avalonia.Controls.ContextMenu.PlacementRectProperty; }
        extension(Rect) { public static Rect Union(Rect a, Rect b) => a.Union(b); }
        extension(Avalonia.Controls.Control e)
        {
            public bool IsKeyboardFocusWithin => e.IsKeyboardFocusWithin_();
            public EventHook<EventArgs> GotKeyboardFocus
            {
                get => new(e, "keyfocus", handler =>
                {
                    void On(object? s, RoutedEventArgs a) => handler(s!, EventArgs.Empty);
                    e.AddHandler(InputElement.GotFocusEvent, On); return () => e.RemoveHandler(InputElement.GotFocusEvent, On);
                });
                set { }
            }
        }
        private static bool IsKeyboardFocusWithin_(this Avalonia.Controls.Control e) => e.GetValue(InputElement.IsKeyboardFocusWithinProperty);
    }
}
/// <summary>The points of a Polyline.</summary>
public sealed class PointCollection : List<Point> { public PointCollection() { } public PointCollection(int capacity) : base(capacity) { } public PointCollection(IEnumerable<Point> points) : base(points) { } public void Freeze() { } }
