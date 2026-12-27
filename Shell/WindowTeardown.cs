using System.Windows;

namespace KillerPDF.Shell;

public partial class MainWindow
{
    private bool _windowResourcesReleased;

    private void MainWindow_Closed(object? sender, EventArgs args)
    {
        if (_windowResourcesReleased) return;
        _windowResourcesReleased = true;
        App.WindowIsGoing(this, "closing the window");   // #587
        Services.ThemeManager.ThemeChanged -= OnThemeChanged;
        App.RememberClosedWindow(this);
        if (Application.Current.MainWindow is null || ReferenceEquals(Application.Current.MainWindow, this))
            Application.Current.MainWindow = App.PrimaryWindow(this);
        _busyCts?.Cancel();
        // #495: a window closed while KillerPDF keeps running gives its tabs' copies back now. They
        // are gathered before the panes let go of their documents and deleted once they have.
        Viewer.CaptureActiveIfAny();
        ViewerB.CaptureActiveIfAny();
        App.Guard.Reached("closing the documents");
        List<string> released = [.. AllSessions().SelectMany(Controls.PdfViewer.TakeReleasableTemps)];
        Viewer.ReleaseWindowResourcesExt();
        ViewerB.ReleaseWindowResourcesExt();
        ReleaseUnreferencedTemps(released, closing: this);
        App.Guard.Reached("window closed");
    }

    /// <summary>True from the moment the window fades out: nothing can open in it anymore.</summary>
#if LINUX
    internal bool IsLeaving => _windowResourcesReleased;
#else
    internal bool IsLeaving => _fadingOut || _windowResourcesReleased;
#endif
}
