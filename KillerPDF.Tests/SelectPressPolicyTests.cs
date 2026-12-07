using KillerPDF.Controls;
using Xunit;
using static KillerPDF.Tests.ViewerSourcePin;

namespace KillerPDF.Tests;

// Issue 556: a text box sitting over page text could not be dragged with the Select tool. The press started a
// text selection of the page text underneath, so the box stayed put unless it was clicked first.
public sealed class SelectPressPolicyTests
{
    [Fact]
    public void ATextBoxOverPageTextOwnsTheDrag() =>
        Assert.False(SelectPressPolicy.TextMayOwnPress(false, false, false, new TextAnnotation()));

    // #127: a highlight or cover over a paragraph still lets the drag select the text it marks.
    [Fact]
    public void AHighlightOverPageTextLeavesTheDragToTheText()
    {
        Assert.True(SelectPressPolicy.TextMayOwnPress(false, false, false, new HighlightAnnotation()));
        Assert.True(SelectPressPolicy.TextMayOwnPress(false, false, false, new CoverAnnotation()));
    }

    [Fact]
    public void BarePageTextOwnsTheDrag() =>
        Assert.True(SelectPressPolicy.TextMayOwnPress(false, false, false, null));

    [Theory]
    [InlineData(true, false, false)]    // Shift or Ctrl builds a multi-selection
    [InlineData(false, true, false)]    // OCR region capture draws its marquee
    [InlineData(false, false, true)]    // a selected annotation under the press keeps click-then-drag
    public void TheMarqueeAndASelectedAnnotationStillWin(bool adding, bool ocr, bool selected) =>
        Assert.False(SelectPressPolicy.TextMayOwnPress(adding, ocr, selected, null));

    // SOURCE PIN (window check: drag a text box over page text on an owned UI VM). The Select press asks the policy,
    // with the topmost movable annotation under the press, before it starts a text selection.
    [Fact]
    public void TheSelectPressAsksThePolicyWithTheTopmostAnnotationBeforeSelectingText()
    {
        string annotations = Viewer("PdfViewer.Annotations.cs").Replace("\r\n", "\n");
        string press = Between(annotations, "bool selectedUnderPress =", "bool hitPlaced = false;");
        int top = press.IndexOf("{ topUnderPress = underPress[i];", StringComparison.Ordinal);
        int policy = press.IndexOf(
            "SelectPressPolicy.TextMayOwnPress(shiftSel, _ocrRegionMode, selectedUnderPress, topUnderPress)\n"
            + "                            && TryBeginTextSelection(pageIdx, pos)", StringComparison.Ordinal);
        Assert.True(top >= 0, "The press no longer finds the topmost movable annotation.");
        Assert.True(policy > top, "The press starts a text selection without asking the policy first.");
        Assert.Contains("_txtSelClickAnnot = topUnderPress;", press);
    }
}
