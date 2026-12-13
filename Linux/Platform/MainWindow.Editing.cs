// Opening, changing and saving a document is the Windows window's own code (KEEP in wpf2cs.py). Here is what that code
// asks of the rest of the window: one window with one pane, and the parts that are not ported yet.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    // ---- One pane ----
    internal PdfViewer Viewer => _viewer;
    internal PdfViewer ViewerB => _viewer;
    private const bool _isSplit = false;
    private static void OpenSplit() { }
    private static void FocusPane(PdfViewer pane) { }
    private IEnumerable<PdfViewer.DocumentSession> AllSessions() => _viewer.SessionsRef;
    private static bool OtherPaneHasDirtyCopyOf(string? file) => false;

    // ---- The names the shared code has for this window's controls ----
    private SearchController Search => _search;
    private TextBlock FileNameLabel => _fileName;
    private ScrollViewer PagePreviewPanel => _viewer.PreviewScroller;
    private readonly Canvas ShortcutsOverlay = new();
    private Grid RootGrid => MainContentGrid;
    private Button? _saveAsBtnRef;

    // ---- Parts that come in with their own features ----
    private void OpenNativeFile(string path) => NotPorted("Opening EPUB and DjVu books");
    private void NoteDocumentOpenedForSession() { }
    private void CompleteProtectedRecovery(string path) { }
    private static void AbandonProtectedRecovery(string path) { }
    private void ScheduleToolbarAvailabilityRefresh() { }
    private void ScheduleSidebarPanelRefresh() { }
    private void UpdateStampIndicator() { }
    private StampSpec? _docStampSpec { get => _viewer.StampSpecRef; set => _viewer.StampSpecRef = value; }
    private bool HasActiveStamps => _docStampSpec is { } stamps && (stamps.NumbersEnabled || stamps.WmEnabled);
    private void SetTool(EditTool tool) { if (tool != EditTool.Select) NotPorted("This tool"); }
    private Task ExportStructuredToAsync(params object?[] _) { NotPorted("Exporting"); return Task.CompletedTask; }

    /// <summary>Closing with unsaved work asks first, and stays open when a save is canceled or fails.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        CommitEditorsForClose();
        if (!_isDirty && !AllSessions().Any(s => s.IsDirty)) return;
        var answer = KillerDialog.AskToSave(this, Loc("Str_Dlg_UnsavedExit"), Loc("Str_Btn_Save"), Loc("Str_Btn_DontSave"), Loc("Str_Btn_CancelDlg"));
        e.Cancel = answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !SaveAllDirtyDocuments());
    }

    // ---- What the viewer asks for ----
    void IViewerHost.MarkDirty(PdfViewer viewer, bool dirty) => MarkViewerDirty(viewer, dirty);
    void IViewerHost.ReconcileHistoryDirty(PdfViewer viewer)
    {
        MarkDirty(!viewer.MatchesSavedCheckpoint(_docStampSpec));
        viewer.CaptureActiveIfAny();
    }
    void IViewerHost.OpenFile(string path) => OpenFile(path);
    void IViewerHost.SetTool(EditTool tool) => SetTool(tool);
    void IViewerHost.SaveAsWithName(string fileName) => SaveAsWithName(fileName, openCopy: true);
    bool IViewerHost.SaveActiveDocument() { SaveInPlace(); return !_isDirty; }
    bool IViewerHost.UnlockOwnerRestrictions() => UnlockOwnerRestrictions();
    void IViewerHost.SaveTempAndReload(bool keepAnnotations, bool preserveZoom, Action<string>? finalizeSavedFile, Action<Dictionary<int, int>>? remapRotations,
        int? selectedPageAfterReload, UndoEntry? documentUndo, bool preserveRenderedPages, Action? onPublished)
        => SaveTempAndReload(keepAnnotations, preserveZoom, finalizeSavedFile, remapRotations, selectedPageAfterReload, documentUndo, preserveRenderedPages, onPublished: onPublished);
}
