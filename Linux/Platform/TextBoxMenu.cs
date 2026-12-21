// The right-click menu of a text box: Cut, Copy, Paste and Select All, as Windows text boxes have
// (Controls.xaml's TextInputContextMenu). The toolkit's text boxes have none, so a right-click fell through to the menu of
// whatever sat under the box, such as the page list's.
using Avalonia.Interactivity;

namespace KillerPDF;

internal static class TextBoxMenu
{
    /// <summary>The menus made here, so a box with a menu of its own keeps it.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ContextMenu, Avalonia.Controls.TextBox> Made = new();

    /// <summary>Gives every text box without a menu of its own this one, made on its first right-click.</summary>
    internal static void Watch()
    {
        // Shift+F10 and the menu key, which the toolkit does not turn into a request for the menu here. The menu key opens on
        // its release, as the window's own menus do (MainWindow.cs): the toolkit takes the release for closing a card already up.
        void ByKey(Avalonia.Controls.TextBox box, Avalonia.Input.KeyEventArgs e)
        {
            if (Ours(box) is not { } menu) return;
            e.Handled = true;
            Refresh(menu, box);
            menu.Open(box);
        }
        Avalonia.Input.InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, e) =>
        {
            if (e.Key == Avalonia.Input.Key.F10 && e.KeyModifiers == Avalonia.Input.KeyModifiers.Shift) ByKey(box, e);
        });
        Avalonia.Input.InputElement.KeyUpEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Apps && e.KeyModifiers == Avalonia.Input.KeyModifiers.None && Ours(box) is { IsOpen: false }) ByKey(box, e);
        });
        Avalonia.Controls.Control.ContextRequestedEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, _) =>
        {
            if (Ours(box) is { } menu) Refresh(menu, box);
        }, RoutingStrategies.Tunnel);
        // The right button. A WPF text box keeps its release to itself, so the right-click menus of what holds it, such as the
        // sidebar's, never see it; the toolkit's text box lets it go on up, where it opened them over this one.
        Avalonia.Input.InputElement.PointerReleasedEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, e) =>
        {
            if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Right || Ours(box) is not { } menu) return;
            e.Handled = true;
            Refresh(menu, box);
            menu.Open(box);
        });
    }

    /// <summary>The box's menu when it is one of these, made now when the box has none.</summary>
    private static ContextMenu? Ours(Avalonia.Controls.TextBox box)
    {
        if (box.ContextFlyout is not null) return null;
        if (box.ContextMenu is null) box.ContextMenu = Build(box);
        return box.ContextMenu is ContextMenu menu && Made.TryGetValue(menu, out _) ? menu : null;
    }

    private static ContextMenu Build(Avalonia.Controls.TextBox box)
    {
        var menu = new ContextMenu { MinWidth = 244, MaxWidth = 244 };
        // A menu inherits text settings from the box it opens on, and the page number box centers its text.
        menu.SetValue(Avalonia.Controls.TextBlock.TextAlignmentProperty, Avalonia.Media.TextAlignment.Left);
        menu.Items.Add(Row("Str_Ctx_Cut", "\uE8C6", box.Cut));
        menu.Items.Add(Row("Str_Ctx_Copy", "\uE8C8", box.Copy));
        menu.Items.Add(Row("Str_Ctx_Paste", "\uE77F", box.Paste));
        menu.Items.Add(new Avalonia.Controls.Separator());
        menu.Items.Add(Row("Str_Ctx_SelectAll", "\uE8B3", box.SelectAll));
        Made.Add(menu, box);
        return menu;
    }

    /// <summary>A read-only box, a password box and an empty selection each rule some rows out, as in WPF.</summary>
    private static void Refresh(ContextMenu menu, Avalonia.Controls.TextBox box)
    {
        var rows = menu.Items.OfType<Avalonia.Controls.MenuItem>().ToArray();
        rows[0].IsEnabled = box.CanCut;
        rows[1].IsEnabled = box.CanCopy;
        rows[2].IsEnabled = box.CanPaste;
        rows[3].IsEnabled = !string.IsNullOrEmpty(box.Text);
    }

    private static MenuItem Row(string header, string glyph, Action act)
    {
        // The plain menu look with the glyph as the icon, as Windows dresses this menu (Controls/DocumentInfoDialog.cs).
        var row = new MenuItem { Icon = glyph };
        row.SetResourceReference(Avalonia.Controls.MenuItem.HeaderProperty, header);
        row.Click += (_, _) => act();
        return row;
    }
}
