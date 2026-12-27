using System.IO;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// With the toolbar hidden, a "..." button in the title bar opens a Toolbar card holding every toolbar command
// as a tile, then Customize and Hide toolbar (filled, Alt+M), as KillerShot does (Steve 2026-11-28).
public sealed class TitleBarToolbarCardTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root(), .. parts]));

    [Fact]
    public void TheCardListsTheBarInOrderThenTheMoreMenuWithoutSeparators()
    {
        var ids = ToolbarCard.Ids(["new", "-", "open"], ["select", "-", "search"], ["compare"]);

        Assert.Equal(["new", "open", "select", "search", "compare"], ids);
    }

    [Fact]
    public void ACommandIsListedOnce()
    {
        var ids = ToolbarCard.Ids(["new", "open"], ["select"], ["open", "select", "merge"]);

        Assert.Equal(["new", "open", "select", "merge"], ids);
    }

    [Theory]
    [InlineData("compare")]
    [InlineData("transform")]
    [InlineData("formfield")]
    public void AButtonTheBarDrawsGetsAFontGlyphOnItsTile(string id)
    {
        string glyph = ToolbarCard.TileGlyph(id, "DrawnByTheBar");

        Assert.Single(glyph);
    }

    // A caption word ending in a period, like Russian "Трансформ.", still takes the break its language lists.
    // "^" in the expected caption stands for the soft hyphen.
    [Theory]
    [InlineData("Трансформ.", "Транс|форм", "Транс^форм.")]
    [InlineData("Seiten zusammenführen", "zusammen|führen", "Seiten zusammen^führen")]
    [InlineData("Weiter…", "Wei|ter", "Wei^ter…")]
    public void ACaptionWordTakesItsListedBreakEvenBeforePunctuation(string caption, string list, string expected)
    {
        Assert.Equal(expected.Replace('^', SoftHyphen), ToolbarCard.WithBreaks(caption, ToolbarCard.Breaks(list)));
    }

    // "-" is how a language says it lists no breaks.
    [Fact]
    public void ADashListsNoBreaks()
    {
        Assert.Empty(ToolbarCard.Breaks("-"));
        Assert.Equal("Merge - pages", ToolbarCard.WithBreaks("Merge - pages", ToolbarCard.Breaks("-")));
    }

    // The soft hyphen is spelled as a code point, because the bare character is invisible in an editor or a diff.
    [Fact]
    public void TheSoftHyphenIsNeverABareCharacterInTheSource()
    {
        string source = Read("Services", "ToolbarCard.cs") + Read("Shell", "TitleBarToolbarCard.cs");

        Assert.DoesNotContain(SoftHyphen, source);
        Assert.Contains("SoftHyphen = (char)0xAD;", source);
    }

    private const char SoftHyphen = (char)0xAD;

    // Every toolbar entry whose icon the bar draws instead of typesetting, read from the layout itself, so a tile
    // never shows the drawn icon's name ("PanHand") in the icon font as a row of boxes.
    [Fact]
    public void EveryDrawnIconGetsAFontGlyphOnItsTile()
    {
        string layout = Read("Shell", "ToolbarLayout.cs");
        var drawn = System.Text.RegularExpressions.Regex.Matches(layout,
                "Add\\(\"(?<id>[a-z]+)\",[^\\n]*?, (?<glyph>[A-Za-z]+Glyph),")
            .Select(match => match.Groups["id"].Value).ToList();

        Assert.Contains("pan", drawn);
        Assert.Equal(4, drawn.Count);
        Assert.All(drawn, id => Assert.Single(ToolbarCard.TileGlyph(id, "DrawnByTheBar")));
    }

    [Fact]
    public void AFontGlyphIsKept()
    {
        Assert.Equal("\uE7C3", ToolbarCard.TileGlyph("new", "\uE7C3"));
    }

    [Fact]
    public void TheTitleBarHasAHiddenToolbarButtonBesideToolSearch()
    {
        string xaml = Read("Shell", "MainWindow.xaml");
        int button = xaml.IndexOf("x:Name=\"TitleToolbarBtn\"", StringComparison.Ordinal);
        int search = xaml.IndexOf("x:Name=\"ToolSearchHost\"", StringComparison.Ordinal);

        Assert.True(button >= 0, "the title bar has no TitleToolbarBtn");
        Assert.True(button < search, "the toolbar button sits before tool search");
        string tag = xaml[xaml.LastIndexOf('<', button)..xaml.IndexOf('>', button)];
        Assert.Contains("Visibility=\"Collapsed\"", tag);
        Assert.Contains("Click=\"TitleToolbarBtn_Click\"", tag);
    }

    [Fact]
    public void TheButtonShowsExactlyWhileTheToolbarIsHidden()
    {
        Assert.Contains("TitleToolbarBtn.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;", Read("Shell", "SettingsPanel.cs"));
        Assert.Contains("TitleToolbarBtn.Visibility = Visibility.Visible;", Read("Shell", "ToolbarStyle.Extras.cs"));
    }

    [Fact]
    public void TheCardEndsWithCustomizeAndAFilledHideToolbar()
    {
        string card = Read("Shell", "TitleBarToolbarCard.cs");

        Assert.Contains("ToolbarCard.Ids(_toolbarLayout.Left, _toolbarLayout.Right, _toolbarLayout.More)", card);
        Assert.Contains("Loc(\"Str_Toolbar_ToolsHeader\")", card);
        Assert.Contains("private const int ToolsColumns = 5;", card);
        Assert.Contains("var breaks = ToolbarCard.Breaks(Loc(\"Str_Toolbar_ToolsBreaks\"));", card);
        Assert.Contains(".Select(t => t with { Shown = ToolbarCard.WithBreaks(t.Shown ?? t.Caption, breaks) }).ToList();", card);
        Assert.Contains("new[] { kitTiles }, ToolsColumns)", card);
        Assert.Contains("SplitToolsKeys(tileButton);", card);
        Assert.Contains("caption.IsHyphenationEnabled = true;", card);
        Assert.Contains("FitHyphenatedCaptions(menu,", card);
        Assert.Contains("new(\"\\uE73F\", Loc(\"Str_Toolbar_Hide\"), \"Alt:M\", ToggleToolbarHidden, false, true) { Checked = true, Drawing = KillerFamily.Controls.IconDrawing.HideBar }", card);
        Assert.Contains("FlyoutPlacement.AttachBelowRight(menu, TitleToolbarBtn)", card);
    }
}
