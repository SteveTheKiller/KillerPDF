// A tab leaving for a window of its own, or for another one that is open. The move itself is Shell/TabTearOut.cs.
using KillerPDF.Controls;
using KillerPDF.Features;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private static long _uses;
    /// <summary>Higher for a window used later. Nothing here says which window is in front, and the one used last nearly always is.</summary>
    private long _lastUsed = ++_uses;

    bool IViewerHost.IsOutsideWindow(System.Windows.Input.MouseEventArgs e) => IsOutsideWindow(e);
    void IViewerHost.TearOutTab(PdfViewer source, PdfViewer.DocumentSession session) => TearOutTab(source, session);
    IReadOnlyList<(string Name, Window Window)> IViewerHost.OtherDocumentWindows() => OtherDocumentWindows();
    void IViewerHost.MoveTabToWindow(PdfViewer source, PdfViewer.DocumentSession session, Window target) => MoveTabToWindow(source, session, target);
    bool IViewerHost.TryMoveTabToWindowUnderCursor(PdfViewer source, PdfViewer.DocumentSession session) => TryMoveTabToWindowUnderCursor(source, session);

    private bool TryMoveTabToWindowUnderCursor(PdfViewer source, PdfViewer.DocumentSession session)
    {
        if (PointerCapture.Last is not { } last || OtherWindowAt(Avalonia.VisualExtensions.PointToScreen(this, last.GetPosition(this))) is not { } other) return false;
        MoveTabToWindow(source, session, other);
        return true;
    }

    private MainWindow? OtherWindowAt(PixelPoint point)
    {
        var others = Application.Current!.Windows.OfType<MainWindow>()
            .Where(w => w != this && w.IsVisible && w.WindowState != WindowState.Minimized).ToList();
        int at = UnderPoint(point,
            [.. others.Select(w => (new PixelRect(w.Position, PixelSize.FromSize(w.Bounds.Size, w.RenderScaling)), w._lastUsed))]);
        return at < 0 ? null : others[at];
    }

    /// <summary>Which of these frames a point on the screen is in, the one used last where they overlap, or -1. Everything is in the screen's own pixels.</summary>
    internal static int UnderPoint(PixelPoint point, IReadOnlyList<(PixelRect Frame, long Used)> windows)
    {
        int best = -1;
        for (int i = 0; i < windows.Count; i++)
            if (windows[i].Frame.Contains(point) && (best < 0 || windows[i].Used > windows[best].Used)) best = i;
        return best;
    }
}
