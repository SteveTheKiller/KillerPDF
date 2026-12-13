// The quieter second line of a list row: muted, and in the row's own text color while the row is selected.
namespace KillerPDF.Controls;

internal static class RowInk
{
    internal static void Follow(TextBlock text)
    {
        text.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        ListBoxItem? row = null;
        void Paint()
        {
            if (row is { IsSelected: true }) text[!TextBlock.ForegroundProperty] = row[!TemplatedControl.ForegroundProperty];
            else text.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        }
        void Changed(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == ListBoxItem.IsSelectedProperty) Paint(); }
        text.AttachedToVisualTree += (_, _) =>
        {
            row = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ListBoxItem>(text);
            if (row == null) return;
            row.PropertyChanged += Changed;
            Paint();
        };
        text.DetachedFromVisualTree += (_, _) => { if (row != null) row.PropertyChanged -= Changed; row = null; };
    }
}
