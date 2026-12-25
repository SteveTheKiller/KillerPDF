#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
#if NET48 || WINDOWS
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Effects;
#endif
using System.Windows.Threading;
using KillerPDF.Controls;

namespace KillerPDF.Shell
{
    /// <summary>When an autohide rail comes out and when it goes, apart from any window.</summary>
    internal sealed class RailReach
    {
        internal const double Depth = 8, BarDepth = 3;
        internal const int RestMs = 150, BarRestMs = 400, LeaveMs = 600;
        private TimeSpan? _since;

        internal bool Out { get; private set; }

        /// <summary>Where the scroll bar is, the edge is thinner, so reaching for the bar doesn't call the rail.</summary>
        internal static bool AtEdge(double fromEdge, bool besideScrollBar) => fromEdge <= (besideScrollBar ? BarDepth : Depth);

        /// <summary>The state at this moment. kept: a menu of the rail's is open, an icon is being dragged or the keyboard is in it.</summary>
        internal bool Step(TimeSpan now, bool atEdge, bool overRail, bool pressed, bool kept, bool besideScrollBar)
        {
            bool stays = Out ? overRail || atEdge || kept : !atEdge || pressed;
            if (stays) { _since = null; return Out; }
            _since ??= now;
            if (now - _since >= TimeSpan.FromMilliseconds(Out ? LeaveMs : besideScrollBar ? BarRestMs : RestMs)) Set(!Out);
            return Out;
        }

        internal void Set(bool isOut) { Out = isOut; _since = null; }
    }

    /// <summary>
    /// Autohide rail: a folded sidebar's icon rail leaves the window, and comes back over the content when the mouse
    /// rests at that edge. The content gets the rail's room once, when the sidebar folds, and is not laid out again
    /// until the sidebar opens. Off by default; the setting is a tile on the sidebar's own card.
    ///
    /// It comes out after the mouse rests 0.15 seconds within 8 px of the edge (0.4 seconds within 3 px on the side
    /// with the content's scroll bar), never while a mouse button is held, at once for the keyboard and for a tap. It
    /// goes 0.6 seconds after the mouse leaves, and waits while one of its menus is open, one of its icons is being
    /// dragged or the keyboard is in it. While it is out, menus placed by FlyoutPlacement open beside it.
    ///
    /// WIRING. The rail is one or more children of a grid (host) that also holds the content (pane):
    ///     _autohide = new RailAutohide(ScaleHost, ContentPane, () => 24, Rail);
    /// When the sidebar folds with the setting on, set the rail's own column (or row) to 0, then
    ///     _autohide.Fold(side, shown: true);      // false at startup, where it is simply away
    /// Before the sidebar opens, moves to another side, or the window goes full screen, and when the setting is
    /// turned off:
    ///     _autohide.Release();                    // then give the column its width back
    /// Fold again after a change of the app size, which changes the thickness.
    /// A menu that isn't placed by FlyoutPlacement, such as the rail's own right-click card, is named with
    /// _autohide.KeepFor(menu) before it opens.
    /// </summary>
    internal sealed class RailAutohide
    {
        private const double SlideMs = 160, ShadowReach = 26;
        private const int Above = 900;

        private readonly Grid _host;
        private readonly FrameworkElement _pane;
        private readonly Func<double> _thickness;
        private readonly FrameworkElement[] _rail;
        private readonly RailReach _reach = new();
        private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromMilliseconds(30) };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<WeakReference<ContextMenu>> _menus = new();
        private readonly TranslateTransform _move = new();
        private readonly ScaleTransform _scale = new(1, 1);
        private readonly Grid _plate = new() { IsHitTestVisible = false };
        private readonly Border _surface = new(), _behind = new(), _grain = new(), _line = new();
        private List<Action>? _restore;
        private Geometry? _clip;
        private Size _clipFor;
        private SidebarSide _side;
        private Window? _window;
        private int _slide;
        private bool _clipped, _pending, _pressed, _grabbed;

