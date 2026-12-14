// The title bar's tool search is Shell/ToolSearch.cs. Here is how a command it finds reaches this window's key handler, and the
// commands it leaves out because the Linux version does not have them yet. A name comes off the list when its feature goes in.
using System.Linq;
using KillerPDF.Services;

namespace KillerPDF.Shell;

/// <summary>The commands the search, the shortcuts card and its map leave out. A class of its own, because the map is made from it
/// while the window's own values are still being set up.</summary>
internal static class NotHereYet
{
    internal static bool Contains(string labelKey) => Labels.Contains(labelKey);
    private static readonly HashSet<string> Labels =
    [
        // Left out of the Document tools panel too: see DocumentTools.cs in wpf2cs.py.
        "Str_DocumentTools_Preflight", "Str_CM_Title", "Str_DocumentTools_Separations", "Str_DocumentTools_Accessibility",
        "Str_DocumentTools_StructuralComparison", "Str_Guided_Title", "Str_DocumentTools_Macros", "Str_DocumentTools_DataMerge",
        "Str_DocumentTools_FormData", "Str_DocumentTools_BookmarkData", "Str_DocumentTools_ProductionLayouts",
        "Str_Watch_Title", "Str_Menu_Scan", "Str_Menu_ConvertOffice",
        "Str_Ctx_OcrPage", "Str_Ocr_Region", "Str_Ocr_ScanToText", "Str_Lbl_Rotate", "Str_ColorCorrection", "Str_TT_ComparePDFs",
        "Str_KS_FileSize", "Str_KS_SidebarSide", "Str_KS_MoveWindow", "Str_KS_ResizeWindow",
        "Str_Sidebar_Left", "Str_Sidebar_Right", "Str_Sidebar_Top", "Str_Sidebar_Bottom",
        "Str_Ctx_MoveToNewWindow", "Str_KS_SplitPane","Str_KS_ToolMenu", "Str_KS_AppSize",
    ];
}

public sealed partial class MainWindow
{
    /// <summary>Runs a command from the shortcut table by its built-in key, past the moved keys and the off switch.</summary>
    private void RunShortcut(KsCap cap)
    {
        if (ToolSearchKeyFor(cap.Id) is not Key key) return;
        if (ShortcutTogglePolicy.IsToggle(key, ModifiersFor(cap.Layer))) { SetKeyboardShortcutsEnabled(!KeyboardShortcutsEnabled); return; }
        RunKey(new KeyEventArgs { RoutedEvent = KeyDownEvent, Source = this, Key = key, KeyModifiers = ModifiersFor(cap.Layer) });
    }
}
