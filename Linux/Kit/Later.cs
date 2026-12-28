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
    /// from the nearest edge or corner. The window manager does the move, as for its own title bar, so snapping and screens
    /// are the desktop's; the window does the size itself (AltSize). GNOME and Plasma 6 keep their own window drag on
    /// Super, so Alt reaches the app; a desktop that drags on Alt itself takes the press before the app sees it. A window
    /// that must stay put turns it off with SetIsEnabled.
    /// </summary>
    public static class AltDrag
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Window, object> Off = new();
        private static bool _registered, _swallowRelease;

        /// <summary>What a press starts. Tests stand in for both.</summary>
        internal static Action<Avalonia.Controls.Window, Avalonia.Input.PointerPressedEventArgs> Move = (w, e) => w.BeginMoveDrag(e);
        internal static Action<Avalonia.Controls.Window, Avalonia.Controls.WindowEdge, Avalonia.Input.PointerPressedEventArgs> Resize = AltSize.Start;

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
            // A size can end without its release, so a new press means that release isn't coming.
            _swallowRelease = false;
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
namespace KillerPDF.Controls
{
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Input;
    using Avalonia.Interactivity;
    using Point = Avalonia.Point;
    using Size = Avalonia.Size;
    using Window = Avalonia.Controls.Window;   // the kit has its own

    /// <summary>
    /// Alt+right-drag sizing that the window does itself. The window manager can't be asked: X11 is told the left button
    /// started it, so nothing happens, and GNOME's Wayland session goes on sizing after the right button is let go.
    /// </summary>
    internal static class AltSize
    {
        private static (Window Window, WindowEdge Edge, PixelPoint Pointer, PixelPoint Place, Size Size)? _from;

        internal static void Start(Window window, WindowEdge edge, PointerPressedEventArgs e)
        {
            if (_from is { } last) End(last.Window);
            _from = (window, edge, Pointer(window, e), window.Position, window.ClientSize);
            e.Pointer.Capture(window);
            window.AddHandler(InputElement.PointerMovedEvent, Move, RoutingStrategies.Tunnel, handledEventsToo: true);
            window.AddHandler(InputElement.PointerReleasedEvent, Release, RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        private static PixelPoint Pointer(Window window, PointerEventArgs e) =>
            window.Position + PixelPoint.FromPoint(e.GetPosition(null), window.RenderScaling);

        private static void Move(object? sender, PointerEventArgs e)
        {
            if (_from is not { } from || sender != from.Window) return;
            var window = from.Window;
            if (!e.GetCurrentPoint(null).Properties.IsRightButtonPressed) { End(window); return; }
            e.Handled = true;
            var (across, down) = Sides(from.Edge);
            // Only X11 lets a window move itself. Elsewhere the right and bottom sides follow the pointer from anywhere.
            bool fixedPlace = window.TryGetPlatformHandle()?.HandleDescriptor != "XID";
            if (fixedPlace) (across, down) = (Math.Abs(across), Math.Abs(down));
            double scale = window.RenderScaling;
            var by = Pointer(window, e) - from.Pointer;
            double width = Math.Clamp(from.Size.Width + across * by.X / scale, Math.Max(window.MinWidth, 120), Math.Max(window.MaxWidth, 120));
            double height = Math.Clamp(from.Size.Height + down * by.Y / scale, Math.Max(window.MinHeight, 40), Math.Max(window.MaxHeight, 40));
            (window.Width, window.Height) = (width, height);
            if (fixedPlace) return;
            // The side opposite the one that moves stays where it is.
            window.Position = new(from.Place.X + (across < 0 ? (int)Math.Round((from.Size.Width - width) * scale) : 0),
                from.Place.Y + (down < 0 ? (int)Math.Round((from.Size.Height - height) * scale) : 0));
        }

        private static (int Across, int Down) Sides(WindowEdge edge) => (
            edge is WindowEdge.West or WindowEdge.NorthWest or WindowEdge.SouthWest ? -1 : edge is WindowEdge.East or WindowEdge.NorthEast or WindowEdge.SouthEast ? 1 : 0,
            edge is WindowEdge.North or WindowEdge.NorthWest or WindowEdge.NorthEast ? -1 : edge is WindowEdge.South or WindowEdge.SouthWest or WindowEdge.SouthEast ? 1 : 0);

        private static void Release(object? sender, PointerReleasedEventArgs e)
        {
            if (_from is not { } from || sender != from.Window) return;
            e.Pointer.Capture(null);
            End(from.Window);   // AltDrag keeps the release from opening a menu
        }

        private static void End(Window window)
        {
            _from = null;
            window.RemoveHandler(InputElement.PointerMovedEvent, Move);
            window.RemoveHandler(InputElement.PointerReleasedEvent, Release);
        }
    }
}
namespace KillerFamily.Windowing
{
    using Avalonia;
    using Avalonia.Controls;
    using Window = Avalonia.Controls.Window;   // the kit has its own

    /// <summary>
    /// Brings back a window that opened out of reach, such as one saved on a screen that is unplugged now. On X11 not
    /// every desktop does. One that can still be dragged stays where it is, and Wayland places every window itself.
    /// </summary>
    internal static class WorkAreaFit
    {
        /// <summary>A screen in pixels, the part of it no panel covers, and its scale.</summary>
        internal readonly record struct Monitor(PixelRect Bounds, PixelRect Work, double Scale);

