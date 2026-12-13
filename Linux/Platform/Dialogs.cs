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
    internal sealed class TextFieldPresetsDialog(Window? owner, PdfTextFieldPresetCollection presets, PdfTextFieldPreset? pending) : LaterDialog(owner, "Text field presets")
    { public bool Saved => false; public PdfTextFieldPresetCollection Result => presets; public string? SavedName => pending?.Name; }
    internal sealed class ParagraphEditDialog(Window? owner, params object?[] _) : LaterDialog(owner, "Editing a paragraph");
    internal sealed class ImageAssetPickerDialog(Window? owner, params object?[] _) : LaterDialog(owner, "The image library") { public string? SelectedPath => null; }
    /// <summary>Alt and drag moves a window by the desktop here, not by the app.</summary>
    internal static class AltDrag { internal static void SetIsEnabled(AvaloniaObject window, bool on) { } }
    internal static class FlyoutPlacement
    {
        /// <summary>The toolkit mirrors a menu's place itself when the window reads right to left.</summary>
        internal static double ScreenX(double x, double popupWidth, AvaloniaObject? target) => x;
    }
    internal sealed class RedactionPropertiesDialog(Window? owner, Color fill, string? overlay, int marks) : LaterDialog(owner, "Redaction properties")
    { public Color Fill => fill; public string? OverlayText => overlay; public bool ApplyToExisting => marks < 0; }
    internal sealed class RedactionFinishDialog(Window? owner, string suggested) : LaterDialog(owner, "Finishing a redaction")
    { public PdfEngineIntegration.SanitizeChoices? Choices => null; public string? OutputPath => suggested; public bool SaveCopy => false; }
    internal sealed class RedactionFindDialog(Window? owner, object pages, object document, Func<KillerPdf.Engine.Documents.PdfRedactionSearchOptions, object> find) : LaterDialog(owner, "Finding text to redact")
    { public IReadOnlyList<KillerPdf.Engine.Documents.PdfRedactionMatch> Checked => []; }
    internal sealed class FieldBorderDialog(Window? owner, Color? color, double width, PdfFormFieldBorderStyle style, Color fill) : LaterDialog(owner, "A field's border")
    { public Color BorderColor => color ?? fill; public double BorderWidth => width; public PdfFormFieldBorderStyle BorderStyle => style; }
    internal static class DwmChrome { internal static int? ThemeBorderColorRef() => null; }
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
