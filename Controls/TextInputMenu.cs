using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerFamily.Controls;

namespace KillerPDF.Controls
{
    /// <summary>Gives every TextBox, RichTextBox and PasswordBox in the app the family text card in place of the
    /// stock Windows Cut/Copy/Paste list: Cut and Copy over Paste and Select All, as tiles on the family card
    /// (CardBuilder), two by two, with no header, since the card acts on the box just right-clicked and a title
    /// would only repeat it. Class handlers cover explicit styles and controls built in code. A box that sets its
    /// own ContextMenu keeps it. The card is filled as it opens, so a tile whose command can't run is dimmed:
    /// Cut and Copy with nothing selected, or in a password box, and Cut and Paste in a read-only box.</summary>
    internal static class TextInputMenu
    {
        /// <summary>The Tag on a card this class fills.</summary>
        internal const string Tag = "TextInputCard";

        /// <summary>The width the family cards give CardBuilder.Menu (320 with the 44 of halo), and the
        /// CardMenu padding on both sides inside it. Two of its three columns make the two by two card.</summary>
        private const double CardWidth = 276, CardPadding = 14;

        private static bool _registered;

        internal static void Register()
        {
            if (_registered) return;
            _registered = true;
            Register(typeof(TextBoxBase));
            Register(typeof(PasswordBox));
        }

        private static void Register(System.Type type)
        {
            EventManager.RegisterClassHandler(type, FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) => Assign(sender)), handledEventsToo: true);
            // WPF may omit Loaded broadcasts for a subtree with no instance lifecycle handlers.
            // Assign before mouse or keyboard context actions, before the stock editor menu opens.
            EventManager.RegisterClassHandler(type, UIElement.PreviewMouseRightButtonDownEvent,
                new MouseButtonEventHandler((sender, _) => Assign(sender)), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler((sender, e) =>
                {
                    if (OpensCard(e.Key, e.SystemKey, Keyboard.Modifiers)) Assign(sender);
                }), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler((sender, _) => Fill(sender)), handledEventsToo: true);
        }

        /// <summary>The Apps key or Shift+F10. WPF reports F10 as Key.System with the F10 in SystemKey, so a check on
        /// e.Key alone never sees Shift+F10.</summary>
        internal static bool OpensCard(Key key, Key systemKey, ModifierKeys modifiers) =>
            key == Key.Apps || (key == Key.System ? systemKey : key) == Key.F10 && modifiers == ModifierKeys.Shift;

        private static void Assign(object sender)
        {
            if (sender is Control box && box.ContextMenu == null)
                box.ContextMenu = new ContextMenu { Tag = Tag };
        }

        private static void Fill(object sender)
        {
            if (sender is Control { ContextMenu: { Tag: Tag } menu } box) Fill(menu, box);
        }

        /// <summary>Fills a text box's card for the box as it is now, for the opening card and for tests.</summary>
        internal static ContextMenu Fill(ContextMenu menu, Control box)
        {
            menu.Items.Clear();
            menu.SetResourceReference(FrameworkElement.StyleProperty, "CardMenu");
            menu.MinWidth = menu.MaxWidth = (CardWidth - CardPadding) / CardBuilder.CardColumns * 2 + CardPadding + 44;
            // The card reads in the app's language, not the box's. A box that holds code or a log is pinned left to
            // right for its text, and its card inherited that, so in Arabic it opened rightward with its tiles backward.
            if (Window.GetWindow(box) is Window window) menu.FlowDirection = window.FlowDirection;
            CardTile Act(string glyph, string caption, string keys, RoutedUICommand command) =>
                new(glyph, Loc(caption), keys, () => { box.Focus(); command.Execute(null, box); },
                    Enabled: command.CanExecute(null, box));
            var tiles = new[]
            {
                Act("\uE8C6", "Str_Ctx_Cut", "Ctrl+X", ApplicationCommands.Cut),
                Act("\uE8C8", "Str_Ctx_Copy", "Ctrl+C", ApplicationCommands.Copy),
                Act("\uE77F", "Str_Ctx_Paste", "Ctrl+V", ApplicationCommands.Paste),
                Act("\uE8B3", "Str_Ctx_SelectAll", "Ctrl+A", ApplicationCommands.SelectAll),
            };
            menu.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(menu, Loc("Str_Card_Actions"), new[] { tiles }, columns: 2), new Thickness(0)));
            return menu;
        }

        private static string Loc(string key) => Application.Current?.TryFindResource(key) as string ?? key;
    }
}
