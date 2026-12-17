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
    /// <summary>The window manager moves and sizes windows on Alt+drag itself, so nothing is hooked.
    /// The switch is kept so a window that turns it off still reads as off.</summary>
    public static class AltDrag
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Window, object> Off = new();
        public static void Register() { }
        public static bool GetIsEnabled(Avalonia.Controls.Window window) => !Off.TryGetValue(window, out _);
        public static void SetIsEnabled(Avalonia.Controls.Window window, bool value) { if (value) Off.Remove(window); else Off.AddOrUpdate(window, true); }
        internal static bool ShouldHandle(Avalonia.Controls.Window window) => GetIsEnabled(window);
    }
}
namespace KillerFamily.Windowing { /// <summary>The compositor keeps a window on its screen.</summary>
    internal static class WorkAreaFit { internal static void Fit(Window _, bool keepMargin = true) { } } }
