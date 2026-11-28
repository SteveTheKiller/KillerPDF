using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    // With the toolbar hidden (Alt+M), the "..." button in the title bar opens the Toolbar card: every toolbar
    // command as a tile, in the layout's order, then Customize toolbar and Hide toolbar, filled, which brings
    // the toolbar back. KillerShot's title bar card, brought over (Steve 2026-11-28).
    public partial class MainWindow
    {
        private void TitleToolbarBtn_Click(object sender, RoutedEventArgs e)
        {
            var menu = BuildTitleBarToolbarCard();
            FlyoutPlacement.AttachBelowRight(menu, TitleToolbarBtn);
            menu.IsOpen = true;
        }

        private ContextMenu BuildTitleBarToolbarCard()
        {
            var menu = MakeThemedMenu();
            if (TryFindResource("CardMenu") is Style card) menu.Style = card;
            menu.Items.Add(KillerFamily.Controls.CardBuilder.Header(Loc("Str_Toolbar_Header")));

            var byId = _toolbarUnits.ToDictionary(unit => unit.Id);
            var commands = new List<CardTile>();
            foreach (string id in ToolbarCard.Ids(_toolbarLayout.Left, _toolbarLayout.Right, _toolbarLayout.More))
            {
                if (!byId.TryGetValue(id, out ToolbarUnit? unit)) continue;
                Button target = unit.Main;
                // After the card closes, so a button that opens its own menu or dialog opens it cleanly.
                commands.Add(new(ToolbarCard.TileGlyph(id, unit.Glyph), Loc(unit.LabelKey), unit.Cap, () =>
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                    {
                        if (target.IsEnabled) target.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, target));
                    })), false, target.IsEnabled));
            }
            CardTile[] bar =
            [
                new("\uE771", Loc("Str_Toolbar_Customize"), null, OpenCustomizeToolbar, false, true),
                new("\uE73F", Loc("Str_Toolbar_Hide"), "Alt:M", ToggleToolbarHidden, false, true) { Checked = true },
            ];
            menu.Items.Add(CardSlot(TileGroups(menu, commands, bar), new Thickness(0)));
            return menu;
        }
    }
}
