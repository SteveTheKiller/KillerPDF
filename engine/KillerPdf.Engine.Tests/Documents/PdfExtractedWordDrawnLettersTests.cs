using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// Issue #545 put a right-to-left word drawn left to right in reading order. Callers that measure where the glyphs
// were drawn, like Fix Page Orientation and the text edit origin, read DrawnLetters, which keeps content order.
public sealed class PdfExtractedWordDrawnLettersTests
{
    private const double Advance = 10;

    private static PdfPageContent Page(string drawn)
    {
        var letters = new List<PdfExtractedLetter>();
        for (int i = 0; i < drawn.Length; i++)
        {
            double x = 50 + i * Advance;
            letters.Add(new PdfExtractedLetter(drawn[i].ToString(), new PdfContentBounds(x, 698, x + Advance, 710),
                "Arial", 12, 12, new PdfPoint(x, 700), new PdfPoint(x + Advance, 700)));
        }
        return new PdfPageContent(612, 792, letters, [], [], [], []);
    }

    [Fact]
    public void HebrewDrawnLeftToRightKeepsItsDrawingOrder()
    {
        PdfExtractedWord word = Assert.Single(Page("םולש").Words);
        Assert.Equal("שלום", word.Text);
        Assert.Equal("ש", word.Letters[0].Value);
        Assert.Equal("םולש", string.Concat(word.DrawnLetters.Select(letter => letter.Value)));
        Assert.Equal(50, word.DrawnLetters[0].StartBaseLine.X);
        Assert.Equal(50 + 4 * Advance, word.DrawnLetters[^1].EndBaseLine.X);
    }

    [Fact]
    public void LeftToRightTextHasTheSameLettersBothWays()
    {
        PdfExtractedWord word = Assert.Single(Page("Hello").Words);
        Assert.Equal(word.Letters, word.DrawnLetters);
    }
}
