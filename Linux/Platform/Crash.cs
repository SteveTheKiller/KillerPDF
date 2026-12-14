// What happens to an error nothing caught. The window that reports it and its words are App.xaml.cs; here is how the toolkit hands one over.
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace KillerPDF;

public partial class App
{
    private static int _crashPending;

    /// <summary>From here on an uncaught error is written to a log and shown, and the app goes on when it can.</summary>
    internal static void CatchCrashes()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            QueueCrashDialog(e.Exception, CrashReporter.Capture(e.Exception, "Dispatcher"));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var error = e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown error");
            string log = CrashReporter.Capture(error, "AppDomain");
            Console.Error.WriteLine($"KillerPDF stopped unexpectedly: {error.Message} Details: {log}");
            // The runtime ends the process after this. The window needs the app's own thread, which is still running when another one failed.
            if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime || Dispatcher.UIThread.CheckAccess()) return;
            try { Dispatcher.UIThread.Invoke(() => ShowCrashDialog(error, log, isFatal: true)); }
            catch (Exception unshown) when (unshown is InvalidOperationException or OperationCanceledException) { }   // the log is written
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            // Reported long after its task ended, so there is nothing left to recover: it only goes in the log.
            e.SetObserved();
            CrashReporter.Capture(e.Exception.Flatten(), "TaskScheduler (observed background fault)");
        };
    }

    /// <summary>Shows the window once the failing step has unwound. One at a time: an error that repeats does not stack windows.</summary>
    private static void QueueCrashDialog(Exception error, string log)
    {
        if (Interlocked.Exchange(ref _crashPending, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            bool goOn;
            try { goOn = ShowCrashDialog(error, log, isFatal: false); }
            finally { Interlocked.Exchange(ref _crashPending, 0); }
            if (!goOn) (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(1);
        }, DispatcherPriority.ApplicationIdle);
    }
}
