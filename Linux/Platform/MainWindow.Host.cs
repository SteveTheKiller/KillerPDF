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
    void IShellServices.SetStatus(string text) => SetStatus(text);
    public int CurrentPageIndex => _viewer.State.CurrentPage;

    // ---- The window's own controls ----
    Window IShellServices.Window => this;
    void IViewerHost.PopulateRecentFilesList(PdfViewer viewer) => PopulateRecentFilesList(viewer);
    void IViewerHost.UpdateFooterFade() => UpdateFooterFade();
    void IViewerHost.UpdateTabStripFade() => UpdateTabStripFade();
    Border? IViewerHost.SearchBar => _searchBar;
    SearchController IViewerHost.Search => Search;
    void IViewerHost.ApplySearchHighlights(int page, Canvas canvas) => ApplySearchHighlights(page, canvas);
    void IViewerHost.HighlightSearchResultsOnCurrentPage() => HighlightSearchResultsOnCurrentPage();
    TextBlock IViewerHost.FileNameLabel => FileNameLabel;
    TextBlock IViewerHost.StatusText => StatusText;
    Avalonia.Controls.Control IViewerHost.ShortcutsOverlay => ShortcutsOverlay;
    CheckBox IViewerHost.LinkConfirmCheck => LinkConfirmCheck;
    void IViewerHost.CloseSearchBar() => CloseSearchBar();
    void IViewerHost.ViewerNavigationChanged(PdfViewer viewer) => SyncPickerState();
    bool IViewerHost.CloseFileEnabled { set => _closeFileBtnRef.IsEnabled = value; }
    void IViewerHost.ViewerZoomChanged(PdfViewer viewer, double zoom) { }
    void IViewerHost.ViewerScrolled(PdfViewer viewer, double horizontal, double vertical) { }
    void IViewerHost.ViewerFocused() { }
    void IViewerHost.ViewerSizeChanged(PdfViewer viewer, object sender, SizeChangedEventArgs e) => PdfViewer.ClipToCard((Avalonia.Controls.Control)sender);
    void IViewerHost.ViewerDrop(PdfViewer viewer, object sender, DragEventArgs e) { e.Handled = true; OnPathsDropped([.. Dropped(e)]); }
    void IViewerHost.ViewerDragOver(PdfViewer viewer, object sender, DragEventArgs e) => e.DragEffects = Dropped(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
    private static IEnumerable<string> Dropped(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? []).Select(f => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f)).OfType<string>();
    void IViewerHost.ViewerDropZoneClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => Open_Click(sender, e);
    void IViewerHost.ClearRecentFiles(object sender, System.Windows.Input.MouseButtonEventArgs e) => RecentClearAll_Click(sender, e);
    void IViewerHost.ViewerTabStripMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (e.Pressed is { } press) PressCaption(press); }
    void IViewerHost.NewDocumentTab(PdfViewer viewer) => NewDocument();
    bool IViewerHost.FullScreen => _fullScreen;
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
    void IViewerHost.FadeOverlayOut(Avalonia.Controls.Control element) => FadeOverlayOut(element);
    void IViewerHost.FadeOutAndRemoveBar(Border? bar) { if (bar?.Parent is Panel panel) panel.Children.Remove(bar); }
    Avalonia.Controls.Control IViewerHost.BuildBarHost(Avalonia.Controls.Control content) => BuildBarHost(content);

    // ---- Panels that come with editing, forms, signing and tab tear-off ----
    void IViewerHost.HideSignaturePopup() => HideSignaturePopup();
    PageAnnotation? IViewerHost.PairPartner(PageAnnotation annotation) => PairPartner(annotation);
    void IViewerHost.RenderStamps(PdfViewer viewer, int page) => RenderStamps(page);
    void IViewerHost.OpenStampTool(PdfViewer viewer) => OpenStampTool();
    bool IViewerHost.StampHitTest(PdfViewer viewer, int page, Point position) => viewer.StampHitTestExt(page, position);
    void IViewerHost.ShowTextSettings() => ShowTextSettings();
    void IViewerHost.HideTextSettings() => HideTextSettings();
    void IViewerHost.StyleEditBox(TextBox box) => StyleEditBox(box);
    void IViewerHost.ApplyTextStyleToSelection() => ApplyTextStyleToSelection();
    void IViewerHost.ShowDrawSettings(EditTool tool) => ShowDrawSettings(tool);
    void IViewerHost.HideDrawSettings() => HideDrawSettings();
    void IViewerHost.PlaceImageFromDialog(Point position, int page) => PlaceImageFromDialog(position, page);
    void IViewerHost.PlaceSignature(Point position, int page) => PlaceSignature(position, page);
    bool IViewerHost.PlaceTextStamp(Point position, int page) => PlaceTextStamp(position, page);
    void IViewerHost.ShowSignaturePopup() => ShowSignaturePopup();
    void IViewerHost.FillSignField(bool initials, int number, int page, double x, double y, double width, double height) => FillSignField(initials, number, page, x, y, width, height);
    void IViewerHost.ShapeToolMouseDown(int page, Point position, System.Windows.Input.MouseButtonEventArgs e) => ShapeToolMouseDown(page, position, e);
    void IViewerHost.CommitShapeDrag(int page) => CommitShapeDrag(page);
    void IViewerHost.UpdateShapePolyRubber(System.Windows.Input.MouseEventArgs e) => UpdateShapePolyRubber(e);
    void IViewerHost.OcrRegion(int page, Rect bounds) => NotPorted("Reading scanned pages");
    void IViewerHost.ShowShortcutsOverlayExclusive() => ShowShortcutsOverlayExclusive();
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
