using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// Issue #545: Hebrew and Arabic drawn left to right come out in reading order for search, redaction and text export.
public sealed class PdfReadingOrderTests
{
    private const double Advance = 10;

    // One glyph per character, each drawn after the last, left to right or right to left along one baseline.
    private static List<PdfExtractedLetter> Draw(string drawn, double y = 700, bool rightToLeft = false)
    {
        var letters = new List<PdfExtractedLetter>();
        for (int i = 0; i < drawn.Length; i++)
        {
            double x = rightToLeft ? 500 - (i + 1) * Advance : 50 + i * Advance;
            letters.Add(new PdfExtractedLetter(drawn[i].ToString(), new PdfContentBounds(x, y - 2, x + Advance, y + 10),
                "Arial", 12, 12, new PdfPoint(x, y), new PdfPoint(x + Advance, y)));
        }
        return letters;
    }

    // One glyph per given letter value, so a letter can carry several UTF-16 characters.
    private static List<PdfExtractedLetter> DrawLetters(string[] drawn, double y = 700)
    {
        var letters = new List<PdfExtractedLetter>();
        for (int i = 0; i < drawn.Length; i++)
        {
            double x = 50 + i * Advance;
            letters.Add(new PdfExtractedLetter(drawn[i], new PdfContentBounds(x, y - 2, x + Advance, y + 10),
                "Arial", 12, 12, new PdfPoint(x, y), new PdfPoint(x + Advance, y)));
        }
        return letters;
    }

    private static PdfPageContent Page(params List<PdfExtractedLetter>[] lines) =>
        new(612, 792, lines.SelectMany(line => line), [], [], [], []);

    [Fact]
    public void HebrewDrawnLeftToRightReadsInOrder()
    {
        PdfPageContent page = Page(Draw("ןחבמ הז םלוע םולש"));
        Assert.Equal("שלום עולם זה מבחן", page.Text);
        Assert.Equal("שלום עולם זה מבחן", Assert.Single(page.Lines).Text);
    }

    [Fact]
    public void ArabicDrawnLeftToRightReadsInOrder()
    {
        PdfPageContent page = Page(Draw("رابتخا اذه ملاعلاب ابحرم"));
        Assert.Equal("مرحبا بالعالم هذا اختبار", page.Text);
    }

    [Fact]
    public void NumbersInsideRightToLeftTextKeepTheirDigitOrder()
    {
        PdfPageContent page = Page(Draw("לקש 250 ריחמ"), Draw("Mixed: price 100 לקש end", 650));
        Assert.Equal("מחיר 250 שקל Mixed: price שקל 100 end", page.Text);
        Assert.Equal("Mixed: price שקל 100 end", page.Lines[1].Text);
    }

    [Fact]
    public void SearchFindsHebrewAndCoversItsGlyphs()
    {
        PdfPageContent page = Page(Draw("ןחבמ הז םלוע םולש"));
        PdfRedactionMatch match = Assert.Single(PdfRedactionSearch.Find([page],
            new PdfRedactionSearchOptions { Kind = PdfRedactionSearchKind.ExactText, Query = "שלום" }).Matches);
        // "םולש" is the last four glyphs drawn, at the right end of the line.
        Assert.Equal(50 + 13 * Advance, match.Bounds.Left, 3);
        Assert.Equal(50 + 17 * Advance, match.Bounds.Right, 3);
        PdfRedactionMatch part = Assert.Single(PdfRedactionSearch.Find([page],
            new PdfRedactionSearchOptions { Kind = PdfRedactionSearchKind.ExactText, Query = "של" }).Matches);
        // The first two letters in reading order are the rightmost two glyphs.
        PdfContentBounds area = Assert.Single(part.Areas);
        Assert.Equal(50 + 15 * Advance, area.Left, 3);
        Assert.Equal(50 + 17 * Advance, area.Right, 3);
        Assert.Single(PdfRedactionSearch.Find([page],
            new PdfRedactionSearchOptions { Kind = PdfRedactionSearchKind.ExactText, Query = "שלום עולם" }).Matches);
    }

    // A letter holding a ligature, a pointed letter or a surrogate pair turns around whole in the line text.
    [Fact]
    public void LineKeepsMultiCharacterLettersWhole()
    {
        // Drawn left to right: "سلام" with a lam-alef ligature, then "שׁ" (shin and its dot) and a surrogate pair.
        PdfPageContent page = Page(DrawLetters(["م", "لا", "س"]), DrawLetters(["ג", "😀", "שׁ", "א"], 650));
        Assert.Equal("سلام", page.Lines[0].Text);
        Assert.Equal("אשׁ😀ג", page.Lines[1].Text);
        Assert.Equal(page.Text, string.Join(" ", page.Lines.Select(line => line.Text)));
    }

    // A mark drawn as a glyph of its own stays on the letter it belongs to.
    [Fact]
    public void LineKeepsACombiningMarkOnItsLetter()
    {
        PdfPageContent page = Page(DrawLetters(["ג", "ב", "ּ", "א"]));
        Assert.Equal("אבּג", Assert.Single(page.Lines).Text);
        PdfExtractedWord word = Assert.Single(page.Words);
        Assert.Equal(["א", "ב", "ּ", "ג"], word.Letters.Select(letter => letter.Value));
        Assert.Equal("אבּג", word.Text);
        Assert.Equal(page.Lines[0].Text, page.Text);
    }

    [Fact]
    public void TextStoredInReadingOrderIsLeftAlone()
    {
        PdfPageContent page = Page(Draw("שלום עולם", rightToLeft: true));
        Assert.Equal("שלום עולם", Assert.Single(page.Lines).Text);
    }

    [Fact]
    public void EnglishIsUntouched()
    {
        PdfPageContent page = Page(Draw("Account 12345 here"));
        Assert.Equal("Account 12345 here", page.Text);
        Assert.Equal("Account 12345 here", Assert.Single(page.Lines).Text);
    }
}
