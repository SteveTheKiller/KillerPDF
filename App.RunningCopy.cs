using System.IO;
using System.Windows;
using KillerFamily.Deployment;
using KillerPDF.Shell;

namespace KillerPDF;

// #587: a KillerPDF that no longer answers must not stop the next one from opening, and one whose windows are gone must end.
// How a launch decides is Services/RunningCopy.cs and what ends a stuck exit is Services/ExitGuard.cs.
public partial class App
{
    /// <summary>
    /// This copy opened beside one that doesn't answer. That copy may hold unsaved work and may wake up, so its stored
    /// session stays as it is: this one neither restores it nor writes its own.
    /// </summary>
    internal static bool Alongside { get; private set; }

    /// <summary>How many of this launch's files another copy took before it stopped answering.</summary>
    internal static int TakenByOther { get; private set; }

    internal static void Started(CopyStart start)
    {
        Alongside = start.Role == CopyRole.Alongside;
        TakenByOther = start.Taken;
    }

    internal static readonly ExitGuard Guard = new("KillerPDF " + AppVersion.Display,
        line => ExitGuard.AppendTo(Path.Combine(CrashReporter.LogDir, "exit.log"), line), ExitGuard.EndProcess,
#if LINUX
        work => Avalonia.Threading.Dispatcher.UIThread.Post(work),
#else
        work => Current?.Dispatcher.BeginInvoke(work),
#endif
        WindowsLeft);

    // A window that is fading out is disabled, so one whose fade never ends doesn't count as in use.
    private static ExitGuard.WindowsLeft WindowsLeft()
    {
        Window[] windows = Current is { } app ? [.. app.Windows.OfType<Window>()] : [];
        return new([.. windows.Select(window => window.GetType().Name)], windows.Any(window => window.IsVisible && window.IsEnabled));
    }

    /// <summary>Called when <paramref name="window"/> can no longer be kept open. Everything in it is saved by then. A window
    /// in the tray is open too; one that was never shown isn't.</summary>
    internal static void WindowIsGoing(MainWindow window, string step)
    {
        Guard.Reached(step);
#if !LINUX
        if (UpdateRestartPrepared) return;   // setup waits for this copy and has its own way with one that hangs
#endif
        if (DocumentWindows.Any(other => !ReferenceEquals(other, window) && other.IsLoaded && !other.IsLeaving)) return;
        Guard.Arm();
    }

    /// <summary>On the window's thread: whether a window can take the message, which is then opened right after the answer.</summary>
    private static bool TakeExternalOpen(string path)
    {
        if (PrimaryWindow() is not { } window) return false;
        window.Dispatcher.BeginInvoke(new Action(() => DeliverExternalOpen(path)));
        return true;
    }
}
