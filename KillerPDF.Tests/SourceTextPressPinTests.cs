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

        Assert.DoesNotContain("_sourceTextArrows = true", Between(source, "private void SelectSourceTextAt(", "private void ClearSourceText()"));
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

        int kept = setup.IndexOf("if (TakeSourceTextView() is { } kept)", StringComparison.Ordinal);
        Assert.True(kept > 0 && kept < setup.IndexOf("_continuousScrollTarget = ", StringComparison.Ordinal));
        Assert.Contains("_sourceTextView = (document, view);", move);
        Assert.DoesNotContain("selectedPageAfterReload", move);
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
