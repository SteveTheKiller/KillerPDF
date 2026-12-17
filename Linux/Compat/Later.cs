// Kit/Later.cs without its empty tray, which is real here (Platform/CloseToTray.cs).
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
namespace KillerPDF.Controls
{
    internal static class TaskbarIdentity { internal static void Track(Avalonia.Controls.Control _) { } }
}
namespace KillerFamily.Windowing
{
    /// <summary>The compositor keeps a window on its screen.</summary>
    internal static class WorkAreaFit { internal static void Fit(Window _) { } }
}
