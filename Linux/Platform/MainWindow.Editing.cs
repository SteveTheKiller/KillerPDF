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
    private const bool _fullScreen = false;
    private static void UpdateOverflowActiveHighlight() { }
    private void EditParagraph(params object?[] _) => NotPorted("Editing a paragraph");
    private void HideSignaturePopup() { }
    private object? _signatureDragOrigin;
    private string? _pendingTextStampTemplate, _pendingTextStampText;
    private SavedSignature? _pendingSignature { get => ActiveViewer.PendingSignatureRef; set => ActiveViewer.PendingSignatureRef = value; }

    // ---- The tool buttons, named as the shared SetTool names them. It paints the chosen one. ----
    private readonly Button _toolPanBtn = new(), _toolSelectBtn = new(), _toolTextBtn = new(), _toolFormFieldBtn = new(), _toolHighlightBtn = new(),
        _toolUnderlineBtn = new(), _toolDrawBtn = new(), _toolShapeBtn = new(), _toolSignatureBtn = new(), _toolImageBtn = new(), _toolCropBtn = new(),
        _toolRotateBtn = new(), _toolMeasureBtn = new(), ToolRedactBtn = new();
    /// <summary>The row of tools under the main one. The icon font has no drawing of most of them, so each shows its name.</summary>
    private WrapPanel ToolRow()
    {
        var row = new WrapPanel { Margin = new(6, 0, 6, 6) };
        foreach (var (button, tool, name, tip, key) in new (Button, EditTool, string, string, string)[]
        {
            (_toolSelectBtn, EditTool.Select, "Str_Lbl_Select", "Str_TT_SelectTool", "V"), (_toolPanBtn, EditTool.Pan, "Str_Lbl_Hand", "Str_TT_HandTool", "P"),
            (_toolTextBtn, EditTool.Text, "Str_Lbl_Text", "Str_TT_TextTool", "T"), (_toolHighlightBtn, EditTool.Highlight, "Str_Lbl_Highlight", "Str_TT_HighlightTool", "H"),
            (_toolUnderlineBtn, EditTool.Line, "Str_Lbl_Line", "Str_TT_LineTool", "L"), (_toolShapeBtn, EditTool.Shape, "Str_Lbl_Shape", "Str_TT_ShapeTool", "O"),
            (_toolDrawBtn, EditTool.Draw, "Str_Lbl_Draw", "Str_TT_DrawTool", "D"), (_toolCropBtn, EditTool.Crop, "Str_Lbl_Crop", "Str_TT_CropTool", "C"),
            (_toolMeasureBtn, EditTool.Measure, "Str_Lbl_Measure", "Str_TT_MeasureTool", "M"),
        })
        {
            button.Content = new TextBlock { Text = Loc(name), FontSize = 12 };
            button.SetResourceReference(StyledElement.ThemeProperty, "ToolbarButton");
            button.Width = double.NaN; button.Padding = new(9, 4);
            button.ToolTip = ShortcutTip(tip, key);
            Avalonia.Automation.AutomationProperties.SetName(button, Loc(name));
            button.Click += (_, _) => SetTool(tool);
            row.Children.Add(button);
        }
        return row;
    }
    private bool ToolKey(Key key)
    {
        if (!HasReadingDocument) return false;
        EditTool? tool = key switch
        {
            Key.P => EditTool.Pan, Key.V => EditTool.Select, Key.T => EditTool.Text, Key.H => EditTool.Highlight, Key.L or Key.U => EditTool.Line,
            Key.O => EditTool.Shape, Key.D => EditTool.Draw, Key.C => EditTool.Crop, Key.M => EditTool.Measure, _ => null,
        };
        if (tool is not { } chosen) return false;
        SetTool(chosen);
        return true;
    }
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
