// Dragging thumbnails into another order, or into another document in the other pane or another window. What a drag carries, where
// it lands and what it does are the Windows window's own rules (Shell/DragDrop.cs). Here are the mouse that carries it, which stays
// inside the program, and files dropped on the list by the desktop.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private PageDragPayload? _pagesMoving;
    private bool _pagesMayReorder;
    private (MainWindow Window, PdfViewer? Viewer)? _pagesOver;   // the list when there is no viewer

    private void WirePageDrag()
    {
        PageList.PreviewMouseLeftButtonDown += PageList_PreviewMouseLeftButtonDown;
        PageList.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_pagesMoving is null) { PageList_PreviewMouseMove(PageList, new(e)); return; }
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) FollowPageDrag(e); else EndPageDrag();
            e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        PageList.AddHandler(PointerReleasedEvent, (_, e) => { if (_pagesMoving is not null) DropPages(e); }, RoutingStrategies.Tunnel, handledEventsToo: true);
        PageList.AddHandler(PointerCaptureLostEvent, (_, _) => EndPageDrag(), handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_pagesMoving is null) return;
            if (e.Key == Key.Escape) EndPageDrag();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        DragDrop.SetAllowDrop(PageList, true);
        PageList.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            bool takes = _doc != null && Dropped(e).Any(IsOpenablePath);
            e.DragEffects = takes ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            if (takes) { UpdatePageDragAutoScroll(e.GetPosition(PageList)); ShowPageDropIndicator(e.GetPosition(PageList)); }
            else LeavePageList();
        });
        PageList.AddHandler(DragDrop.DragLeaveEvent, (_, _) => LeavePageList());
        PageList.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            string[] files = [.. Dropped(e).Where(IsOpenablePath)];
            int at = _pageDropInsertionIndex;
            LeavePageList();
            if (_doc is null || files.Length == 0) return;
            e.Handled = true;
            AppendFilesToCurrentDoc(files, at >= 0 ? at : _doc.PageCount);
        });
    }

    private void LeavePageList() { StopPageDragAutoScroll(); HidePageDropIndicator(); }

    /// <summary>A limited document's pages may go to another tab, which asks for the owner password, but not into another order.</summary>
    private void BeginPageDrag(PageDragPayload pages, bool restricted, System.Windows.Input.MouseEventArgs e)
    {
        (_pagesMoving, _pagesMayReorder, _pageDragArmed) = (pages, !restricted, false);
        e.Inner.Pointer.Capture(PageList);
        System.Windows.Input.Mouse.OverrideCursor = _pageDragCursor?.Cursor;
        Avalonia.Controls.ToolTip.SetServiceEnabled(PageList, false);
    }

    private void FollowPageDrag(PointerEventArgs e)
    {
        Point at = e.GetPosition(this);
        var onScreen = Avalonia.VisualExtensions.PointToScreen(this, at);
        var window = new Rect(Bounds.Size).Contains(at) ? this : OtherWindowAt(onScreen);
        var over = window?.PagesOver(_pagesMoving!, _pagesMayReorder, window == this ? at : window.PointToClient(onScreen), out _);
        (MainWindow, PdfViewer?)? now = over is { } place ? (window!, place.Viewer) : null;
        if (_pagesOver is { } before && before != now) before.Window.LeavePages(before.Viewer);
        _pagesOver = now;
    }

    /// <summary>Marks where the pages would land at a point of this window, and answers with it. The list is the place without a viewer.</summary>
    private (PdfViewer? Viewer, bool Takes)? PagesOver(PageDragPayload pages, bool reorder, Point at, out int insertAt)
    {
        insertAt = -1;
        if (PageList.IsEffectivelyVisible && Avalonia.VisualExtensions.TranslatePoint(this, at, PageList) is { } inList && new Rect(PageList.Bounds.Size).Contains(inList))
        {
            bool takes = _doc != null && (reorder || pages.SourceViewer != ActiveViewer);
            if (!takes) { LeavePageList(); return (null, false); }
            UpdatePageDragAutoScroll(inList);
            ShowPageDropIndicator(inList);
            insertAt = _pageDropInsertionIndex;
            return (null, insertAt >= 0);
        }
        foreach (var viewer in Panes)
        {
            if (!viewer.IsEffectivelyVisible || Avalonia.VisualExtensions.TranslatePoint(this, at, viewer) is not { } inside || !new Rect(viewer.Bounds.Size).Contains(inside)) continue;
            FocusPane(viewer);
            var there = new DragEventArgs(DragDrop.DragOverEvent, new DataTransfer(), this, at, KeyModifiers.None) { Source = this.InputHitTest(at) };
            if (pages.SourceViewer != viewer && viewer.ShowPageImportDropIndicator(there, out insertAt)) return (viewer, true);
            viewer.HidePageImportDropIndicator();
            return (viewer, false);
        }
        return null;
    }

    private void LeavePages(PdfViewer? viewer)
    {
        if (viewer is null) LeavePageList(); else viewer.HidePageImportDropIndicator();
    }

    private void DropPages(PointerReleasedEventArgs e)
    {
        var (pages, reorder) = (_pagesMoving!, _pagesMayReorder);
        FollowPageDrag(e);
        var place = _pagesOver;
        int insertAt = -1;
        bool takes = false;
        if (place is { } at)
        {
            var point = at.Window == this ? e.GetPosition(this) : at.Window.PointToClient(Avalonia.VisualExtensions.PointToScreen(this, e.GetPosition(this)));
            takes = at.Window.PagesOver(pages, reorder, point, out insertAt) is { Takes: true };
        }
        EndPageDrag(landed: takes);
        e.Pointer.Capture(null);
        e.Handled = true;
        if (!takes || place is not { } to) return;
        // The move rebuilds the list, so it runs once this click is over.
        Dispatcher.UIThread.Post(() =>
        {
            if (to.Window != this) to.Window.Activate();
            var target = to.Viewer ?? to.Window.ActiveViewer;
            if (target == pages.SourceViewer) to.Window.MovePagesTo(pages.PageIndices, insertAt);
            else to.Window.ImportDraggedPages(target, pages, insertAt);
        }, DispatcherPriority.Background);
    }

    private void EndPageDrag(bool landed = false)
    {
        if (_pagesMoving is not { } pages) return;
        _pagesMoving = null;
        if (_pagesOver is { } over) over.Window.LeavePages(over.Viewer);
        _pagesOver = null;
        LeavePageList();
        System.Windows.Input.Mouse.OverrideCursor = null;
        _pageDragCursor?.Dispose();
        _pageDragCursor = null;
        PageList.ClearValue(Avalonia.Controls.ToolTip.ServiceEnabledProperty);
        if (!landed) FocusPane(pages.SourceViewer);
    }
}

