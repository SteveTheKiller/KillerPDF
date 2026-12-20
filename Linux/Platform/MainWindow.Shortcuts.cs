// What happens to a key before it runs a command: the off switch, the keys a user moved, and what a text box keeps. The order is
// the one in Shell/KeyboardShortcuts.cs. The shortcuts card, its map and the window that moves keys are shared files.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    /// <summary>The press as the key its command was made with, or null when there is nothing left to run.</summary>
    private KeyEventArgs? AsShortcut(KeyEventArgs e)
    {
        // A button, list or slider in the tool's options row keeps the keys it uses itself.
        if (ToolOptionsBar.OwnsKey(e.Source, e.Key, e.KeyModifiers)) return null;
        if (ShortcutTogglePolicy.IsToggle(e.Key, e.KeyModifiers))
        {
            if (!System.Windows.Input.Keyboard.Repeating) SetKeyboardShortcutsEnabled(!KeyboardShortcutsEnabled);
            e.Handled = true;
            return null;
        }
        // A check box or option on the page is pressed with these, and the arrows go through a set of options.
        if (e.KeyModifiers == KeyModifiers.None && e.Source is Visual on && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<FormToggleSurface>(on, includeSelf: true) is { } toggle
            && (e.Key is Key.Space or Key.Enter || toggle.Kind == FormToggleSurface.ToggleKind.Radio && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)) return null;
        // So is a button in a form.
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Space or Key.Enter && e.Source is Visual pressed
            && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<FormPushButton>(pressed, includeSelf: true) is not null) return null;
        // One click only selects a text field. A character typed then goes into it, as the text that follows this key.
        if (e.Source is MainWindow or ScrollViewer or DocumentSurface && _doc is not null && !ShortcutsOverlay.IsVisible && !AboutOverlay.IsVisible
            && ActiveViewer.CanTypeIntoSelectedFormFieldExt && FormFieldTypeAhead.StartsEditing(e.Key, e.KeyModifiers, e.KeySymbol is [var typed] ? typed : '\0')
            && ActiveViewer.BeginTypedFormFieldEditExt()) return null;
        bool typing = e.Source is Avalonia.Controls.TextBox { IsReadOnly: false };
        if (!KeyboardShortcutsEnabled)
        {
            bool staysOn = ShortcutTogglePolicy.StaysOn(e.Key, e.KeyModifiers, Key.None, ShortcutsOverlay.IsVisible || AboutOverlay.IsVisible);
            if (staysOn) StayOnShortcut(e.Key);
            e.Handled = staysOn || ShortcutTogglePolicy.SuppressWhenDisabled(e.Key, typing);
            return null;
        }
        ShowHeldLayer(e.Key, down: true);
        var (key, modifiers, system, swallow) = TranslateShortcut(e.Key, e.KeyModifiers, Key.None);
        if (key == Key.System) key = system;
        bool moved = key != e.Key || modifiers != e.KeyModifiers;
        if (!moved && !swallow) return e;
        if (typing && EditableTextShortcutPolicy.KeepInTextBox(e.Key, e.KeyModifiers)) return null;
        // The key a command moved away from does nothing now.
        if (swallow) { e.Handled = true; return null; }
        return new KeyEventArgs { RoutedEvent = e.RoutedEvent, Source = e.Source, Key = key, KeyModifiers = modifiers };
    }

    /// <summary>The map shows the keys of the Ctrl, Shift and Alt being held. A modifier's own press does not count itself yet, and its
    /// release still does.</summary>
    private void ShowHeldLayer(Key key, bool down)
    {
        KeyModifiers own = key switch
        {
            Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
            Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
            Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt,
            _ => KeyModifiers.None,
        };
        if (own == KeyModifiers.None) return;
        var held = System.Windows.Input.Keyboard.Modifiers;
        System.Windows.Input.Keyboard.Modifiers = down ? held | own : held & ~own;
        KbSyncLayerFromModifiers();
    }

    private void ToggleShortcutsCard()
    {
        if (ShortcutsOverlay.IsVisible) FadeOverlayOut(ShortcutsOverlay); else ShowShortcutsOverlayExclusive();
    }

    private void ToggleAboutCard()
    {
        if (AboutOverlay.IsVisible) CloseAboutOverlay(); else ShowAboutOverlay();
    }
}
