// Dragging a bookmark in the Outline panel, inside the window. Where a drop lands, what it means and how the list scrolls
// near its edges are the Windows window's own rules (Shell/OutlineDrag.cs); here are the mouse and the mark it draws.
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private OutlineNodeRef? _outlineMoving;
    private DispatcherTimer? _outlineDragScroll;
    private Point _outlineDragAt;

    private void WireOutlineDrag()
    {
        if (_outlineDragWired) return;
        _outlineDragWired = true;
        OutlineTree.PreviewMouseLeftButtonDown += OutlineDrag_PreviewMouseLeftButtonDown;
        OutlineTree.AddHandler(PointerMovedEvent, (_, e) => DragOutline(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        OutlineTree.AddHandler(PointerReleasedEvent, (_, e) => DropOutline(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        OutlineTree.AddHandler(PointerCaptureLostEvent, (_, _) => EndOutlineDrag(), handledEventsToo: true);
        // Escape gives the drag up with nothing moved, as it does for pages.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_outlineMoving is null) return;
            if (e.Key == Key.Escape) EndOutlineDrag();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private void DragOutline(PointerEventArgs e)
    {
        if (!e.GetCurrentPoint(OutlineTree).Properties.IsLeftButtonPressed) { EndOutlineDrag(); return; }
        _outlineDragAt = e.GetPosition(OutlineScrollViewer);
        if (_outlineMoving is null)
        {
            if (_outlineDragArmed is null) return;
            Vector moved = e.GetPosition(OutlineTree) - _outlineDragStart;
            if (Math.Abs(moved.X) <= System.Windows.SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(moved.Y) <= System.Windows.SystemParameters.MinimumVerticalDragDistance) return;
            (_outlineMoving, _outlineDragArmed) = (_outlineDragArmed, null);
            ClearBookmarkMultiSelection();
            e.Pointer.Capture(OutlineTree);
            Avalonia.Controls.ToolTip.SetServiceEnabled(OutlineTree, false);
            // Held still near an edge, the list keeps scrolling, as it does in a desktop drag.
            _outlineDragScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _outlineDragScroll.Tick += (_, _) => { ScrollOutlineWhileDragging(_outlineDragAt); MarkOutlineDrop(); };
            _outlineDragScroll.Start();
        }
        MarkOutlineDrop();
        e.Handled = true;
    }

    private OutlineDrop? OutlineDropNow() =>
        _outlineMoving is { } moving && new Rect(OutlineScrollViewer.Bounds.Size).Contains(_outlineDragAt)
        && OutlineScrollViewer.TranslatePoint(_outlineDragAt, OutlineTree) is { } at ? OutlineDropAt(at, moving) : null;

    private void MarkOutlineDrop()
    {
        var drop = OutlineDropNow();
        OutlineTree.Cursor = drop is null ? new Cursor(StandardCursorType.No) : Cursors.SizeAll;
        if (drop is { } spot) ShowOutlineDropMarker(spot); else HideOutlineDropMarker();
    }

    private void DropOutline(PointerReleasedEventArgs e)
    {
        _outlineDragArmed = null;
        if (_outlineMoving is not { } moving) return;
        _outlineDragAt = e.GetPosition(OutlineScrollViewer);
        var landed = OutlineDropNow();
        EndOutlineDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
        if (landed is not { } drop) return;
        var (identity, target, place) = (moving.Identity, drop.Target.Identity, drop.Place);
        // The move rebuilds the rows, so it runs once this click is over.
        Dispatcher.UIThread.Post(() =>
        {
            if (!CanEditBookmarks) return;
            ApplyEngineBookmarkEdit(items => BookmarkTreeEdit.Move(items, identity, target, place));
            SelectMovedBookmark(identity, moving.Bookmark.Title, moving.PageIndex);
        }, DispatcherPriority.Background);
    }

    private void EndOutlineDrag()
    {
        if (_outlineMoving is null) return;
        _outlineMoving = null;
        _outlineDragScroll?.Stop();
        _outlineDragScroll = null;
        OutlineTree.ClearValue(CursorProperty);
        OutlineTree.ClearValue(Avalonia.Controls.ToolTip.ServiceEnabledProperty);
        HideOutlineDropMarker();
    }

    /// <summary>A line with a dot for a drop between rows, or an outline around the row that becomes the parent.</summary>
    private sealed class OutlineDropMarker : Avalonia.Controls.Control
    {
        private Rect _at;
        private bool _box;
        private IBrush _brush = Brushes.SteelBlue;

        internal OutlineDropMarker(Visual tree)
        {
            IsHitTestVisible = false;
            IsVisible = false;
            AdornerLayer.SetAdornedElement(this, tree);
        }

        internal void Show(Rect at, bool box, IBrush brush)
        {
            (_at, _box, _brush) = (at, box, brush);
            IsVisible = true;
            InvalidateVisual();
        }

        internal void Hide() => IsVisible = false;

        public override void Render(Avalonia.Media.DrawingContext dc)
        {
            if (_box) { dc.DrawRectangle(null, new Avalonia.Media.Pen(_brush, 1.5), _at, 3, 3); return; }
            dc.FillRectangle(_brush, new Rect(_at.Left, _at.Top - 1, _at.Width, 2));
            dc.DrawEllipse(_brush, null, new Point(_at.Left, _at.Top), 3, 3);
        }
    }
}
