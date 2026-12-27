using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Customize Toolbar offers the commands of the Open, Save, OCR and page menus as buttons (#588). They start on neither the toolbar
// nor the More menu.
public sealed class MenuCommandTests
{
    private static readonly ToolbarAvailability.State NoDocument = new(false, false, false, false, 0, -1, 0);
    private static readonly ToolbarAvailability.State OnePageSelected = new(true, false, false, false, 1, 1, 3);
    private static readonly ToolbarAvailability.State NothingSelected = new(true, false, false, false, 0, -1, 3);
    private static readonly ToolbarAvailability.State Book = new(false, false, false, false, 0, -1, 10, HasReadingDocument: true) { IsBook = true };

    [Fact]
    public void OnlyTheOpenMenusCommandsWorkWithNothingOpen()
        => Assert.Equal(["import", "scan", "convertoffice"],
            MenuCommands.All.Select(command => command.Id).Where(id => ToolbarAvailability.MainEnabled(id, NoDocument)));

    [Theory]
    [InlineData("exporttable")]
    [InlineData("rotateleft")]
    [InlineData("upsidedown")]
    [InlineData("rotateright")]
    [InlineData("duplicate")]
    [InlineData("insertblank")]
    [InlineData("insertpages")]
    [InlineData("exportpage")]
    [InlineData("rasterize")]
    [InlineData("extractimage")]
    [InlineData("paragraph")]
    public void APageCommandWaitsForASelectedPage(string id)
    {
        Assert.False(ToolbarAvailability.MainEnabled(id, NothingSelected));
        Assert.True(ToolbarAvailability.MainEnabled(id, OnePageSelected));
        Assert.False(ToolbarAvailability.MainEnabled(id, Book));
    }

    [Theory]
    [InlineData("saveas")]
    [InlineData("reducesize")]
    [InlineData("exportimages")]
    [InlineData("ocrregion")]
    [InlineData("searchablepdf")]
    [InlineData("fixorientation")]
    [InlineData("reverse")]
    [InlineData("addblank")]
    public void ADocumentCommandNeedsNoSelectedPage(string id)
    {
        Assert.True(ToolbarAvailability.MainEnabled(id, NothingSelected));
        Assert.False(ToolbarAvailability.MainEnabled(id, Book));
    }

    [Fact]
    public void ACommandItsMenuDimsIsDimmedOnTheToolbarToo()
    {
        foreach (string id in new[] { "removepassword", "paste", "deleteselected", "clearpage", "back", "forward", "bookmode", "converttopdf" })
            Assert.False(ToolbarAvailability.MainEnabled(id, OnePageSelected), id);
        Assert.True(ToolbarAvailability.MainEnabled("removepassword", OnePageSelected with { CanRemovePassword = true }));
        Assert.True(ToolbarAvailability.MainEnabled("paste", OnePageSelected with { CanPaste = true }));
        Assert.True(ToolbarAvailability.MainEnabled("deleteselected", OnePageSelected with { HasMarkSelected = true }));
        Assert.True(ToolbarAvailability.MainEnabled("clearpage", OnePageSelected with { CanClearPage = true }));
        Assert.True(ToolbarAvailability.MainEnabled("back", Book with { CanGoBack = true }));
        Assert.True(ToolbarAvailability.MainEnabled("forward", Book with { CanGoForward = true }));
        Assert.True(ToolbarAvailability.MainEnabled("bookmode", Book with { TwoPageView = true }));
        Assert.True(ToolbarAvailability.MainEnabled("converttopdf", Book));
        Assert.True(ToolbarAvailability.MainEnabled("selectall", Book));
    }

    // ---- The menus and the catalog ----

    // Commands with a toolbar button of their own.
    private static readonly string[] OnTheToolbarAlready =
    [
        "Str_Menu_Save", "Str_Ctx_OcrPage", "Str_Ctx_ExtractPages", "Str_Tf_Suffix", "Str_Lbl_Rotate", "Str_ColorCorrection", "Str_Ctx_StampPages",
        "Str_TT_ComparePDFs", "Str_Lbl_MoveUp", "Str_Lbl_MoveDown", "Str_Ctx_DeletePage", "Str_Ctx_DeletePages", "Str_Ctx_UndoLast",
        "Str_Ctx_Redo", "Str_Ctx_Print", "Str_Lbl_Text", "Str_Lbl_Image", "Str_Lbl_Signature", "Str_Lbl_Highlight", "Str_Lbl_Redact",
    ];

    // Tiles that open other tiles, the clicked spot's field presets, what the menu offers only for text you have selected, and the
    // zoom buttons, which are in the footer.
    private static readonly string[] NotACommandOfItsOwn =
    [
        "Str_Card_PageTools", "Str_Card_CleanUp", "Str_Card_FromPage", "Str_Card_Move", "Str_FieldPreset_Menu",
        "Str_Ctx_Copy", "Str_Annot_Comment", "Str_Lbl_Underline", "Str_Lbl_Strike", "Str_Lbl_ZoomIn", "Str_Lbl_ZoomOut",
    ];

    private static IEnumerable<(string Key, string Glyph)> MenuTiles()
    {
        string files = ShellSource.Read("Shell", "FileOperations.cs"), ocr = ShellSource.Read("Shell", "Ocr.cs");
        string page = ShellSource.Read("Shell", "ContextMenu.cs"), card = ShellSource.Read("Shell", "PageCard.cs");
        string menus = ShellSource.Between(files, "private OpenMenuCommand[] DocumentCreationCommands()", "var recents = App.GetRecentFiles();")
            + ShellSource.Between(files, "private void SaveMenu_Click(", "private void DocInfo_Click(")
            + ShellSource.Between(ocr, "private void OcrMenu_Click(", "private static void SetBusyMessage(")
            + ShellSource.Between(page, "private void AddPageMenuItems(", "private Button NavRowButton(")
            + ShellSource.Between(page, "private List<CardTile> ViewTiles()", "private void DuplicatePage(")
            + ShellSource.Between(card, "private ContextMenu BuildPageCard(", "private MenuItem PageCardHeader(");
        // A few glyphs have a name: string saveAsGlyph = "..."; with the character itself or its code.
        var named = Regex.Matches(menus, "string (\\w+Glyph) = \\(*\"(?:(.)|\\\\u([0-9A-Fa-f]{4}))\"").ToDictionary(match => match.Groups[1].Value,
            match => match.Groups[2].Success ? match.Groups[2].Value : ((char)Convert.ToInt32(match.Groups[3].Value, 16)).ToString());
        foreach (string line in menus.Split('\n'))
        {
            if (!Regex.IsMatch(line, "new\\(|Tile\\(|MakeMenuItem\\(|NavRowButton\\(|\\(\\w+Glyph, ")) continue;
            Match key = Regex.Match(line, "\"(Str_\\w+)\"");
            if (!key.Success) continue;
            Match code = Regex.Match(line, "\\\\u([0-9A-Fa-f]{4})\"|GlyphText\\(0x([0-9A-Fa-f]{4})\\)");
            Match literal = Regex.Match(line, "\"([\uE000-\uF8FF])\"");
            Match name = Regex.Match(line, "\\b(\\w+Glyph)\\b");
            // Away from the OCR menu its Language tile needs a longer name.
            yield return (key.Groups[1].Value == "Str_Ocr_Language" ? "Str_Ocr_LanguageButton" : key.Groups[1].Value,
                code.Success ? ((char)Convert.ToInt32(code.Groups[1].Value + code.Groups[2].Value, 16)).ToString()
                : literal.Success ? literal.Groups[1].Value
                : name.Success && named.TryGetValue(name.Value, out string? glyph) ? glyph : "");
        }
    }

    [Fact]
    public void EveryCommandInTheMenusCanBeAButtonWithTheIconItHasThere()
    {
        var tiles = MenuTiles().ToList();
        var offered = MenuCommands.All.ToDictionary(command => command.LabelKey);
        Assert.Equal([], tiles.Select(tile => tile.Key).Distinct().Except(offered.Keys).Except(OnTheToolbarAlready).Except(NotACommandOfItsOwn));
        Assert.Equal([], offered.Keys.Except(tiles.Select(tile => tile.Key)));
        foreach (var (key, glyph) in tiles.Where(tile => offered.ContainsKey(tile.Key)))
            Assert.True(offered[key].Glyph == glyph,
                $"{key} has U+{(int)offered[key].Glyph[0]:X4} as a button and {(glyph.Length == 0 ? "none" : $"U+{(int)glyph[0]:X4}")} in its menu");
    }

    [Fact]
    public void EveryCommandRunsSomethingAndHasAnIdOfItsOwn()
    {
        string run = ShellSource.Read("Shell", "MenuCommandButtons.cs"), buttons = ShellSource.Read("Shell", "ToolbarLayout.cs");
        Assert.Equal(MenuCommands.All.Count, MenuCommands.All.Select(command => command.Id).Distinct().Count());
        Assert.All(MenuCommands.All, command =>
        {
            Assert.Contains($"case \"{command.Id}\":", run);
            Assert.DoesNotContain($"Add(\"{command.Id}\",", buttons);
        });
    }

    // ---- The saved arrangement ----

    private const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Lazy<Type> Window = new(() =>
    {
        string config = AppContext.BaseDirectory.Contains(@"\Release\") ? "Release" : "Debug";
        string dll = Path.Combine(ShellSource.Root(), "bin", config, "net10.0-windows", "KillerPDF.dll");
        Assert.True(File.Exists(dll), "build KillerPDF first: " + dll);
        return Assembly.LoadFrom(dll).GetType("KillerPDF.Shell.MainWindow", throwOnError: true)!;
    });

    private static object Call(string method, object? argument) => Window.Value.GetMethod(method, Any)!.Invoke(null, [argument])!;

    // What a saved arrangement becomes once it is read, in the form it is saved in.
    private static string Loaded(string? saved)
        => (string)Call("FormatToolbarLayout", Call("NormalizeToolbarLayout", Call("ParseToolbarLayout", saved)));

    private const string Default = "new,close,open,save,ocr,flatten,print,undo,redo,compare,-,merge,extract,-,delete,moveup,movedown;"
        + "select,text,highlight,line,shape,draw,image,signature,crop,transform,colorcorrection,measure,redact,stamp,-,formfield,-,clear,-,search;pan";

    [Fact]
    public void TheDefaultToolbarIsWhatItWasAndHasNoMenuCommand() => Assert.Equal(Default, Loaded(null));

    [Fact]
    public void AnArrangementSavedBeforeLoadsUnchanged()
    {
        const string saved = "open,save,-,print,new,close,ocr,flatten,undo,redo,merge,extract,delete,moveup,movedown;"
            + "select,text,highlight,line,shape,draw,image,signature,crop,transform,colorcorrection,measure,redact,formfield,clear,search;pan,stamp,compare";
        Assert.Equal(saved, Loaded(saved));
    }

    [Fact]
    public void AMenuCommandStaysWhereItWasPutOnTheToolbarOrInTheMoreMenu()
    {
        string saved = Default.Replace("open,", "open,scan,").Replace(";pan", ";pan,saveas");
        Assert.Equal(saved, Loaded(saved));
    }
}
