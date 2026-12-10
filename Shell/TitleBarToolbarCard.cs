using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Threading;
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    // With the toolbar hidden (Alt+M), the "..." button in the title bar opens the Tools card: every toolbar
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
            // Every toolbar command is a long list, so this card is five tiles across instead of the family's three, with
            // narrow tiles whose captions wrap and less padding inside each tile, so the icons sit close together
            // (Steve 2026-12-10). The tiles find their style and caption width by resource key, so this card's own
            // entries apply to it alone. A word wider than a caption still widens every column (CardBuilder.FitLongestWord
            // keeps a caption width the card set for its current width, and grows it when a word needs more).
            menu.MinWidth = menu.MaxWidth = ToolsTileWidth * ToolsColumns + Frame + Halo;
            menu.Resources["CardCaptionWidth"] = ToolsCaptionWidth;
            menu.Resources["CardCaptionWidthFor"] = menu.MaxWidth;
            if (TryFindResource("CardQuickButton") is Style tile)
                menu.Resources["CardQuickButton"] = new Style(typeof(Button), tile)
                {
                    Setters = { new Setter(Control.PaddingProperty, new Thickness(1, 4, 1, 3)) }
                };
            menu.Items.Add(KillerFamily.Controls.CardBuilder.Header(Loc("Str_Toolbar_ToolsHeader")));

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
            // One group, so Customize and Hide fill out the last row instead of starting a short row of their own.
            var breaks = ToolsBreaks(Loc("Str_Toolbar_ToolsBreaks"));
            var kitTiles = commands.Concat(bar).Select(KitTile)
                .Select(t => t with { Shown = WithBreaks(t.Shown ?? t.Caption, breaks) }).ToList();
            var tiles = KillerFamily.Controls.CardBuilder.TileGroups(menu, Loc("Str_Card_Actions"),
                new[] { kitTiles }, ToolsColumns);
            var language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.IetfLanguageTag);
            FitHyphenatedCaptions(menu, kitTiles.Select(t => (t.Shown ?? t.Caption).TrimEnd('.', '…').TrimEnd()), language);
            if (tiles.Child is Panel grid)
                foreach (Button tileButton in grid.Children.OfType<Button>())
                    tileButton.Loaded += (_, _) =>
                    {
                        SplitToolsKeys(tileButton);
                        if (tileButton.Template?.FindName("Caption", tileButton) is TextBlock caption)
                        {
                            caption.Language = language;
                            caption.IsHyphenationEnabled = true;
                        }
                    };
            menu.Items.Add(CardSlot(tiles, new Thickness(0)));
            return menu;
        }

        // WPF's own hyphenation knows English only, so each language lists its caption words too long for these
        // tiles in Str_Toolbar_ToolsBreaks, with "|" where the word may break ("zusammen|führen"). The drawn caption
        // gets a soft hyphen there, which shows as a hyphen only when the line breaks at it; the tile's accessible
        // name and tooltip keep the plain word.
        private static Dictionary<string, string> ToolsBreaks(string list)
        {
            var breaks = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string word in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                breaks.TryAdd(word.Replace("|", ""), word.Replace('|', '­'));
            return breaks;
        }

        private static string WithBreaks(string caption, Dictionary<string, string> breaks)
            => breaks.Count == 0 ? caption
                : string.Join(" ", caption.Split(' ').Select(word => breaks.TryGetValue(word, out string? marked) ? marked : word));

        // The kit widens every column to the longest whole word (CardBuilder.FitLongestWord), so one long German
        // compound made the whole card wide. This card lays each caption out the way its tile will, with its breaks,
        // at the narrow width, and widens the columns only as far as the text still reaches: a word with no break
        // listed, or a language that doesn't hyphenate.
        private static void FitHyphenatedCaptions(ContextMenu menu, IEnumerable<string> captions, XmlLanguage language)
        {
            double need = ToolsCaptionWidth;
            foreach (string text in captions)
            {
                var probe = new TextBlock
                {
                    Text = text, FontFamily = menu.FontFamily, FontSize = 11, Language = language,
                    IsHyphenationEnabled = true, TextWrapping = TextWrapping.WrapWithOverflow, TextAlignment = TextAlignment.Left,
                };
                probe.Measure(new Size(ToolsCaptionWidth, double.PositiveInfinity));
                probe.Arrange(new Rect(0, 0, ToolsCaptionWidth, probe.DesiredSize.Height));
                for (TextPointer? at = probe.ContentStart; at is not null; at = at.GetNextInsertionPosition(LogicalDirection.Forward))
                {
                    Rect edge = at.GetCharacterRect(LogicalDirection.Backward);
                    if (!edge.IsEmpty) need = Math.Max(need, Math.Ceiling(edge.Right));
                }
            }
            menu.MinWidth = menu.MaxWidth = (need + ToolsTileWidth - ToolsCaptionWidth) * ToolsColumns + Frame + Halo;
            menu.Resources["CardCaptionWidth"] = need;
            menu.Resources["CardCaptionWidthFor"] = menu.MaxWidth;
        }

        // A tile this narrow can't fit a chord like "(Ctrl+Shift+O)" on one line, so a chord longer than
        // ToolsKeysOneLine shows on two, broken at the "+" nearest its middle. Only the drawn line changes; the
        // tile's AcceleratorKey, which a screen reader announces, keeps the chord as it is.
        private static void SplitToolsKeys(Button tile)
        {
            string keys = AutomationProperties.GetAcceleratorKey(tile);
            if (keys.Length <= ToolsKeysOneLine || tile.Template?.FindName("Shortcut", tile) is not TextBlock shortcut) return;
            int best = -1;
            for (int i = 0; i < keys.Length - 1; i++)
                if (keys[i] == '+' && (best < 0 || Math.Abs(i + 1 - keys.Length / 2.0) < Math.Abs(best + 1 - keys.Length / 2.0)))
                    best = i;
            if (best >= 0) shortcut.Text = "(" + keys[..(best + 1)] + "\n" + keys[(best + 1)..] + ")";
        }

        private const int ToolsKeysOneLine = 9;

        private const int ToolsColumns = 5;
        // Captions wrap at 58px; the tile adds 3px each side.
        private const double ToolsCaptionWidth = 58;
        private const double ToolsTileWidth = 64;
        // The card's 7px padding and 1px border on each side.
        private const double Frame = 16;
        // The card template's 22px shadow halo on each side, outside its tiles.
        private const double Halo = 44;
    }
}
