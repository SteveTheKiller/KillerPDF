// Opening, changing and saving a document is the Windows window's own code (KEEP in wpf2cs.py). Here is what that code
// asks of the rest of the window, and the parts that are not ported yet.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    // ---- The names the shared code has for this window's controls ----
    private ScrollViewer PagePreviewPanel => ActiveViewer.PreviewScroller;

    // ---- Parts that come in with their own features ----
    private void OpenNativeFile(string path) => NotPorted("Opening EPUB and DjVu books");
    private void NoteDocumentOpenedForSession() { }
    private void CompleteProtectedRecovery(string path) { }
    private static void AbandonProtectedRecovery(string path) { }
    private void CorrectPictureColor(ImageAnnotation picture, bool placed) => NotPorted("Color correction");

    private bool HasSelectedMark => _selectedAnnotation is not null || _selectedSet.Count > 0 || ActiveViewer.HasSelectedSourceImageExt;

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
    void IViewerHost.OpenFile(string path) => OpenFile(path);
    void IViewerHost.SetTool(EditTool tool) => SetTool(tool);
    void IViewerHost.SaveAsWithName(string fileName) => SaveAsWithName(fileName, openCopy: true);
    bool IViewerHost.SaveActiveDocument() { SaveInPlace(); return !_isDirty; }
    bool IViewerHost.UnlockOwnerRestrictions() => UnlockOwnerRestrictions();
    void IViewerHost.SaveTempAndReload(bool keepAnnotations, bool preserveZoom, Action<string>? finalizeSavedFile, Action<Dictionary<int, int>>? remapRotations,
        int? selectedPageAfterReload, UndoEntry? documentUndo, bool preserveRenderedPages, Action? onPublished)
        => SaveTempAndReload(keepAnnotations, preserveZoom, finalizeSavedFile, remapRotations, selectedPageAfterReload, documentUndo, preserveRenderedPages, onPublished: onPublished);
}
