using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

// What the pages of the phone apps are filled with, and the cards that ask something. The app's half of Page is the
// frame around it, and its half of Dialogs are the questions only it asks.
namespace KillerPDF.Screens
{
    internal partial class Page
    {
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
                (tap.HorizontalAlignment, tap.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
                content = tap;
            }
            return new Border { Child = content, MinHeight = 52, Padding = new(0, 8), BorderBrush = K.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 0, 0, 1) };
        }

        /// <summary>What a setting is set to, at the end of a line that opens the choices.</summary>
        protected Control Choice(string value) => new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { K.Text(value, 15, "MutedTextBrush"), K.Icon("down", 11, "MutedTextBrush") },
        };

        protected static WrapPanel Chips() => new() { ItemSpacing = 6, LineSpacing = 6 };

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
            tap.Colors(K.P[Kit.FieldBrush], K.P["RowHoverBrush"]);
            return tap;
        }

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
            Card = app.Kit.Card(scrolls ? new Scroller(content, new(Kit.CardPadding), new(app.Kit.CardCorner)) : content);
            Card.Margin = new(app.Safe.Left + 18, app.Safe.Top + 18, app.Safe.Right + 18, app.Safe.Bottom + 18);
            Card.VerticalAlignment = VerticalAlignment.Center;
            Card.MaxWidth = width;
            Children.Add(Card);
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        }

        internal Border Card { get; }
    }

    internal static partial class Dialogs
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

        internal static StackPanel Head(Kit k, string title, string? body)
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

        /// <summary>The answer that destroys something, alone at the start of the card, and the others together at its end. So a
        /// thumb can't hit the wrong one.</summary>
        internal static Grid Apart(Tap destroys, params Control[] others)
        {
            var end = Answers(others);
            end.Margin = default;
            Grid.SetColumn(end, 1);
            return new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 24, Margin = new(0, 14, 0, 0), Children = { destroys, end } };
        }

        internal static Tap Cancel(AppView app, Action action) => app.Kit.Act(Kit.CloseIcon, app.Kit.W["Btn_Cancel"], action, "MutedTextBrush");

        /// <summary>A question with answers of its own. Back means none of them. One with the trash can destroys something, and is
        /// red and alone.</summary>
        internal static void Choose(AppView app, string title, string body, params (string Icon, string Text, string Color, Action Action)[] answers) => Choose(app, title, body, null, answers);

        /// <param name="closed">Whatever the answer was, and right before it does something.</param>
        internal static void Choose(AppView app, string title, string body, Action? closed, params (string Icon, string Text, string Color, Action Action)[] answers)
        {
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            Tap? destroys = null;
            var others = new List<Control>();
            foreach (var (icon, text, color, action) in answers)
            {
                void Answer() { app.Close(dialog); action(); }
                if (icon == "trash") destroys = app.Kit.Danger(icon, text, Answer);
                else others.Add(app.Kit.Act(icon, text, Answer, color));
            }
            content.Children.Add(destroys == null ? Answers([.. others]) : Apart(destroys, [.. others]));
            app.Show(dialog, closed);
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
            content.Children.Add(icon == "trash" ? Apart(app.Kit.Danger(icon, yes, Yes), cancel) : Answers(cancel, app.Kit.Act(icon, yes, Yes)));
            app.Show(dialog, () => done.TrySetResult(answer));
            return done.Task;
        }

        /// <summary>Asks for a line of text. Null when it was called off. Check returns what is wrong with
        /// an answer, or null.</summary>
        internal static Task<string?> Line(AppView app, string title, string text, string yes, Func<string, string?>? check = null, string? body = null, string placeholder = "")
        {
            var done = new TaskCompletionSource<string?>();
            var k = app.Kit;
            var content = Head(k, title, body);
            var dialog = new Dialog(app, content);
            var box = k.Box(placeholder);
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

        /// <summary>A list to choose one from. Each choice closes the card and then does its work.</summary>
        internal static Dialog List(AppView app, string title, IEnumerable<(string Text, string? Icon, bool IsChosen, Action Action)> choices, string? body = null)
        {
            var content = Head(app.Kit, title, body);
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
            return dialog;
        }

        /// <summary>A card with the caller's own content below its title. What is beside or below the content
        /// stays in sight while the content scrolls.</summary>
        /// <param name="isApart">Whether a line runs above what is below. Answers need none.</param>
        internal static Dialog Custom(AppView app, string title, Control content, string? body = null, Action? closed = null, Control? beside = null, Control? below = null, double width = 420, bool isApart = true)
        {
            var head = Head(app.Kit, title, body);
            Panel all = head;
            if (beside == null && below == null) head.Children.Add(content);
            else
            {
                DockPanel.SetDock(head, Dock.Top);
                head.Margin = new(4, 2, 4, 8);
                var both = new DockPanel { Children = { head } };
                // What scrolls reaches the edges of the card, and its shadow too. With something below, it ends there.
                double room = Kit.CardPadding, end = room, round = app.Kit.CardCorner;
                if (below != null)
                {
                    (end, round) = (0, 0);
                    var foot = new Border { Margin = new(-room, 0), Padding = new(room, isApart ? 4 : 0, room, 0), Child = below };
                    if (isApart) (foot.BorderBrush, foot.BorderThickness) = (app.Kit.P["MenuBorderBrush"], new(0, 1, 0, 0));
                    DockPanel.SetDock(foot, Dock.Bottom);
                    both.Children.Add(foot);
                }
                var columns = new Grid { ColumnDefinitions = new("*,Auto") };
                columns.Children.Add(new Scroller(content, new(room, 0, beside == null ? room : 6, end), new(0, 0, beside == null ? round : 0, round)) { Margin = new(-room, 0, beside == null ? -room : 0, -end) });
                if (beside != null)
                {
                    var edge = new Border { BorderBrush = app.Kit.P["MenuBorderBrush"], BorderThickness = new(1, 0, 0, 0), Child = new Scroller(beside, new(6, 0, room, end), new(0, 0, round, 0)) { Margin = new(0, 0, -room, -end) } };
                    Grid.SetColumn(edge, 1);
                    columns.Children.Add(edge);
                }
                both.Children.Add(columns);
                all = both;
            }
            var dialog = new Dialog(app, all, scrolls: beside == null && below == null, width);
            app.Show(dialog, closed);
            return dialog;
        }

        /// <summary>The themes by name and, for those that have them, the accents as pills below each other at the end, as in
        /// the Windows app. The card stays open while there are accents to choose from.</summary>
        internal static void Theme(AppView app)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            Dialog dialog = null!;
            void Again(string theme, string? accent)
            {
                Keep(app, "Theme", theme);
                if (accent != null) Keep(app, Palette.AccentSetting(theme), accent);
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
                    string name = w[Kit.AccentWord + accent];
                    // Each shows its accent the way a selection does.
                    var face = new Palette(k.P.Theme, accent)["SelectionBg"];
                    var pill = k.Button(new Control(), chosen ? k.Chosen(name) : name, () => Again(k.P.Theme, accent), 42);
                    (pill.HorizontalAlignment, pill.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
                    (pill.CornerRadius, pill.BorderThickness) = (new(k.P.Theme == "98SE" ? 0 : 14), new(3));
                    pill.BorderBrush = chosen ? k.P.Flat("TextBrush") : Brushes.Transparent;
                    pill.Colors(face, face);
                    k.SayOn(pill, chosen);
                    if (chosen) pill.Loaded += (_, _) => pill.BringIntoView();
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
                var colors = new Palette(theme, Kept(app, Palette.AccentSetting(theme)) ?? Palette.FirstAccent(theme));
                var sample = new Border
                {
                    Width = 28, Height = 28, CornerRadius = new(14), Background = colors.Flat("PaneBrush"), BorderBrush = k.P.Flat("DimTextBrush"), BorderThickness = new(1),
                    Child = new Ellipse { Width = 12, Height = 12, Fill = colors.Fill },
                };
                var row = k.Row(w[Kit.NameOf(theme)], () => Again(theme, null), isChosen: theme == k.P.Theme, before: sample);
                if (theme == k.P.Theme) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            string words = w["Theme_FilmGrain"];
            var grain = k.Switch(Grain.IsOn, words, on => { Keep(app, Grain.Setting, on ? "1" : "0"); Grain.Turn(app, on); });
            Grid.SetColumn(grain, 1);
            var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(8, 0, 4, 0), Children = { k.Text(words), grain } };
            dialog = Custom(app, w[Kit.ThemeWord], all, beside: pills, below: line);
        }
    }
}
