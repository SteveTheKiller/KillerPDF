// F11. The fade over the switch and the hint after it are Shell/FullScreen.cs (KEEP in wpf2cs.py). Here is the switch itself: the
// desktop covers the monitor when asked and puts the window back, so its place is noted only for the settings saved at exit.
using KillerPDF.Controls;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private bool _fullScreen, _fsAnimating;
    private WindowState _fsPrevState;
    private double _fsPrevLeft, _fsPrevTop, _fsPrevW, _fsPrevH;

    private void ApplyFullScreen(bool entering)
    {
        if (_fullScreen == entering) return;
        _fullScreen = entering;
        TitleBarBorder.IsVisible = FooterBorder.IsVisible = ResizeGripDots.IsVisible = _sidebar.IsVisible = !entering;
        ToolbarRowBorder.IsVisible = !entering && !_toolbarHidden;
        // The documents lie over the sidebar's column too, so the column keeps its width, and may even change it, underneath.
        Grid.SetColumn(_documentPanes, entering ? 0 : 1);
        Grid.SetColumnSpan(_documentPanes, entering ? 2 : 1);
        if (entering) ContentPane.Margin = new Thickness(0);
        else ContentPane.SetResourceReference(MarginProperty, "SplitHostMargin");
        foreach (var pane in Panes)
        {
            pane.RebuildTabStripExt();   // its strip, and the card's corners, follow _fullScreen
            pane.FillWindow(entering);
        }
        if (entering)
        {
            _fsPrevState = WindowState;
            (_fsPrevLeft, _fsPrevTop, _fsPrevW, _fsPrevH) = (Left, Top, Bounds.Width, Bounds.Height);
        }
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
