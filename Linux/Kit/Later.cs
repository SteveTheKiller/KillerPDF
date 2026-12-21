// Windows-only pieces the shared shell files call: the tray, the taskbar, contrast themes and fitting a window to the screen.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerFamily.Accessibility
{
    /// <summary>An icon a screen reader skips.</summary>
    public sealed class Glyph : TextBlock
    {
        protected override Type StyleKeyOverride => typeof(TextBlock);
        public Glyph() => Avalonia.Automation.AutomationProperties.SetAccessibilityView(this, Avalonia.Automation.AccessibilityView.Raw);
    }
    internal static class HighContrastResources { internal static bool GetIsActive(Avalonia.Controls.Control _) => false; }
}
namespace KillerFamily.Shell { internal sealed partial class CloseToTray { internal const string SettingName = "CloseToTray"; internal bool HideInstead(System.ComponentModel.CancelEventArgs e) => false; } }
namespace KillerPDF.Controls
{
    internal static class TaskbarIdentity { internal static void Track(Avalonia.Controls.Window _) { } }
    /// <summary>The window manager draws the frame, its corners and its border, so the theme has none to set.</summary>
    internal static class DwmChrome
    {
        internal static bool SetRoundedCorners(Avalonia.Controls.Window w, bool rounded) => false;
        internal static void SetThemeBorder(Avalonia.Controls.Window w, Action<IntPtr, int>? writeBorder = null) { }
    }
    /// <summary>
    /// Alt+drag as on Windows: Alt and the left button anywhere in a window moves it, Alt and the right button sizes it
    /// from the nearest edge or corner. The window manager does the move and the size, as for its own title bar, so
    /// snapping and screens are the desktop's. GNOME and Plasma 6 keep their own window drag on Super, so Alt reaches the
    /// app; a desktop that drags on Alt itself takes the press before the app sees it. A window that must stay put turns
    /// it off with SetIsEnabled.
    /// </summary>
    public static class AltDrag
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Window, object> Off = new();
        private static bool _registered, _swallowRelease;

        /// <summary>Hands a press to the window manager. Tests stand in for it: a headless window has none.</summary>
        internal static Action<Avalonia.Controls.Window, Avalonia.Input.PointerPressedEventArgs> Move = (w, e) => w.BeginMoveDrag(e);
        internal static Action<Avalonia.Controls.Window, Avalonia.Controls.WindowEdge, Avalonia.Input.PointerPressedEventArgs> Resize = (w, edge, e) => w.BeginResizeDrag(edge, e);

        public static void Register()
        {
            if (_registered) return;
            _registered = true;
            Avalonia.Input.InputElement.PointerPressedEvent.AddClassHandler<Avalonia.Controls.Window>(Pressed,
                Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
            Avalonia.Input.InputElement.PointerReleasedEvent.AddClassHandler<Avalonia.Controls.Window>(Released,
                Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        private static void Pressed(Avalonia.Controls.Window window, Avalonia.Input.PointerPressedEventArgs e)
        {
            if (e.KeyModifiers != Avalonia.Input.KeyModifiers.Alt || !ShouldHandle(window)) return;
            var point = e.GetCurrentPoint(window);
            if (point.Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                Move(window, e);
            }
            else if (point.Properties.IsRightButtonPressed && window.CanResize && window.WindowState == Avalonia.Controls.WindowState.Normal)
            {
                e.Handled = true;
                _swallowRelease = true;   // no context menu on the release
                Resize(window, EdgeAt(point.Position, window.Bounds.Size), e);
            }
        }

        private static void Released(Avalonia.Controls.Window window, Avalonia.Input.PointerReleasedEventArgs e)
        {
            if (!_swallowRelease || e.InitialPressMouseButton != Avalonia.Input.MouseButton.Right) return;
            _swallowRelease = false;
            e.Handled = true;
        }

        /// <summary>The edge or corner a size started at <paramref name="inside"/> moves, as Windows' AltDrag.EdgesAt picks
        /// it: the outer thirds pick their side, and the middle third, across or down, the nearer one.</summary>
        internal static Avalonia.Controls.WindowEdge EdgeAt(Avalonia.Point inside, Avalonia.Size size)
        {
            double fx = size.Width > 0 ? inside.X / size.Width : 0.5, fy = size.Height > 0 ? inside.Y / size.Height : 0.5;
            int x = fx < 1 / 3.0 ? -1 : fx > 2 / 3.0 ? 1 : 0, y = fy < 1 / 3.0 ? -1 : fy > 2 / 3.0 ? 1 : 0;
            if (x == 0 && y == 0) { x = fx < 0.5 ? -1 : 1; y = fy < 0.5 ? -1 : 1; }
            return (x, y) switch
            {
                (-1, -1) => Avalonia.Controls.WindowEdge.NorthWest, (0, -1) => Avalonia.Controls.WindowEdge.North,
                (1, -1) => Avalonia.Controls.WindowEdge.NorthEast, (-1, 0) => Avalonia.Controls.WindowEdge.West,
                (1, 0) => Avalonia.Controls.WindowEdge.East, (-1, 1) => Avalonia.Controls.WindowEdge.SouthWest,
                (0, 1) => Avalonia.Controls.WindowEdge.South, _ => Avalonia.Controls.WindowEdge.SouthEast,
            };
        }
        public static bool GetIsEnabled(Avalonia.Controls.Window window) => !Off.TryGetValue(window, out _);
        public static void SetIsEnabled(Avalonia.Controls.Window window, bool value) { if (value) Off.Remove(window); else Off.AddOrUpdate(window, true); }
        internal static bool ShouldHandle(Avalonia.Controls.Window window) => GetIsEnabled(window);
    }
}
namespace KillerFamily.Windowing { /// <summary>The compositor keeps a window on its screen.</summary>
    internal static class WorkAreaFit { internal static void Fit(Window _, bool keepMargin = true) { } } }
