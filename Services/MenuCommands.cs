namespace KillerPDF.Services;

/// <summary>A menu command that can also be a toolbar button. <paramref name="Glyph"/> is the icon its menu shows and
/// <paramref name="Cap"/> its shortcut, written the way ShortcutTable.Cap reads it.</summary>
internal sealed record MenuCommand(string Id, string Glyph, string LabelKey, string? Cap = null);

/// <summary>
/// The commands of the Open, Save, OCR and page menus that have no toolbar button of their own (#588). Customize Toolbar lists them,
/// in this order, so any of them can be put on the toolbar or in the More menu. None is there until somebody puts it there. The ids
/// are saved in the toolbar's arrangement, so they never change.
/// </summary>
internal static class MenuCommands
{
    internal static readonly IReadOnlyList<MenuCommand> All =
    [
        // Open
        new("import", "\uE8B9", "Str_Menu_Import"),
        new("scan", "\uE8FE", "Str_Menu_Scan"),
        new("convertoffice", "\uE8A5", "Str_Menu_ConvertOffice"),
        // Save
        new("saveas", "\uE792", "Str_Menu_SaveAs", "CtrlShift:S"),
        new("reducesize", "\uE73F", "Str_Menu_ReduceSize", "AltShift:Z"),
        new("zip", "\uF012", "Str_Menu_CompressZip", "AltShift:C"),
        new("exportimages", "\uE8B9", "Str_Menu_ExportImages", "AltShift:E"),
        new("exportdocument", "\uEDE1", "Str_Menu_ExportDocument", "CtrlShift:E"),
        new("exporttable", "\uE80A", "Str_TableExport_Title", "AltShift:T"),
        new("removepassword", "\uE785", "Str_Menu_RemovePassword"),
        new("protect", "\uE72E", "Str_Menu_ProtectDocument", "CtrlShift:P"),
        // OCR
        new("ocrregion", "\uEF20", "Str_Ocr_Region", "CtrlShift:I"),
        new("searchablepdf", "\uE8A5", "Str_Ocr_SearchablePdf"),
        new("scantotext", "\uE70F", "Str_Ocr_ScanToText", "CtrlShift:R"),
        new("extracttext", "\uE8D2", "Str_Ocr_ExtractText"),
        new("ocrlanguage", "\uF2B7", "Str_Ocr_LanguageButton"),   // "Language" alone, as in the menu, would read as the app's
        // A page's right-click menus
        new("back", "\uE72B", "Str_Kb_Back", "Alt:Left"),
        new("forward", "\uE72A", "Str_Kb_Forward", "Alt:Right"),
        new("rotateleft", "\uE7AD", "Str_Ctx_RotateCCWShort", "Ctrl:L"),
        new("upsidedown", "\uE895", "Str_Ctx_UpsideDown", "CtrlShift:U"),
        new("rotateright", "\uE7AD", "Str_Ctx_RotateCWShort", "Ctrl:R"),
        new("duplicate", "\uF413", "Str_Ctx_DuplicatePage"),
        new("insertblank", "\uE7C3", "Str_Ctx_InsertBlank"),
        new("addblank", "\uE7C3", "Str_Ctx_AddBlankPage", "AltShift:A"),
        new("insertpages", "\uE710", "Str_Ctx_InsertPages"),
        new("exportpage", "\uEB9F", "Str_Ctx_ExportPageImage"),
        new("fixorientation", "\uE8B4", "Str_Pages_FixOrientation", "AltShift:O"),
        new("straighten", "\uE809", "Str_Pages_Straighten", "AltShift:S"),
        new("dividespreads", "\uEA3D", "Str_Pages_DivideSpreads", "AltShift:D"),
        new("reverse", "\uEC8F", "Str_Pages_Reverse", "AltShift:R"),
        new("rasterize", "\uE91B", "Str_Pages_RasterizeRegion", "AltShift:L"),
        new("extractimage", "\uEB9F", "Str_ExtractImage_Menu"),
        new("paragraph", "\uE933", "Str_Paragraph_Title", "AltShift:P"),
        new("clearpage", "\uE75C", "Str_Ctx_ClearPage"),
        new("paste", "\uE77F", "Str_Ctx_Paste", "Ctrl:V"),
        new("selectall", "\uE8B3", "Str_Ctx_SelectAll", "Ctrl:A"),
        new("deleteselected", "\uE74D", "Str_Ctx_DeleteSel", "Del"),
        new("bookmode", "\uE736", "Str_View_BookMode", "B"),
        new("fullscreen", "\uE740", "Str_Ctx_FullScreen", "F11"),
        new("converttopdf", "\uEA90", "Str_NativePdf_Convert"),
    ];

    private static readonly Dictionary<string, MenuCommand> ById = All.ToDictionary(command => command.Id);

    internal static MenuCommand? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>Whether something other than the document or its selected pages decides if the command can run, such as the clipboard.
    /// Nothing announces those changes, so such a button is looked at again after each click and key.</summary>
    internal static bool ChangesQuietly(string id) => id is "paste" or "deleteselected" or "clearpage" or "back" or "forward" or "bookmode" or "removepassword";
}
