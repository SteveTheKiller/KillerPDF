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

// The app's half of the kit's Kit/Dialogs.cs.
namespace KillerPDF.Screens
{
    /// <summary>Something that covers the whole screen, with a title and a way back at the top.</summary>
    internal partial class Page : Surface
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

        /// <summary>Ready-made colors, each named by its color, for something that always has one.</summary>
        protected Grid Tiles(IReadOnlyList<(string Name, Color Color)> colors, Func<Color> now, Action<Color> chosen)
        {
            var tiles = ColorTiles.Make(App, 5, colors, () => now(), color => { if (color is { } one) chosen(one); }, W.Short("Bar_MoreColors"));
            tiles.Margin = new(0, 6, 0, 0);
            return tiles;
        }
    }

    internal static partial class Dialogs
    {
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
