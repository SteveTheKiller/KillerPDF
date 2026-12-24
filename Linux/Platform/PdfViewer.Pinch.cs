// Two fingers zoom the page. The zooming is Controls/Viewer/PdfViewer.Zoom.cs, and this hands it the toolkit's gesture as WPF would.
namespace KillerPDF.Controls;

public partial class PdfViewer
{
    internal void FollowPinch()
    {
        double last = 1;
        bool begun = false;
        TouchScroll.Enable(PagePreviewPanel, () => HoldsSomething, DropHalfDone);
        PagePreviewPanel.GestureRecognizers.Add(new PinchGestureRecognizer());
        PagePreviewPanel.AddHandler(PinchEvent, (_, e) =>
        {
            if (!begun) { DropHalfDone(); begun = true; last = 1; PagePreview_ManipulationStarting(this, new()); }
            if (last > 0 && e.Scale > 0) PagePreview_ManipulationDelta(this, new(e.Scale / last, e.ScaleOrigin));
            last = e.Scale;
            e.Handled = true;
        });
        PagePreviewPanel.AddHandler(PinchEndedEvent, (_, _) =>
        {
            if (!begun) return;   // one finger lifting
            begun = false;
            PagePreview_ManipulationCompleted(this, new());
        });
    }

    /// <summary>A wheel tilted sideways, or two fingers moving across a touchpad, moves the page across. The shared handler knows only
    /// up and down, so it gets what is left of a slanted swipe and never a wheel that went nowhere.</summary>
    internal void FollowTilt() => PagePreviewPanel.AddHandler(PointerWheelChangedEvent, (_, e) =>
    {
        if (e.Delta.X == 0) return;
        int right = (int)Math.Round(-e.Delta.X * 120);
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) ScrollHorizontalExt(right != 0 ? right : -Math.Sign(e.Delta.X));
        if (e.Delta.Y == 0) e.Handled = true;
    }, RoutingStrategies.Tunnel);

    /// <summary>The press started a stroke or a shape, or took hold of something on the page, so the finger finishes that instead of scrolling.</summary>
    private bool HoldsSomething => _isDrawing || _redactDrawing || _isDraggingAnnot || _isResizingSig || _draggingTextEditHandle
        || _activeCropHandleTag is not null || _sourceImageDrag is not null || _sourceTextDrag is not null
        || _txtSelActive && _currentTool != EditTool.Select;

    /// <summary>Scrolling or zooming took over from a press that had begun drawing or selecting. Nothing of it stays on the page.</summary>
    private void DropHalfDone()
    {
        _handPress = null;   // the Hand tool's press is no click any more
        if (_isDrawing)
        {
            _isDrawing = false;
            (_activePreview?.Parent as Panel)?.Children.Remove(_activePreview!);
            _activePreview = null;
            _activeInk = null;
        }
        if (_redactDrawing) CancelRedactionDrag();
        if (_isSelecting || _txtSelActive)
        {
            _isSelecting = false;
            ClearTextSelection();
        }
    }
}
