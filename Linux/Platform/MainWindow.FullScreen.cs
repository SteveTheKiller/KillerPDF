// F11. The fade over the switch and the hint after it are Shell/FullScreen.cs (KEEP in wpf2cs.py). Here is the switch itself: the
// desktop covers the monitor when asked and puts the window back, so its place is noted only for the settings saved at exit.
using KillerPDF.Controls;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private bool _fullScreen, _fsAnimating;
    private WindowState _fsPrevState;
    private double _fsPrevLeft, _fsPrevTop, _fsPrevW, _fsPrevH;

    private (int Column, int Columns, int Row, int Rows) _fsPanePlace;

    private void PlacePanes((int Column, int Columns, int Row, int Rows) at)
    {
        Grid.SetColumn(_documentPanes, at.Column); Grid.SetColumnSpan(_documentPanes, at.Columns);
        Grid.SetRow(_documentPanes, at.Row); Grid.SetRowSpan(_documentPanes, at.Rows);
    }

    private void ApplyFullScreen(bool entering)
    {
        if (_fullScreen == entering) return;
        if (entering) ShowRail();   // an autohide rail goes back into its track, and leaves again at the end (ApplySidebarSide)
        _fullScreen = entering;
        ApplyAltDrag();   // which must not move a full-screen window
        TitleBarBorder.IsVisible = FooterBorder.IsVisible = ResizeGripDots.IsVisible = _sidebar.IsVisible = !entering;
        ToolbarRowBorder.IsVisible = !entering && !_toolbarHidden;
        // The documents lie over the sidebar's place too, so it keeps its size, and may even change it, underneath.
        if (entering)
        {
            _fsPanePlace = (Grid.GetColumn(_documentPanes), Grid.GetColumnSpan(_documentPanes), Grid.GetRow(_documentPanes), Grid.GetRowSpan(_documentPanes));
            PlacePanes((0, 3, 0, 2));
        }
        else PlacePanes(_fsPanePlace);
        ContentPane.Margin = entering ? new Thickness(0) : DocPaneInsetMargin();
        if (!entering) ApplySidebarSide();   // which waits for the end of full screen, so a theme picked meanwhile is followed here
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

    /// <summary>The desktop can end full screen by itself. Its answers while it switches are not that, so this looks again once it is done.
    /// Nor is what it says of a window in the tray: that one comes back in full screen (CloseToTray).</summary>
    private void FollowDesktopOutOfFullScreen()
    {
        if (!_fullScreen || !IsVisible || WindowState is WindowState.FullScreen or WindowState.Minimized) return;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            if (!_fullScreen || !IsVisible || _fsAnimating || WindowState is WindowState.FullScreen or WindowState.Minimized) return;
            _fsPrevState = WindowState;
            ApplyFullScreen(false);
        }, TimeSpan.FromMilliseconds(500));
    }
}
