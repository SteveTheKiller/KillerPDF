// Controls/AltDrag.cs for Linux: Alt and the left button move any window of the app, and Alt and the right button size it from the
// nearest edge or corner. Some desktops do this themselves and never let the press through, and then this has nothing to do.
using Avalonia.Interactivity;

namespace KillerPDF.Controls;

using Window = Avalonia.Controls.Window;

internal static class AltDrag
{
    private static readonly AttachedProperty<bool> IsEnabledProperty = AvaloniaProperty.RegisterAttached<Window, bool>("IsEnabled", typeof(AltDrag), true);
    private static bool _registered;
    private static (Window Window, WindowEdge Edge, PixelPoint Pointer, PixelPoint Place, Size Size)? _sizing;

    internal static void SetIsEnabled(AvaloniaObject window, bool on) => window.SetValue(IsEnabledProperty, on);

    /// <summary>Covers every window the app opens. Called once, at startup.</summary>
    internal static void Register()
    {
        if (_registered) return;
        _registered = true;
        InputElement.PointerPressedEvent.AddClassHandler<Window>(Press, RoutingStrategies.Tunnel);
        InputElement.PointerMovedEvent.AddClassHandler<Window>(Move, RoutingStrategies.Tunnel);
        InputElement.PointerReleasedEvent.AddClassHandler<Window>(Release, RoutingStrategies.Tunnel);
    }

    private static void Press(Window window, PointerPressedEventArgs e)
    {
        // A window closed in the middle of a resize never sees its button let go; its leftover must not block every other window.
        if (_sizing is { } stale && !stale.Window.IsVisible) _sizing = null;
        if (e.KeyModifiers != KeyModifiers.Alt || !window.GetValue(IsEnabledProperty) || _sizing != null) return;
        var buttons = e.GetCurrentPoint(null).Properties;
        if (buttons.IsLeftButtonPressed) { e.Handled = true; window.BeginMoveDrag(e); return; }
        if (!buttons.IsRightButtonPressed || !window.CanResize || window.WindowState != WindowState.Normal) return;
        e.Handled = true;
        var edge = EdgeAt(e.GetPosition(null), window.ClientSize);
        // The X11 way of handing a resize to the desktop names the left button, so a window that knows its own place sizes itself.
        if (window.TryGetPlatformHandle()?.HandleDescriptor != "XID" && !Check.Headless) { window.BeginResizeDrag(edge, e); return; }
        e.Pointer.Capture(window);
        _sizing = (window, edge, Pointer(window, e), window.Position, window.ClientSize);
    }

    private static PixelPoint Pointer(Window window, PointerEventArgs e) => window.Position + PixelPoint.FromPoint(e.GetPosition(null), window.RenderScaling);

    /// <summary>The outer thirds of a window pick their edge, so a corner's third picks the corner. The middle picks the nearest corner.</summary>
    internal static WindowEdge EdgeAt(Point at, Size size)
    {
        double x = size.Width > 0 ? at.X / size.Width : 0.5, y = size.Height > 0 ? at.Y / size.Height : 0.5;
        int across = x < 1 / 3.0 ? -1 : x > 2 / 3.0 ? 1 : 0, down = y < 1 / 3.0 ? -1 : y > 2 / 3.0 ? 1 : 0;
        if (across == 0 && down == 0) (across, down) = (x < 0.5 ? -1 : 1, y < 0.5 ? -1 : 1);
        return (across, down) switch
        {
            (-1, -1) => WindowEdge.NorthWest, (0, -1) => WindowEdge.North, (1, -1) => WindowEdge.NorthEast, (-1, 0) => WindowEdge.West,
            (1, 0) => WindowEdge.East, (-1, 1) => WindowEdge.SouthWest, (0, 1) => WindowEdge.South, _ => WindowEdge.SouthEast,
        };
    }

    private static void Move(Window window, PointerEventArgs e)
    {
        if (_sizing is not { } from || from.Window != window) return;
        if (!e.GetCurrentPoint(null).Properties.IsRightButtonPressed) { _sizing = null; return; }
        e.Handled = true;
        double scale = window.RenderScaling;
        var by = Pointer(window, e) - from.Pointer;
        int across = from.Edge is WindowEdge.West or WindowEdge.NorthWest or WindowEdge.SouthWest ? -1 : from.Edge is WindowEdge.East or WindowEdge.NorthEast or WindowEdge.SouthEast ? 1 : 0;
        int down = from.Edge is WindowEdge.North or WindowEdge.NorthWest or WindowEdge.NorthEast ? -1 : from.Edge is WindowEdge.South or WindowEdge.SouthWest or WindowEdge.SouthEast ? 1 : 0;
        double width = Math.Clamp(from.Size.Width + across * by.X / scale, Math.Max(window.MinWidth, 120), Math.Max(window.MaxWidth, 120));
        double height = Math.Clamp(from.Size.Height + down * by.Y / scale, Math.Max(window.MinHeight, 40), Math.Max(window.MaxHeight, 40));
        (window.Width, window.Height) = (width, height);
        // The side opposite the one that moves stays where it is.
        window.Position = new(from.Place.X + (across < 0 ? (int)Math.Round((from.Size.Width - width) * scale) : 0),
            from.Place.Y + (down < 0 ? (int)Math.Round((from.Size.Height - height) * scale) : 0));
    }

    private static void Release(Window window, PointerReleasedEventArgs e)
    {
        if (_sizing is not { } from || from.Window != window) return;
        _sizing = null;
        e.Handled = true;   // no menu opens where the window was let go
        e.Pointer.Capture(null);
    }
}
