using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using KillerPDF.Services;
using Xunit;

// One app and one set of settings per process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace KillerPDF.Linux.Tests
{
    /// <summary>The Linux app, started once with no display on a thread of its own. Its settings, its files and the desktop's
    /// settings all live in a folder of this run's.</summary>
    internal static class LinuxApp
    {
        internal static readonly string Folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "killerpdf-linux-tests", Guid.NewGuid().ToString("N"))).FullName;
        private static readonly Lazy<Thread> Started = new(Start);

        /// <summary>Runs a check on the app's thread. It starts at 100%: a dialog without an owner takes the size the app said last,
        /// which could be an earlier test's.</summary>
        internal static void Run(Action check)
        {
            _ = Started.Value;
            Dispatcher.UIThread.Invoke(() =>
            {
                KillerFamily.Windowing.DialogScale.SetAppSize(_sizer ??= new KillerFamily.Compat.Window(), 1);
                check();
            });
        }

        private static KillerFamily.Compat.Window? _sizer;

        /// <summary>Lets the app go on for a while: its timers, its layout and what it posts.</summary>
        internal static void Wait(int milliseconds)
        {
            var frame = new DispatcherFrame();
            DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
            Dispatcher.UIThread.PushFrame(frame);
        }

        /// <summary>Lets the app go on until nothing has held it up for a second, which takes longer on a busy computer.</summary>
        internal static void Rest()
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            for (int quiet = 0; quiet < 10 && limit.Elapsed < TimeSpan.FromSeconds(30);)
            {
                var slice = System.Diagnostics.Stopwatch.StartNew();
                Wait(100);
                quiet = slice.ElapsedMilliseconds < 200 ? quiet + 1 : 0;
            }
        }

        private static Thread Start()
        {
            // A KDE desktop where a turn of the wheel is five lines and a drag starts after nine pixels.
            string desktop = Directory.CreateDirectory(Path.Combine(Folder, "config")).FullName;
            File.WriteAllText(Path.Combine(desktop, "kdeglobals"), "[General]\nWheelScrollLines=8\n[KDE]\nWheelScrollLines=5\nStartDragDist=9\n");
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", desktop);
            string settings = Directory.CreateDirectory(Path.Combine(Folder, "settings")).FullName;
            File.WriteAllText(Path.Combine(settings, "settings.json"), """{"WindowState":"Normal","NoRecentFiles":"1"}""");
            Environment.SetEnvironmentVariable("KILLERPDF_CONFIG", settings);
            AppDataPaths.StartupSmokeRoot = Folder;

            var ready = new TaskCompletionSource();
            var thread = new Thread(() =>
            {
                try
                {
                    Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
                    if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
                    AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                        .With(Program.Fonts).SetupWithoutStarting();
                    ready.SetResult();
                }
                catch (Exception e) { ready.SetException(e); return; }
                Dispatcher.UIThread.MainLoop(CancellationToken.None);
            }) { IsBackground = true, Name = "KillerPDF" };
            if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Task.GetAwaiter().GetResult();
            // The app ends itself 15 seconds after its last window has closed (#587), and here that would end the run.
            _ = App.Guard.Hold("the tests");
            return thread;
        }
    }
}
