using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerPDF.Services;
using KillerPDF.Shell;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The family language picker (Killendar's): every language in two columns, native name on the
    /// left and locale code on the right, as radio rows in the button's own ContextMenu. Rebuilt on
    /// each open so the current locale is the checked row. A pick leaves it open; a pick across reading
    /// directions turns it and moves it to the rail's new side (2026-12-08).
    /// </summary>
    internal sealed class LanguageMenu
    {
        // English pinned first; the rest alphabetical by locale code. Native names are written as
        // escapes so this file stays pure ASCII - a literal glyph does not survive every tool.
        private static readonly (Locale Loc, string Name, string Code)[] Languages =
        [
            (Locale.EnUS, "English", "en-US"),
            (Locale.Ar,   "\x0627\x0644\x0639\x0631\x0628\x064A\x0629", "ar"),
            (Locale.Bn,   "\u09AC\u09BE\u0982\u09B2\u09BE", "bn"),
            (Locale.CsCZ, "\u010Ce\u0161tina", "cs-CZ"),
            (Locale.De,   "Deutsch", "de-DE"),
            (Locale.Es,   "Espa\u00F1ol", "es"),
            (Locale.FaIR, "\u0641\u0627\u0631\u0633\u06CC", "fa-IR"),
            (Locale.Fr,   "Fran\u00E7ais", "fr-FR"),
            (Locale.HeIL, "\u05E2\u05D1\u05E8\u05D9\u05EA", "he-IL"),
            (Locale.HiIN, "\u0939\u093F\u0928\u094D\u0926\u0940", "hi-IN"),
            (Locale.HuHU, "Magyar", "hu-HU"),
            (Locale.IdID, "Bahasa Indonesia", "id-ID"),
            (Locale.ItIT, "Italiano", "it-IT"),
            (Locale.JaJP, "\u65E5\u672C\u8A9E", "ja-JP"),
            (Locale.KkKZ, "\u049A\u0430\u0437\u0430\u049B\u0448\u0430", "kk-KZ"),
            (Locale.KoKR, "\uD55C\uAD6D\uC5B4", "ko-KR"),
            (Locale.NbNO, "Norsk bokm\u00E5l", "nb-NO"),
            (Locale.PlPL, "Polski", "pl-PL"),
            (Locale.PtBR, "Portugu\u00EAs (Brasil)", "pt-BR"),
            (Locale.RuRU, "\u0420\u0443\u0441\u0441\u043A\u0438\u0439", "ru-RU"),
            (Locale.SlSI, "Sloven\u0161\u010Dina", "sl-SI"),
            (Locale.SvSE, "Svenska", "sv-SE"),
            (Locale.TrTR, "T\u00FCrk\u00E7e", "tr-TR"),
            (Locale.UkUA, "\u0423\u043A\u0440\u0430\u0457\u043D\u0441\u044C\u043A\u0430", "uk-UA"),
            (Locale.UrPK, "\u0627\u0631\u062F\u0648", "ur-PK"),
            (Locale.ViVN, "Ti\u1EBFng Vi\u1EC7t", "vi-VN"),
            (Locale.ZhCN, "\u4E2D\u6587 (\u7B80\u4F53)", "zh-CN"),
            (Locale.ZhTW, "\u4E2D\u6587 (\u7E41\u9AD4)", "zh-TW"),
        ];

        private readonly ContextMenu _menu;
        private readonly FrameworkElement _button;
        private readonly FrameworkElement _pane;
        private readonly Action _localeChanged;

        internal LanguageMenu(ContextMenu menu, FrameworkElement button, FrameworkElement contentPane,
                              Action localeChanged)
        {
            _menu = menu;
            _button = button;
            _pane = contentPane;
            _localeChanged = localeChanged;
            _button.ContextMenuOpening += (_, e) => { e.Handled = true; Open(); };
        }

        /// <summary>Rebuilds the items and opens the menu beside its button, inside the content
        /// pane (Shell/FlyoutPlacement.cs), with the family fade.</summary>
        internal void Open()
        {
            if (_menu.IsOpen) { _menu.IsOpen = false; return; }
            Build();
            FlyoutPlacement.UsePane(_pane);
            FlyoutPlacement.Attach(_menu, null);   // a big menu: always the pane corner
            _menu.IsOpen = true;
            Anim.FadeIn(_menu);
        }

        private void Build()
        {
            _menu.Items.Clear();
            _menu.Padding = new Thickness(0);   // the columns' margin is the whole 8px edge, as in the theme menu
            var current = LocaleManager.Current;

            // Two columns, so the last row stays on screen in a short window. The left column fills
            // first, which keeps reading order and English at the top.
            // Each hover row sits 8px from the card's outer edge (family rule): the 1px border, then 15 left
            // less the row's -8, 7 top and bottom, and 5 right plus the row's own 2.
            var columns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(15, 7, 5, 7) };
            // 226 = the old 200 plus the 18px flag and its 8px gap, so long names keep their room.
            var left = new StackPanel { Width = 226 };
            var right = new StackPanel { Width = 226 };
            var divider = new Border
            {
                Width = 1,
                // 8px from the line to the hover box on both sides: the right column's rows reach 8px back past their column.
                Margin = new Thickness(6, 8, 16, 8),
                Opacity = 0.18,
                IsHitTestVisible = false,
                OpacityMask = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0),
                        new GradientStop(Colors.Black, 0.15),
                        new GradientStop(Colors.Black, 0.85),
                        new GradientStop(Colors.Transparent, 1),
                    },
                },
            };
            divider.SetResourceReference(Border.BackgroundProperty, "TextBrush");
            columns.Children.Add(left);
            columns.Children.Add(divider);
            columns.Children.Add(right);
            // The rows take the language lists' spacing (any other two-column language list in the app uses
            // RowMargin and RowPadding too) in place of the flyout rows' (on 98SE those are packed menu rows).
            // Horizontal padding stays the radio row's.
            var radioPad = (Thickness)Application.Current.FindResource("ThemeRadioPadding");
            columns.Resources["ThemeRadioMargin"] = RowMargin;
            columns.Resources["ThemeRadioPadding"] = RowPadding(radioPad.Left, radioPad.Right);

            // Only the languages this app builds in, so no row leaves it on English (ShippedLanguages.cs).
            var shipped = Array.FindAll(Languages, l => ShippedLanguages.Ships(LocaleManager.FileFor(l.Loc)));
            int half = (shipped.Length + 1) / 2;
            int index = 0;
            foreach (var (loc, name, code) in shipped)
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var flag = LanguageFlags.Badge(loc);
                flag.Margin = new Thickness(0, 0, 8, 0);
                var nameBlock = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
                // Each name reads in its own language's direction, so the Brazilian Portuguese name keeps
                // its parentheses in a right-to-left menu and the Arabic name keeps its order in a left-to-right one.
                nameBlock.FlowDirection = LayoutDirection.For(new System.Globalization.CultureInfo(code));
                Grid.SetColumn(nameBlock, 1);
                var codeBlock = new TextBlock
                {
                    Text = code,
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                codeBlock.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                Grid.SetColumn(codeBlock, 2);
                grid.Children.Add(flag);
                grid.Children.Add(nameBlock);
                grid.Children.Add(codeBlock);

                var item = new RadioButton
                {
                    Content = grid,
                    Tag = loc,
                    GroupName = "LangGroup",
                    Style = (Style)Application.Current.FindResource("ThemeRadio"),
                    IsChecked = loc == current,
                };
                item.Checked += LocaleItem_Checked;
                (index++ < half ? left : right).Children.Add(item);
            }
            // The rows' 8px gap is for between rows; under the last one it would double the bottom edge.
            foreach (var column in new[] { left, right })
                if (column.Children.Count > 0 && column.Children[^1] is FrameworkElement last)
                    last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);

            // A raw panel added to a ContextMenu is wrapped in the normal MenuItem template, which
            // reserves an icon gutter and row padding around the WHOLE picker. PanelMenuItem is the
            // shared gutter-free container for custom menu panels like this one.
            _menu.Items.Add(new MenuItem
            {
                Header = columns,
                StaysOpenOnClick = true,
                Style = (Style)Application.Current.FindResource("PanelMenuItem"),
            });
        }

        /// <summary>The gap under a row in the two-column language lists, from the theme.</summary>
        internal static Thickness RowMargin => (Thickness)Application.Current.FindResource("LanguageRowMargin");

        /// <summary>A language-list row's padding: the theme's top and bottom with the caller's sides.</summary>
        internal static Thickness RowPadding(double left, double right)
        {
            var pad = (Thickness)Application.Current.FindResource("LanguageRowPadding");
            return new Thickness(left, pad.Top, right, pad.Bottom);
        }

        private void LocaleItem_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton { Tag: Locale loc } || loc == LocaleManager.Current) return;
            var before = LayoutDirection.Current;
            LocaleManager.Apply(loc);
            _localeChanged();
            // The family rule: the menu stays open after a pick, so languages can be compared without reopening
            // it. The window turns with the language, but the open menu is a popup of its own that keeps its old
            // direction and corner, so a pick across reading directions reopens it on the rail's new side.
            if (LayoutDirection.Current != before && _menu.IsOpen)
                _menu.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
                {
                    if (!_menu.IsOpen) return;   // closed meanwhile (Esc, a click away): leave it closed
                    _menu.IsOpen = false;
                    Build();
                    FlyoutPlacement.UsePane(_pane);
                    FlyoutPlacement.Attach(_menu, null);
                    _menu.IsOpen = true;
                    // Keyboard users keep their place on the language they just picked.
                    _menu.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
                        CheckedRow(_menu)?.Focus());
                });
        }

        private static RadioButton? CheckedRow(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is RadioButton { IsChecked: true } hit) return hit;
                if (CheckedRow(child) is { } deeper) return deeper;
            }
            return null;
        }
    }
}
