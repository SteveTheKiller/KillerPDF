// Shapes, screen reader peers for drawn cards, and the pointer override the map's drags use.
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace System.Windows.Shapes
{
    /// <summary>The shape members both toolkits have, by the name the shared files use.</summary>
    public static class Shape
    {
        public static readonly AvaloniaProperty StrokeProperty = Avalonia.Controls.Shapes.Shape.StrokeProperty, FillProperty = Avalonia.Controls.Shapes.Shape.FillProperty;
    }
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
    /// <summary>A line through points, drawn again when one is added or taken away, as WPF's is.</summary>
    public class Polyline : Avalonia.Controls.Shapes.Polyline
    {
        public Polyline()
        {
            var points = new Avalonia.Collections.AvaloniaList<Point>();
            points.CollectionChanged += (_, _) => InvalidateGeometry();
            Points = points;
        }
    }
    /// <inheritdoc cref="Polyline"/>
    public class Polygon : Avalonia.Controls.Shapes.Polygon
    {
        public Polygon()
        {
            var points = new Avalonia.Collections.AvaloniaList<Point>();
            points.CollectionChanged += (_, _) => InvalidateGeometry();
            Points = points;
        }
    }
}
namespace System.Windows.Automation.Provider
{
    public interface IRawElementProviderSimple;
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
    public class FrameworkElementAutomationPeer(Avalonia.Controls.Control owner) : AutomationPeer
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
        public bool IsEnabled() => owner.IsEnabled;
    }
}
namespace KillerFamily.Compat
{
    /// <summary>Carries a shared file's WPF peer to Avalonia's side.</summary>
    internal class PeerBridge(Avalonia.Controls.Control owner, System.Windows.Automation.Peers.FrameworkElementAutomationPeer peer) : Avalonia.Automation.Peers.ControlAutomationPeer(owner)
    {
        protected override Avalonia.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => (Avalonia.Automation.Peers.AutomationControlType)(int)peer.ControlType;
        protected override string GetClassNameCore() => peer.ClassName;
        protected override string? GetNameCore() => peer.Name;
        protected override bool IsKeyboardFocusableCore() => peer.Focusable;
        internal static Avalonia.Automation.Peers.AutomationPeer For(Avalonia.Controls.Control owner, System.Windows.Automation.Peers.FrameworkElementAutomationPeer peer) =>
            peer.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider item ? new Selectable(owner, peer, item) : new PeerBridge(owner, peer);
        private sealed class Selectable(Avalonia.Controls.Control owner, System.Windows.Automation.Peers.FrameworkElementAutomationPeer peer, ISelectionItemProvider item) : PeerBridge(owner, peer), Avalonia.Automation.Provider.ISelectionItemProvider
        {
            public bool IsSelected => item.IsSelected;
            public Avalonia.Automation.Provider.ISelectionProvider? SelectionContainer => null;
            public void Select() => item.Select();
            public void AddToSelection() => item.AddToSelection();
            public void RemoveFromSelection() => item.RemoveFromSelection();
        }
    }
    public abstract class PeeredDecorator : Decorator
    {
        private protected abstract System.Windows.Automation.Peers.FrameworkElementAutomationPeer? WpfPeer();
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
                    if (app.MainWindow is not { } window) return () => { };
                    void On(object? s, EventArgs e) => handler(s!, e);
                    window.Deactivated += On; return () => window.Deactivated -= On;
                });
                set { }
            }
        }
        // Inside a control, the bare name ContextMenu is its own property rather than the type.
        extension(Avalonia.Controls.ContextMenu menu) { public AvaloniaProperty PlacementRectangleProperty => Avalonia.Controls.ContextMenu.PlacementRectProperty; }
        extension(Rect)
        {
            public static Rect Union(Rect a, Rect b) => a.Union(b);
            public static Rect Inflate(Rect rect, double x, double y) { rect.Inflate(x, y); return rect; }
            /// <summary>Where two rects overlap, or an empty rect when they do not.</summary>
            public static Rect Intersect(Rect a, Rect b) => a.Intersect(b);
        }
        // WPF's Rect changes in place, Avalonia's returns a new one. The calls with an Avalonia
        // overload (Union and Intersect with a rect) cannot be caught here and would do nothing,
        // so shared code uses the static Rect.Union and Rect.Intersect for those.
        extension(ref Rect rect)
        {
            /// <summary>Grows each side by x and y, or shrinks for negatives; empty once a side goes below zero, as WPF's is.</summary>
            public void Inflate(double x, double y)
            {
                double width = rect.Width + 2 * x, height = rect.Height + 2 * y;
                rect = width < 0 || height < 0 ? default : new Rect(rect.X - x, rect.Y - y, width, height);
            }
            /// <summary>Grows to take in a point.</summary>
            public void Union(Point point)
            {
                double left = Math.Min(rect.X, point.X), top = Math.Min(rect.Y, point.Y);
                rect = new Rect(left, top, Math.Max(rect.Right, point.X) - left, Math.Max(rect.Bottom, point.Y) - top);
            }
        }
        extension(Avalonia.Controls.Control e)
        {
            public bool IsKeyboardFocusWithin => e.IsKeyboardFocusWithin_();
            public EventHook<RoutedEventArgs> GotKeyboardFocus
            {
                get => new(e, "keyfocus", handler =>
                {
                    void On(object? s, RoutedEventArgs a) => handler(s!, a);
                    e.AddHandler(InputElement.GotFocusEvent, On); return () => e.RemoveHandler(InputElement.GotFocusEvent, On);
                });
                set { }
            }
        }
        private static bool IsKeyboardFocusWithin_(this Avalonia.Controls.Control e) => e.GetValue(InputElement.IsKeyboardFocusWithinProperty);
    }
}
/// <summary>The points of a Polyline.</summary>
public sealed class PointCollection : List<Point> { public PointCollection() { } public PointCollection(int capacity) : base(capacity) { } public void Freeze() { } }
