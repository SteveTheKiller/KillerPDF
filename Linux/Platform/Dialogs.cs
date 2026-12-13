// The prompts the viewer asks with, and the tool windows that are not ported yet.
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;

namespace KillerPDF
{
    /// <summary>The family message box, in the toolkit's own controls.</summary>
    internal static class KillerDialog
    {
        public static MessageBoxResult Show(Window? owner, string message, string title = "KillerPDF", MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None) =>
            Ask(owner, message, title, buttons, null, false).Result;

        public static (MessageBoxResult result, bool isChecked) ShowWithCheckbox(Window? owner, string message, string checkboxText, string title = "KillerPDF",
            MessageBoxButton buttons = MessageBoxButton.OKCancel, MessageBoxResult? defaultResult = null, bool checkboxInitial = false) => Ask(owner, message, title, buttons, checkboxText, checkboxInitial);

        public static MessageBoxResult AskToSave(Window? owner, string message, string saveLabel, string dontSaveLabel, string cancelLabel) =>
            ShowChoices(owner, message, [saveLabel, dontSaveLabel, cancelLabel]) switch { 0 => MessageBoxResult.Yes, 1 => MessageBoxResult.No, _ => MessageBoxResult.Cancel };

        public static int ShowChoices(Window? owner, string message, string[] labels, int accentIndex = 0, string title = "KillerPDF") => Run(owner, message, title, labels, accentIndex, null);

        private static (MessageBoxResult Result, bool Checked) Ask(Window? owner, string message, string title, MessageBoxButton buttons, string? check, bool initial)
        {
            (string Key, MessageBoxResult Value)[] set = buttons switch
            {
                MessageBoxButton.OKCancel => [("Str_Btn_OK", MessageBoxResult.OK), ("Str_Btn_Cancel", MessageBoxResult.Cancel)],
                MessageBoxButton.YesNo => [("Str_Btn_Yes", MessageBoxResult.Yes), ("Str_Btn_No", MessageBoxResult.No)],
                MessageBoxButton.YesNoCancel => [("Str_Btn_Yes", MessageBoxResult.Yes), ("Str_Btn_No", MessageBoxResult.No), ("Str_Btn_Cancel", MessageBoxResult.Cancel)],
                _ => [("Str_Btn_OK", MessageBoxResult.OK)],
            };
            var box = check == null ? null : new CheckBox { Content = check, IsChecked = initial, Margin = new(0, 12, 0, 0) };
            int picked = Run(owner, message, title, [.. set.Select(s => Word(s.Key))], 0, box);
            var closed = set[^1].Value is MessageBoxResult.Cancel or MessageBoxResult.No ? set[^1].Value : MessageBoxResult.OK;
            return (picked < 0 ? closed : set[picked].Value, box?.IsChecked == true);
        }

        private static string Word(string key) => Application.Current?.TryFindResource(key) as string ?? key[(key.LastIndexOf('_') + 1)..];

        private static int Run(Window? owner, string message, string title, string[] labels, int accent, CheckBox? check)
        {
            int picked = -1;
            var buttons = labels.Select((label, i) => Controls.UiKit.Make(label, i == accent)).ToArray();
            var body = new StackPanel { Margin = new(20), MinWidth = 300, MaxWidth = 560 };
            body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
            if (check != null) body.Children.Add(check);
            body.Children.Add(Controls.UiKit.ButtonRow(buttons));
            var box = new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, Content = body, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            box.SetResourceReference(TemplatedControl.BackgroundProperty, "BackgroundBrush");
            for (int i = 0; i < buttons.Length; i++) { int at = i; buttons[i].Click += (_, _) => { picked = at; box.Close(); }; }
            box.KeyDown += (_, e) => { if (e.Key == Key.Escape) box.Close(); };
            var frame = new Avalonia.Threading.DispatcherFrame();
            box.Closed += (_, _) => frame.Continue = false;
            if (owner is { IsVisible: true }) _ = box.ShowDialog(owner); else box.Show();
            buttons[Math.Clamp(accent, 0, buttons.Length - 1)].Focus();
            Dispatcher.UIThread.PushFrame(frame);
            return picked;
        }
    }
}

namespace KillerPDF.Controls
{
    /// <summary>A tool window that is not ported yet. Asking for it says so, and the caller sees it canceled.</summary>
    internal abstract class LaterDialog(Window? owner, string name)
    {
        public bool? ShowDialog() { KillerDialog.Show(owner, name + " is not in the Linux version yet."); return false; }
    }
    internal sealed class TextFieldPresetsDialog(Window? owner, PdfTextFieldPresetCollection presets, PdfTextFieldPreset? pending) : LaterDialog(owner, "Text field presets")
    { public bool Saved => false; public PdfTextFieldPresetCollection Result => presets; public string? SavedName => pending?.Name; }
    internal sealed class ColorPickerDialog(Window? owner, Color initial) : LaterDialog(owner, "The color picker") { public bool Accepted => false; public Color SelectedColor => initial; }
    internal sealed class RedactionPropertiesDialog(Window? owner, Color fill, string? overlay, int marks) : LaterDialog(owner, "Redaction properties")
    { public Color Fill => fill; public string? OverlayText => overlay; public bool ApplyToExisting => marks < 0; }
    internal sealed class RedactionFinishDialog(Window? owner, string suggested) : LaterDialog(owner, "Finishing a redaction")
    { public PdfEngineIntegration.SanitizeChoices? Choices => null; public string? OutputPath => suggested; public bool SaveCopy => false; }
    internal sealed class RedactionFindDialog(Window? owner, object pages, object document, Func<KillerPdf.Engine.Documents.PdfRedactionSearchOptions, object> find) : LaterDialog(owner, "Finding text to redact")
    { public IReadOnlyList<KillerPdf.Engine.Documents.PdfRedactionMatch> Checked => []; }
    internal sealed class FieldBorderDialog(Window? owner, Color? color, double width, PdfFormFieldBorderStyle style, Color fill) : LaterDialog(owner, "A field's border")
    { public Color BorderColor => color ?? fill; public double BorderWidth => width; public PdfFormFieldBorderStyle BorderStyle => style; }
    internal sealed class ConfirmDialog(string title, string message, string ok, bool installer = false, bool notice = false)
    { public bool? ShowDialog() { KillerDialog.Show(null, message, title); return notice || installer || ok.Length > 0; } }
    /// <summary>What the shared theme setup tells the Windows dialog frame; the toolkit's windows have none of it.</summary>
    internal static class DialogChrome { internal static string AppName { get; set; } = ""; internal static int WordmarkSplit { get; set; } internal static Uri? IconUri { get; set; } }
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
