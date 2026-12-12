using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerPDF.Shell
{
    /// <summary>
    /// APP-OWNED: KillerPDF's side of the kit window card (Shell/SystemMenu.cs). The card takes the
    /// same text options as the app's other code-built menus, and the app fills the card's three free
    /// spots: Full screen beside Move and Size, then the toolbar and page navigation buttons toggles
    /// before Close, so the card is a square of nine (Steve 2026-11-27).
    /// </summary>
    public partial class MainWindow
    {
        partial void CustomizeSystemMenu(ContextMenu menu)
        {
            TextOptions.SetTextFormattingMode(menu, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(menu, TextRenderingMode.Grayscale);
        }

        partial void AddSystemMenuTiles(List<List<KillerFamily.Controls.CardTile>> groups)
        {
            // The page card's own Full Screen tile (ViewTiles), so the icon, F11 and the filled state match there.
            groups[1].Add(KitTile(ViewTiles()[0]));
            // The toolbar toggle is always here: with the toolbar hidden, its own right-click card (where Hide
            // toolbar lives) is gone too, and this card is still a right-click away.
            groups[2].InsertRange(0,
            [
                ToolbarTile(Loc("Str_Toolbar_Show"), GestureFor("Alt:M"), !_toolbarHidden, ToggleToolbarHidden),
                PageNavigationTile(Loc("Str_NavigationButtons_Show"), Loc("Str_NavigationButtons_Tile"),
                    GestureFor("AltShift:N"), PageNavigationButtonsEnabled, TogglePageNavigationButtons),
            ]);
        }

        /// <summary>The toolbar toggle, filled while the toolbar shows, the way the page buttons tile works. E700 is
        /// the three-bar menu glyph.</summary>
        internal static KillerFamily.Controls.CardTile ToolbarTile(string caption, string? keys, bool shown, System.Action toggle)
            => new(char.ConvertFromUtf32(0xE700), caption, keys, toggle) { Checked = shown };

        /// <summary>The page navigation buttons toggle, filled while the buttons are on. E76C is the next page
        /// button's own chevron (MainWindow.xaml NextPageBtn), turned as that one is right to left. The full sentence is the tooltip and accessible
        /// name; the tile shows the short caption, which fits without trimming.</summary>
        internal static KillerFamily.Controls.CardTile PageNavigationTile(string caption, string shown, string? keys, bool on, System.Action toggle)
            => new(Controls.SideArrow.For(char.ConvertFromUtf32(0xE76C), Services.LayoutDirection.Current), caption, keys, toggle) { Checked = on, Shown = shown };

        partial void SystemMenuOpening() => SyncPageNavigationButtons();
    }
}
