using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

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
            content.Children.Add(Apart(
                k.Danger("trash", k.W["Btn_DontSave"], () => { answer = false; app.Close(dialog); }),
                Cancel(app, () => app.Close(dialog)),
                k.Act("tick", k.W["Btn_Save"], () => { answer = true; app.Close(dialog); })));
            app.Show(dialog, () => done.TrySetResult(answer));
            return done.Task;
        }

        /// <summary>Another app changed the file since it was read. True replaces it, false saves a copy elsewhere,
        /// and null, from Cancel or Back, leaves everything as it is.</summary>
        internal static Task<bool?> Changed(AppView app, string document)
        {
            var done = new TaskCompletionSource<bool?>();
            var k = app.Kit;
            var content = Head(k, document, k.W.Of("Dlg_SaveConflict", document));
            var dialog = new Dialog(app, content);
            bool? answer = null;
            content.Children.Add(Apart(
                k.Danger("save", k.W["Btn_Replace"], () => { answer = true; app.Close(dialog); }),
                Cancel(app, () => app.Close(dialog)),
                k.Act("saveas", k.W["KS_SaveAs"], () => { answer = false; app.Close(dialog); })));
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

        // Where the kit's theme card reads and keeps what was chosen.
        private static string? Kept(AppView app, string setting) => Settings.Get(setting);
        private static void Keep(AppView app, string setting, string value) => Settings.Set(setting, value);
    }
}
