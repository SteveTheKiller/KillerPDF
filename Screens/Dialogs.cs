using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace KillerPDF.Screens
{
    /// <summary>Something that covers the whole screen, with a title and a way back at the top.</summary>
    internal class Page : Surface
    {
        protected AppView App { get; }
        protected Kit K => App.Kit;
        protected Words W => App.Kit.W;

        protected Page(AppView app)
        {
            App = app;
            Background = app.Kit.Ground("BackgroundBrush");
            Cover(app.Kit.P);
        }

        /// <summary>Back was asked for. A page with something to lose asks first.</summary>
        internal virtual void Leave() => App.Close(this);

        private Control? _copyright;

        /// <summary>The line at the bottom of the first screens and of About. Nothing else has room for it.</summary>
        protected Control Copyright()
        {
            const string text = "© 2026 Steve the Killer";
            var line = K.Text(text, 13, "MutedTextBrush", TextWrapping.NoWrap);
            (line.Opacity, line.FlowDirection) = (0.8, FlowDirection.LeftToRight);
            var site = K.Button(line, text, () => App.Browse("thekiller.net"), 0);
            (site.Height, site.HorizontalAlignment) = (28, HorizontalAlignment.Stretch);
            AutomationProperties.SetControlTypeOverride(site, AutomationControlType.Hyperlink);
            DockPanel.SetDock(site, Dock.Bottom);
            return _copyright = site;
        }

        /// <summary>Keeps clear of what the system draws over. The keyboard needs the copyright's room.</summary>
        internal void Place()
        {
            Padding = _title == null ? App.Safe : new(App.Safe.Left, App.HeadTop, App.Safe.Right, App.Safe.Bottom);
            _copyright?.IsVisible = !App.IsKeyboardOpen;
            if (_title is not { Child: { } heading }) return;
            _title.Margin = new(TitleGap, 0, 0, 0);
            if (App.Hole is not { } hole) return;
            // Before the camera if it fits there, and otherwise behind it, where there is more room.
            const double start = 6 + Kit.Finger;
            heading.Measure(Size.Infinity);
            if (start + TitleGap + heading.DesiredSize.Width <= hole.Left) return;
            _title.Margin = new(hole.Right + TitleGap - start, 0, 0, 0);
        }

        private const double TitleGap = 6;
        private Viewbox? _title;

        /// <summary>The title row with what the page is for at its end and, below it, whatever scrolls. What is
        /// under the title stays in sight.</summary>
        protected Control Titled(string title, Control content, Control? action = null, Control? under = null, bool scrolls = true)
        {
            var top = new DockPanel { Height = 56, Margin = new(6, 0, 6, 0) };
            var back = K.IconButton("back", W["Kb_Back"], Leave, 18);
            DockPanel.SetDock(back, Dock.Left);
            top.Children.Add(back);
            if (action != null) { DockPanel.SetDock(action, Dock.Right); top.Children.Add(action); }
            var heading = K.Text(title, 20, wrap: TextWrapping.NoWrap);
            AutomationProperties.SetHeadingLevel(heading, 1);
            _title = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(TitleGap, 0, 0, 0), Child = heading };
            top.Children.Add(_title);
            DockPanel.SetDock(top, Dock.Top);
            // A page that is dragged on fills what is left, and does not scroll under the finger.
            Control scroll = scrolls ? Dialogs.Scroll(new Border { Child = content, MaxWidth = 640, Padding = new(18, 0, 18, 24) }) : content;
            if (under == null) return new DockPanel { Children = { top, scroll } };
            DockPanel.SetDock(under, Dock.Top);
            return new DockPanel { Children = { top, under, scroll } };
        }

        protected TextBlock Heading(string text)
        {
            var heading = K.Text(text, 14, "PrimaryBrush");
            heading.Margin = new(0, 18, 0, 2);
            AutomationProperties.SetHeadingLevel(heading, 2);
            return heading;
        }

        /// <summary>One setting: what it is, what that means, and its control at the end.</summary>
        protected Border Line(string title, string? hint, Control? control, Action? pressed = null)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { K.Text(title) } };
            if (hint != null) { var small = K.Text(hint, 12.5, "DimTextBrush"); small.Margin = new(0, 2, 0, 0); words.Children.Add(small); }
            var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Children = { words } };
            if (control != null) { Grid.SetColumn(control, 1); row.Children.Add(control); }
            Control content = row;
            if (pressed != null)
            {
                var tap = K.Button(row, title, pressed, 50);
                tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                tap.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                content = tap;
            }
            return new Border { Child = content, MinHeight = 52, Padding = new(0, 8), BorderBrush = K.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 0, 0, 1) };
        }

        protected static WrapPanel Chips() => new() { ItemSpacing = 6, LineSpacing = 6 };

        private readonly List<Action> _picks = [];

        /// <summary>A setting with no picture of its own, as in KillerNotes: its value and a chevron at the end. A tap
        /// opens the choices with the current one ticked, and the row shows the new value after a choice.</summary>
        protected Border Pick(string title, Func<string> now, Func<IEnumerable<(string Text, bool IsChosen, Action Action)>> choices, string? hint = null)
        {
            var value = new ContentControl();
            Border? line = null;
            void Show()
            {
                string shown = now();
                value.Content = Choice(shown);
                if (line?.Child is Tap tap) AutomationProperties.SetName(tap, title + ", " + shown);
            }
            line = Line(title, hint, value, () => Dialogs.List(App, title,
                choices().Select(c => (c.Text, (string?)null, c.IsChosen, (Action)(() => { c.Action(); Show(); })))));
            Show();
            _picks.Add(Show);
            return line;
        }

        /// <summary>A <see cref="Pick(string, Func{string}, Func{IEnumerable{ValueTuple{string, bool, Action}}}, string?)"/>
        /// row over a set of values, each shown by its name.</summary>
        protected Border Pick<T>(string title, IEnumerable<T> values, Func<T> now, Func<T, string> name, Action<T> choose, string? hint = null) =>
            Pick(title, () => name(now()), () => values.Select(v => (name(v), EqualityComparer<T>.Default.Equals(v, now()), (Action)(() => choose(v)))), hint);

        /// <summary>One of a row of tools, as in KillerNotes' sketch bar: an icon, filled with the accent while it is the
        /// one in use.</summary>
        protected Tap Tool(string icon, string name, bool isOn, Action action)
        {
            var tap = K.Button(K.Icon(icon, 22, isOn ? K.OnPrimary : "TextBrush"), name, action);
            if (isOn)
            {
                tap.Colors(K.P.Fill, K.P.Fill);
                AutomationProperties.SetItemStatus(tap, W["Phone_Chosen"]);
            }
            return tap;
        }

        /// <summary>Shows again what every row from <see cref="Pick"/> is set to, after a change from somewhere else.</summary>
        protected void Picked() { foreach (var show in _picks) show(); }

        /// <summary>Ready-made colors as solid tiles, each named by its color, and a last tile that opens the color
        /// picker and shows a color that came from there.</summary>
        protected WrapPanel Tiles(IReadOnlyList<(string Name, Color Color)> colors, Func<Color> now, Action<Color> chosen)
        {
            var tiles = Chips();
            tiles.Margin = new(0, 6, 0, 0);
            Border Face(Color color, bool isOn) => new()
            {
                Width = 34, Height = 34, CornerRadius = K.P.Corner(), Background = new SolidColorBrush(color),
                // The ring is in the text's color, since the accent can be the tile's own.
                BorderThickness = new(isOn ? 3 : 1), BorderBrush = K.P.Flat(isOn ? "TextBrush" : "DimTextBrush"),
            };
            void Fill()
            {
                tiles.Children.Clear();
                var ink = now();
                foreach (var (name, color) in colors)
                    tiles.Children.Add(K.Button(Face(color, color == ink), name, () => { chosen(color); Fill(); }));
                bool own = !colors.Any(c => c.Color == ink);
                tiles.Children.Add(K.Button(own ? Face(ink, true) : K.Icon("theme", 22), W.Short("Bar_MoreColors"),
                    () => ColorPicker.Show(App, now(), chosen, closed: Fill)));
            }
            Fill();
            return tiles;
        }

        protected TextBlock Label(string key)
        {
            var label = K.Text(W[key], 12.5, "MutedTextBrush");
            label.Margin = new(0, 12, 0, 0);
            return label;
        }

        /// <summary>A field that is tapped instead of typed in.</summary>
        protected Tap Choose(string label, string shown, Action action, string? heard = null, TextWrapping wrap = TextWrapping.NoWrap)
        {
            var row = new DockPanel();
            var arrow = K.Icon("down", 11, "MutedTextBrush");
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.AddRange([arrow, K.Text(shown, 16, wrap: wrap)]);
            var tap = K.Button(row, label + ", " + (heard ?? shown), action, 50);
            (tap.HorizontalAlignment, tap.HorizontalContentAlignment, tap.Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch, new(12, 0));
            (tap.BorderBrush, tap.BorderThickness) = (K.P["InputBorderBrush"], new(1));
            tap.Colors(K.P["InputFieldBrush"], K.P["RowHoverBrush"]);
            return tap;
        }

        protected Control Choice(string value) => new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { K.Text(value, 15, "MutedTextBrush"), K.Icon("down", 11, "MutedTextBrush") },
        };

        /// <summary>The line under a field that says what is wrong with it.</summary>
        protected TextBlock Wrong() => Dialogs.Wrong(K);
    }

    /// <summary>A card in the middle of the screen. Touching beside it closes it.</summary>
    internal sealed class Dialog : Panel
    {
        internal Dialog(AppView app, Control content, bool scrolls = true, double width = 420)
        {
            var scrim = new Border { Background = new SolidColorBrush(Colors.Black, 0.55) };
            scrim.Tapped += (_, _) => app.Close(this);
            Children.Add(scrim);
            var card = app.Kit.Card(scrolls ? new Scroller(content, new(Kit.CardPadding), new(app.Kit.CardCorner)) : content);
            card.Margin = new(18 + app.Safe.Left, app.Safe.Top + 18, 18 + app.Safe.Right, app.Safe.Bottom + 18);
            card.VerticalAlignment = VerticalAlignment.Center;
            card.MaxWidth = width;
            Children.Add(card);
            Card = card;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        }

        internal Border Card { get; }
    }

    internal static class Dialogs
    {
        internal static ScrollViewer Scroll(Control inside) => new Scroller(inside);

        internal static TextBlock Wrong(Kit k)
        {
            var wrong = k.Text("", 13.5, "WarnBrush");
            wrong.IsVisible = false;
            AutomationProperties.SetLiveSetting(wrong, AutomationLiveSetting.Assertive);
            return wrong;
        }

        internal static void Say(this TextBlock wrong, string text) => (wrong.Text, wrong.IsVisible) = (text, true);

        private static StackPanel Head(Kit k, string title, string? body)
        {
            var head = new StackPanel { Spacing = 8, Margin = new(4, 2, 4, 0) };
            var text = k.Text(title, 18);
            AutomationProperties.SetHeadingLevel(text, 1);
            head.Children.Add(text);
            if (!string.IsNullOrEmpty(body)) head.Children.Add(k.Text(body, 14.5, "MutedTextBrush"));
            return head;
        }

        // Long answers take more than one line rather than being cut off.
        internal static WrapPanel Answers(params Control[] buttons)
        {
            var row = new WrapPanel { ItemsAlignment = WrapPanelItemsAlignment.End, ItemSpacing = 4, Margin = new(0, 14, 0, 0) };
            row.Children.AddRange(buttons);
            return row;
        }

        // The answer that deletes is at the end of the card and Cancel at its start, so a thumb can't hit the wrong one.
        private static Grid Apart(Tap cancel, Tap delete)
        {
            (cancel.HorizontalAlignment, delete.HorizontalAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Right);
            Grid.SetColumn(delete, 1);
            return new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 24, Margin = new(0, 14, 0, 0), Children = { cancel, delete } };
        }

        internal static Tap Cancel(AppView app, Action action) => app.Kit.Act("x", app.Kit.W["Btn_Cancel"], action, "MutedTextBrush");

        /// <summary>A question with answers of its own. Back means none of them.</summary>
        internal static void Choose(AppView app, string title, string body, params (string Icon, string Text, string Color, Action Action)[] answers)
        {
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            content.Children.Add(Answers([.. answers.Select(a => app.Kit.Act(a.Icon, a.Text, () => { app.Close(dialog); a.Action(); }, a.Color))]));
            app.Show(dialog);
        }

        /// <summary>A yes or no question. The other button and Back both mean no. A yes with the trash can deletes, and is red.</summary>
        internal static Task<bool> Ask(AppView app, string title, string? body, string icon, string yes)
        {
            var done = new TaskCompletionSource<bool>();
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            bool answer = false;
            void Yes() { answer = true; app.Close(dialog); }
            var cancel = Cancel(app, () => app.Close(dialog));
            content.Children.Add(icon == "trash" ? Apart(cancel, app.Kit.Danger(icon, yes, Yes)) : Answers(cancel, app.Kit.Act(icon, yes, Yes)));
            app.Show(dialog, () => done.TrySetResult(answer));
            return done.Task;
        }

        /// <summary>Something the person has to read, until it is closed.</summary>
        internal static Task Tell(AppView app, string title, string body)
        {
            var done = new TaskCompletionSource();
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            content.Children.Add(Answers(app.Kit.Act("tick", app.Kit.W["Btn_OK"], () => app.Close(dialog))));
            app.Show(dialog, () => done.TrySetResult());
            return done.Task;
        }

        /// <summary>Asks for a line of text. Null when it was called off. Check returns what is wrong with
        /// an answer, or null.</summary>
        internal static Task<string?> Line(AppView app, string title, string text, string yes, Func<string, string?>? check = null)
        {
            var done = new TaskCompletionSource<string?>();
            var k = app.Kit;
            var content = Head(k, title, null);
            var dialog = new Dialog(app, content);
            var box = k.Box("");
            box.Text = text;
            AutomationProperties.SetName(box, title);
            var wrong = Wrong(k);
            string? answer = null;
            void Accept()
            {
                string value = (box.Text ?? "").Trim();
                if (check?.Invoke(value) is { } problem) { wrong.Say(problem); return; }
                answer = value;
                app.Close(dialog);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Accept(); } };
            content.Children.Add(k.Field(box));
            content.Children.Add(wrong);
            content.Children.Add(Answers(Cancel(app, () => app.Close(dialog)), k.Act("tick", yes, Accept)));
            app.Show(dialog, () => done.TrySetResult(answer));
            box.SelectAll();
            Kit.Focus(box);
            return done.Task;
        }

        /// <summary>Several lines of text, one answer a line, as the desktop's PromptLines asks. Null when canceled.</summary>
        internal static Task<string?> Lines(AppView app, string title, string body, string yes)
        {
            var done = new TaskCompletionSource<string?>();
            var k = app.Kit;
            var content = Head(k, title, body);
            var dialog = new Dialog(app, content);
            var box = k.Box("");
            (box.AcceptsReturn, box.TextWrapping, box.MinHeight) = (true, Avalonia.Media.TextWrapping.Wrap, 96);
            AutomationProperties.SetName(box, title);
            string? answer = null;
            content.Children.Add(k.Field(box));
            content.Children.Add(Answers(Cancel(app, () => app.Close(dialog)), k.Act("tick", yes, () => { answer = box.Text ?? ""; app.Close(dialog); })));
            app.Show(dialog, () => done.TrySetResult(answer));
            Kit.Focus(box);
            return done.Task;
        }

        /// <summary>A document with changes is about to go. True saves first, false lets the changes go, and
        /// null, from Cancel or Back, keeps the document open.</summary>
        internal static Task<bool?> Unsaved(AppView app, string document)
        {
            var done = new TaskCompletionSource<bool?>();
            var k = app.Kit;
            var content = Head(k, document, k.W["Dlg_UnsavedClose"]);
            var dialog = new Dialog(app, content);
            bool? answer = null;
            // In words: three icons side by side would leave the person guessing which one loses the changes.
            content.Children.Add(Answers(
                k.Act("x", k.W["Btn_Cancel"], () => app.Close(dialog), "MutedTextBrush", words: true),
                k.Act("x", k.W["Btn_DontSave"], () => { answer = false; app.Close(dialog); }, "MutedTextBrush", words: true),
                k.Act("save", k.W["Btn_Save"], () => { answer = true; app.Close(dialog); }, words: true)));
            app.Show(dialog, () => done.TrySetResult(answer));
            return done.Task;
        }

        /// <summary>Asks for the password of a locked document. Null when the person called it off.</summary>
        internal static Task<string?> Password(AppView app, string document, bool wrong, string? why = null)
        {
            var done = new TaskCompletionSource<string?>();
            var k = app.Kit;
            var content = Head(k, k.W["Sign_Password"], why ?? k.W.Of("PasswordProtected", document));
            var dialog = new Dialog(app, content);
            var (field, box) = k.Password(k.W["Sign_Password"]);
            var said = Wrong(k);
            if (wrong) said.Say(k.W["Protection_ReasonWrongPassword"]);
            string? answer = null;
            void Accept()
            {
                if (string.IsNullOrEmpty(box.Text)) return;
                answer = box.Text;
                app.Close(dialog);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Accept(); } };
            content.Children.Add(field);
            content.Children.Add(said);
            content.Children.Add(Answers(Cancel(app, () => app.Close(dialog)), k.Act("unlock", k.W["Btn_Open"], Accept)));
            app.Show(dialog, () => done.TrySetResult(answer));
            Kit.Focus(box);
            return done.Task;
        }

        /// <summary>A list to choose one from. Each choice closes the card and then does its work.</summary>
        internal static void List(AppView app, string title, IEnumerable<(string Text, string? Icon, bool IsChosen, Action Action)> choices)
        {
            var content = Head(app.Kit, title, null);
            var dialog = new Dialog(app, content);
            var rows = new StackPanel();
            foreach (var (text, icon, isChosen, action) in choices)
            {
                var row = app.Kit.Row(text, () => { app.Close(dialog); action(); }, icon, isChosen);
                if (isChosen) row.Loaded += (_, _) => row.BringIntoView();
                rows.Children.Add(row);
            }
            content.Children.Add(rows);
            app.Show(dialog);
        }

        /// <summary>A card with the caller's own content below its title. What is beside the content stays
        /// in sight while the content scrolls, and so is what is below it.</summary>
        internal static Dialog Custom(AppView app, string title, Control content, string? body = null, Action? closed = null, Control? beside = null, Control? below = null, double width = 420)
        {
            var head = Head(app.Kit, title, body);
            Panel all = head;
            double room = Kit.CardPadding, corner = app.Kit.CardCorner;
            if (below != null && beside == null)
            {
                DockPanel.SetDock(head, Dock.Top);
                DockPanel.SetDock(below, Dock.Bottom);
                head.Margin = new(4, 2, 4, 8);
                all = new DockPanel { Children = { head, below, new Scroller(content, new(room, 0)) } };
            }
            else if (beside == null) head.Children.Add(content);
            else
            {
                DockPanel.SetDock(head, Dock.Top);
                head.Margin = new(4, 2, 4, 8);
                // With something below them they end there and not at the edge of the card.
                var (end, round) = below == null ? (room, corner) : (0, 0);
                var edge = new Border { BorderBrush = app.Kit.P["MenuBorderBrush"], BorderThickness = new(1, 0, 0, 0), Child = new Scroller(beside, new(6, 0, room, end), new(0, 0, round, 0)) { Margin = new(0, 0, -room, -end) } };
                Grid.SetColumn(edge, 1);
                var both = new DockPanel { Children = { head } };
                if (below != null)
                {
                    var foot = new Border { BorderBrush = app.Kit.P["MenuBorderBrush"], BorderThickness = new(0, 1, 0, 0), Margin = new(-room, 0), Padding = new(room, 4, room, 0), Child = below };
                    DockPanel.SetDock(foot, Dock.Bottom);
                    both.Children.Add(foot);
                }
                both.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), Children = { new Scroller(content, new(room, 0, 6, end), new(0, 0, 0, round)) { Margin = new(-room, 0, 0, -end) }, edge } });
                all = both;
            }
            var dialog = new Dialog(app, all, scrolls: beside == null && below == null, width);
            app.Show(dialog, closed);
            return dialog;
        }

        /// <summary>The languages by the names they call themselves, with the round flags of the Windows app.</summary>
        internal static void Language(AppView app)
        {
            var k = app.Kit;
            Dialog dialog = null!;
            var all = new StackPanel();
            foreach (var (name, file) in Words.Languages)
            {
                var row = k.Row(Words.NameOf(file), () => { app.Close(dialog); Settings.Set("Locale", name); app.Restyle(); }, isChosen: name == k.W.Language, after: new Flag(k, name, 28));
                if (name == k.W.Language) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            dialog = Custom(app, k.W["Language"], all);
        }

        /// <summary>The themes by name and, for those that have them, the accents as pills below each other
        /// at the end, as in the Windows app.</summary>
        internal static void Theme(AppView app)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            Dialog dialog = null!;
            void Again(string theme, string? accent)
            {
                Settings.Set("Theme", theme);
                if (accent != null) Settings.Set(Palette.AccentSetting(theme), accent);
                app.Close(dialog);
                app.Restyle();
                if (Palette.HasAccents(theme)) Theme(app);
            }
            UniformGrid? pills = null;
            if (Palette.HasAccents(k.P.Theme))
            {
                pills = new UniformGrid { Columns = 1, RowSpacing = 8, Width = 42 };
                foreach (string accent in Palette.Accents)
                {
                    bool chosen = accent == k.P.Accent;
                    // Each shows its accent the way a selection does.
                    var face = new Palette(k.P.Theme, accent)["SelectionBg"];
                    var pill = k.Button(new Control(), w["Color_" + accent], () => Again(k.P.Theme, accent), 42);
                    (pill.HorizontalAlignment, pill.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
                    (pill.CornerRadius, pill.BorderThickness) = (new(k.P.Theme == "98SE" ? 0 : 14), new(3));
                    pill.BorderBrush = chosen ? k.P.Flat("TextBrush") : Brushes.Transparent;
                    pill.Colors(face, face);
                    if (chosen) AutomationProperties.SetItemStatus(pill, w["Phone_Chosen"]);
                    pills.Children.Add(pill);
                }
                // They fill the height of the card, and scroll where that is too low for them.
                pills.Loaded += (_, _) =>
                {
                    if (pills.FindAncestorOfType<Scroller>() is not { } scroll) return;
                    void Fit() => pills.MinHeight = Math.Max(0, scroll.Viewport.Height - scroll.Room);
                    scroll.SizeChanged += (_, _) => Fit();
                    Fit();
                };
            }
            var all = new StackPanel();
            foreach (string theme in Palette.Themes)
            {
                var colors = new Palette(theme, Settings.Get(Palette.AccentSetting(theme)) ?? Palette.FirstAccent(theme));
                var sample = new Border
                {
                    Width = 28, Height = 28, CornerRadius = new(14), Background = colors.Flat("PaneBrush"), BorderBrush = k.P.Flat("DimTextBrush"), BorderThickness = new(1),
                    Child = new Ellipse { Width = 12, Height = 12, Fill = colors.Fill },
                };
                var row = k.Row(w["Theme_" + theme], () => Again(theme, null), isChosen: theme == k.P.Theme, before: sample);
                row.Padding = new(8, 4, 28, 4);   // a little room between the names and the accents
                if (theme == k.P.Theme) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            string name = w["Theme_FilmGrain"];
            var grain = k.Switch(Grain.IsOn, name, on => { Options.Set(Grain.Setting, on); Grain.Turn(app, on); });
            Grid.SetColumn(grain, 1);
            var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(8, 0, 4, 0), Children = { k.Text(name), grain } };
            dialog = Custom(app, w["Theme"], all, beside: pills, below: line);
            // Only as wide as the names and accents need, with no empty middle.
            dialog.Card.HorizontalAlignment = HorizontalAlignment.Center;
        }
    }
}
