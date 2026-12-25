// The data grid, window and clipboard members the shared files call by WPF's names.
using System.Windows;
using Avalonia.VisualTree;
namespace KillerFamily.Compat;

#if !NO_TABLES
public sealed class RowFinder(Avalonia.Controls.Control owner)
{
    public Avalonia.Controls.Control? ContainerFromItem(object item) => owner is ItemsControl list ? list.ContainerFromItem(item)
        : owner.GetVisualDescendants().OfType<DataGridRow>().FirstOrDefault(r => r.IsVisible && ReferenceEquals(r.DataContext, item));
}
#endif
public static class GridExtensions
{
#if !NO_TABLES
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
#endif
    extension(ScrollViewer viewer) { public bool CanContentScroll { get => false; set { } } }
    /// <summary>Lists here always scroll by the pixel, which is what turning content scrolling off asks WPF for.</summary>
    extension(ScrollViewer) { public static void SetCanContentScroll(AvaloniaObject e, bool on) { } }
    /// <summary>WPF sets the rows' content alignment on the list; here each row has its own, so the list hands it down by style.</summary>
    extension(Avalonia.Controls.ItemsControl list)
    {
        public HorizontalAlignment HorizontalContentAlignment
        {
            set => list.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.Is<Avalonia.Controls.ListBoxItem>(x))
            {
                Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.ContentControl.HorizontalContentAlignmentProperty, value) },
            });
        }
    }
    /// <summary>Where a row starts. Avalonia works it out as WPF does but keeps it to itself.</summary>
    extension(Avalonia.Controls.RowDefinition row) { public double Offset => FinalOffset(row); }
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "get_FinalOffset")]
    private static extern double FinalOffset(Avalonia.Controls.DefinitionBase definition);
    extension(Avalonia.Controls.Window)
    {
        /// <summary>The app window around an element, also from inside an open menu.</summary>
        public static Window? GetWindow(Visual? element)
        {
            for (var top = element == null ? null : TopLevel.GetTopLevel(element); top != null; top = top is PopupRoot popup ? popup.ParentTopLevel : null)
                if (top is Window window) return window;
            return null;
        }
    }
    extension(Avalonia.Application app)
    {
        public List<Window> Windows => (app.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<Window>().ToList() ?? [];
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
    private static Avalonia.Input.Platform.IClipboard? Board => Avalonia.Application.Current?.MainWindow?.Clipboard;
    public static bool ContainsText() => Board != null;
    /// <summary>Other programs hand text over in their own time, so this waits, with the window still running.</summary>
    public static string GetText()
    {
        if (Board is not { } board) return "";
        var asked = Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(board);
        var frame = new Avalonia.Threading.DispatcherFrame();
        _ = Task.WhenAny(asked, Task.Delay(2000)).ContinueWith(_ => frame.Continue = false);
        if (!asked.IsCompleted) Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
        return asked.IsCompletedSuccessfully ? asked.Result ?? "" : "";
    }
    public static void SetText(string text) { if (Board is { } board) _ = Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(board, text); }
}
