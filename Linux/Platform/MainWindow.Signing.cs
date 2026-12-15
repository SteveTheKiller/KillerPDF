// Dragging a signature from the picker onto the page. The press, the drag and the drop all stay in this window, so the
// pointer is followed here instead of starting a desktop drag. Picking one and then clicking the page is the shared code.
using KillerPDF.Controls;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private const double SignatureDragDistance = 4;

    private void InitializeSignaturePlacement(PdfViewer viewer)
    {
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_signatureDragRunning || _signatureDragOrigin is not { } origin || !ReferenceEquals(origin.Viewer, viewer)) return;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !SignatureDragIsCurrent(origin)) { _signatureDragOrigin = null; return; }
            var moved = e.GetPosition(viewer) - origin.Press;
            if (Math.Max(Math.Abs(moved.X), Math.Abs(moved.Y)) >= SignatureDragDistance) _signatureDragRunning = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            // Each pane adds its own handler to the window, so only the pane the drag started in may finish it.
            if (_signatureDragOrigin is not { } started || !ReferenceEquals(started.Viewer, viewer)) return;
            bool dropped = _signatureDragRunning;
            var origin = _signatureDragOrigin;
            _signatureDragRunning = false; _signatureDragOrigin = null;
            if (!dropped || origin == null || !SignatureDragIsCurrent(origin)) return;
            var drop = new DragEventArgs(DragDrop.DropEvent, new DataTransfer(), this, e.GetPosition(this), e.KeyModifiers);
            if (!viewer.TryGetSignatureDropTargetExt(drop, out var canvas, out int page, out var position)) return;
            e.Handled = true;
            _activeCanvas = canvas!;
            PlaceSignature(position, page);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}
