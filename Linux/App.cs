using System.Text.Json;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;
using KillerPDF.Services;

namespace KillerPDF;

/// <summary>The Linux side of App: settings in one JSON file, owned temp files, and startup.</summary>
public partial class App : Application
{
    internal static string[] Args = [];
    /// <summary>This copy's place as the one that is running. Null for a check of the window that found another copy at work.</summary>
    internal static SingleInstance? Instance;
    // What the shared delivery code asks for: only Explorer starts the app with Shift held.
    private const bool StartedWithShift = false;
    private static readonly System.Diagnostics.Stopwatch SinceStartup = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>What this launch was asked to open: files, by their full paths, and a page a browser handed over. --page goes with the
    /// first, and each can also name its own, as file.pdf#page=3.</summary>
    internal static LaunchTarget[] Launches()
    {
        int? page = LaunchTarget.FromArguments(Args, File.Exists)?.Page;
        return [.. Files(Args).Select(a => LaunchTarget.FromText(AppPackage.LocalPath(a), File.Exists))
            .Where(open => File.Exists(open.Path) || ProtocolRegistrar.IsHandoffLaunch(open.Path))
            .Select((open, i) => new LaunchTarget(File.Exists(open.Path) ? Path.GetFullPath(open.Path) : open.Path, i == 0 ? page ?? open.Page : open.Page))];
    }

    /// <summary>What a launch sends to the copy already running. Each message ends at a line break, so a name with a line break or
    /// another control character in it goes as a file address, which writes them escaped; the listener turns it back into the path.</summary>
    internal static string Forwarded(LaunchTarget open)
    {
        string message = open.Path.Any(char.IsControl) && Path.IsPathFullyQualified(open.Path)
            ? new Uri(open.Path).AbsoluteUri + (open.Page is int page ? "#page=" + page.ToString(System.Globalization.CultureInfo.InvariantCulture) : "")
            : open.Message;
        // The menu entry's New Window, as Shift+Enter in File Explorer: the running copy gathers these into a window of their own.
        return NewWindow && File.Exists(open.Path) ? Services.ShiftLaunch.Mark(message) : message;
    }

    /// <summary>The New Window mark with no file after it: the launcher's New Window, which asks the running copy for an empty window.</summary>
    internal static readonly string EmptyNewWindow = Services.ShiftLaunch.Mark("");

    /// <summary>What a launch hands the running copy: its files, or with --new-window and none, the ask for an empty window.</summary>
    internal static string[] Sent() => Launches() is { Length: > 0 } files ? [.. files.Select(Forwarded)] : NewWindow ? [EmptyNewWindow] : [];

    // An option, so a file after a bare -- with that name is a file.
    private static bool NewWindow => Array.IndexOf(Args, "--new-window") is var at and >= 0 && (Array.IndexOf(Args, "--") is var stop && (stop < 0 || at < stop));

    /// <summary>A message from another launch as the window takes it: a file address back to its path, keeping a New Window mark.</summary>
    internal static string Received(string message) => Services.ShiftLaunch.TryUnmark(message, out string marked)
        ? Services.ShiftLaunch.Mark(AppPackage.LocalPath(marked))
        : AppPackage.LocalPath(message);

