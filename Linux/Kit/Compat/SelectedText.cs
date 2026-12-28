using System.Runtime.CompilerServices;
using Avalonia;

namespace KillerFamily.Compat;

/// <summary>Keeps a closed list's text up to date. WPF shows the chosen entry's new text when the language changes;
/// Avalonia copies the text when the entry is chosen, and went on showing the old language.</summary>
internal static class SelectedText
{
    /// <summary>Call once, before the first window opens.</summary>
    internal static void Track() => Avalonia.Controls.ContentControl.ContentProperty.Changed.AddClassHandler<Avalonia.Controls.ComboBoxItem>((item, _) =>
    {
        // The entry belongs to its list from the start, also while the list was never opened.
        if (item.Parent is Avalonia.Controls.ComboBox list && list.SelectedItem == item) Update(list, item);
    });

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "UpdateSelectionBoxItem")]
    private static extern void Update(Avalonia.Controls.ComboBox list, object? item);
}
