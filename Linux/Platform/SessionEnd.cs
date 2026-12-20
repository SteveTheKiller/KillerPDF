// App.OnSessionEnding for Linux. A logout reaches the app two ways: a desktop with an X session manager asks the toolkit,
// and the rest end the user's processes with SIGTERM (or SIGHUP when the terminal goes). A plain kill is the same SIGTERM.
// Each one asks about unsaved work as Windows does at a logout, and a Cancel keeps the app open.
using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace KillerPDF;

public partial class App
{
    /// <summary>Every document window has agreed to the session ending, so closing them asks nothing more.</summary>
    internal bool SessionEndingConfirmed { get; private set; }
    private bool _sessionEndingAsked;
    private static readonly List<PosixSignalRegistration> EndSignals = [];

    private void WatchForSessionEnd(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // Only the session manager raises this: the app's own Shutdown skips it.
        desktop.ShutdownRequested += (_, e) => { if (!e.Cancel && !ConfirmSessionEnding(desktop)) e.Cancel = true; };
        foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGHUP })
            EndSignals.Add(PosixSignalRegistration.Create(signal, context =>
            {
                context.Cancel = true;   // the app ends itself once the question is answered
                Dispatcher.UIThread.Post(() => { if (ConfirmSessionEnding(desktop)) desktop.Shutdown(); });
            }));
    }

    private bool ConfirmSessionEnding(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (SessionEndingConfirmed) return true;
        if (_sessionEndingAsked) return false;   // a second signal while the question is still open
        _sessionEndingAsked = true;
        try
        {
            var approvals = new List<(Shell.MainWindow Window, long Revision)>();
            foreach (var window in desktop.Windows.OfType<Shell.MainWindow>().ToArray())
            {
                if (!window.ConfirmSessionEnding(out long revision)) return false;
                approvals.Add((window, revision));
            }
            // A window opened or edited while the question was open has not agreed.
            var remaining = desktop.Windows.OfType<Shell.MainWindow>().ToArray();
            if (remaining.Length != approvals.Count
                || remaining.Any(window => !approvals.Any(approval => ReferenceEquals(approval.Window, window)))
                || approvals.Any(approval => approval.Window.SessionEndingEditRevision != approval.Revision))
                return false;
            foreach (var approval in approvals) approval.Window.SaveSessionEndingSettings();
            SessionEndingConfirmed = true;
            return true;
        }
        finally { _sessionEndingAsked = false; }
    }
}
