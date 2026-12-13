// The tool windows that are not ported yet, and the Windows-only helpers the shared code asks for.
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Controls
{
    /// <summary>A tool window that is not ported yet. Asking for it says so, and the caller sees it canceled.</summary>
    internal abstract class LaterDialog(Window? owner, string name)
    {
        public bool? ShowDialog() { KillerDialog.Show(owner, name + " is not in the Linux version yet."); return false; }
    }
    /// <summary>Alt and drag moves a window by the desktop here, not by the app.</summary>
    internal static class AltDrag { internal static void SetIsEnabled(AvaloniaObject window, bool on) { } }
    /// <summary>The desktop draws the window's edge here.</summary>
    internal static class DwmChrome { internal static int? ThemeBorderColorRef() => null; internal static void SetThemeBorder(Window window) { } }
    internal sealed class NativeDiagnosticsDialog(Window? owner, params object?[] _) : LaterDialog(owner, "The list of document problems");
}

namespace KillerPDF.Features
{
    internal static class CliRunner
    {
        internal static List<int>? CliParsePageRange(string range, int pages, out string error)
        {
            List<int> found = string.IsNullOrWhiteSpace(range) ? [] : [.. PdfBurn.StampPageRange(range, pages)];
            error = found.Count > 0 ? "" : "Empty page range";
            return found.Count > 0 ? found : null;
        }
    }
}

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
