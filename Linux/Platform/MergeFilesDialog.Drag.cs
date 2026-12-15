// Dragging in the Merge window: a file's row to a new place, pages to a new place, and files in from the file manager. Where
// a drop lands is the Windows dialog's own rule (Controls/MergeFilesDialog.cs); here are the mouse and the mark it draws.
using System.Windows;
using KillerPDF.Services;

namespace KillerPDF;

internal sealed partial class MergeFilesDialog
{
    private int _draggedRow = -1;

    private void WireDrops()
    {
        foreach (var list in new[] { _list, _grid })
        {
            list.AddHandler(PointerReleasedEvent, (_, e) => DropDragged(e), RoutingStrategies.Tunnel, handledEventsToo: true);
            list.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), handledEventsToo: true);
        }
        // Escape during a drag gives it up with nothing moved; it closes the dialog only when nothing is being dragged.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || (_draggedPages is null && _draggedRow < 0)) return;
            EndDrag();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = DroppedFiles(e).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            Point spot = e.GetPosition(_grid);
            if (e.DragEffects != DragDropEffects.None && OverGrid(spot)) ShowDropMarker(DropTarget(spot)); else _dropMarker?.Hide();
        });
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => _dropMarker?.Hide());
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            e.Handled = true;
            _dropMarker?.Hide();
            string[] files = DroppedFiles(e);
            if (files.Length == 0) return;
            // On the page view, the new files' pages go where they were dropped, not at the end.
            Point spot = e.GetPosition(_grid);
            if (OverGrid(spot)) InsertDropped(files, DropTarget(spot).Index); else AddAndSelect(files);
        });
    }

    private static string[] DroppedFiles(DragEventArgs e) =>
        [.. (e.DataTransfer.TryGetFiles() ?? []).Select(file => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file)).OfType<string>()];

    private static bool PastDragDistance(Vector moved) =>
        Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance;

    // A tile dragged past the drag distance takes the selection with it when it is part of it.
    private void StartPageDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
        if (_draggedPages is null)
        {
            if (_pagePressAt is not { } start || _pagePressTile < 0 || !PastDragDistance(e.GetPosition(_grid) - start)) return;
            int tile = _pagePressTile;
            _pagePressAt = null;
            _collapseToTile = -1;
            int[] selected = SelectedTiles();
            int[] moving = selected.Contains(tile) ? selected : [tile];
            e.Inner.Pointer.Capture(_grid);
            // The drag holds the pages, not their places: a page count can arrive while it runs and move every place after it.
            _draggedPages = [.. moving.Select(index => _arrangement.Pages[index])];
        }
        Point spot = e.GetPosition(_grid);
        bool over = OverGrid(spot);
        Cursor = over ? Cursors.SizeAll : new Cursor(StandardCursorType.No);
        if (over) ShowDropMarker(DropTarget(spot)); else _dropMarker?.Hide();
        e.Handled = true;
    }

    // A row dragged past the drag distance moves to where it is dropped.
    private void StartRowDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
        if (_draggedRow < 0)
        {
            if (_pressAt is not { } start || _pressRow < 0 || !PastDragDistance(e.GetPosition(_list) - start)) return;
            _pressAt = null;
            e.Inner.Pointer.Capture(_list);
            _draggedRow = _pressRow;
        }
        Cursor = new Rect(_list.Bounds.Size).Contains(e.GetPosition(_list)) ? Cursors.SizeAll : new Cursor(StandardCursorType.No);
        e.Handled = true;
    }

    private void DropDragged(PointerReleasedEventArgs e)
    {
        _pressAt = _pagePressAt = null;
        MergePage[]? pages = _draggedPages;
        int from = _draggedRow;
        if (pages is null && from < 0) return;
        Point spot = e.GetPosition(_grid), at = e.GetPosition(_list);
        int slot = pages is not null && OverGrid(spot) ? DropTarget(spot).Index : -1;
        // Below the last row moves to the end; let go outside the list and nothing moves.
        int row = from >= 0 && new Rect(_list.Bounds.Size).Contains(at) ? RowAt(at) is var hit and >= 0 ? hit : _files.Paths.Count - 1 : -1;
        EndDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
        // The move rebuilds the list, so it runs once this click is over.
        Dispatcher.UIThread.Post(() =>
        {
            if (slot >= 0)
            {
                int[] places = _arrangement.IndicesOf(pages!);
                int landing = _arrangement.MoveTo(places, slot);
                if (landing >= 0) SelectTiles(landing, places.Length);
            }
            else if (row >= 0)
            {
                _files.Move(from, row);
                _arrangement.FollowFileOrder(_files.Paths);
                Refresh(Math.Clamp(row, 0, _files.Paths.Count - 1));
            }
        });
    }

    private void EndDrag()
    {
        if (_draggedPages is null && _draggedRow < 0) return;
        _draggedPages = null;
        _draggedRow = -1;
        ClearValue(CursorProperty);
        _dropMarker?.Hide();
    }

    /// <summary>The line between tiles where a drop goes.</summary>
    private sealed class PageDropMarker : Avalonia.Controls.Control
    {
        private double _x, _top, _bottom;
        private IBrush _brush = Brushes.SteelBlue;

        internal PageDropMarker(Visual grid)
        {
            IsHitTestVisible = false;
            IsVisible = false;
            AdornerLayer.SetAdornedElement(this, grid);
        }

        internal void Show(double x, double top, double bottom, IBrush brush)
        {
            (_x, _top, _bottom, _brush) = (x, top, bottom, brush);
            IsVisible = true;
            InvalidateVisual();
        }

        internal void Hide() => IsVisible = false;

        public override void Render(Avalonia.Media.DrawingContext dc)
        {
            dc.FillRectangle(_brush, new Rect(_x - 1, _top + 3, 2, Math.Max(0, _bottom - _top - 6)));
            dc.DrawEllipse(_brush, null, new Point(_x, _top + 3), 3, 3);
        }
    }
}