        internal RailAutohide(Grid host, FrameworkElement pane, Func<double> thickness, params FrameworkElement[] rail)
        {
            _host = host;
            _pane = pane;
            _thickness = thickness;
            _rail = rail;
            _surface.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
            _grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            _grain.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
            _line.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            // Trash Polka on Linux inks every plain surface that can be clicked, at the place it has when the window opens.
            // These two start outside the window and move.
            _surface.IsHitTestVisible = _behind.IsHitTestVisible = false;
            var behind = new Canvas { ClipToBounds = true };
            behind.Children.Add(_behind);
            _behind.RenderTransform = _scale;
#if !(NET48 || WINDOWS)
            _behind.RenderTransformOrigin = Avalonia.RelativePoint.TopLeft;
#endif
            foreach (var layer in new FrameworkElement[] { _surface, behind, _grain, _line }) _plate.Children.Add(layer);
            _plate.RenderTransform = _move;
            _plate.SizeChanged += (_, _) => Fit();
            // The window can be resized while the rail is out, and a theme picked from it can change the toolbar's height.
            _plate.LayoutUpdated += (_, _) => { if (IsOut) { Align(); Clip(true); } };
            Ground = host;
            _ticker.Tick += (_, _) => Step();
            foreach (var part in rail) part.GotFocus += (_, _) => { KeyUsed(); Look(); };
            KeyboardInside = KeyboardIn;
            Pointer = MouseNow;
        }

        /// <summary>The rail is off the content: folded, with the setting on.</summary>
        internal bool Away => _restore != null;

        /// <summary>The rail is out over the content.</summary>
        internal bool IsOut => Away && _reach.Out;

        /// <summary>The side the content's scroll bar is on, in the reading direction.</summary>
        internal SidebarSide ScrollBarSide { get; set; } = SidebarSide.Right;

