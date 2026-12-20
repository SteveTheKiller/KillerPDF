using Xunit;
using static KillerPDF.Tests.ViewerSourcePin;

namespace KillerPDF.Tests;

// SOURCE PINS (issue 565). The viewer is not compiled into this project, so no headless test can press the mouse
// on a page. SourceTextMoveTests covers what a move does to the file.
public sealed class SourceTextPressPinTests
{
    // Dragging over text to copy it must stay what a drag from an unframed line does.
    [Fact]
    public void OnlyAPressOnFramedTextStartsAMoveAndAnAnnotationOnTopKeepsThePress()
    {
        string annotations = Viewer("PdfViewer.Annotations.cs");
        int move = annotations.IndexOf("topUnderPress is null && TryBeginSourceTextDrag(pageIdx, pos)", StringComparison.Ordinal);
        int select = annotations.IndexOf("if (SelectPressPolicy.TextMayOwnPress(", StringComparison.Ordinal);

        Assert.True(move > 0 && move < select);
        Assert.Contains("if (!IsOverSourceText(page, point)", Between(Viewer("PdfViewer.SourceText.cs"),
            "private bool TryBeginSourceTextDrag(", "private bool MoveSourceTextDrag("));
    }

    // Readers click a page and then scroll it with the arrows, so one click alone must not let them move text.
    [Fact]
    public void TheArrowsKeepScrollingAfterASingleClickOnText()
    {
        string source = Viewer("PdfViewer.SourceText.cs");

        Assert.DoesNotContain("_sourceTextArrows = true", Between(source, "private void SelectSourceTextAt(", "internal bool SourceTextTakesArrows"));
        Assert.Contains("!_sourceTextArrows", Between(source, "private bool NudgeSourceText(", "internal bool CommitSourceTextNudge()"));
    }

    [Fact]
    public void ACoverOrARedactionMarkIsCheckedBeforeThePageIsRewritten()
    {
        string move = Between(Viewer("PdfViewer.SourceText.cs"), "private void MoveSourceText(Vector moved)", "private void KeepSourceText(");

        Assert.True(move.IndexOf("SourceTextMove.IsCovered(", StringComparison.Ordinal)
            < move.IndexOf("SaveTempAndReload(", StringComparison.Ordinal));
        Assert.True(move.IndexOf("SourceTextMove.StaysOnPage(", StringComparison.Ordinal)
            < move.IndexOf("SaveTempAndReload(", StringComparison.Ordinal));
    }

    // A reload fits the page, so without this a zoomed-in reader loses the place on every move.
    [Fact]
    public void AMoveKeepsTheZoomAndTheScrollPosition()
    {
        string setup = Between(Viewer("PdfViewer.Viewport.cs"), "internal void SetupContinuousView(", "private void AddContinuousSlot(int i)");
        string move = Between(Viewer("PdfViewer.SourceText.cs"), "private void MoveSourceText(Vector moved)", "private void KeepSourceText(");

        int kept = setup.IndexOf("KeptPlace is { } kept", StringComparison.Ordinal);
        Assert.True(kept > 0 && kept < setup.IndexOf("_continuousScrollTarget = ", StringComparison.Ordinal));
        Assert.Contains("SaveTempAndReload(", move);
        Assert.DoesNotContain("selectedPageAfterReload", move);
        Assert.DoesNotContain("remapRotations", move);
    }

    // Every page edit reloads here, so this is where a text edit, a crop or a removed link keeps the place. An
    // edit that adds, removes, moves or turns pages passes remapRotations and goes to the page it picks instead.
    [Fact]
    public void AnEditToWhatIsOnAPageKeepsTheZoomAndTheScrollPosition()
    {
        string reload = Between(Source("Shell", "TempReload.cs"), "private void SaveTempAndReload(", "private bool WorkingCopyInUse(");

        int captured = reload.IndexOf("var place = remapRotations is null && !preserveRenderedPages ? ActiveViewer.CapturePlace() : null;", StringComparison.Ordinal);
        int published = reload.IndexOf("_doc = candidateDocument;", StringComparison.Ordinal);
        int kept = reload.IndexOf("if (place is not null) ActiveViewer.KeepPlaceThroughReload(place);", StringComparison.Ordinal);
        Assert.True(captured > 0 && captured < published && published < kept);
        Assert.True(kept < reload.IndexOf("ActiveViewer.SetupContinuousView(", StringComparison.Ordinal));
    }

