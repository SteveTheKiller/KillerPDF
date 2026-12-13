using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class ContinuousPageLayoutTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleColumnKeepsPageOrderAndIgnoresTheBookToggle(bool book)
    {
        var pages = ContinuousPageLayout.Create([200, 300, 100], 100, twoPage: false, book: book);
        Assert.Equal(new double[] { 0, 212, 524 }, pages.Select(page => page.Top));
        Assert.All(pages, page => Assert.Equal(0, page.Left));
        Assert.Empty(ContinuousPageLayout.Create([], 100, twoPage: true, book: book));
        var cover = Assert.Single(ContinuousPageLayout.Create([200], 100, twoPage: true, book: book));
        Assert.Equal(book ? 56 : 0, cover.Left);
    }

    [Fact]
    public void BookCoverIsCenteredAloneBeforeFacingPages()
    {
        var pages = ContinuousPageLayout.Create([200, 300, 100, 150], 100, twoPage: true, book: true);
        Assert.Equal(56, pages[0].Left);
        Assert.Equal(0, pages[0].Top);
        Assert.Equal(0, pages[1].Left);
        Assert.Equal(212, pages[1].Top);
        Assert.Equal(112, pages[2].Left);
        Assert.Equal(212, pages[2].Top);
        Assert.Equal(524, pages[3].Top);
    }

    [Fact]
    public void FacingPagesShareARowAndNextSpreadClearsTheTallerPage()
    {
        var pages = ContinuousPageLayout.Create([200, 300, 100], 100, twoPage: true, book: false);
        Assert.Equal(0, pages[0].Left);
        Assert.Equal(0, pages[0].Top);
        Assert.Equal(112, pages[1].Left);
        Assert.Equal(0, pages[1].Top);
        Assert.Equal(0, pages[2].Left);
        Assert.Equal(312, pages[2].Top);
    }

    // Undo can bring back pages of other sizes, such as after a crop. The reader stays on the same page, as far
    // down it as before, instead of at the same distance from the top of the document.
    [Theory]
    [InlineData(250, new double[] { 0, 212, 524 }, new double[] { 0, 212, 524 }, 250)]   // nothing changed size
    [InlineData(250, new double[] { 0, 212, 524 }, new double[] { 0, 412, 724 }, 450)]   // the page before grew
    [InlineData(500, new double[] { 0, 212, 524 }, new double[] { 0, 212, 324 }, 324)]   // this page got shorter
    [InlineData(600, new double[] { 0, 212, 524 }, new double[] { 0, 212 }, 288)]        // the last page is gone
    [InlineData(330, new double[] { 0, 0, 312, 312 }, new double[] { 0, 0, 412, 412 }, 430)]   // facing pages
    [InlineData(40, new double[0], new double[] { 0, 212 }, 40)]
    [InlineData(40, new double[] { 0, 212 }, new double[0], 40)]
    public void AReaderKeepsThePlaceOnTheSamePageWhenPageSizesChange(double offset, double[] before, double[] after, double kept)
    {
        Assert.Equal(kept, ContinuousPageLayout.KeepPlace(offset, before, after));
    }
}
