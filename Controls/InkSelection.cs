using System.Windows.Controls;
using System.Windows.Data;

namespace KillerPDF.Controls;

/// <summary>A selection for boxes on a page, whose letters have the document's color and not the theme's.</summary>
internal static class InkSelection
{
    /// <summary>Selected words keep the box's own letter color, also when it changes, on a selection light enough to read
    /// them on. The theme's selection would give them its letter color, near white on a white page in the dark themes.</summary>
    internal static void Follow(Control box)
    {
        BindingOperations.SetBinding(box, TextBox.SelectionTextBrushProperty, new Binding(nameof(Control.Foreground)) { Source = box });
        // Without this, WPF fills it at full strength while words are drawn over their selection (SelectedWords).
        if (box is TextBox text) text.SelectionOpacity = 0.4;
        else if (box is PasswordBox secret) secret.SelectionOpacity = 0.4;
    }
}
