// The title bar's tool search is Shell/ToolSearch.cs. Here is how a command it finds reaches this window's key handler.
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    /// <summary>Runs a command from the shortcut table by its built-in key, past the moved keys and the off switch.</summary>
    private void RunShortcut(KsCap cap)
    {
        if (ToolSearchKeyFor(cap.Id) is not Key key) return;
        if (ShortcutTogglePolicy.IsToggle(key, ModifiersFor(cap.Layer))) { SetKeyboardShortcutsEnabled(!KeyboardShortcutsEnabled); return; }
        RunKey(new KeyEventArgs { RoutedEvent = KeyDownEvent, Source = this, Key = key, KeyModifiers = ModifiersFor(cap.Layer) });
    }
}