        /// <summary>The panel or border whose background shows behind a rail that stays: the host itself, unless the app
        /// says otherwise. The rail carries that stretch of it along, so Trash Polka's ink runs on under it.</summary>
        internal FrameworkElement Ground
        {
            get => _ground;
            set
            {
                _ground = value;
                var background = value is Border ? Border.BackgroundProperty : Panel.BackgroundProperty;
#if NET48 || WINDOWS
                _behind.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding { Path = new PropertyPath(background), Source = value });
#else
                _behind.Bind(Border.BackgroundProperty, value.GetObservable(background));
#endif
            }
        }
        private FrameworkElement _ground = null!;

        // What a check stands in for: the pointer in the host's frame (null while it is elsewhere) and the keyboard.
        internal Func<(Point At, bool Pressed)?> Pointer { get; set; }
        internal Func<bool> KeyboardInside { get; set; }

        /// <summary>Takes the rail off the content. shown: it is out at first and goes once the mouse isn't on it.</summary>
        internal void Fold(SidebarSide side, bool shown)
        {
            Release();
            _side = side;
            bool strip = side.IsStrip();
            _restore = new List<Action>();
            var across = side switch
            {
                SidebarSide.Left => HorizontalAlignment.Left,
                SidebarSide.Right => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Stretch,
            };
            var down = side switch
            {
                SidebarSide.Top => VerticalAlignment.Top,
                SidebarSide.Bottom => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Stretch,
            };
            Grid.SetColumn(_plate, Grid.GetColumn(_rail[0])); Grid.SetColumnSpan(_plate, Grid.GetColumnSpan(_rail[0]));
            Grid.SetRow(_plate, Grid.GetRow(_rail[0])); Grid.SetRowSpan(_plate, Grid.GetRowSpan(_rail[0]));
            _plate.Width = strip ? double.NaN : _thickness();
            _plate.Height = strip ? _thickness() : double.NaN;
            _line.BorderThickness = side switch
            {
                SidebarSide.Left => new Thickness(0, 0, 1, 0),
                SidebarSide.Right => new Thickness(1, 0, 0, 0),
                SidebarSide.Top => new Thickness(0, 0, 0, 1),
                _ => new Thickness(0, 1, 0, 0),
            };
            Panel.SetZIndex(_plate, Above - 1);
            _host.Children.Add(_plate);
            foreach (var part in _rail.Append(_plate))
            {
                if (strip)
                {
                    Put(part, Grid.RowProperty, 0);
                    Put(part, Grid.RowSpanProperty, Math.Max(1, _host.RowDefinitions.Count));
                }
                else
                {
                    Put(part, Grid.ColumnProperty, 0);
                    Put(part, Grid.ColumnSpanProperty, Math.Max(1, _host.ColumnDefinitions.Count));
                }
                Put(part, FrameworkElement.HorizontalAlignmentProperty, across);
                Put(part, FrameworkElement.VerticalAlignmentProperty, down);
                if (ReferenceEquals(part, _plate)) continue;
                // Its column or row gave it this size. A part with a size of its own keeps that.
                if (strip && double.IsNaN(part.Height)) Put(part, FrameworkElement.HeightProperty, _thickness() / Scale(part));
                if (!strip && double.IsNaN(part.Width)) Put(part, FrameworkElement.WidthProperty, _thickness() / Scale(part));
                int own = Panel.GetZIndex(part);
                Panel.SetZIndex(part, Above + own);   // the parts keep their order among themselves
                _restore.Add(() => Panel.SetZIndex(part, own));
                Put(part, UIElement.RenderTransformProperty, _move);
                Put(part, UIElement.OpacityProperty, 1.0);
                Put(part, UIElement.IsHitTestVisibleProperty, false);
            }
            Dress();
            FlyoutPlacement.SetRailOver(_pane, root => IsOut ? SlotIn(root) : null);
            Attach();
            _reach.Set(shown);
            if (shown) Show();
            else Hide();
            Look();
        }

        /// <summary>Puts the rail back where it was in the grid.</summary>
        internal void Release()
        {
            if (_restore == null) return;
            _slide++;
            _ticker.Stop();
            _move.BeginAnimation(Axis(), null);
            _move.X = _move.Y = 0;
            _reach.Set(false);
            Clip(false);
            FlyoutPlacement.SetRailOver(_pane, null);
            _host.Children.Remove(_plate);
            foreach (var put in _restore) put();
            _restore = null;
            Detach();
        }

        /// <summary>Keeps the rail out while this menu is open.</summary>
        internal void KeepFor(ContextMenu menu)
        {
            _menus.RemoveAll(one => !one.TryGetTarget(out var known) || ReferenceEquals(known, menu));
            _menus.Add(new WeakReference<ContextMenu>(menu));
            Look();
        }

        /// <summary>Something moved: looks again until the rail has settled.</summary>
        internal void Look()
        {
            if (_restore == null) return;
            Step();
            if (!_ticker.IsEnabled && (_reach.Out || _pending)) _ticker.Start();
        }

        private void Step()
        {
            if (_restore == null) return;
            var pointer = Pointer();
            bool bar = _side == ScrollBarSide, edge = false, over = false, pressed = pointer?.Pressed == true;
            if (pointer is { } p && SlotIn(_host) is { } slot)
            {
                double from = FromEdge(slot, p.At);
                // The window's own border lies outside a rail at the left or right, and counts as its edge. Above a top
                // rail and below a bottom one are the toolbar and the footer, which don't.
                bool beside = _side.IsStrip() ? from >= 0 && p.At.X >= slot.Left && p.At.X <= slot.Right : p.At.Y >= slot.Top && p.At.Y <= slot.Bottom;
                edge = beside && RailReach.AtEdge(from, bar);
                over = beside && from <= (_side.IsStrip() ? slot.Height : slot.Width);
            }
            if (!pressed) _grabbed = false;
            else if (!_pressed) _grabbed = _reach.Out && over;   // one of its icons is being pressed or dragged
            _pressed = pressed;
            bool keys = KeyboardInside() && !MouseSince(pointer?.At);
            bool was = _reach.Out;
            if (!was && keys) _reach.Set(true);
            _reach.Step(_clock.Elapsed, edge, over, pressed, keys || _grabbed || FlyoutPlacement.Showing || MenuOpen(), bar);
            _pending = edge;
            if (_reach.Out && !was) ComeOut();
            else if (was && !_reach.Out) Go();
            if (!_reach.Out && !_pending) _ticker.Stop();
        }

        private double FromEdge(Rect slot, Point at) => _side switch
        {
            SidebarSide.Left => at.X - slot.Left,
            SidebarSide.Right => slot.Right - at.X,
            SidebarSide.Top => at.Y - slot.Top,
            _ => slot.Bottom - at.Y,
        };

        private bool MenuOpen() => _menus.Any(one => one.TryGetTarget(out var menu) && menu.IsOpen);

        private bool KeyboardIn() => InputManager.Current.MostRecentInputDevice is KeyboardDevice && _rail.Any(part => part.IsKeyboardFocusWithin);

        // Where the mouse was at the last key. Once it has moved from there, the keyboard doesn't keep the rail any more:
        // a menu closed with Esc leaves the keyboard on its icon.
        private Point? _mouseAtKey;
        private bool _mouseSince;

        private void KeyUsed() { _mouseAtKey = Pointer()?.At; _mouseSince = false; }

        private bool MouseSince(Point? now)
        {
            if (_mouseAtKey is not { } then) _mouseAtKey = now;
            else if (now is not { } at || Math.Abs(at.X - then.X) + Math.Abs(at.Y - then.Y) > 4) _mouseSince = true;
            return _mouseSince;
        }

        private void ComeOut()
        {
            Dress();
            Show();
            Slide(Off(), 0, null);
        }

        private void Go()
        {
            // An icon clicked with the mouse still has the keyboard. Left there, the next key would call the rail back.
            if (_rail.Any(part => part.IsKeyboardFocusWithin))
            {
#if NET48 || WINDOWS
                // The window takes it: with the keyboard nowhere, Windows sends no keys at all and the app's shortcuts stop.
                // It has to forget the icon first, or it hands the keyboard right back to it.
                if (_window != null) FocusManager.SetFocusedElement(_window, null);
                if (_window?.Focus() != true) Keyboard.ClearFocus();
#else
                Keyboard.ClearFocus();   // gives it to the window
#endif
            }
            foreach (var part in _rail) part.IsHitTestVisible = false;
            Slide(0, Off(), Hide);
        }

        private void Show()
        {
            Clip(true);
            foreach (var part in _rail) { part.Opacity = 1; part.IsHitTestVisible = true; }
            _plate.Opacity = 1;
        }

        // Not drawn and not clickable, but still in the window: Tab and a screen reader find its buttons.
        private void Hide()
        {
            _move.BeginAnimation(Axis(), null);
            Shift(Off());
            foreach (var part in _rail) { part.Opacity = 0; part.IsHitTestVisible = false; }
            _plate.Opacity = 0;
            Clip(false);
        }

        private double Off() => (_thickness() + ShadowReach) * (_side.IsTrailing() ? 1 : -1);
        private DependencyProperty Axis() => _side.IsStrip() ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        private double Shift() => _side.IsStrip() ? _move.Y : _move.X;
        private void Shift(double at) { if (_side.IsStrip()) _move.Y = at; else _move.X = at; }

        private void Slide(double from, double to, Action? landed)
        {
            int slide = ++_slide;
            double now = Shift();   // a rail called back halfway turns around where it is
            bool halfway = Math.Abs(now) > 0.5 && Math.Abs(now) < Math.Abs(Off()) - 0.5;
            void Land()
            {
                if (slide != _slide || _restore == null) return;
                _move.BeginAnimation(Axis(), null);
                Shift(to);
                landed?.Invoke();
            }
            if (!Anim.Enabled) { Land(); return; }
            var glide = new DoubleAnimation(halfway ? now : from, to, Anim.Length(SlideMs)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            glide.Completed += (_, _) => Land();
            _move.BeginAnimation(Axis(), glide);
        }

        /// <summary>The rail's place over the content while it is out, in root's frame.</summary>
        private Rect? SlotIn(FrameworkElement root)
        {
            if (_plate.ActualWidth <= 0 || _plate.ActualHeight <= 0 || !_plate.IsDescendantOf(root)) return null;
            var still = new Rect(-_move.X, -_move.Y, _plate.ActualWidth, _plate.ActualHeight);
            return _plate.TransformToAncestor(root).TransformBounds(still);
        }

        // Cuts only at the rail's own edge, so it never slides over a toolbar or footer beside the content, and the
        // content's shadow on the other sides stays.
        private void Clip(bool on)
        {
            var size = new Size(_host.ActualWidth, _host.ActualHeight);
            if (on == _clipped && (!on || size == _clipFor)) return;
            if (!on) { _clipped = false; _host.Clip = _clip; _clip = null; return; }
            if (!_clipped) _clip = _host.Clip;
            _clipped = true;
            _clipFor = size;
            const double far = 100000;
            double width = _host.ActualWidth > 0 ? _host.ActualWidth : far, height = _host.ActualHeight > 0 ? _host.ActualHeight : far;
            _host.Clip = new RectangleGeometry(_side switch
            {
                SidebarSide.Left => new Rect(0, -far, 2 * far, 3 * far),
                SidebarSide.Right => new Rect(width - 2 * far, -far, 2 * far, 3 * far),
                SidebarSide.Top => new Rect(-far, 0, 3 * far, 2 * far),
                _ => new Rect(-far, height - 2 * far, 3 * far, 2 * far),
            });
        }

        // The background behind the rail, held where it is in the window, and the shadow kept to the content's side: without
        // that, its blur reaches the toolbar and footer past the rail's ends.
        private void Fit()
        {
            double width = _plate.ActualWidth, height = _plate.ActualHeight;
            if (_restore == null || width <= 0 || height <= 0 || SlotIn(_host) is null) return;
            Align();
            _plate.Clip = new RectangleGeometry(_side switch
            {
                SidebarSide.Left => new Rect(0, 0, width + ShadowReach, height),
                SidebarSide.Right => new Rect(-ShadowReach, 0, width + ShadowReach, height),
                SidebarSide.Top => new Rect(0, 0, width, height + ShadowReach),
                _ => new Rect(0, -ShadowReach, width, height + ShadowReach),
            });
        }

        // The app size can scale the host and not the ground. The background keeps the ground's own size and is scaled as a
        // whole, because Trash Polka's ink is a brush with a fixed size. By way of the window: between two elements beside
        // each other, the Linux one leaves that scale out. Rounded, so that a rail sliding by fractions lays nothing out.
        private void Align()
        {
            if (SlotIn(_host) is not { } slot || _ground.ActualWidth <= 0 || _ground.ActualHeight <= 0) return;
            Point InHost(Point at) => _window == null ? _ground.TranslatePoint(at, _host) : _window.TranslatePoint(_ground.TranslatePoint(at, _window), _host);
            Point one = InHost(new Point()), other = InHost(new Point(_ground.ActualWidth, _ground.ActualHeight));
            _behind.Width = _ground.ActualWidth;
            _behind.Height = _ground.ActualHeight;
            _scale.ScaleX = Math.Round((other.X - one.X) / _ground.ActualWidth, 5);
            _scale.ScaleY = Math.Round((other.Y - one.Y) / _ground.ActualHeight, 5);
            Canvas.SetLeft(_behind, Math.Round(one.X - slot.Left, 2));
            Canvas.SetTop(_behind, Math.Round(one.Y - slot.Top, 2));
        }

        /// <summary>The surface and shadow of the theme on show. The shadow is the family menus', falling on the content:
        /// 98SE's is the short one of its menus, and a high contrast theme has none.</summary>
        private void Dress()
        {
            Fit();
            double soft = _host.TryFindResource("FlyoutShadowOpacity") is double shade ? shade : 0.5;
            bool classic = soft == 0 && _host.TryFindResource("EdgeFadeOpacity") is 0.0;
            _surface.Effect = soft == 0 && !classic ? null : new DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = classic ? 5 : 22, ShadowDepth = classic ? 5 : 4, Opacity = classic ? 0.35 : soft,
                Direction = _side switch { SidebarSide.Left => 0, SidebarSide.Right => 180, SidebarSide.Top => 270, _ => 90 },
            };
        }

        // WPF scales an element's own size with its LayoutTransform. The Linux one keeps the size and scales what's inside.
        private static double Scale(FrameworkElement part)
