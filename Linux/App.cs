using System.Text.Json;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using KillerPDF.Services;

namespace KillerPDF;

/// <summary>The Linux side of App: settings in one JSON file, owned temp files, and startup.</summary>
public partial class App : Application
{
    internal static string[] Args = [];
    internal static string? Option(string name) { int i = Array.IndexOf(Args, "--" + name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }

    private static string ConfigRoot => Environment.GetEnvironmentVariable("KILLERPDF_CONFIG")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KillerPDF");
    private static string SettingsPath => Path.Combine(ConfigRoot, "settings.json");
    private static readonly Lazy<Dictionary<string, string>> Settings = new(() =>
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(SettingsPath)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    });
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
        try
        {
            Directory.CreateDirectory(ConfigRoot);
            string next = SettingsPath + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(Settings.Value));
            File.Move(next, SettingsPath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine(e.Message); }
    }

    internal static bool IsPortable() => false;
    internal static bool IsStartupSmoke => false;
    internal static string SmokeDataRoot => ConfigRoot;
    internal static void ForgetClosedWindowFile(string? path) { }

    private static readonly Lazy<string> TempRoot = new(() => Directory.CreateTempSubdirectory("killerpdf-").FullName);
    internal static string MakeTempFile(string tag) => Path.Combine(TempRoot.Value, $"{tag}-{Guid.NewGuid():N}.pdf");
    internal static bool IsCleanupOwnedPath(string path) => TempRoot.IsValueCreated && Path.GetFullPath(path).StartsWith(TempRoot.Value + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    internal static void DeleteTempFiles()
    {
        if (!TempRoot.IsValueCreated) return;
        try { Directory.Delete(TempRoot.Value, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        AppTheme.Configure();
        ThemeManager.Initialize();
        if (Option("theme") is { } theme) ThemeManager.Apply(theme == "98SE" ? Theme.SE98 : Enum.Parse<Theme>(theme));
        RequestedThemeVariant = ThemeManager.Current is Theme.Light or Theme.SE98 ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        KillerFamily.Compat.TreeExtensions.TrackInput();
        foreach (string part in new[] { "Controls/Controls.xaml", "AppStyles.xaml" }) Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerPDF/" + part)));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        LocaleManager.Initialize();
        Controls.GrainTexture.Publish();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Shell.MainWindow(Args.Where(a => !a.StartsWith('-') && File.Exists(a)).ToArray());
            desktop.Exit += (_, _) => DeleteTempFiles();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    internal static FontManagerOptions Fonts => new()
    {
        DefaultFamilyName = "avares://KillerPDF/Fonts/#Killer Sans UI",
        // The Windows faces the themes name, as their closest faces here.
        FontFamilyMappings = new Dictionary<string, FontFamily>
        {
            ["Segoe MDL2 Assets"] = new("avares://KillerPDF/Fonts/#Killer Icons"),
            ["Marlett"] = new("avares://KillerPDF/Fonts/#Killer Icons"),
            ["Segoe UI"] = new("avares://KillerPDF/Fonts/#Killer Sans UI"),
            ["Microsoft Sans Serif"] = new("Liberation Sans"), ["Consolas"] = new("Liberation Mono"), ["Courier New"] = new("Liberation Mono"),
        },
    };

    [STAThread]
    public static int Main(string[] args)
    {
        App.Args = args;
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        Visual.ClipToBoundsProperty.OverrideDefaultValue<UserControl>(false);   // the viewer's pane shadow falls outside it
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        if (args.Length > 1 && args[0] == "--check") return Check.Run(args[1]);
        if (args.Length > 1 && args[0] == "--check-live") return Check.Run(args[1], live: true);
        return AppBuilder.Configure<App>().UsePlatformDetect().With(Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning).StartWithClassicDesktopLifetime(args);
    }
}