        /// <summary>The screens a window can be moved between, none where the desktop places it. Tests stand in for it.</summary>
        internal static Func<Window, IReadOnlyList<Monitor>> Monitors = window => window.TryGetPlatformHandle()?.HandleDescriptor == "XID"
            ? [.. window.Screens.All.Select(s => new Monitor(s.Bounds, s.WorkingArea, s.Scaling))] : [];

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, Avalonia.Threading.DispatcherTimer> Waiting = new();

        /// <summary>
        /// A desktop that brings windows back itself gets the time to do it, so the two don't both move one: the window has
        /// to be still for half a second first, counted from when the app is done starting. After that it is left alone.
        /// </summary>
        internal static void Fit(Window window, bool keepMargin = true)
        {
            if (!Waiting.TryGetValue(window, out var timer))
            {
                // Background, so that a move the desktop already made is known before this looks.
                timer = new(Avalonia.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
                Waiting.Add(window, timer);
                timer.Tick += (_, _) => { timer.Stop(); BringBack(window); };
                window.PositionChanged += (_, _) => Again();
                window.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TopLevel.ClientSizeProperty) Again();
                    // One that opened maximized shows its own place only when it is restored.
                    else if (e.Property == Window.WindowStateProperty) Start();
                };
            }
            Start();

            void Again() { if (timer.IsEnabled) Start(); }
            void Start()
            {
                timer.Stop();
                timer.Start();
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (timer.IsEnabled) { timer.Stop(); timer.Start(); } }, Avalonia.Threading.DispatcherPriority.Background);
            }
        }

        /// <summary>
        /// Sets a window's smallest size, which an app makes larger with its own size, so that what is in the window keeps its
        /// room. It stops at the size of the window's screen, and a window that is smaller than it grows. Works from the
        /// constructor on.
        /// </summary>
        internal static void SetMinimum(Window window, double minWidth, double minHeight)
        {
            Set();
            // Which screen it is on is known for certain only once it is open.
            if (window.IsVisible) return;
            void Opened(object? sender, EventArgs e) { window.Opened -= Opened; Cut(); }
            window.Opened += Opened;

            void Set()
            {
                var room = Room(window);
                window.MinWidth = Math.Min(minWidth, room?.Width ?? minWidth);
                window.MinHeight = Math.Min(minHeight, room?.Height ?? minHeight);
                if (window.WindowState != WindowState.Normal) return;
                double width = window.IsVisible ? window.ClientSize.Width : window.Width, height = window.IsVisible ? window.ClientSize.Height : window.Height;
                if (width < window.MinWidth || width > room?.Width) window.Width = window.MinWidth;
                if (height < window.MinHeight || height > room?.Height) window.Height = window.MinHeight;
            }
            void Cut() { if (Room(window) is { } room && (window.MinWidth > room.Width || window.MinHeight > room.Height)) Set(); }
        }

        /// <summary>The size of the window's screen that no panel covers, in the app's units, or null when no screen is known.</summary>
        internal static Size? Room(Window window)
        {
            var screens = Monitors(window);
            if (screens.Count > 0)
            {
                var on = screens.FirstOrDefault(s => s.Bounds.Contains(window.Position));
                if (on.Scale <= 0) on = screens[0];
                return new Size(Math.Floor(on.Work.Width / on.Scale), Math.Floor(on.Work.Height / on.Scale));
            }
            return (window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary) is { } screen
                ? new Size(Math.Floor(screen.WorkingArea.Width / screen.Scaling), Math.Floor(screen.WorkingArea.Height / screen.Scaling)) : null;
        }

        private static void BringBack(Window window)
        {
            if (!window.IsVisible || window.WindowState != WindowState.Normal) return;
            var size = window.ClientSize * window.RenderScaling;
            var at = new PixelRect(window.Position, new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height)));
            var screens = Monitors(window);
            if (screens.Count == 0 || screens.Any(s => Reachable(at, s))) return;
            var screen = screens.MinBy(s => Distance(at, s.Bounds));
            // The size is the app's own units, so on another screen it covers that screen's scale in pixels.
            double width = window.ClientSize.Width, height = window.ClientSize.Height;
            if (window.SizeToContent == SizeToContent.Manual)
            {
                double wide = Math.Max(window.MinWidth, Math.Min(width, screen.Work.Width / screen.Scale));
                double high = Math.Max(window.MinHeight, Math.Min(height, screen.Work.Height / screen.Scale));
                if (wide != width) window.Width = width = wide;
                if (high != height) window.Height = height = high;
            }
            window.Position = new(
                Math.Max(screen.Work.X, Math.Min(at.X, screen.Work.Right - (int)Math.Ceiling(width * screen.Scale))),
                Math.Max(screen.Work.Y, Math.Min(at.Y, screen.Work.Bottom - (int)Math.Ceiling(height * screen.Scale))));
        }

        /// <summary>Whether enough of the title bar is on the screen to drag, as WindowPlacement asks on Windows.</summary>
        private static bool Reachable(PixelRect window, Monitor screen) =>
            Math.Min(window.Right, screen.Bounds.Right) - Math.Max(window.X, screen.Bounds.X) >= 40 * screen.Scale
            && window.Y >= screen.Bounds.Y - 8 * screen.Scale && window.Y <= screen.Bounds.Bottom - 40 * screen.Scale;

        private static double Distance(PixelRect a, PixelRect b)
        {
            double across = Math.Max(0, Math.Max(b.X - a.Right, a.X - b.Right)), down = Math.Max(0, Math.Max(b.Y - a.Bottom, a.Y - b.Bottom));
            return across * across + down * down;
        }
    }
}
