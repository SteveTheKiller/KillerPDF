// F11. The fade over the switch and the hint after it are Shell/FullScreen.cs (KEEP in wpf2cs.py). Here is the switch itself: the
// desktop covers the monitor when asked, so the window's own place needs no saving.
using KillerPDF.Controls;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private bool _fullScreen, _fsAnimating;
    private WindowState _fsPrevState;

    private void ApplyFullScreen(bool entering)
    {
        if (_fullScreen == entering) return;
        _fullScreen = entering;
        TitleBarBorder.IsVisible = FooterBorder.IsVisible = ResizeGripDots.IsVisible = _sidebar.IsVisible = !entering;
        ToolbarRowBorder.IsVisible = !entering && !_toolbarHidden;
        // The document lies over the sidebar's column too, so the column keeps its width, and may even change it, underneath.
        Grid.SetColumn(_viewer, entering ? 0 : 1);
        Grid.SetColumnSpan(_viewer, entering ? 2 : 1);
        _viewer.RebuildTabStripExt();   // its strip, and the card's corners, follow _fullScreen
        _viewer.FillWindow(entering);
        if (entering) _fsPrevState = WindowState;
        WindowState = entering ? WindowState.FullScreen : _fsPrevState;
        if (!entering) UpdateFooterFade();
        DrawWindowEdge();
    }

    /// <summary>The desktop can end full screen by itself. Its answers while it switches are not that, so this looks again once it is done.</summary>
    private void FollowDesktopOutOfFullScreen()
    {
        if (!_fullScreen || WindowState is WindowState.FullScreen or WindowState.Minimized) return;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            if (!_fullScreen || _fsAnimating || WindowState is WindowState.FullScreen or WindowState.Minimized) return;
            _fsPrevState = WindowState;
            ApplyFullScreen(false);
        }, TimeSpan.FromMilliseconds(500));
    }
}
