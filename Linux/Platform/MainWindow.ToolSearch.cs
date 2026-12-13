// The title bar's tool search is Shell/ToolSearch.cs. Here is how a command it finds reaches this window's key handler, and the
// commands it leaves out because the Linux version does not have them yet. A name comes off the list when its feature goes in.
using System.Linq;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private static readonly HashSet<string> NotHereYet =
    [
        .. ShortcutTable.DocumentToolKeys.Select(tool => tool.LabelKey),
        "Str_DocumentTools", "Str_Rail_DocumentTools", "Str_Rail_Comments", "Str_Rail_Attachments", "Str_Rail_Layers", "Str_Rail_Signatures",
        "Str_Lbl_DigitalSig", "Str_Watch_Title", "Str_Menu_Scan", "Str_Menu_ConvertOffice",
        "Str_Pages_FixOrientation", "Str_Pages_Straighten", "Str_Pages_DivideSpreads", "Str_Pages_RasterizeRegion",
        "Str_Ctx_OcrPage", "Str_Ocr_Region", "Str_Ocr_ScanToText", "Str_Lbl_Rotate", "Str_ColorCorrection", "Str_TT_ComparePDFs",
        "Str_KS_Print", "Str_TableExport_Title", "Str_Menu_ExportImages", "Str_Menu_ExportDocument", "Str_Menu_ReduceSize",
        "Str_Menu_CompressZip", "Str_Lbl_Flatten", "Str_Lbl_Merge", "Str_Ctx_ExtractPages", "Str_Protect_Name",
        "Str_KS_FileSize", "Str_KS_ThisList", "Str_KS_About", "Str_KS_Toggle", "Str_Settings_Title",
        "Str_Sidebar_Left", "Str_Sidebar_Right", "Str_Sidebar_Top", "Str_Sidebar_Bottom",
        "Str_Ctx_MoveToNewWindow", "Str_KS_SplitPane", "Str_KS_FullScreen", "Str_KS_ToolMenu", "Str_KS_AppSize",
    ];

    private sealed record DocumentTool(char? Key, bool Enabled, Action Run);
    private static List<DocumentTool> DocumentToolsForState() => [];

    /// <summary>Runs a command from the shortcut table by handing its built-in key to the window's key handler.</summary>
    private void RunShortcut(KsCap cap)
    {
        if (ToolSearchKeyFor(cap.Id) is not Key key) return;
        OnKeys(this, new KeyEventArgs { RoutedEvent = KeyDownEvent, Source = this, Key = key, KeyModifiers = ModifiersFor(cap.Layer) });
    }
}
