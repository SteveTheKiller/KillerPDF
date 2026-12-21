// The right-click menu of a text box: Cut, Copy, Paste and Select All as tiles on the family card (CardBuilder), the
// look of every other right-click menu in the app. No header: the card acts on the box just right-clicked, and a title
// would only repeat it (Controls.xaml's TextInputContextMenu). The toolkit's text boxes have no menu, so a right-click fell
// through to the menu of whatever sat under the box, such as the page list's.
using Avalonia.Interactivity;
using KillerFamily.Controls;

namespace KillerPDF;

internal static class TextBoxMenu
{
    /// <summary>The cards made here, so a box with a menu of its own keeps it.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ContextMenu, Avalonia.Controls.TextBox> Made = new();

    /// <summary>Gives every text box without a menu of its own this card, made fresh for each opening.</summary>
    internal static void Watch()
    {
        // Shift+F10 and the menu key, which the toolkit does not turn into a request for the menu here. The menu key opens on
        // its release, as the window's own menus do (MainWindow.cs): the toolkit takes the release for closing a card already up.
        Avalonia.Input.InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, e) =>
        {
            if (e.Key == Avalonia.Input.Key.F10 && e.KeyModifiers == Avalonia.Input.KeyModifiers.Shift) Open(box, e);
        });
        Avalonia.Input.InputElement.KeyUpEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Apps && e.KeyModifiers == Avalonia.Input.KeyModifiers.None && box.ContextMenu is not { IsOpen: true }) Open(box, e);
        });
        // The right button. A WPF text box keeps its release to itself, so the right-click menus of what holds it, such as the
        // sidebar's, never see it; the toolkit's text box lets it go on up, where it opened them over this one.
        Avalonia.Input.InputElement.PointerReleasedEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, e) =>
        {
            if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Right) Open(box, e);
        });
    }

    private static void Open(Avalonia.Controls.TextBox box, RoutedEventArgs e)
    {
        if (box.ContextFlyout is not null) return;
        if (box.ContextMenu is { } had && (had is not ContextMenu mine || !Made.TryGetValue(mine, out _))) return;   // a menu of its own
        e.Handled = true;
        _ = OpenAsync(box);
    }

    private static async Task OpenAsync(Avalonia.Controls.TextBox box)
    {
        // Paste is offered only with text to paste, as WPF's own check does on Windows.
        bool text = false;
        if (Avalonia.Controls.TopLevel.GetTopLevel(box)?.Clipboard is { } board)
        {
            var asked = Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(board);
            text = await Task.WhenAny(asked, Task.Delay(1000)) == asked && !string.IsNullOrEmpty(await asked);
        }
        // Made again each time: a tile is dimmed or not when it is made, and the selection and clipboard change between openings.
        var card = Build(box, text);
        box.ContextMenu = card;
        // Let go of it once it closes, or the toolkit reopens the old card, with its old dimming, on the next right-click.
        card.Closed += (_, _) => { if (ReferenceEquals(box.ContextMenu, card)) box.ContextMenu = null; };
        card.Open(box);
    }

    /// <summary>A read-only box, a password box and an empty selection each rule some tiles out, as in WPF.</summary>
    private static ContextMenu Build(Avalonia.Controls.TextBox box, bool clipboardHasText)
    {
        // Two by two, as the tray card puts four tiles (CloseToTray.cs): two columns as wide as the page card's three are, so
        // the tiles keep their size and the card fits the grid.
        var card = CardBuilder.Menu((CardWidth - CardPadding) / CardBuilder.CardColumns * 2 + CardPadding);
        // A card inherits text settings from the box it opens on, and the page number box centers its text.
        card.SetValue(Avalonia.Controls.TextBlock.TextAlignmentProperty, Avalonia.Media.TextAlignment.Left);
        CardTile[] tiles =
        [
            new("\uE8C6", Loc("Str_Ctx_Cut"), "Ctrl+X", box.Cut, Enabled: box.CanCut),
            new("\uE8C8", Loc("Str_Ctx_Copy"), "Ctrl+C", box.Copy, Enabled: box.CanCopy),
            new("\uE77F", Loc("Str_Ctx_Paste"), "Ctrl+V", box.Paste, Enabled: box.CanPaste && clipboardHasText),
            new("\uE8B3", Loc("Str_Ctx_SelectAll"), "Ctrl+A", box.SelectAll, Enabled: !string.IsNullOrEmpty(box.Text)),
        ];
        card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, Loc("Str_Card_Actions"), [tiles], columns: 2), new Avalonia.Thickness(0)));
        Made.Add(card, box);
        return card;
    }

    /// <summary>The width the page card and the tray card give CardBuilder.Menu (PageCard.cs: 320 with the 44 of halo), and the
    /// CardMenu theme's padding on both sides inside it.</summary>
    private const double CardWidth = 276, CardPadding = 14;

    private static string Loc(string key) => Avalonia.Application.Current!.TryGetResource(key, null, out var value) && value is string text ? text : key;
}
