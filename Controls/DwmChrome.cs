using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The DWM frame attributes any WindowStyle="None" window in the app needs: rounded corners and
    /// a themed 1px border. Both are no-ops before Windows 11, which is why every call swallows its
    /// failure rather than guarding on a version.
    ///
    /// A window with square corners also gets no system drop shadow, so this is what makes a
    /// borderless window look like a window at all.
    /// </summary>
    internal static class DwmChrome
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;

        private const int DWMWCP_DONOTROUND = 1;
        private const int DWMWCP_ROUND = 2;
        private static readonly DependencyProperty ThemeBorderRefreshProperty = DependencyProperty.RegisterAttached(
            "ThemeBorderRefresh", typeof(Action), typeof(DwmChrome), new PropertyMetadata(null));

        internal static void ObserveThemeBorder(Window w, Action refresh)
        {
            bool observed = w.GetValue(ThemeBorderRefreshProperty) is Action;
            w.SetValue(ThemeBorderRefreshProperty, refresh);
            if (observed) return;

            Action apply = () => (w.GetValue(ThemeBorderRefreshProperty) as Action)?.Invoke();
            var source = HwndSource.FromHwnd(new WindowInteropHelper(w).Handle);
            HwndSourceHook hook = (IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg == 0x031A || msg == 0x0015)
                    KillerFamily.Accessibility.HighContrastResources.RefreshSystemColors();
                return IntPtr.Zero;
            };
            source?.AddHook(hook);
            KillerFamily.Accessibility.HighContrastResources.SystemColorsRefreshed += apply;
            w.Closed += (_, _) =>
            {
                KillerFamily.Accessibility.HighContrastResources.SystemColorsRefreshed -= apply;
                source?.RemoveHook(hook);
                w.ClearValue(ThemeBorderRefreshProperty);
            };
        }

        /// <summary>Rounds or squares a window's corners. Square when maximized, so it sits flush
        /// to the screen edges. Returns true when DWM accepted the preference, so a caller can tell
        /// whether the system draws the edge (Windows 11) or the window must draw its own; callers
        /// that do not care ignore the result.</summary>
        internal static bool SetRoundedCorners(Window w, bool rounded)
        {
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return false;
                int pref = rounded ? DWMWCP_ROUND : DWMWCP_DONOTROUND;
                return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)) == 0;
            }
            catch { return false; /* pre-Win11: attribute unsupported */ }
        }

        /// <summary>
        /// Tints the frame border to the theme instead of leaving it system gray. Reads
        /// AppBorderBrush if the theme defines one, else PaneBorderBrush - the override exists for
        /// palettes whose pane borders are deliberately near-invisible. Call at SourceInitialized
        /// and again after every theme change.
        /// </summary>
        internal static void SetThemeBorder(Window w, Action<IntPtr, int>? writeBorder = null)
        {
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return;
                ObserveThemeBorder(w, () => SetThemeBorder(w, writeBorder));
                int? colorref = ThemeBorderColorRef();
                if (colorref is int value)
                {
                    if (writeBorder != null) writeBorder(hwnd, value);
                    else _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref value, sizeof(int));
                }
            }
            catch { /* pre-Win11: attribute unsupported */ }
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out SnapRect rect);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out SnapRect value, int size);
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref SnapMonitorInfo info);

        [StructLayout(LayoutKind.Sequential)]
        private struct SnapRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SnapMonitorInfo
        {
            public int Size;
            public SnapRect Monitor, Work;
            public uint Flags;
        }

        /// <summary>
        /// True when a Normal-state window sits flush against a side of its monitor's work area and
        /// against its top or bottom, which is where every half and quarter snap puts it. Snapping
        /// leaves WindowState at Normal, so position is the only tell. <paramref name="fillsScreen"/>
        /// is true when it is flush on all four sides: snapped to the whole work area, which looks
        /// and behaves like maximized. Compared in device pixels, with 2px of slack, against the
        /// visible frame: the plain window rect can include invisible resize borders that put a
        /// snapped window several pixels past the work area.
        /// </summary>
        internal static bool IsSnapped(Window w, out bool fillsScreen)
        {
            fillsScreen = false;
            if (w.WindowState != WindowState.Normal) return false;
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return false;
                if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out SnapRect win, Marshal.SizeOf(typeof(SnapRect))) != 0
                    && !GetWindowRect(hwnd, out win)) return false;
                IntPtr monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
                var info = new SnapMonitorInfo { Size = Marshal.SizeOf(typeof(SnapMonitorInfo)) };
                if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
                bool left = Math.Abs(win.Left - info.Work.Left) <= 2;
                bool right = Math.Abs(win.Right - info.Work.Right) <= 2;
                bool top = Math.Abs(win.Top - info.Work.Top) <= 2;
                bool bottom = Math.Abs(win.Bottom - info.Work.Bottom) <= 2;
                fillsScreen = left && right && top && bottom;
                return (left || right) && (top || bottom);
            }
            catch { return false; }
        }

        /// <summary>
        /// Family rule for the window's own 1px edge when it is not floating. A window that fills
        /// the screen, maximized or snapped to the whole work area, is flush to every screen edge
        /// and has no edge. A window snapped smaller keeps one so it still reads against the window
        /// beside it: Windows 11 draws no outline of its own on a snapped window. A floating window
        /// keeps whatever the app draws there, so this returns <paramref name="floatingEdge"/>.
        /// </summary>
        internal static bool ShowsClientEdge(bool maximized, bool snapped, bool fillsScreen, bool floatingEdge)
        {
            if (maximized || fillsScreen) return false;
            return snapped || floatingEdge;
        }

        /// <summary>DWMWA_COLOR_NONE: no system border at all.</summary>
        internal const int BorderColorNone = unchecked((int)0xFFFFFFFE);

        /// <summary>
        /// The COLORREF for the Windows 11 1px window border under the current theme, or null when
        /// the theme names no border brush. A theme that draws its own raised outer frame (98SE:
        /// FrameOuterDarkThickness is non-zero) gets NO system border. The tinted 1px line sat
        /// outside the frame's black bottom and right edge as a light gray strip, a second edge
        /// along the right and bottom of the window; on the top and left it blended into the
        /// frame's light edge, which is why only two sides showed it.
        /// </summary>
        internal static int? ThemeBorderColorRef()
        {
            if (Application.Current?.TryFindResource("FrameOuterDarkThickness") is Thickness frame
                && (frame.Left > 0 || frame.Top > 0 || frame.Right > 0 || frame.Bottom > 0))
                return BorderColorNone;
            if ((Application.Current?.TryFindResource("AppBorderBrush")
                 ?? Application.Current?.TryFindResource("PaneBorderBrush")) is SolidColorBrush b)
                // COLORREF is 0x00BBGGRR, not RGB.
                return b.Color.R | (b.Color.G << 8) | (b.Color.B << 16);
            return null;
        }
    }
}
