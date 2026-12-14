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
    private void CompleteProtectedRecovery(string path) { }
    private static void AbandonProtectedRecovery(string path) { }

    private bool HasSelectedMark => _selectedAnnotation is not null || _selectedSet.Count > 0 || ActiveViewer.HasSelectedSourceImageExt;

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
