// Kit/Compat/Grids.cs for one view with its windows stacked in it (SINGLEVIEW): the same members, with a window found among the
// layers of the view and not as a top-level window of its own, and the clipboard's wait made the platform's. The kit's copy is the
// source; a change there comes here too.
using System.Windows;
using Avalonia.VisualTree;
namespace KillerFamily.Compat;

public sealed class RowFinder(Avalonia.Controls.Control owner)
{
    public Avalonia.Controls.Control? ContainerFromItem(object item) => owner is ItemsControl list ? list.ContainerFromItem(item)
        : owner.GetVisualDescendants().OfType<DataGridRow>().FirstOrDefault(r => r.IsVisible && ReferenceEquals(r.DataContext, item));
}
public static class GridExtensions
{
    extension(DataGridRow row) { public object? Item => row.DataContext; }
    extension(ItemsControl)
    {
        public static Avalonia.Controls.Control? ContainerFromElement(DataGrid grid, AvaloniaObject? inside) =>
            inside is Visual v && grid.IsVisualAncestorOf(v) ? v.FindAncestorOfType<DataGridRow>(true) : null;
    }
    extension(Avalonia.Controls.DataGridColumnHeader header)
    {
        /// <summary>Avalonia keeps a header's column to itself, so it is found by what the header shows.</summary>
        public DataGridColumn? Column => header.Content is { } shown ? header.FindAncestorOfType<DataGrid>()?.Columns.FirstOrDefault(c => Equals(c.Header, shown)) : null;
    }
    extension(DataGrid grid) { public void ScrollIntoView(object item) => grid.ScrollIntoView(item, null); }
    extension(ScrollViewer viewer) { public bool CanContentScroll => false; }
    /// <summary>Where a row starts. Avalonia works it out as WPF does but keeps it to itself.</summary>
    extension(Avalonia.Controls.RowDefinition row) { public double Offset => FinalOffset(row); }
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "get_FinalOffset")]
    private static extern double FinalOffset(Avalonia.Controls.DefinitionBase definition);
    extension(Window)
    {
        /// <summary>The app window around an element, also from inside an open menu: the layer it is in, or the one the menu
        /// was opened from.</summary>
        public static Window? GetWindow(Visual? element)
        {
            for (Visual? at = element; at != null;)
            {
                if (at.FindAncestorOfType<Window>(includeSelf: true) is { } window) return window;
                // A menu or popup is a top level of its own; its window is the one the popup belongs to.
                at = TopLevel.GetTopLevel(at) is PopupRoot { Parent: Popup popup } ? popup.PlacementTarget ?? popup.Parent as Visual : null;
            }
            // An element not shown yet belongs to the window on top.
            return element == null ? null : ViewHost.Top as Window;
        }
    }
    extension(Avalonia.Application app)
    {
        public List<Window> Windows => [.. ViewHost.Open.OfType<Window>()];
    }
    extension(Avalonia.Controls.ToolTip) { /// <summary>A tooltip loads each time it shows.</summary>
        public static RoutedEvent OpenedEvent => Avalonia.Controls.Control.LoadedEvent; }
    extension(EventManager)
    {
        public static void RegisterClassHandler(Type type, RoutedEvent routed, RoutedEventHandler handler) => routed.AddClassHandler(type, (s, e) => handler(s!, e));
    }
}
public static class Clipboard
{
    private static Avalonia.Input.Platform.IClipboard? Board => TopLevel.GetTopLevel(ViewHost.Root)?.Clipboard;
    public static bool ContainsText() => Board != null;
    /// <summary>Other programs hand text over in their own time, so this waits, with the app still running.</summary>
    public static string GetText()
    {
        if (Board is not { } board) return "";
        var asked = Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(board);
        var waited = Task.WhenAny(asked, Task.Delay(2000));
        ViewHost.WaitWhile(() => !waited.IsCompleted);
        return asked.IsCompletedSuccessfully ? asked.Result ?? "" : "";
    }
    public static void SetText(string text) { if (Board is { } board) _ = Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(board, text); }
}
