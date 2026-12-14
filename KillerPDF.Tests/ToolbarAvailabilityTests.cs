using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class ToolbarAvailabilityTests
{
    private static readonly ToolbarAvailability.State NoDocument = new(false, false, false, false, 0, -1, 0);
    private static readonly ToolbarAvailability.State ReadingBook = new(false, false, false, false, 0, -1, 10, HasReadingDocument: true);
    private static readonly ToolbarAvailability.State ThreePagesSecondSelected = new(true, true, false, false, 1, 1, 3);

    [Fact]
    public void SaveMenuWaitsForADocumentNowThatDocumentToolsHaveTheirOwnPanel()
    {
        // Document tools moved to their sidebar panel, so with no PDF open the Save dropdown has
        // nothing to offer and waits for a document like the Save button beside it.
        Assert.False(ToolbarAvailability.MainEnabled("save", NoDocument));
        Assert.False(ToolbarAvailability.GroupEnabled("save", NoDocument));
    }

    [Theory]
    [InlineData("ocr")]
    [InlineData("print")]
    [InlineData("flatten")]
    [InlineData("undo")]
    [InlineData("delete")]
    public void OtherGroupsWaitForADocument(string id)
    {
        Assert.False(ToolbarAvailability.MainEnabled(id, NoDocument));
        Assert.False(ToolbarAvailability.GroupEnabled(id, NoDocument));
    }

    [Fact]
    public void NewAndOpenNeedNoDocument()
    {
        Assert.True(ToolbarAvailability.MainEnabled("new", NoDocument));
        Assert.True(ToolbarAvailability.MainEnabled("open", NoDocument));
        Assert.False(ToolbarAvailability.MainEnabled("pan", NoDocument));
        Assert.False(ToolbarAvailability.MainEnabled("select", NoDocument));
    }

    [Fact]
    public void PanAndSelectWorkForPdfAndReadingBooksWhileEditingToolsWaitForPdf()
    {
        Assert.True(ToolbarAvailability.MainEnabled("pan", ThreePagesSecondSelected));
        Assert.True(ToolbarAvailability.MainEnabled("select", ThreePagesSecondSelected));
        Assert.True(ToolbarAvailability.MainEnabled("pan", ReadingBook));
        Assert.True(ToolbarAvailability.MainEnabled("select", ReadingBook));
        Assert.False(ToolbarAvailability.MainEnabled("text", ReadingBook));
        Assert.False(ToolbarAvailability.MainEnabled("draw", ReadingBook));
    }

    [Theory]
    [InlineData("close")]
    [InlineData("search")]
    public void CloseAndFindTextWorkOnABookAsTheirKeysDo(string id)
    {
        Assert.True(ToolbarAvailability.MainEnabled(id, ReadingBook));
        Assert.True(ToolbarAvailability.GroupEnabled(id, ReadingBook));
        Assert.True(ToolbarAvailability.MainEnabled(id, ThreePagesSecondSelected));
        Assert.False(ToolbarAvailability.MainEnabled(id, NoDocument));
    }

    [Fact]
    public void MergeNeedsNoDocumentBecauseItBuildsANewOne()
    {
        // #495: Merge makes a new document from the files picked in its dialog, so it works with nothing open,
        // from the button, Alt+Shift+B and Tool Search alike.
        Assert.True(ToolbarAvailability.MainEnabled("merge", NoDocument));
        Assert.True(ExpandedShortcutGate.Runs(false, false, false, System.Windows.Input.Key.B,
            System.Windows.Input.ModifierKeys.Alt | System.Windows.Input.ModifierKeys.Shift));
        string root = System.AppContext.BaseDirectory;
        var directory = new System.IO.DirectoryInfo(root);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "KillerPDF.csproj")))
            directory = directory.Parent;
        string search = System.IO.File.ReadAllText(System.IO.Path.Combine(directory!.FullName, "Shell", "ToolSearch.cs"));
        int start = search.IndexOf("ToolSearchWithoutDocument =", System.StringComparison.Ordinal);
        int end = search.IndexOf("];", start, System.StringComparison.Ordinal);
        Assert.Contains("\"Str_Lbl_Merge\"", search[start..end], System.StringComparison.Ordinal);
    }

    [Fact]
    public void PageCommandsFollowTheSelection()
    {
        Assert.True(ToolbarAvailability.MainEnabled("delete", ThreePagesSecondSelected));
        Assert.True(ToolbarAvailability.MainEnabled("moveup", ThreePagesSecondSelected));
        Assert.True(ToolbarAvailability.MainEnabled("movedown", ThreePagesSecondSelected));
        Assert.True(ToolbarAvailability.MainEnabled("undo", ThreePagesSecondSelected));
        Assert.False(ToolbarAvailability.MainEnabled("redo", ThreePagesSecondSelected));
        Assert.False(ToolbarAvailability.MainEnabled("delete", ThreePagesSecondSelected with { SelectedCount = 3 }));
        Assert.False(ToolbarAvailability.MainEnabled("movedown", ThreePagesSecondSelected with { SelectedIndex = 2 }));
    }
}