    // An option's value is not a file even when a file has that name, and after a bare -- everything is one.
    private static readonly HashSet<string> TakesValue = ["--page", "--theme", "--lang-file"];
    private static IEnumerable<string> Files(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--") { foreach (string rest in args[(i + 1)..]) yield return rest; yield break; }
            if (TakesValue.Contains(args[i])) { i++; continue; }
            if (!args[i].StartsWith('-')) yield return args[i];
        }
    }

    internal static string? Option(string name) { int i = Array.IndexOf(Args, "--" + name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }

    private static string ConfigRoot => Environment.GetEnvironmentVariable("KILLERPDF_CONFIG") ?? AppPackage.PortableFolder
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "KillerPDF");
    private static string SettingsPath => Path.Combine(ConfigRoot, "settings.json");
    private static readonly Lazy<Dictionary<string, string>> Settings = new(() =>
    {
        string text;
        try { text = File.ReadAllText(SettingsPath); }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        // A file that is there but cannot be read now may read later, so nothing is written over it this run.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _settingsUnreadable = true; return []; }
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? []; }
        catch (JsonException)
        {
            // A damaged file is kept beside the new one instead of being replaced by it.
            try { File.Copy(SettingsPath, SettingsPath + ".damaged", true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _settingsUnreadable = true; }
            return [];
        }
    });
    private static bool _settingsUnreadable;
    internal const string NoRecentFilesSetting = "NoRecentFiles";
    internal static string? GetSetting(string name) => Settings.Value.GetValueOrDefault(name);
    internal static void SetSetting(string name, string value)
    {
        if (Settings.Value.TryGetValue(name, out string? now) && now == value) return;
        Settings.Value[name] = value; SaveSettings();
    }
    internal static void RemoveSetting(string name) { if (Settings.Value.Remove(name)) SaveSettings(); }
    private static void SaveSettings()
    {
        // Written beside the real file and moved over it, so a crash cannot leave half a file.
        if (_settingsUnreadable) return;
        try
        {
            Directory.CreateDirectory(ConfigRoot);
            string next = SettingsPath + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(Settings.Value));
            File.Move(next, SettingsPath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine(e.Message); }
    }

    /// <summary>Clear all Data: every setting, the downloaded OCR models, and the copies a crashed run left. This run's own copies stay, because an open document
    /// is one of them and nothing here stops a file in use from being deleted.</summary>
    internal static bool ClearAllData()
    {
        try { _folderAutomation?.Pause(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        if (!StopFolderAutomation()) return false;
        try { if (Directory.Exists(FolderAutomationDirectory)) Directory.Delete(FolderAutomationDirectory, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine(e.Message); }
        Settings.Value.Clear();
        try { File.Delete(SettingsPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine(e.Message); }
        // The stored session is a file of its own, outside the settings.
        _sessionSaveTimer?.Stop();
        ForgetClosedSessionWindows();
        SessionStore.Delete(SessionStore.DefaultFile);
        try { if (Directory.Exists(AppDataPaths.TessDataDirectory)) Directory.Delete(AppDataPaths.TessDataDirectory, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine(e.Message); }
        TempFiles.Value.CleanupStale();
        return true;
    }

    internal static bool IsPortable() => false;
    internal static bool IsStartupSmoke => false;
    internal static string SmokeDataRoot => ConfigRoot;
    /// <summary>Windows starts the app again when its drawing fails. Nothing here does.</summary>
    internal static bool RestartedAfterRenderFailure => false;

    /// <summary>Working copies, some of them decrypted, so only this user may look inside. They sit on the disk and not in /tmp,
    /// which is often memory: a big document has several copies while it is edited.</summary>
    private static readonly Lazy<ProcessTempFiles> TempFiles = new(() =>
    {
        string root = Path.Combine(AppDataPaths.LocalRoot, "Temp");
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Directory.CreateDirectory(root, mine);
            File.SetUnixFileMode(root, mine);   // a folder that was already there keeps its old mode otherwise
        }
        return new ProcessTempFiles(root);
    });
    internal static string MakeTempFile(string tag) => TempFiles.Value.CreatePath(tag);
    internal static string MakeImportDirectory() => TempFiles.Value.CreateImportDirectoryPath();
    internal static bool IsCleanupOwnedPath(string path) => TempFiles.Value.Owns(path);
    internal static void ReleaseSessionTemps(IEnumerable<string> paths) => TempFiles.Value.Release(paths);
    /// <summary>This run's copies, and those of a run that crashed.</summary>
    internal static void DeleteTempFiles() { TempFiles.Value.Dispose(); TempFiles.Value.CleanupStale(); }
    /// <summary>The same at the end of a command, under the shared code's name for it.</summary>
    internal static void CleanupSessionTemps() => DeleteTempFiles();

    private static readonly Dictionary<string, string> SuggestedNames = [];
    internal static void RememberSuggestedName(string tempPath, string fileName) => SuggestedNames[tempPath] = fileName;
    internal static string? TakeSuggestedName(string tempPath) => SuggestedNames.Remove(tempPath, out string? name) ? name : null;

    // Most recent first. A line each, as a name here may hold the bar the Windows list is split on.
    internal static List<string> GetRecentFiles() => [.. (GetSetting("RecentFiles") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)];
    internal static void AddRecentFile(string path)
    {
        if (GetSetting(NoRecentFilesSetting) == "1" || string.IsNullOrWhiteSpace(path) || path.Contains('\n')) return;
        SetSetting("RecentFiles", string.Join('\n', RecentFilesList.With(GetRecentFiles(), path, 10)));
    }
    internal static void ClearRecentFiles() => RemoveSetting("RecentFiles");
    internal static void RemoveRecentFile(string path)
    {
        var rest = GetRecentFiles().Where(p => p != path).ToList();
        if (rest.Count == 0) ClearRecentFiles(); else SetSetting("RecentFiles", string.Join('\n', rest));
    }

    public override void Initialize()
    {
        Name = "KillerPDF";   // what a screen reader calls the app
        AvaloniaXamlLoader.Load(this);
    }
    public override void OnFrameworkInitializationCompleted()
    {
        AppTheme.Configure();
        FontManager.Current.AddFontCollection(new BuiltInFonts());
        _ = Task.Run(Services.InstalledFontCatalog.Warm);
        ThemeManager.Initialize();
        // A name that is not a theme is ignored, as an unknown option is, instead of stopping the app before it opens.
        if (Option("theme") is { } theme && (theme == "98SE" ? Theme.SE98 : Enum.TryParse(theme, out Theme named) && Enum.IsDefined(named) ? named : (Theme?)null) is { } chosen)
            ThemeManager.Apply(chosen);
        RequestedThemeVariant = ThemeManager.Current is Theme.Light or Theme.SE98 ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        FilmGrain.Initialize();   // the saved grain choice, after the theme and before any window, as on Windows
        KillerPDF.Controls.AnimationSwitch.Start();   // and the saved Animations box
        // Linux desktops have no contrast palette to hand over, so while the desktop asks for high contrast the app shows
        // Black without grain, saving neither; the saved theme comes back when the desktop stops asking.
        KillerFamily.Accessibility.DesktopContrast.Changed += () =>
        {
            System.Windows.SystemParameters.Changed(nameof(System.Windows.SystemParameters.HighContrast));
            ThemeManager.StandIn(KillerFamily.Accessibility.DesktopContrast.High ? Theme.Black : null);
        };
        KillerFamily.Accessibility.DesktopContrast.Watch();
        DisplayProfiles.Watch();   // the monitor color profiles the desktop set, from colord
        TextBoxMenu.Watch();   // Cut, Copy, Paste and Select All on a text box's right-click
        IconTheme.Watch();   // the desktop's icon theme for the file window, which GNOME gives only through the portal
        LinuxUpdate.AppImageAsset = "KillerPDF-x86_64.AppImage";   // its name in the release's SHA256SUMS.txt (build/build-appimage.ps1)
        KillerFamily.Compat.TreeExtensions.TrackInput();
        KillerFamily.Compat.SelectedText.Track();   // a closed list shows its choice in the new language
        KillerFamily.Accessibility.AccessibleControls.Initialize();
        foreach (string part in new[] { "Controls/Controls.xaml", "Controls/Picker.xaml", "AppStyles.xaml", "AppShared.xaml" }) Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerPDF/" + part)));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        // Translator test mode, as App.xaml.cs has it: an outside translation file wins over the saved language.
        if (Option("lang-file") is string langFile) { try { LocaleManager.ExternalFile = Path.GetFullPath(langFile); } catch { /* bad path: normal locale */ } }
        LocaleManager.Initialize();
        LayoutDirection.Install();
        Controls.GrainTexture.Publish();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (!Check.Running) CatchCrashes();
            WatchForSessionEnd(desktop);
            // Copies a crashed run left, some of them decrypted, go now instead of at the next clean exit, as on Windows. A copy
            // that a running KillerPDF still holds stays.
            TempFiles.Value.CleanupStale();
            var first = new Shell.MainWindow(Launches()[TakenByOther..]);
            desktop.MainWindow = first;
            // File window icons are read for the screen's own pixels, as Windows hands them out for its scale.
            first.Opened += (_, _) => IconTheme.Scale = first.RenderScaling;
            first.ScalingChanged += (_, _) => IconTheme.Scale = first.RenderScaling;
            // The installer's offer to become the default PDF app, made once after the first window shows. A check run
            // asks for it by name instead (MainWindow's "defaultoffer").
            if (!Check.Running)
                first.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => DefaultPdfApp.OfferOnce(first), Avalonia.Threading.DispatcherPriority.Background);
            bool opened = false;
            first.Opened += (_, _) => Volatile.Write(ref opened, true);
            Instance?.Listen(message =>
            {
                if (message != EmptyNewWindow) return TakeExternalOpen(Received(message));
                if (PrimaryWindow() is null) return false;
                new Shell.MainWindow(Array.Empty<LaunchTarget>()).Show();
                return true;
            }, starting: () => !Volatile.Read(ref opened) && SinceStartup.Elapsed < TimeSpan.FromSeconds(30));
            StartFolderAutomationIfConfigured();
            // The place is given up first, so a launch from here on opens a window of its own instead of one that is going away.
            desktop.Exit += (_, _) =>
            {
                Instance?.Dispose();
                Guard.Reached("stopping automatic folders");
                StopFolderAutomation();
                Guard.Reached("deleting temporary files");
                DeleteTempFiles();
                Guard.Reached("exited");
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    internal static FontManagerOptions Fonts
    {
        get
        {
            var faces = new Dictionary<string, FontFamily>
            {
                ["Segoe MDL2 Assets"] = new("avares://KillerPDF/Fonts/#Killer Icons"),
                ["Marlett"] = new("avares://KillerPDF/Fonts/#Killer Icons"),
                ["Liberation Sans"] = BuiltInFonts.Family("Liberation Sans"), ["Liberation Serif"] = BuiltInFonts.Family("Liberation Serif"), ["Liberation Mono"] = BuiltInFonts.Family("Liberation Mono"),
            };
            // The Windows faces the themes name, as their closest faces here. One that is installed keeps its name: the system also
            // picks it for scripts the app's own faces lack, and a stand-in without those letters would leave the text blank.
            var installed = SkiaSharp.SKFontManager.Default.GetFontFamilies().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, face) in new (string, FontFamily)[]
            {
                ("Segoe UI", new("avares://KillerPDF/Fonts/#Killer Sans UI")),
                ("Microsoft Sans Serif", BuiltInFonts.Family("Liberation Sans")), ("Arial", BuiltInFonts.Family("Liberation Sans")),
                ("Consolas", BuiltInFonts.Family("Liberation Mono")), ("Courier New", BuiltInFonts.Family("Liberation Mono")),
            })
                if (!installed.Contains(name)) faces[name] = face;
            return new() { DefaultFamilyName = "avares://KillerPDF/Fonts/#Killer Sans UI", FontFamilyMappings = faces };
        }
    }

    /// <summary>The toolkit's drawing and the app's words for a command, with no window, theme or screen.</summary>
    internal static void ReadyWithoutWindow() =>
        AppBuilder.Configure<CommandApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).With(Fonts).SetupWithoutStarting();

    private sealed class CommandApp : Application
    {
        public override void Initialize()
        {
            FontManager.Current.AddFontCollection(new BuiltInFonts());
            Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        }
    }

    [System.Runtime.InteropServices.DllImport("libc.so.6", EntryPoint = "dlopen")]
    private static extern nint OpenLibrary(string path, int flags);

    /// <summary>Ties the text shaper that ships with the app to its own code. FreeType 2.14 loads the system's HarfBuzz for the whole process
    /// while fontconfig reads a font that isn't in its cache yet. A shaper still looking for its functions after that finds the system's, and the app crashes.</summary>
    private static void BindTextShaper()
    {
        const int now = 2;
        try { OpenLibrary(Path.Combine(AppContext.BaseDirectory, "libHarfBuzzSharp.so"), now); }
        catch (EntryPointNotFoundException) { }   // a C library from before 2.34, older than any FreeType that does this
    }

    [STAThread]
    public static int Main(string[] args)
    {
        BindTextShaper();   // before anything looks for a font
        App.Args = args;
        Services.WorkingCopies.Create = App.MakeTempFile;   // before a command writes its first copy
        KillerFamily.Deployment.StartupRegistration.IconName = "net.killerpdf.KillerPDF";   // the name every package installs the icon under
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        Visual.ClipToBoundsProperty.OverrideDefaultValue<UserControl>(false);   // the viewer's pane shadow falls outside it
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        if (args.Length > 1 && args[0] == "--check") return Check.Run(args[1]);
        if (args.Length > 1 && args[0] == "--check-live") return Check.Run(args[1], live: true);
        var windowCatchesItsOwn = App.CatchCommandCrashes();
        // Save as KillerPDF on pictures in the file manager: headless, and never handed to an open window.
        if (Services.ImagesToPdfPlan.VerbFiles(args) is { } verbImages) return Services.ImagesToPdfCommand.Run(verbImages);
        // A leading -- says that everything after it is a file to open, even a name that starts with a dash.
        if (!(args.Length > 0 && args[0] == "--") && Features.CliRunner.TryRunCli(args, out int result)) return result;
        windowCatchesItsOwn();
        App.Instance = SingleInstance.Claim(App.Sent(), out var start);
        if (App.Instance is null) return 0;
        App.Started(start);
        return AppBuilder.Configure<App>().UsePlatformDetect().With(Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning).StartWithClassicDesktopLifetime(args);
    }
}