#if NET48 || WINDOWS
            => part.LayoutTransform is ScaleTransform { ScaleX: > 0 } scale ? scale.ScaleX : 1;
#else
            => 1;
#endif

        /// <summary>Sets a value on the rail and remembers what was there.</summary>
        private void Put(FrameworkElement part, DependencyProperty property, object value)
        {
            object? own = part.GetValue(property);
#if NET48 || WINDOWS
            bool set = part.ReadLocalValue(property) != DependencyProperty.UnsetValue;
#else
            bool set = part.IsSet(property);
#endif
            part.SetValue(property, value);
            _restore!.Add(() => { if (set) part.SetValue(property, own); else part.ClearValue(property); });
        }

        // ---- The window's pointer ----

        private void Attach()
        {
            if (_window != null) return;
            _window = Window.GetWindow(_host);
            if (_window == null)
            {
                _host.Loaded -= HostLoaded;
                _host.Loaded += HostLoaded;
                return;
            }
            _window.PreviewMouseMove += Moved;
            _window.MouseLeave += Moved;
            _window.PreviewMouseDown += Pressed;
            _window.PreviewKeyDown += Typed;
#if NET48 || WINDOWS
            if (PresentationSource.FromVisual(_window) is HwndSource source) source.AddHook(Frame);
            else _window.SourceInitialized += WindowMade;   // folded before the window is there
#endif
        }