    // Continuous fitted the page after every page edit, where the other views keep the reader's own zoom.
    [Fact]
    public void AReloadInContinuousViewKeepsTheZoom()
    {
        Assert.Contains("ActiveViewer.SetupContinuousView(contIdx, fitDefault: false)", Source("Shell", "TempReload.cs"));
    }

    // Undo and redo share this path. It reloads the document too, so it has to hand the place over before the
    // view is built again.
    [Fact]
    public void UndoingADocumentChangeKeepsTheZoomAndTheScrollPosition()
    {
        string undo = Between(Viewer("PdfViewer.Annotations.cs"), "else // Document snapshot", "private void PushUndo(UndoEntry entry)");

        int captured = undo.IndexOf("var place = CapturePlace();", StringComparison.Ordinal);
        int kept = undo.IndexOf("KeepPlaceThroughReload(place);", StringComparison.Ordinal);
        Assert.True(captured > 0 && captured < undo.IndexOf("_doc = replacement;", StringComparison.Ordinal));
        Assert.True(kept > undo.IndexOf("_doc = replacement;", StringComparison.Ordinal)
            && kept < undo.IndexOf("SetupContinuousView(reIdx)", StringComparison.Ordinal));
    }

    // Outside Continuous the percentage comes from the size the page was drawn at. A reload clears that size, so
    // the zoom box showed about half the real zoom until the next zoom step.
    [Fact]
    public void TheZoomBoxIsUpdatedOnceTheReloadedPageHasItsSize()
    {
        string render = Between(Viewer("PdfViewer.Viewport.cs"), "private async Task RenderPrimaryAsync(", "private void RemoveSecondaryTilesNotIn(");

        int size = render.IndexOf("_renderDims[pageIndex] = (dipW, dipH);", StringComparison.Ordinal);
        Assert.True(size > 0 && render.IndexOf("SyncZoomBox();", size, StringComparison.Ordinal) > size);
    }

    // The right page of a spread has no size until its own tile is there, after the footer was first written.
    [Fact]
    public void TheFooterShowsTheRealZoomForTheRightPageOfASpread()
    {
        string tile = Between(Viewer("PdfViewer.Viewport.cs"), "private void AddSecondaryTile(", "expectedSession = _active;");

        int added = tile.LastIndexOf("_pageContentPanel.Children.Add(tile);", StringComparison.Ordinal);
        Assert.True(added > 0 && tile.IndexOf("PresentCurrentPageStatus(FitPageStatus(pi));", added, StringComparison.Ordinal) > added);
    }

    // Outside Continuous the page is drawn in the background, and it drops the selection when it arrives. Without
    // the frame the next arrow press scrolls the page instead of moving the text.
    [Fact]
    public void DrawingThePageKeepsTheFrameOnItsText()
    {
        string render = Between(Viewer("PdfViewer.Viewport.cs"), "private async Task RenderPrimaryAsync(", "private void RemoveSecondaryTilesNotIn(");

        Assert.Contains("ClearSelection(keepSourceText: HasSourceText && _sourceText?.Page == pageIndex);", render);
        Assert.Contains("if (!keepSourceText) ClearSourceText();", Viewer("PdfViewer.Annotations.cs"));
    }

    // Arrow presses wait for a pause before the page is rewritten, so a save or an undo has to write them first.
    [Fact]
    public void AnyOtherKeyWritesWaitingArrowPressesBeforeItRuns()
    {
        string keys = Source("Shell", "KeyboardShortcuts.cs");
        int flush = keys.IndexOf("ActiveViewer.CommitSourceTextNudge();", StringComparison.Ordinal);

        Assert.True(flush > 0 && flush < keys.IndexOf("TryRunExpandedShortcut(key == Key.System", StringComparison.Ordinal));
        Assert.Contains("ActiveViewer.IsMovingSourceText && ActiveViewer.CancelSourceText()", keys);
    }
}
