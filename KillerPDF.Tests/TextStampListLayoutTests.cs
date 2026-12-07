using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue #542: the Sign card's text stamp list follows the window's height instead of stopping at 170, and it opens
// at the stamp used last.
public sealed class TextStampListLayoutTests
{
    [Fact]
    public void TheListFillsTheRoomBelowTheCardInWholeRows()
    {
        // A 900 tall document area, the card at 40 and 500 tall, of which the list is 170: the rest of the card
        // takes 330, so the room is 900 - 40 - 330 - 4 = 526. That holds ten whole 48 tall rows, 480.
        Assert.Equal(480, TextStampListLayout.ListHeight(900, 40, 500, 170, 48));
        Assert.Equal(526, TextStampListLayout.ListHeight(900, 40, 500, 170, 0));
    }

    [Fact]
    public void AShortWindowStillShowsTheOldHeight() =>
        Assert.Equal(TextStampListLayout.ShortestList, TextStampListLayout.ListHeight(500, 40, 500, 170, 48));

    [Fact]
    public void TheShortestListIsTheOldFixedHeight() => Assert.Equal(170, TextStampListLayout.ShortestList);

    [Fact]
    public void AnUnmeasuredCardKeepsTheOldHeight() =>
        Assert.Equal(TextStampListLayout.ShortestList, TextStampListLayout.ListHeight(0, 0, 0, 0, 0));

    [Theory]
    [InlineData(0, 0)]     // the first stamp is already in view
    [InlineData(3, 0)]     // so is the fourth, which ends at 192 of a 200 view
    [InlineData(4, 192)]   // the fifth would be cut off, so it goes to the top
    [InlineData(9, 280)]   // the last stamps stop at the end of the list instead of leaving a gap
    [InlineData(-1, 0)]    // no stamp used yet, or the used one was deleted
    public void TheListOpensWithTheLastUsedStampInView(int index, double offset)
    {
        // Ten 48 tall rows in a 200 tall view.
        var tops = new double[10];
        for (int i = 0; i < tops.Length; i++) tops[i] = i * 48;
        Assert.Equal(offset, TextStampListLayout.OpeningOffset(index, tops, 48, 200));
    }

    [Fact]
    public void TheLastUsedStampIsFoundByItsId()
    {
        var templates = new[] { new TextStampTemplate { Id = "a" }, new TextStampTemplate { Id = "b" }, new TextStampTemplate { Id = "c" } };
        Assert.Equal(1, TextStampListLayout.IndexOf(templates, "b"));
        Assert.Equal(-1, TextStampListLayout.IndexOf(templates, "gone"));
        Assert.Equal(-1, TextStampListLayout.IndexOf(templates, null));
    }

    [Fact]
    public void TheSignCardUsesTheLayoutAndRemembersThePick()
    {
        string source = ShellSource.Read("Shell", "TextStamps.cs");
        Assert.DoesNotContain("MaxHeight = 170", source, System.StringComparison.Ordinal);
        Assert.Contains("TextStampListLayout.ListHeight(", source, System.StringComparison.Ordinal);
        Assert.Contains("TextStampListLayout.OpeningOffset(", source, System.StringComparison.Ordinal);
        Assert.Contains("App.SetSetting(LastTextStampSetting, template.Id)", source, System.StringComparison.Ordinal);
        string signing = ShellSource.Read("Shell", "Signing.cs");
        Assert.Contains("FitTextStampList(popup, previewGrid)", signing, System.StringComparison.Ordinal);
    }
}