/// <summary>The first dragged page, half clear, with how many there are: Services/PageDragCursor.cs, drawn by this toolkit.</summary>
internal sealed class PageDragCursor : IDisposable
{
    internal Cursor Cursor { get; }
    private PageDragCursor(Cursor cursor) => Cursor = cursor;
    public void Dispose() => Cursor.Dispose();

    internal static PageDragCursor? Create(Avalonia.Media.Imaging.Bitmap? page, int count)
    {
        if (page is null || page.PixelSize.Width <= 0 || page.PixelSize.Height <= 0) return null;
        double scale = Math.Min(104.0 / page.PixelSize.Width, 138.0 / page.PixelSize.Height);
        var sheet = new Rect(10, 10, page.PixelSize.Width * scale, page.PixelSize.Height * scale);
        using var picture = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(124, 162), new Vector(96, 96));
        using (var draw = picture.CreateDrawingContext())
        {
            draw.DrawRectangle(Avalonia.Media.Brushes.White, new Avalonia.Media.Pen(Avalonia.Media.Brushes.Black, 1), sheet);
            using (draw.PushOpacity(0.5)) draw.DrawImage(page, sheet);
            if (count > 1)
            {
                var words = new Avalonia.Media.FormattedText(count.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture,
                    Avalonia.Media.FlowDirection.LeftToRight, Avalonia.Media.Typeface.Default, 11, Avalonia.Media.Brushes.White);
                double wide = Math.Max(22, words.Width + 12);
                var badge = new Rect(sheet.Right - wide + 7, sheet.Top - 7, wide, 20);
                draw.DrawRectangle(Avalonia.Media.Brushes.Black, null, badge, 10, 10);
                draw.DrawText(words, new Point(badge.Left + (badge.Width - words.Width) / 2, badge.Top + (badge.Height - words.Height) / 2));
            }
        }
        return new(new Cursor(picture, new PixelPoint(4, 4)));
    }
}
