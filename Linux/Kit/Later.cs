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
namespace KillerFamily.Shell { internal sealed class CloseToTray { internal const string SettingName = "CloseToTray"; internal bool HideInstead(System.ComponentModel.CancelEventArgs e) => false; } }
namespace KillerPDF.Controls
{
    internal static class TaskbarIdentity { internal static void Track(Avalonia.Controls.Window _) { } }
}
namespace KillerFamily.Windowing { /// <summary>The compositor keeps a window on its screen.</summary>
    internal static class WorkAreaFit { internal static void Fit(Window _) { } } }
