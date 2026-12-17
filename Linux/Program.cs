using Avalonia.Headless;
using KillerPDF.Services;

namespace KillerPDF;

/// <summary>The desktop's start: the scripted check, the command line, one copy at a time, and the window.</summary>
static class Program
{
    internal static FontManagerOptions Fonts => App.Fonts;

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

    [STAThread]
    public static int Main(string[] args)
    {
        App.Args = args;
        App.Prepare();
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        if (args.Length > 1 && args[0] == "--check") return Check.Run(args[1]);
        if (args.Length > 1 && args[0] == "--check-live") return Check.Run(args[1], live: true);
        if (Features.CliRunner.TryRunCli(args, out int result)) return result;
        App.Instance = SingleInstance.Claim([.. App.Launches().Select(App.Forwarded)], out bool failed);
        if (App.Instance is null)
        {
            if (failed) Console.Error.WriteLine("KillerPDF is already running but does not answer.");
            return failed ? 1 : 0;
        }
        return AppBuilder.Configure<App>().UsePlatformDetect().With(Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning).StartWithClassicDesktopLifetime(args);
    }
}
