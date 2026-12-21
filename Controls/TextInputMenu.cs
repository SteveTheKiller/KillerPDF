using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerFamily.Controls;

namespace KillerPDF.Controls
{
    /// <summary>Gives every plain text box in the app the family text card in place of the stock Cut/Copy/Paste list:
    /// Cut, Copy and Paste over Undo, Redo and Select All, as tiles on the family card (CardBuilder), three by two,
    /// with no header, since the card acts on the box just right-clicked and a title would only repeat it. Class
    /// handlers cover explicit styles and controls built in code. A box that sets its own ContextMenu keeps it, so a
    /// rich editor with its own card is left alone. The card is filled as it opens, so a tile whose command can't run
    /// is dimmed: Cut and Copy with nothing selected or in a password box, Cut and Paste in a read-only box, and Undo
    /// and Redo until the box has an edit to take back or do again. On Windows it covers TextBox, RichTextBox and
    /// PasswordBox; on Linux, TextBox, which is the password box there too.</summary>
    internal static class TextInputMenu
    {
        /// <summary>The Tag on a card this class fills.</summary>
        internal const string Tag = "TextInputCard";

        /// <summary>The width the family cards give CardBuilder.Menu (320 with the 44 of halo). The three columns fill it.</summary>
        private const double CardWidth = 276;

        private static bool _registered;

        internal static void Register()
        {
            if (_registered) return;
            _registered = true;
#if NET48 || WINDOWS
            Register(typeof(TextBoxBase));
            Register(typeof(PasswordBox));
#else
            // The card is in place before any request: one made during a right-click is too late for that click to open,
            // so the box's first right-click showed nothing and only a second one opened the card.
            Avalonia.Controls.Control.LoadedEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, _) => Assign(box), handledEventsToo: true);
            // One request covers the right button, the Apps key and Shift+F10, and it reaches the box before its menu opens.
            Avalonia.Input.InputElement.ContextRequestedEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, _) =>
            {
                Assign(box);
                Fill(box);
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
#endif
        }

#if NET48 || WINDOWS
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
        /// e.Key alone never sees Shift+F10. Ctrl+Shift+F10 is left to the app.</summary>
        internal static bool OpensCard(Key key, Key systemKey, ModifierKeys modifiers) =>
            key == Key.Apps || (key == Key.System ? systemKey : key) == Key.F10 && modifiers == ModifierKeys.Shift;
#endif

        private static void Assign(object sender)
        {
            if (sender is Control box && box.ContextMenu == null)
                box.ContextMenu = new ContextMenu { Tag = Tag };
        }

        private static void Fill(object sender)
        {
            if (sender is Control { ContextMenu: { Tag: Tag } menu } box) Fill((ContextMenu)menu, box);
        }

        /// <summary>What a tile runs on its box, and whether it can run now.</summary>
        private readonly record struct BoxCommand(System.Action<Control> Run, System.Func<Control, bool> Can);

#if NET48 || WINDOWS
        private static BoxCommand Of(RoutedUICommand command) => new(box => command.Execute(null, box), box => command.CanExecute(null, box));

        private static readonly BoxCommand Cut = Of(ApplicationCommands.Cut), Copy = Of(ApplicationCommands.Copy),
            Paste = Of(ApplicationCommands.Paste), Undo = Of(ApplicationCommands.Undo), Redo = Of(ApplicationCommands.Redo),
            SelectAll = Of(ApplicationCommands.SelectAll);
#else
        // Avalonia's TextBox carries its own edit commands and says when each can run; a password box can't cut or copy.
        private static BoxCommand Of(System.Action<Avalonia.Controls.TextBox> run, System.Func<Avalonia.Controls.TextBox, bool> can) =>
            new(box => { if (box is Avalonia.Controls.TextBox text) run(text); }, box => box is Avalonia.Controls.TextBox text && can(text));

        private static readonly BoxCommand Cut = Of(b => b.Cut(), b => b.CanCut), Copy = Of(b => b.Copy(), b => b.CanCopy),
            Paste = Of(b => b.Paste(), b => b.CanPaste), Undo = Of(b => b.Undo(), b => b.CanUndo), Redo = Of(b => b.Redo(), b => b.CanRedo),
            SelectAll = Of(b => b.SelectAll(), b => b.Text is { Length: > 0 });
#endif

        /// <summary>Fills a text box's card for the box as it is now, for the opening card and for tests. Each tile's Id
        /// is cut, copy, paste, undo, redo or selectall.</summary>
        internal static ContextMenu Fill(ContextMenu menu, Control box)
        {
            menu.Items.Clear();
            menu.SetResourceReference(FrameworkElement.StyleProperty, "CardMenu");
            menu.MinWidth = menu.MaxWidth = CardWidth + 44;
            // The card reads in the app's language, not the box's. A box that holds code or a log is pinned left to
            // right for its text, and its card inherited that, so in Arabic it opened rightward with its tiles backward.
            if (Window.GetWindow(box) is Window window) menu.FlowDirection = window.FlowDirection;
            CardTile Act(string id, string glyph, string caption, string keys, BoxCommand command) =>
                new(glyph, Loc(caption), keys, () => { box.Focus(); command.Run(box); }, Enabled: command.Can(box)) { Id = id };
            var tiles = new[]
            {
                Act("cut", "\uE8C6", "Str_Ctx_Cut", "Ctrl+X", Cut),
                Act("copy", "\uE8C8", "Str_Ctx_Copy", "Ctrl+C", Copy),
                Act("paste", "\uE77F", "Str_Ctx_Paste", "Ctrl+V", Paste),
                Act("undo", "\uE7A7", "Str_Kb_Undo", "Ctrl+Z", Undo),
                Act("redo", "\uE7A6", "Str_Kb_Redo", "Ctrl+Y", Redo),
                Act("selectall", "\uE8B3", "Str_Ctx_SelectAll", "Ctrl+A", SelectAll),
            };
            menu.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(menu, Loc("Str_Card_Actions"), new[] { tiles }), new Thickness(0)));
            return menu;
        }

        private static string Loc(string key) => Application.Current?.TryFindResource(key) as string ?? key;
    }
}
