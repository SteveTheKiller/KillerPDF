// What the shared viewer asks of its window. A member that belongs to a panel not ported yet says so in the status line.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private void NotPorted(string what) => SetStatus(what + " is not in the Linux version yet.");

    public string Loc(string key) => Avalonia.Application.Current is { } app && app.TryFindResource(key) is string text ? text : key;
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

    // ---- Opening ----
    public void OpenFile(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".djvu" or ".djv" or ".epub") { NotPorted("Opening EPUB and DjVu books"); return; }
        _viewer.NativeDocumentRef?.Close(); _viewer.NativeDocumentRef = null;
        try
        {
            _viewer.DocumentRef?.Close(); _viewer.DocumentRef = null;
            if (PdfRestrictions.ReadEncryptionState(path) == PdfEncryptionState.Encrypted) { NotPorted("Opening protected files"); return; }
            var document = PdfWorkingDocument.Open(path, null);
            _viewer.DocumentRef = document;
            var source = CompleteDocumentSource.Capture(document);
            _viewer.CompleteDocumentSourceRef = source;
            _viewer.CurrentFileRef = source.Path;
            _viewer.CloseEngineDocumentSessionExt();
            int pages = _viewer.EnsureEngineDocumentSessionExt().Pages.Count;
            if (pages == 0) throw new InvalidOperationException("The PDF contains no pages.");
            _viewer.PublishedFileRef = null;
            _viewer.OriginalFileRef = path; _viewer.SuggestedNameRef = null;
            _viewer.LoadedRevisionRef = FileRevision.Capture(path);
            _fileName.Text = Path.GetFileName(path);
            Title = _fileName.Text + " - KillerPDF";
            _viewer.StampSpecRef = null;
            _viewer.AnnotationsRef.Clear(); _viewer.UndoStackRef.Clear(); _viewer.RedoStackRef.Clear(); _viewer.PageRotationsRef.Clear();
            _viewer.NavBackRef.Clear(); _viewer.NavForwardRef.Clear(); _viewer.RenderDimsRef.Clear();
            _viewer.FormTextValuesRef.Clear(); _viewer.FormChoiceValuesRef.Clear(); _viewer.FormCheckValuesRef.Clear(); _viewer.FormRadioValuesRef.Clear();
            _viewer.FormFontSizesRef.Clear(); _viewer.FormTextStylesRef.Clear();
            _search.ClearPageResults();
            _viewer.OpenedFromProtectedRef = false; _viewer.ProtectionRef = OpenedProtection.None;
            _viewer.BootstrapDocumentView(0, autoFit: true);
            SetStatus(string.Format(Loc("Str_Opened"), _fileName.Text, pages));
            _viewer.CompleteTabLoadExt();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or FormatException or ArgumentException)
        {
            _viewer.DocumentRef?.Close(); _viewer.DocumentRef = null;
            _viewer.CloseEngineDocumentSessionExt();
            SetStatus(string.Format(Loc("Str_Dlg_FailedOpen"), error.Message));
        }
    }

    // ---- The window's own controls ----
    Window IShellServices.Window => this;
    bool IViewerHost.SidebarShowingOutlines => false;
    void IViewerHost.PopulateRecentFilesList(PdfViewer viewer) { }
    void IViewerHost.SwitchSidebarToPagesTab() { }
    void IViewerHost.SyncSidebarToDocState(bool hasDoc, bool startup) { }
    void IViewerHost.UpdateFooterFade() { }
    void IViewerHost.UpdateTabStripFade() { }
    Border? IViewerHost.SearchBar => _searchBar;
    SearchController IViewerHost.Search => _search;
    TextBlock IViewerHost.FileNameLabel => _fileName;
    TreeView IViewerHost.OutlineTree { get; } = new();
    Button IViewerHost.SidebarOutlinesTab { get; } = new();
    TextBlock IViewerHost.StatusText => _status;
    Avalonia.Controls.Control IViewerHost.ShortcutsOverlay => _shortcuts;
    CheckBox IViewerHost.LinkConfirmCheck => _linkConfirm;
    void IViewerHost.CloseSearchBar() { _searchBox.Text = ""; _viewer.Focus(); }
    void IViewerHost.ViewerPageChanged(PdfViewer viewer, int page) { if (!_pageBox.IsFocused) _pageBox.Text = (page + 1).ToString(); }
    void IViewerHost.ViewerNavigationChanged(PdfViewer viewer) { _syncing = true; _views.SelectedIndex = (int)viewer.State.Mode; _syncing = false; }
    void IViewerHost.EnsureSidebarPageVisible(PdfViewer viewer, int page) { }
    void IViewerHost.ScrollSidebar(PdfViewer viewer, double delta) { }
    void IViewerHost.ClearSidebarPages(PdfViewer viewer) { }
    string IViewerHost.PageJumpText { get => _pageBox.Text ?? ""; set => _pageBox.Text = value; }
    bool IViewerHost.PageJumpEnabled { set => _pageBox.IsEnabled = value; }
    bool IViewerHost.CloseFileEnabled { set { } }
    string IViewerHost.PageTotalText { set => _pageTotal.Text = value + "  "; }
    void IViewerHost.SelectAllPageJumpText() => _pageBox.SelectAll();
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
    void IViewerHost.ViewerDropZoneClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => _ = Ask();
    void IViewerHost.ClearRecentFiles(object sender, System.Windows.Input.MouseButtonEventArgs e) { }
    void IViewerHost.ViewerBackgroundRightClick(object sender, System.Windows.Input.MouseButtonEventArgs e) { }
    void IViewerHost.ViewerTabStripMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) { }
    void IViewerHost.NewDocumentTab(PdfViewer viewer) => _ = Ask();
    void IViewerHost.SetTabPlacement(bool bottom) { }
    bool IViewerHost.FullScreen => false;
    bool IViewerHost.SpaceHeld => System.Windows.Input.Keyboard.Down.Contains(Key.Space);
    bool IViewerHost.IsViewerFocused(PdfViewer viewer) => true;
    bool IViewerHost.IsSplitView => false;
    bool IViewerHost.IsViewportLayoutReady => IsVisible;
    void IViewerHost.FocusViewer(PdfViewer viewer) { }
    bool IViewerHost.OtherViewerHasFile(PdfViewer viewer, string? file) => false;
    void IViewerHost.RunWithViewerContext(PdfViewer viewer, Action work) => work();
    Cursor IViewerHost.CursorForTool(EditTool tool) => tool == EditTool.Select ? Cursors.Arrow : Cursors.IBeam;
    string IViewerHost.WordsToText(IEnumerable<PdfExtractedWord> words) => string.Join(' ', words.Select(w => w.Text));
    SolidColorBrush IViewerHost.SwatchDimBorder { get; } = new(Color.FromArgb(80, 128, 128, 128));
    void IViewerHost.FadeOverlayOut(Avalonia.Controls.Control element) => element.IsVisible = false;
    void IViewerHost.FadeOutAndRemoveBar(Border? bar) { if (bar?.Parent is Panel panel) panel.Children.Remove(bar); }
    Avalonia.Controls.Control IViewerHost.BuildBarHost(Avalonia.Controls.Control content) => content;
    string IViewerHost.GestureFor(string cap) => cap;
    MenuItem IViewerHost.MakeMenuItem(string header, RoutedEventHandler click, string? gesture, string? glyph)
    {
        var item = new MenuItem { Header = header };
        item.Click += (s, e) => click(s!, e);
        return item;
    }
    ContextMenu IViewerHost.MakeThemedMenu() => new();

    // ---- Panels that come with editing, forms, signing and tab tear-off ----
    void IViewerHost.MarkDirty(PdfViewer viewer, bool dirty) { }
    void IViewerHost.ReconcileHistoryDirty(PdfViewer viewer) { }
    void IViewerHost.SetTool(EditTool tool) { if (tool != EditTool.Select) NotPorted("This tool"); }
    void IViewerHost.SaveAsWithName(string fileName) => NotPorted("Saving");
    bool IViewerHost.SaveActiveDocument() { NotPorted("Saving"); return false; }
    bool IViewerHost.UnlockOwnerRestrictions() { NotPorted("Unlocking"); return false; }
    void IViewerHost.FillCardMenu(ContextMenu menu, int columns, IReadOnlyList<ViewerCardTile> tiles)
    {
        foreach (var tile in tiles)
        {
            var item = new MenuItem { Header = tile.Caption, IsEnabled = tile.Enabled };
            if (tile.Act is { } act) item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
    }
    void IViewerHost.ShowObjectCard(PdfViewer viewer, ViewerObjectCard card, Avalonia.Controls.Control target) { }
    void IViewerHost.HideSignaturePopup() { }
    void IViewerHost.SaveTempAndReload(bool keepAnnotations, bool preserveZoom, Action<string>? finalizeSavedFile, Action<Dictionary<int, int>>? remapRotations,
        int? selectedPageAfterReload, UndoEntry? documentUndo, bool preserveRenderedPages, Action? onPublished) => NotPorted("Changing the document");
    void IViewerHost.RecordNavJump() { }
    PageAnnotation? IViewerHost.PairPartner(PageAnnotation annotation) => null;
    void IViewerHost.RenderStamps(PdfViewer viewer, int page) { }
    void IViewerHost.OpenStampTool(PdfViewer viewer) => NotPorted("Stamping");
    bool IViewerHost.StampHitTest(PdfViewer viewer, int page, Point position) => false;
    void IViewerHost.ShowTextSettings() { }
    void IViewerHost.HideTextSettings() { }
    void IViewerHost.StyleEditBox(TextBox box) { }
    void IViewerHost.ApplyTextStyleToSelection() { }
    void IViewerHost.ShowDrawSettings(EditTool tool) { }
    void IViewerHost.HideDrawSettings() { }
    void IViewerHost.PlaceImageFromDialog(Point position, int page) => NotPorted("Placing images");
    void IViewerHost.PlaceSignature(Point position, int page) => NotPorted("Signing");
    bool IViewerHost.PlaceTextStamp(Point position, int page) => false;
    void IViewerHost.ShowSignaturePopup() => NotPorted("Signing");
    void IViewerHost.FillSignField(bool initials, int number, int page, double x, double y, double width, double height) => NotPorted("Signing");
    void IViewerHost.ShapeToolMouseDown(int page, Point position, System.Windows.Input.MouseButtonEventArgs e) { }
    void IViewerHost.CommitShapeDrag(int page) { }
    void IViewerHost.UpdateShapePolyRubber(System.Windows.Input.MouseEventArgs e) { }
    void IViewerHost.OcrRegion(int page, Rect bounds) => NotPorted("Reading scanned pages");
    void IViewerHost.ShowShortcutsOverlayExclusive() { }
    PageAnnotation? IViewerHost.CloneAnnotation(PageAnnotation annotation) => null;
    TextDecorationCollection? IViewerHost.BuildDecorations(bool underline, bool strike) =>
        !underline && !strike ? null : [.. (underline ? TextDecorations.Underline : []), .. (strike ? TextDecorations.Strikethrough : [])];
    void IViewerHost.PopulateContextMenu(PdfViewer viewer, Point point, int page) { }
    void IViewerHost.RefreshPageList(PdfViewer viewer) { }
    void IViewerHost.LoadOutlines(PdfViewer viewer) { }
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
