// What a window takes from the last run. The tabs are Shell/SessionRestore.cs, and what is saved at exit is SaveWindowSettings in
// Shell/MainWindow.xaml.cs. Here is the order they come in, and the window's own size and place.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    /// <summary>The first window keeps the size, the place and the last session. One opened after it takes none of them.</summary>
    private readonly bool _ownsWindowGeometry;

    /// <summary>The size, place and state of the last run. A desktop that keeps a window's place to itself (Wayland) takes only the size and state.</summary>
    private void RestoreWindowBounds()
    {
        if (!_ownsWindowGeometry) return;
        var desktop = Screens.All.Select(screen => screen.WorkingArea).Aggregate(new PixelRect(), (all, area) => all.Width == 0 ? area : all.Union(area));
        var saved = StartupWindowPlacement.Decide(App.GetSetting, Width, Height, desktop.X, desktop.Y, desktop.Width, desktop.Height, tornOut: false);
        if (saved.Width is { } width && saved.Height is { } height) (Width, Height) = (width, height);
        if (saved.Left is { } left && saved.Top is { } top)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new((int)left, (int)top);
        }
        if (saved.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>The tab or files this window was opened for, or else the last session.</summary>
    private void OpenStartupTabs(LaunchTarget[] files, PdfViewer.DocumentSession? tornOut)
    {
        RestoreWindowSettings();
        WireSessionStore();
        if (tornOut != null)
        {
            SetRestoredSessions([tornOut], tornOut);
            ActiveViewer.ApplySessionStateExt(tornOut);
            ActiveViewer.RebuildTabStripExt();
            // A tab that was never looked at has not read its document yet.
            if (tornOut.Doc == null && tornOut.DeferredPath != null) ActiveViewer.MaterializeDeferredExt(tornOut);
            else { OpenSidebarForDocument(); ActiveViewer.RenderActiveSessionExt(); }
        }
        else if (files.Length > 0)
            foreach (var file in files) OpenFromExternal(file.Message);
        else RestoreLastSession(["KillerPDF"]);   // the files named at launch are handled above
        // An unanswered bar keeps the stored session as it is, so the list it offers is not written over.
        if (!_sessionPromptPending) App.ReleaseSessionWrites();
        TellAboutOtherCopy();
        Dispatcher.BeginInvoke(ShowWhatsNewAfterUpdate, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>The icon the window hides behind when the user wants that.</summary>
    private KillerFamily.Shell.CloseToTray _tray = null!;

    /// <summary>Brought forward for a file another launch handed over, out of the tray if it is there. Some desktops only mark the
    /// window as wanting attention instead.</summary>
    public void RestoreAndActivate() => _tray.ShowWindow();
}
