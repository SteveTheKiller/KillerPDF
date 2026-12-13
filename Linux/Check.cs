using System.Diagnostics;
using Avalonia.Headless;
using Avalonia.Threading;
using KillerPDF.Services;

namespace KillerPDF;

/// <summary>Drives the real window with no display: --check script.txt. One command a line; every result is printed.
/// open file | page n | zoom x | fit width|page | view name | theme name | search text | next | scroll dy | glide frames dy | drawn | wait ms | shot file | state</summary>
static class Check
{
    private static bool _live;
    internal static int Run(string script, bool live = false)
    {
        _live = live;
        Trace.Listeners.Add(new ConsoleTraceListener());
        if (live) AppBuilder.Configure<App>().UsePlatformDetect().With(Program.Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning).SetupWithoutStarting();
        else AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, Fps = 1, FrameBufferFormat = Avalonia.Platform.PixelFormats.Bgra8888 }).With(Program.Fonts)
            .LogToTrace(Avalonia.Logging.LogEventLevel.Warning).SetupWithoutStarting();
        var window = new Shell.MainWindow([]) { Width = 1280, Height = 900 };
        window.Show();
        Settle(200);
        int failed = 0;
        bool timed = script.Contains("timed");   // a timed script waits with "drawn", not for quiet
        foreach (string line in File.ReadAllLines(script))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            int cut = line.IndexOf(' ');
            string verb = cut < 0 ? line : line[..cut], rest = cut < 0 ? "" : line[(cut + 1)..];
            var clock = Stopwatch.StartNew();
            string answer = "";
            try
            {
                if (verb == "wait") Settle(int.Parse(rest));
                else if (verb == "shot" && live) Process.Start("grim", rest).WaitForExit();
                else if (verb == "shot") { Settle(30); using var frame = window.CaptureRenderedFrame(); frame!.Save(rest); answer = $"{frame.PixelSize}"; }
                else if (verb == "drawn") answer = Drawn(window);
                else if (verb == "glide") answer = Glide(window, rest.Split(' '));
                else answer = window.Drive(verb, rest);
                if (!timed && verb is not ("wait" or "shot" or "state" or "drawn" or "glide")) Quiet(window);
            }
            catch (Exception e) { failed++; answer = "FAILED " + e; }
            Console.WriteLine($"{clock.ElapsedMilliseconds,6} ms  {line}  {answer}");
        }
        App.DeleteTempFiles();
        return failed;
    }
    /// <summary>Runs the app's own loop, timers and all, for this long.</summary>
    private static void Settle(int ms)
    {
        using var end = new CancellationTokenSource(ms);
        var frames = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Background, (_, _) => AvaloniaHeadlessPlatform.ForceRenderTimerTick());
        if (!_live) frames.Start();
        Dispatcher.UIThread.MainLoop(end.Token);
        frames.Stop();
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
