// Split view is the Windows window's own code (Shell/SplitPane.cs, PaneDrag.cs). Here is what it asks of the desktop: how much room
// the window has beside it, and moving and sizing it. A desktop that keeps the window's place to itself (Wayland) does not move it.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private ColumnDefinition PaneACol => ContentPane.ColumnDefinitions[0];
    private ColumnDefinition PaneGutterCol => ContentPane.ColumnDefinitions[1];
    private ColumnDefinition PaneBCol => ContentPane.ColumnDefinitions[2];

    /// <summary>The desktop does not say when it has put the window against an edge, so only a window that fills the screen counts.</summary>
    private bool _chromeSquared => _fullScreen || WindowState == WindowState.Maximized;

    /// <summary>An edge of the window is being dragged. The desktop takes the mouse for that and does not say when it is done, so it
    /// lasts until the mouse is back over the window with no button held.</summary>
    private bool _inWindowSizeMove;

    private void ResizeByEdge(WindowEdge edge, PointerPressedEventArgs press)
    {
        _inWindowSizeMove = true;
        BeginResizeDrag(edge, press);
    }
    private void EndResizeByEdge(object? sender, PointerEventArgs e)
    {
        if (_inWindowSizeMove && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) _inWindowSizeMove = false;
    }

    /// <summary>An open document's picture in the Compare menu.</summary>
    private static Controls.PixelImage DocumentRowIcon(string? path) =>
        new() { Source = ShellIcons.Large(path ?? "document.pdf", isFolder: false), Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform };

    /// <summary>The work area of the screen the window is on, in the desktop's own pixels.</summary>
    private PixelRect? WorkArea => Screens.ScreenFromWindow(this)?.WorkingArea;
    private double RoomToGrowRight() => WorkArea is { } area ? Math.Max(0, (area.Right - Position.X) / RenderScaling - Bounds.Width) : 0;
    private double RoomToGrowLeft() => WorkArea is { } area ? Math.Max(0, (Position.X - area.X) / RenderScaling) : 0;
    private double CurrentWorkAreaWidth() => WorkArea is { } area ? area.Width / RenderScaling : double.PositiveInfinity;

    private void ShiftAndResizeWindow(double leftDelta, double widthDelta)
    {
        if (leftDelta != 0) Position = Position.WithX(Position.X + (int)Math.Round(leftDelta * RenderScaling));
        if (widthDelta != 0) Width = Math.Max(MinWidth, Bounds.Width + widthDelta);
    }
}
