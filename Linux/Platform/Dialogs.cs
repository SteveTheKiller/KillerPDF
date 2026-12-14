// The Windows-only helpers the shared code asks for.
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Controls
{
    /// <summary>Alt and drag moves a window by the desktop here, not by the app.</summary>
    internal static class AltDrag { internal static void SetIsEnabled(AvaloniaObject window, bool on) { } }
    /// <summary>The desktop draws the window's edge here.</summary>
    internal static class DwmChrome { internal static int? ThemeBorderColorRef() => null; internal static void SetThemeBorder(Window window) { } }}

namespace KillerPDF.Presentation
{
    /// <summary>Only the Windows page window needs other controls cut out of it.</summary>
    internal static class ViewportOcclusion { internal static void SetOccludes(AvaloniaObject element, bool on) { } internal static void Invalidate() { } }
    /// <summary>The wheel comes straight from the toolkit, so it has no replayed native message to look up.</summary>
    internal static class WindowsPdfViewportHost
    {
        internal static ModifierKeys GetWheelModifiers(MouseWheelEventArgs _) => Keyboard.Modifiers;
        internal static Point GetWheelPosition(MouseWheelEventArgs e, Avalonia.Controls.Control relativeTo) => e.GetPosition(relativeTo);
        internal static Action? CaptureWheelAnchor(MouseWheelEventArgs e, ScrollViewer viewport) => null;
    }
}
