using System.Diagnostics;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerPDF.Services;

namespace KillerPDF;

/// <summary>Drives the real window with no display: --check script.txt. One command a line; every result is printed.
/// open file | page n | zoom x | fit width|page | view name | theme name | search text | next | scroll dy | glide frames dy | drawn | wait ms | shot file | state
/// click x y modifier | wheel x y notches modifier (a touchpad's step is part of a notch) | tilt x y notches (the wheel sideways, to the right) | dclick|rclick|move x y | drag x y x y | hold x y x y (a drag that keeps the button down) | drop x y | key Name modifiers | down|up Name (a key held, and let go) | language name | menu file (a picture of the open menu) | box Name (where a part lies) | colors x y width height (how many are drawn there)
/// A dialog holds up the step that opened it, so its answers go on the lines above that step, each after "> ":
/// say (its words and buttons) | press Button | key Name modifiers | type text | click x y | shot file | colors x y width height | wait.</summary>
static class Check
{
    private static bool _live;
    /// <summary>The toolkit's warnings, with the place of the control each one is about: it only gives the type.</summary>
    private sealed class Named(Avalonia.Logging.ILogSink inner) : Avalonia.Logging.ILogSink
    {
        public bool IsEnabled(Avalonia.Logging.LogEventLevel level, string area) => inner.IsEnabled(level, area);
        public void Log(Avalonia.Logging.LogEventLevel level, string area, object? source, string message) => inner.Log(level, area, source, message);
        public void Log(Avalonia.Logging.LogEventLevel level, string area, object? source, string message, params object?[] values)
        {
            inner.Log(level, area, source, message, values);
            foreach (var about in values.OfType<Avalonia.Controls.Control>())
                Console.WriteLine("           about " + string.Join(" < ", about.GetVisualAncestors().OfType<Avalonia.Controls.Control>().Prepend(about).Take(9)
                    .Select(c => $"{c.GetType().Name}{(c.Name is { Length: > 0 } name ? "#" + name : "")} {c.Bounds.Width:0}x{c.Bounds.Height:0}")));
        }
    }
    /// <summary>True while the window is drawn with no display.</summary>
    internal static bool Headless { get; private set; }
    /// <summary>True while a script drives the app, which reports an error itself.</summary>
    internal static bool Running { get; private set; }
    internal static int Run(string script, bool live = false)
    {
        _live = live; Headless = !live; Running = true;
        App.Args = [.. App.Args.Skip(2)];   // what follows the script is the launch to check
        App.Instance = SingleInstance.Claim([], out _);
        var app = new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime();   // as the real app has: copying goes through its main window
        Trace.Listeners.Add(new ConsoleTraceListener());
        if (live) AppBuilder.Configure<App>().UsePlatformDetect().With(Program.Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning).SetupWithLifetime(app);
        else AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, Fps = 1, FrameBufferFormat = Avalonia.Platform.PixelFormats.Bgra8888 }).With(Program.Fonts)
            .LogToTrace(Avalonia.Logging.LogEventLevel.Warning).SetupWithLifetime(app);
        Avalonia.Logging.Logger.Sink = new Named(Avalonia.Logging.Logger.Sink!);
        var window = (Shell.MainWindow)app.MainWindow!;
        if (App.GetSetting("WindowWidth") is null) (window.Width, window.Height) = (1280, 900);   // the saved size is something to check too
        var dialogs = () => app.Windows.Where(w => w is not Shell.MainWindow && w.IsVisible);
        window.Show();
        Settle(200);
        int failed = 0;
        bool timed = script.Contains("timed");   // a timed script waits with "drawn", not for quiet
        var answers = new Queue<string>(); int ignored = 0;
        Avalonia.Controls.Window? busy = null;   // the dialog an answer is still being given to
        var asked = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
        {
            if (!live) AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            if (dialogs().LastOrDefault() is not { } dialog) { ignored = 0; return; }
            if (dialog == busy) return;   // a click or drag draws while it goes on, and the next answer waits for its end
            if (answers.TryDequeue(out string? answer))
            {
                ignored = 0;
                var before = busy; busy = dialog;
                // Posted, so this timer keeps answering while one answer waits on a dialog of its own.
                Dispatcher.UIThread.Post(() =>
                {
                    try { Console.WriteLine($"           > {answer}  {Answer(dialog, answer)}"); }
                    catch (Exception e) { failed++; Console.WriteLine($"           > {answer}  FAILED {e}"); }
                    finally { busy = before; }
                });
            }
            else if (++ignored == 12) { failed++; Console.WriteLine("           > FAILED, nothing answers " + Words(dialog)); dialog.Close(); }
        });
        asked.Start();
        if (!_tipsWatched)
        {
            _tipsWatched = true;
            Avalonia.Controls.ToolTip.IsOpenProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((owner, change) => { if (change.NewValue is true) _tipOwner = owner; });
        }
        foreach (string line in File.ReadAllLines(script))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("> ")) { answers.Enqueue(line[2..]); continue; }
            int cut = line.IndexOf(' ');
            string verb = cut < 0 ? line : line[..cut], rest = cut < 0 ? "" : line[(cut + 1)..];
            var clock = Stopwatch.StartNew();
            string answer = "";
            try
            {
                if (verb == "wait") Settle(int.Parse(rest));
                else if (verb == "window")   // the steps that follow go to this one, counted from 1 in the order they opened
                {
                    var all = app.Windows.OfType<Shell.MainWindow>().Where(w => w.IsVisible).ToList();
                    window = all[int.Parse(rest) - 1]; answer = $"{all.Count} open, this one at {window.Position}, {window.Bounds.Size}, active {window.IsActive}";
                }
                else if (verb == "shot" && live)
                {
                    // The path goes over whole, so one with spaces is still one file, and a failed capture fails the step.
                    var grim = new ProcessStartInfo("grim");
                    grim.ArgumentList.Add(rest);
                    using var capture = Process.Start(grim)!;
                    capture.WaitForExit();
                    if (capture.ExitCode != 0) throw new InvalidOperationException($"grim could not capture {rest} (exit {capture.ExitCode}).");
                }
                else if (verb == "shot") { Settle(30); using var frame = window.CaptureRenderedFrame(); frame!.Save(rest, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); answer = $"{frame.PixelSize}"; }
                else if (verb is "click" or "dclick" or "rclick" or "move" or "drag" or "hold" or "drop" or "wheel" or "tilt" or "key" or "pinch" or "swipe" or "altdrag") answer = Hand(window, verb, rest.Split(' '));
                // A key held down: each further "down" is an auto-repeat, which X sends without a release (detectable auto-repeat).
                else if (verb == "down") window.KeyPress(Enum.Parse<Key>(rest.Split(' ')[0]), Held(rest), PhysicalKey.None, null);
                else if (verb == "up") window.KeyRelease(Enum.Parse<Key>(rest.Split(' ')[0]), Held(rest), PhysicalKey.None, null);
                else if (verb == "type") window.KeyTextInput(rest);
                else if (verb == "menu") { Settle(30); answer = MenuShot(rest); }
                else if (verb == "tip") { Settle(30); answer = TipShot(window, rest); }   // the tooltip up now, and its picture when a file is named
                else if (verb == "focus") answer = Focused(window);
                else if (verb == "signal") { SendSignal(Environment.ProcessId, rest == "HUP" ? 1 : 15); Settle(300); }   // what a logout or a plain kill sends
                else if (verb == "leftover") { Settle(30); answer = Leftover(window); if (answer != "none") failed++; }
                else if (verb == "box") { Settle(30); answer = Boxes(window, rest); }
                else if (verb == "colors") { Settle(30); answer = Colors(window, rest); }
                else if (verb == "drawn") answer = Drawn(window);
                else if (verb == "theme?")   // the theme on screen, the saved one, and whether grain and contrast are on
                    answer = $"{Services.ThemeManager.Current} saved {Services.ThemeManager.GetSetting("Theme") ?? "none"} contrast {System.Windows.SystemParameters.HighContrast} grain {Avalonia.Application.Current!.Resources["FilmGrainVisibility"]}";
                else if (verb == "glide") answer = Glide(window, rest.Split(' '));
                else answer = window.Drive(verb, rest);
                if (!window.IsVisible) answer = app.Windows.Contains(window) ? "the window is hidden" : "the window has closed";
                else if (!timed && verb is not ("wait" or "shot" or "state" or "focus" or "leftover" or "box" or "colors" or "drawn" or "glide" or "theme?"))
                {
                    Quiet(window);
                    if (verb is not ("click" or "dclick" or "rclick" or "move" or "drag" or "key" or "menu" or "tip")) answer = window.Drive("state", "");
                }
            }
            catch (Exception e) { failed++; answer = "FAILED " + e; }
            Console.WriteLine($"{clock.ElapsedMilliseconds,6} ms  {line}  {answer}");
            if (answers.Count > 0) { failed++; Console.WriteLine("           FAILED, no dialog asked for: " + string.Join(" | ", answers)); answers.Clear(); }
        }
        asked.Stop();
        App.Instance?.Dispose();
        App.DeleteTempFiles();
        return failed;
    }
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "kill")]
    private static extern int SendSignal(int pid, int signal);

    /// <summary>One answer to a dialog. Nothing here waits, because the dialog's own loop is what is running.</summary>
    private static string Answer(Avalonia.Controls.Window dialog, string line)
    {
        int cut = line.IndexOf(' ');
        string verb = cut < 0 ? line : line[..cut], rest = cut < 0 ? "" : line[(cut + 1)..];
        switch (verb)
        {
            case "wait": return "";
            case "say": return Words(dialog);
            case "focus": return Focused(dialog);
            case "type": dialog.KeyTextInput(rest); return "";
            case "key": Press(dialog, rest.Split(' ')); return "";
            case "press": Click(dialog, Buttons(dialog).First(b => b.Name == rest).At); return "";
            case "click": { var at = rest.Split(' '); Click(dialog, new(double.Parse(at[0]), double.Parse(at[1]))); return ""; }
            case "drag":
            {
                var at = rest.Split(' ').Select(double.Parse).ToArray();
                Point from = new(at[0], at[1]), to = new(at[2], at[3]);
                dialog.MouseMove(from); dialog.MouseDown(from, Avalonia.Input.MouseButton.Left);
                for (int i = 1; i <= 10; i++) dialog.MouseMove(from + (to - from) * (i / 10.0), RawInputModifiers.LeftMouseButton);
                dialog.MouseUp(to, Avalonia.Input.MouseButton.Left);
                return "";
            }
            case "shot": { using var frame = dialog.CaptureRenderedFrame(); frame!.Save(rest, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); return $"{frame.PixelSize}"; }
            case "colors": return Colors(dialog, rest);
            default: throw new ArgumentException("Unknown answer: " + verb);
        }
    }
    /// <summary>What the window still shows or says in English after a switch to another language: its text, tooltips and spoken names.</summary>
    private static string Leftover(TopLevel on)
    {
        var english = new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") };
        var words = english.Keys.OfType<string>().Select(k => (English: english[k] as string, Now: Avalonia.Application.Current!.TryFindResource(k) as string)).Where(w => w.English?.Trim().Length > 1).ToList();
        var now = words.Select(w => w.Now).ToHashSet();
        // A sentence with a number or a name in it is known by the words around them.
        System.Text.RegularExpressions.Regex Around(string s) => new("^" + System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Escape(s), @"\\\{\d[^}]*}", ".+") + "$", System.Text.RegularExpressions.RegexOptions.Singleline);
        var changed = words.Where(w => w.Now != w.English && !now.Contains(w.English)).Select(w => w.English!).ToHashSet();
        var shaped = changed.Where(s => s.Contains("{0") && s.Count(char.IsLetter) > 4).Select(Around).ToList();
        bool Old(string? s) => s != null && (changed.Contains(s) || changed.Contains(s.Split('\n')[0].Split(" (")[0]) || shaped.Any(r => r.IsMatch(s)));
        var found = new SortedSet<string>();
        foreach (var part in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(on).OfType<Avalonia.Controls.Control>().Where(c => c.IsEffectivelyVisible))
        {
            string? shown = part is Avalonia.Controls.TextBlock t ? t.Inlines is { Count: > 0 } parts ? parts.Text : t.Text : null;
            if (Old(shown)) found.Add("shows '" + shown + "'");
            if (Avalonia.Controls.ToolTip.GetTip(part) is { } tip && (tip as string ?? (tip as Avalonia.Controls.TextBlock)?.Text) is var told && Old(told)) found.Add("tip '" + told + "'");
            if (Old(Avalonia.Automation.AutomationProperties.GetName(part))) found.Add("name '" + Avalonia.Automation.AutomationProperties.GetName(part) + "'");
        }
        return found.Count == 0 ? "none" : $"{found.Count}: " + string.Join(" | ", found.Select(f => f.Replace('\n', ' ')));
    }
    /// <summary>Where each part with this name lies in the window, and what cuts it on the way up.</summary>
    private static string Boxes(TopLevel on, string name) => string.Join("", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(on).OfType<Avalonia.Controls.Control>().Where(c => c.Name == name && c.IsEffectivelyVisible)
        .Select(c => "\n           " + string.Join(" < ", c.GetSelfAndVisualAncestors().OfType<Avalonia.Controls.Control>().Where(p => p == c || p.ClipToBounds || p.Clip != null).Take(6)
            .Select(p => $"{p.GetType().Name}#{p.Name} {(Avalonia.VisualExtensions.TransformToVisual(p, on) is { } at ? new Rect(p.Bounds.Size).TransformToAABB(at) : default)}{(p.Clip is { } cut ? " cut " + cut.Bounds : "")}"))));
    /// <summary>How many colors a rectangle of the drawn window has, and its first one.</summary>
    private static string Colors(TopLevel on, string area)
    {
        int[] a = [.. area.Split(' ').Select(int.Parse)];
        using var frame = on.CaptureRenderedFrame();
        using var pixels = frame!.Lock();
        var all = new List<int>();
        for (int y = a[1]; y < a[1] + a[3]; y++)
            for (int x = a[0]; x < a[0] + a[2]; x++) all.Add(System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4));
        return $"{all.Distinct().Count()} from {all[0]:X8}";
    }
    private static string Focused(TopLevel on) => string.Join(" < ", (on.FocusManager!.GetFocusedElement() as Visual)?.GetSelfAndVisualAncestors().OfType<Avalonia.Controls.Control>()
        .Take(6).Select(c => $"{c.GetType().Name}#{c.Name} {c.Bounds.Width:0}x{c.Bounds.Height:0}{(Avalonia.Automation.AutomationProperties.GetName(c) is { } name ? $" '{name}'" : "")}") ?? ["nothing"]);
    private static void Click(TopLevel on, Point at)
    {
        on.MouseMove(at); on.MouseDown(at, Avalonia.Input.MouseButton.Left); on.MouseUp(at, Avalonia.Input.MouseButton.Left);
    }
    // "key OemSemicolon Control Shift =+": a last word starting with = is what the key types on the keyboard layout in use.
    private static RawInputModifiers Held(string keyAndModifiers) => keyAndModifiers.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..].Where(word => !word.StartsWith('=')).Aggregate(RawInputModifiers.None, (all, name) => all | Enum.Parse<RawInputModifiers>(name));
    private static void Press(TopLevel on, string[] key)
    {
        var held = Held(string.Join(' ', key));
        string? types = key is [.., ['=', .. var typed]] && key.Length > 1 ? typed
            : key is [[var letter]] ? char.ToLowerInvariant(letter).ToString() : null;   // a plain letter says what it types
        on.KeyPress(Enum.Parse<Key>(key[0]), held, PhysicalKey.None, types); on.KeyRelease(Enum.Parse<Key>(key[0]), held, PhysicalKey.None, null);
    }
    private static IEnumerable<(string Name, Point At, bool On)> Buttons(Visual top) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top).OfType<Avalonia.Controls.Button>().Where(b => b.IsEffectivelyVisible)
        .Select(b => (Avalonia.Automation.AutomationProperties.GetName(b) ?? (b.Content as string) ?? (b.Content as Avalonia.Controls.TextBlock)?.Text ?? "?",
            Avalonia.VisualExtensions.TranslatePoint(b, new(b.Bounds.Width / 2, b.Bounds.Height / 2), top) ?? default, b.IsEffectivelyEnabled));
    private static string Words(Avalonia.Controls.Window dialog) => $"{dialog.GetType().Name} {dialog.Bounds.Width:0} x {dialog.Bounds.Height:0} at {dialog.Position} '{string.Join(" / ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog)
        .OfType<Avalonia.Controls.TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Inlines is { Count: > 0 } parts ? parts.Text : t.Text).Where(t => !string.IsNullOrWhiteSpace(t)))}' "
        + string.Join(" | ", Buttons(dialog).Select(b => $"{(b.On ? b.Name : "[" + b.Name + "]")} @{b.At.X:0} {b.At.Y:0}"));
    /// <summary>Runs the app's own loop, timers and all, for this long.</summary>
    private static void Settle(int ms)
    {
        using var end = new CancellationTokenSource(ms);
        var frames = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Background, (_, _) => AvaloniaHeadlessPlatform.ForceRenderTimerTick());
        if (!_live) frames.Start();
        Dispatcher.UIThread.MainLoop(end.Token);
        frames.Stop();
    }
    /// <summary>The mouse and the keys, as the toolkit gets them: on the newest open menu when one is up, else on the window.</summary>
    private static string Hand(Shell.MainWindow window, string verb, string[] rest)
    {
        var on = OpenMenu ?? window;
        if (verb == "key")
        {
            bool? taken = null;   // whether anything acted on the press
            void Saw(object? _, KeyEventArgs e) => taken ??= e.Handled;
            on.AddHandler(InputElement.KeyDownEvent, Saw, RoutingStrategies.Bubble, handledEventsToo: true);
            Press(on, rest);
            on.RemoveHandler(InputElement.KeyDownEvent, Saw);
            Settle(200); return (taken == true ? "taken, " : "NOT TAKEN, ") + Menus();
        }
        Point Spot(int i) => new(double.Parse(rest[i]), double.Parse(rest[i + 1]));
        if (verb == "pinch")   // two fingers around a spot, from one distance apart to another
        {
            Point At(double apart) => new(apart / 2, 0);
            double from = double.Parse(rest[2]), to = double.Parse(rest[3]);
            var left = on.TouchBegin(Spot(0) - At(from)); var right = on.TouchBegin(Spot(0) + At(from));
            for (int i = 1; i <= 10; i++)
            {
                double apart = from + (to - from) * (i / 10.0);
                on.TouchMove(left, Spot(0) - At(apart)); on.TouchMove(right, Spot(0) + At(apart)); Settle(20);
            }
            on.TouchEnd(left, Spot(0) - At(to)); on.TouchEnd(right, Spot(0) + At(to));
            Settle(500);
            return "";
        }
        if (verb == "swipe")   // one finger
        {
            var finger = on.TouchBegin(Spot(0));
            for (int i = 1; i <= 10; i++) { on.TouchMove(finger, Spot(0) + (Spot(2) - Spot(0)) * (i / 10.0)); Settle(20); }
            on.TouchEnd(finger, Spot(2)); Settle(500);
            return "";
        }
        if (verb == "altdrag")   // Alt and the right button
        {
            on.MouseDown(Spot(0), Avalonia.Input.MouseButton.Right, RawInputModifiers.Alt);
            on.MouseMove(Spot(2), RawInputModifiers.Alt | RawInputModifiers.RightMouseButton); Settle(50);
            on.MouseUp(Spot(2), Avalonia.Input.MouseButton.Right, RawInputModifiers.Alt); Settle(200);
            return $"{window.Position}, {window.ClientSize}, {Menus()}";
        }
        var button = verb == "rclick" ? Avalonia.Input.MouseButton.Right : Avalonia.Input.MouseButton.Left;
        on.MouseMove(Spot(0), verb == "drop" ? RawInputModifiers.LeftMouseButton : RawInputModifiers.None); Settle(30);
        if (verb == "move") { Settle(300); return Menus(); }
        if (verb is "wheel" or "tilt")
        {
            double notches = double.Parse(rest[2], System.Globalization.CultureInfo.InvariantCulture);
            var keys = rest.Length > 3 ? Enum.Parse<RawInputModifiers>(rest[3]) : RawInputModifiers.None;
            for (double left = Math.Abs(notches); left > 0; left--) { double step = Math.Sign(notches) * Math.Min(left, 1); on.MouseWheel(Spot(0), verb == "tilt" ? new(-step, 0) : new(0, step), keys); Settle(20); }
            return "";
        }
        if (verb == "dclick") { on.MouseDown(Spot(0), button); on.MouseUp(Spot(0), button); }
        bool far = verb is "drag" or "hold";
        var with = verb is "click" && rest.Length > 2 ? Enum.Parse<RawInputModifiers>(rest[2]) : RawInputModifiers.None;
        if (verb != "drop") on.MouseDown(Spot(0), button, with);
        if (far) for (int i = 1; i <= 10; i++) { on.MouseMove(Spot(0) + (Spot(2) - Spot(0)) * (i / 10.0), RawInputModifiers.LeftMouseButton); Settle(20); }
        if (verb != "hold") on.MouseUp(far ? Spot(2) : Spot(0), button, with);
        Settle(300);
        return Menus();
    }
    private static TopLevel? OpenMenu => KillerFamily.Compat.ContextMenu.OpenNow is [.., var menu] ? TopLevel.GetTopLevel(menu) : null;
    /// <summary>What the open menu offers; a dimmed one is in brackets.</summary>
    private static string Menus() => OpenMenu is not { } top ? "no menu" : "menu " + string.Join(" | ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top).OfType<Avalonia.Controls.Button>()
        .Select(b => (Name: Avalonia.Automation.AutomationProperties.GetName(b) ?? "?", At: Avalonia.VisualExtensions.TranslatePoint(b, new(b.Bounds.Width / 2, b.Bounds.Height / 2), top) ?? default, On: b.IsEffectivelyEnabled))
        .Select(b => $"{(b.On ? b.Name : "[" + b.Name + "]")} @{b.At.X:0} {b.At.Y:0}")
        .Concat(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top).OfType<Avalonia.Controls.MenuItem>().Where(m => m.Header is string)
            .Select(m => (Name: (string)m.Header!, At: Avalonia.VisualExtensions.TranslatePoint(m, new(m.Bounds.Width / 2, m.Bounds.Height / 2), top) ?? default, On: m.IsEffectivelyEnabled))
            .Select(m => $"{(m.On ? m.Name : "[" + m.Name + "]")} @{m.At.X:0} {m.At.Y:0}")));
    // The control whose tooltip is up, so "tip" can show what it says and how it looks.
    private static Avalonia.Controls.Control? _tipOwner;
    private static bool _tipsWatched;
    private static string TipShot(Shell.MainWindow window, string file)
    {
        if (_tipOwner is not { } owner || !Avalonia.Controls.ToolTip.GetIsOpen(owner)) return "no tooltip";
        var tip = typeof(Avalonia.Controls.ToolTip).GetField("ToolTipProperty", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?.GetValue(null) is AvaloniaProperty property ? owner.GetValue(property) as Avalonia.Controls.Control : null;
        object? content = Avalonia.Controls.ToolTip.GetTip(owner);
        string says = ((content is Avalonia.Controls.TextBlock words
            ? words.Inlines is { Count: > 0 } runs ? string.Concat(runs.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : words.Text
            : content?.ToString()) ?? "").Replace("\n", " / ");
        if (tip != null && TopLevel.GetTopLevel(tip) is { } top && !ReferenceEquals(top, window) && file.Length > 0)
        {
            using var frame = top.CaptureRenderedFrame(); frame!.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return $"'{says}' {frame.PixelSize} at {top.PointToScreen(default)}";
        }
        return $"'{says}'";
    }

    private static string MenuShot(string file)
    {
        if (OpenMenu is not { } top) return "no menu";
        using var frame = top.CaptureRenderedFrame(); frame!.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        return $"{frame.PixelSize} at {top.PointToScreen(default)}";
    }
    /// <summary>Runs the window until every page in view has its picture, at most 60 seconds, and gives its longest freeze.</summary>
    private static string Drawn(Shell.MainWindow window)
    {
        var all = Stopwatch.StartNew(); double frozen = 0;
        while (!window.ViewIsDrawn && all.ElapsedMilliseconds < 60000)
        {
            var turn = Stopwatch.StartNew();
            Settle(5);
            frozen = Math.Max(frozen, turn.Elapsed.TotalMilliseconds - 5);
        }
        return $"{(window.ViewIsDrawn ? "drawn" : "NOT DRAWN")} longest freeze {frozen:0} ms memory {Environment.WorkingSet >> 20} MB";
    }
    /// <summary>Scrolls a step a frame, 16 ms apart at best, and gives the frame times and how many frames showed a blank page.</summary>
    private static string Glide(Shell.MainWindow window, string[] rest)
    {
        var times = new List<double>(); int blank = 0; double draw = 0;
        for (int i = 0; i < int.Parse(rest[0]); i++)
        {
            var turn = Stopwatch.StartNew();
            if (_live)   // the time between frames the window was given
            {
                using var shown = new CancellationTokenSource(5000);
                window.RequestAnimationFrame(_ => { window.Drive("scroll", rest[1]); shown.Cancel(); });
                Dispatcher.UIThread.MainLoop(shown.Token);
                times.Add(turn.Elapsed.TotalMilliseconds);
                if (!window.ViewIsDrawn) blank++;
                continue;
            }
            window.Drive("scroll", rest[1]);
            Dispatcher.UIThread.RunJobs();
            double laid = turn.Elapsed.TotalMilliseconds;
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            draw += turn.Elapsed.TotalMilliseconds - laid;
            double ms = turn.Elapsed.TotalMilliseconds;
            times.Add(ms);
            if (!window.ViewIsDrawn) blank++;
            Settle((int)Math.Max(1, 16 - ms));
        }
        times.Sort();
        return $"drawing {draw / times.Count:0.0} ms of {times.Average():0.0} average, frame median {times[times.Count / 2]:0.0} ms, 95% {times[times.Count * 95 / 100]:0.0} ms, worst {times[^1]:0.0} ms, blank {blank} of {times.Count}";
    }
    /// <summary>Runs the window until nothing changes on it for 150 ms, at most 60 seconds.</summary>
    private static void Quiet(Shell.MainWindow window)
    {
        var all = Stopwatch.StartNew(); var still = Stopwatch.StartNew(); string last = "";
        while (still.ElapsedMilliseconds < 150 && all.ElapsedMilliseconds < 60000)
        {
            Settle(15);
            string now = window.Drive("state", "");
            if (now != last) { last = now; still.Restart(); }
        }
    }
}