#if NET48 || WINDOWS
        private void WindowMade(object? sender, EventArgs e)
        {
            if (_window == null) return;
            _window.SourceInitialized -= WindowMade;
            (PresentationSource.FromVisual(_window) as HwndSource)?.AddHook(Frame);
        }
#endif

        private void Typed(object? sender, KeyEventArgs e) => KeyUsed();

        private void HostLoaded(object? sender, RoutedEventArgs e)
        {
            _host.Loaded -= HostLoaded;
            if (_restore != null) Attach();
        }

        private void Detach()
        {
            if (_window == null) return;
            _window.PreviewMouseMove -= Moved;
            _window.MouseLeave -= Moved;
            _window.PreviewMouseDown -= Pressed;
            _window.PreviewKeyDown -= Typed;
#if NET48 || WINDOWS
            _window.SourceInitialized -= WindowMade;
            (PresentationSource.FromVisual(_window) as HwndSource)?.RemoveHook(Frame);
#endif
            _window = null;
        }

        private void Moved(object? sender, MouseEventArgs e) => Look();

        // A finger doesn't hover, so a tap at the edge brings the rail, and only that.
        private void Pressed(object? sender, MouseButtonEventArgs e)
        {
#if NET48 || WINDOWS
            if (e.StylusDevice == null) return;
#else
            if (e.Inner.Pointer.Type != PointerType.Touch) return;
#endif
            var at = e.GetPosition(_host);
            if (_reach.Out || SlotIn(_host) is not { } slot || !slot.Contains(at) || !RailReach.AtEdge(FromEdge(slot, at), false)) return;
            _reach.Set(true);
            ComeOut();
            _ticker.Start();
            e.Handled = true;
        }

        private (Point, bool)? MouseNow()
        {
            if (_window == null) return null;
#if NET48 || WINDOWS
            if (!_window.IsMouseOver) return MouseOnFrame();
#else
            if (!_window.IsMouseOver) return null;
#endif
            var inWindow = Mouse.GetPosition(_window);
            if (inWindow.X < 0 || inWindow.Y < 0 || inWindow.X > _window.ActualWidth || inWindow.Y > _window.ActualHeight) return null;
            return (Mouse.GetPosition(_host), Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed);
        }

#if NET48 || WINDOWS
        // Over the window's resize border the content hears nothing, and WPF doesn't know where the mouse is. Windows does.
        private (Point, bool)? MouseOnFrame()
        {
            const int Left = 1, Right = 2;
            if (PresentationSource.FromVisual(_host) is not HwndSource source || !GetCursorPos(out var at) || WindowFromPoint(at) != source.Handle) return null;
            return (_host.PointFromScreen(new Point(at.X, at.Y)), GetAsyncKeyState(Left) < 0 || GetAsyncKeyState(Right) < 0);
        }

        private IntPtr Frame(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int NonClientMove = 0x00A0, FirstBorder = 10, LastBorder = 17;   // HTLEFT to HTBOTTOMRIGHT
            if (message == NonClientMove && wParam.ToInt32() is >= FirstBorder and <= LastBorder) Look();
            return IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint { internal int X, Y; }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out ScreenPoint at);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(ScreenPoint at);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
#endif
    }
}
