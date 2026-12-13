// What the shared viewer asks of its window. A member that belongs to a panel not ported yet says so in the status line.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private void NotPorted(string what) => SetStatus(what + " is not in the Linux version yet.");

    string IShellServices.Loc(string key) => Loc(key);
    internal static string Loc(string key) => Avalonia.Application.Current is { } app && app.TryFindResource(key) is string text ? text : key;
    public void SetStatus(string text) => _status.Text = text;

    // ---- Search ----
    string? ISearchHost.CurrentFile => _viewer.CurrentFileRef;
    long ISearchHost.SearchRevision => 0;
    Guid? ISearchHost.NativeSearchRevisionId => _viewer.NativeDocumentRef?.CaptureReadRevision().Id;
    CurrentSearchSnapshot ISearchHost.CaptureSearchSnapshot() => _viewer.CaptureCurrentSearchSnapshot();
    public int CurrentPageIndex => _viewer.State.CurrentPage;
    bool ISearchHost.IsPageOnScreen(int page) => _viewer.IsPageOnScreen(page);
    void ISearchHost.GoToPage(int page) => _viewer.NavigateToPageExt(page);
    void ISearchHost.SetResultText(string text) => _matches.Text = text;
    void ISearchHost.SetResultCount(string text, string? tooltip) { _matches.Text = text; ToolTip.SetTip(_matches, tooltip); }
    void ISearchHost.ClearHighlights() => ClearHighlights();
    void ISearchHost.RepaintHighlights() => Highlight();
    bool ISearchHost.IsCovered(int page, double left, double bottom, double right, double top) => false;
    private void ClearHighlights()
    {
        foreach (var canvas in _viewer.AllPageCanvasesExt())
            foreach (var mark in canvas.Children.Where(c => c.Tag is "SearchHighlight").ToList()) canvas.Children.Remove(mark);
    }
    private void Highlight()
    {
        ClearHighlights();
        foreach (int page in _search.PagesWithResults)
            if (_viewer.VisibleCanvasForPageExt(page) is { } canvas) ApplySearchHighlights(page, canvas);
    }
    void IViewerHost.HighlightSearchResultsOnCurrentPage() => Highlight();
    public void ApplySearchHighlights(int page, Canvas canvas)
    {
        if (page < 0 || !_search.TryGetPageRects(page, out var rects) || !_viewer.RenderDimsRef.TryGetValue(page, out var drawn)) return;
        double width, height; int turned;
        if (_viewer.NativeDocumentRef is { } native)
        {
            if (page >= native.PageCount) return;
            var geometry = native.GetNativePageGeometry(page);
            (width, height) = SearchController.NativeHighlightPageSize(geometry);
            turned = geometry.IntrinsicRotation;
        }
        else
        {
            if (_viewer.DocumentRef is null || page >= _viewer.EnsureEngineDocumentSessionExt().PageCount) return;
            var geometry = _viewer.EnsureEngineDocumentSessionExt().Pages[page];
            (width, height, turned) = (geometry.Width, geometry.Height, geometry.Rotation);
        }
        if (width <= 0 || height <= 0) return;
        int rotation = _viewer.PageRotationsRef.TryGetValue(page, out int stored) ? stored : turned;
        foreach (var (left, bottom, right, top) in rects)
        {
            bool current = _search.IsCurrentArea(page, new(left, bottom, right, top));
            Rect match = RedactionGeometry.PageToCanvas(left, bottom, right, top, width, height, drawn.w, drawn.h, rotation);
            double pad = Math.Min(match.Width, match.Height) * 0.30;
            var mark = new Rectangle
            {
                Fill = new SolidColorBrush(current ? Color.FromArgb(150, 255, 190, 0) : Color.FromArgb(70, 255, 165, 0)),
                StrokeThickness = current ? 3.5 : 1, RadiusX = pad * 0.6, RadiusY = pad * 0.6,
                Width = Math.Max(match.Width + pad * 2, 4), Height = Math.Max(match.Height + pad * 2, 4), IsHitTestVisible = false, Tag = "SearchHighlight",
            };
            if (current) mark.SetResourceReference(Shape.StrokeProperty, "SelectionAccent");
            else mark.Stroke = new SolidColorBrush(Color.FromArgb(140, 255, 165, 0));
            Canvas.SetLeft(mark, match.X - pad); Canvas.SetTop(mark, match.Y - pad);
            canvas.Children.Add(mark);
        }
    }

    // ---- The window's own controls ----
    Window IShellServices.Window => this;
    void IViewerHost.PopulateRecentFilesList(PdfViewer viewer) { }
    void IViewerHost.UpdateFooterFade() { }
    void IViewerHost.UpdateTabStripFade() { }
    Border? IViewerHost.SearchBar => _searchBar;
    SearchController IViewerHost.Search => _search;
    TextBlock IViewerHost.FileNameLabel => _fileName;
    TextBlock IViewerHost.StatusText => _status;
    Avalonia.Controls.Control IViewerHost.ShortcutsOverlay => _shortcuts;
    CheckBox IViewerHost.LinkConfirmCheck => _linkConfirm;
    void IViewerHost.CloseSearchBar() { _searchBox.Text = ""; _viewer.Focus(); }
    void IViewerHost.ViewerNavigationChanged(PdfViewer viewer) { _syncing = true; _views.SelectedIndex = (int)viewer.State.Mode; _syncing = false; }
    bool IViewerHost.CloseFileEnabled { set { } }
    void IViewerHost.SyncZoomDisplay(string? fitTag, string text) { _zoomTag = fitTag; _zoomBox.Text = text; }
    string? IViewerHost.SelectedZoomTag => _zoomTag;
    void IViewerHost.CollapseZoomTextSelection() { }
    void IViewerHost.ViewerZoomChanged(PdfViewer viewer, double zoom) { }
    void IViewerHost.ViewerScrolled(PdfViewer viewer, double horizontal, double vertical) { }
    void IViewerHost.ViewerFocused() { }
    void IViewerHost.ViewerSizeChanged(PdfViewer viewer, object sender, SizeChangedEventArgs e) => PdfViewer.ClipToCard((Avalonia.Controls.Control)sender);
    void IViewerHost.ViewerDrop(PdfViewer viewer, object sender, DragEventArgs e) { foreach (string file in Dropped(e)) viewer.OpenInNewTabExt(file); }
    void IViewerHost.ViewerDragOver(PdfViewer viewer, object sender, DragEventArgs e) => e.DragEffects = Dropped(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
    private static IEnumerable<string> Dropped(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? []).Select(f => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f)).OfType<string>();
    void IViewerHost.ViewerDropZoneClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => Ask();
    void IViewerHost.ClearRecentFiles(object sender, System.Windows.Input.MouseButtonEventArgs e) { }
    void IViewerHost.ViewerTabStripMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) { }
    void IViewerHost.NewDocumentTab(PdfViewer viewer) => NewDocument();
    bool IViewerHost.FullScreen => false;
    bool IViewerHost.SpaceHeld => System.Windows.Input.Keyboard.Down.Contains(Key.Space);
    bool IViewerHost.IsViewerFocused(PdfViewer viewer) => true;
    bool IViewerHost.IsSplitView => false;
    bool IViewerHost.IsViewportLayoutReady => IsVisible;
    void IViewerHost.FocusViewer(PdfViewer viewer) { }
    bool IViewerHost.OtherViewerHasFile(PdfViewer viewer, string? file) => false;
    void IViewerHost.RunWithViewerContext(PdfViewer viewer, Action work) => work();
    Cursor IViewerHost.CursorForTool(EditTool tool) => CursorForTool(tool);
    string IViewerHost.WordsToText(IEnumerable<PdfExtractedWord> words) => string.Join(' ', words.Select(w => w.Text));
    SolidColorBrush IViewerHost.SwatchDimBorder => _swatchDimBorder;
    void IViewerHost.FadeOverlayOut(Avalonia.Controls.Control element) => element.IsVisible = false;
    void IViewerHost.FadeOutAndRemoveBar(Border? bar) { if (bar?.Parent is Panel panel) panel.Children.Remove(bar); }
    Avalonia.Controls.Control IViewerHost.BuildBarHost(Avalonia.Controls.Control content) => BuildBarHost(content);

    // ---- Panels that come with editing, forms, signing and tab tear-off ----
    void IViewerHost.HideSignaturePopup() { }
    PageAnnotation? IViewerHost.PairPartner(PageAnnotation annotation) => PairPartner(annotation);
    void IViewerHost.RenderStamps(PdfViewer viewer, int page) { }
    void IViewerHost.OpenStampTool(PdfViewer viewer) => NotPorted("Stamping");
    bool IViewerHost.StampHitTest(PdfViewer viewer, int page, Point position) => false;
    void IViewerHost.ShowTextSettings() => ShowTextSettings();
    void IViewerHost.HideTextSettings() => HideTextSettings();
    void IViewerHost.StyleEditBox(TextBox box) => StyleEditBox(box);
    void IViewerHost.ApplyTextStyleToSelection() => ApplyTextStyleToSelection();
    void IViewerHost.ShowDrawSettings(EditTool tool) => ShowDrawSettings(tool);
    void IViewerHost.HideDrawSettings() => HideDrawSettings();
    void IViewerHost.PlaceImageFromDialog(Point position, int page) => PlaceImageFromDialog(position, page);
    void IViewerHost.PlaceSignature(Point position, int page) => NotPorted("Signing");
    bool IViewerHost.PlaceTextStamp(Point position, int page) => false;
    void IViewerHost.ShowSignaturePopup() => NotPorted("Signing");
    void IViewerHost.FillSignField(bool initials, int number, int page, double x, double y, double width, double height) => NotPorted("Signing");
    void IViewerHost.ShapeToolMouseDown(int page, Point position, System.Windows.Input.MouseButtonEventArgs e) => ShapeToolMouseDown(page, position, e);
    void IViewerHost.CommitShapeDrag(int page) => CommitShapeDrag(page);
    void IViewerHost.UpdateShapePolyRubber(System.Windows.Input.MouseEventArgs e) => UpdateShapePolyRubber(e);
    void IViewerHost.OcrRegion(int page, Rect bounds) => NotPorted("Reading scanned pages");
    void IViewerHost.ShowShortcutsOverlayExclusive() { }
    PageAnnotation? IViewerHost.CloneAnnotation(PageAnnotation annotation) => CloneAnnotation(annotation);
    TextDecorationCollection? IViewerHost.BuildDecorations(bool underline, bool strike) => BuildDecorations(underline, strike);
    PdfViewer? IViewerHost.TabDropTarget(PdfViewer source, System.Windows.Input.MouseEventArgs e) => null;
    void IViewerHost.UpdateTabDragFeedback(PdfViewer source, PdfViewer.DocumentSession session, System.Windows.Input.MouseEventArgs e, PdfViewer? target) { }
    void IViewerHost.HideTabDragFeedback() { }
    void IViewerHost.MoveTabToPane(PdfViewer source, PdfViewer target, PdfViewer.DocumentSession session, System.Windows.Input.MouseEventArgs e) { }
    bool IViewerHost.IsOutsideWindow(System.Windows.Input.MouseEventArgs e) => false;
    void IViewerHost.TearOutTab(PdfViewer source, PdfViewer.DocumentSession session) { }
    IReadOnlyList<(string Name, Window Window)> IViewerHost.OtherDocumentWindows() => [];
    void IViewerHost.MoveTabToWindow(PdfViewer source, PdfViewer.DocumentSession session, Window target) { }
    bool IViewerHost.TryMoveTabToWindowUnderCursor(PdfViewer source, PdfViewer.DocumentSession session) => false;
}
