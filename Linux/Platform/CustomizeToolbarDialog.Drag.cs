// Dragging a row in the toolbar's Customize window, within one list or across the two. The drop follows the Windows rules:
// the lower half of a row means after it, empty space means the end, and only buttons go to More.
using Avalonia.VisualTree;
using KillerPDF.Services;

namespace KillerPDF.Controls;

internal sealed partial class CustomizeToolbarDialog
{
    private ListBoxItem? _dragged;

    private void DragRows(ListBox list)
    {
        list.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { EndDrag(); return; }
            if (_dragged == null)
            {
                if (_dragItem == null) return;
                Vector moved = e.GetPosition(this) - _dragStart;
                if (Math.Abs(moved.X) < System.Windows.SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(moved.Y) < System.Windows.SystemParameters.MinimumVerticalDragDistance) return;
                (_dragged, _dragItem) = (_dragItem, null);
            }
            Cursor = ListAt(e.GetPosition(this)) is { } over && CanDrop(_dragged, over) ? Cursors.SizeAll : new Cursor(StandardCursorType.No);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        list.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_dragged is { } row && ListAt(e.GetPosition(this)) is { } target && CanDrop(row, target)) DropRow(row, target, e);
            EndDrag();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        list.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), handledEventsToo: true);
        // Escape during a drag gives it up with nothing moved; it closes the dialog only when nothing is being dragged.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || _dragged is null) return;
            EndDrag();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private void EndDrag() { if (_dragged != null) { _dragged = null; Cursor = Cursors.Arrow; } }

    private ListBox? ListAt(Point at) => (this.InputHitTest(at) as Visual)?.FindAncestorOfType<ListBox>(includeSelf: true) is { } list && (list == _bar || list == _more) ? list : null;

    private void DropRow(ListBoxItem row, ListBox list, PointerEventArgs e)
    {
        var source = row.FindAncestorOfType<ListBox>();
        if (source == null) return;
        var target = (this.InputHitTest(e.GetPosition(this)) as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (target == row) return;
        int index = target == null ? list.Items.Count : list.Items.IndexOf(target);
        if (target != null && e.GetPosition(target).Y > target.Bounds.Height / 2) index++;
        int from = source.Items.IndexOf(row);
        source.Items.Remove(row);
        if (source == list && from < index) index--;
        list.Items.Insert(Math.Clamp(index, 0, list.Items.Count), row);
        list.SelectedItem = row;
        Activate(list);
        SyncButtons();
    }
}
