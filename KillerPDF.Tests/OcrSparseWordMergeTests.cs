using System.Linq;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue #543: the sparse pass that recovers dropped number columns must not add junk. The junk words here are the
// kinds it read on a scanned table with colored cells: a whole cell read as one tall word, cell borders read as
// brackets and bars, and stray single letters.
public sealed class OcrSparseWordMergeTests
{
    private static PdfOcrPixelWord Word(string text, int left, int top, int width = 80, int height = 20, float confidence = 0.95f) =>
        new(text, confidence, left, top, left + width, top + height);

    private static readonly PdfOcrPixelWord[] Automatic =
    [
        Word("Counter", 300, 100), Word("Charges", 390, 100),
        Word("Permits", 300, 130), Word("and", 390, 130, 40), Word("Dues", 440, 130),
        Word("Hired", 300, 160), Word("Help", 390, 160),
    ];

    private static PdfOcrResult Merge(params PdfOcrPixelWord[] sparse) =>
        OcrSparseWordMerge.Merge("automatic text", 0.9f, Automatic, sparse);

    [Fact]
    public void AMissedCodeGoesInBeforeItsDescription()
    {
        PdfOcrResult result = Merge(Word("48120", 200, 100, 60));
        Assert.Equal(["48120", "Counter", "Charges"], result.Words.Take(3).Select(word => word.Text));
        Assert.StartsWith("48120 Counter Charges" + System.Environment.NewLine, result.Text);
    }

    [Fact]
    public void AWordTheAutomaticPassReadIsNotAddedTwice()
    {
        PdfOcrResult result = Merge(Word("Counter", 302, 101));
        Assert.Equal(Automatic.Length, result.Words.Count);
        Assert.Equal("automatic text", result.Text);
    }

    [Theory]
    [InlineData("Asia", 55, 0.63f)]   // a colored cell read as one word, far taller than the page's text
    [InlineData("|b]", 20, 0.90f)]    // a cell border read as a bar and a bracket
    [InlineData("[HN", 20, 0.90f)]    // an unmatched bracket from the cell's left edge
    [InlineData("a", 18, 0.66f)]      // a stray single letter
    [InlineData("48500", 20, 0.40f)]  // not confident enough
    public void JunkFromTheSparsePassIsLeftOut(string text, int height, float confidence)
    {
        PdfOcrResult result = Merge(Word(text, 600, 300, 60, height, confidence));
        Assert.Equal(Automatic.Length, result.Words.Count);
        Assert.Equal("automatic text", result.Text);
    }

    [Fact]
    public void OnARightToLeftLineAMissedWordGoesInAtItsReadingEnd()
    {
        // Tesseract gives an Arabic, Hebrew, Persian or Urdu line in reading order, right to left.
        PdfOcrPixelWord[] line = [Word("ثلاثة", 500, 100), Word("اثنان", 400, 100), Word("واحد", 300, 100)];
        PdfOcrResult right = OcrSparseWordMerge.Merge("x", 0.9f, line, [Word("4812", 600, 100, 60)]);
        Assert.Equal(["4812", "ثلاثة", "اثنان", "واحد"], right.Words.Select(word => word.Text));
        PdfOcrResult left = OcrSparseWordMerge.Merge("x", 0.9f, line, [Word("4813", 200, 100, 60)]);
        Assert.Equal(["ثلاثة", "اثنان", "واحد", "4813"], left.Words.Select(word => word.Text));
    }

    [Fact]
    public void AOneWordLineTakesItsDirectionFromThePage()
    {
        // The second line has a single word, so only the page's other lines say it reads right to left.
        PdfOcrPixelWord[] page = [Word("ثلاثة", 500, 100), Word("اثنان", 400, 100), Word("واحد", 300, 100),
            Word("أربعة", 500, 200)];
        PdfOcrResult result = OcrSparseWordMerge.Merge("x", 0.9f, page, [Word("4814", 400, 200, 60)]);
        Assert.Equal(["ثلاثة", "اثنان", "واحد", "أربعة", "4814"], result.Words.Select(word => word.Text));
    }

    [Fact]
    public void AddingAWordKeepsTheBreakBetweenParagraphs()
    {
        PdfOcrPixelWord[] words = [Word("First", 300, 100), Word("Second", 300, 200)];
        PdfOcrResult result = OcrSparseWordMerge.Merge("First\n\nSecond", 0.9f, words, [Word("4812", 200, 100, 60)]);
        string nl = System.Environment.NewLine;
        Assert.Equal("4812 First" + nl + nl + "Second", result.Text);
    }

    [Fact]
    public void APageWithNoInkLeftSkipsTheSparsePass()
    {
        byte[] page = new byte[400 * 400];
        System.Array.Fill(page, (byte)255);
        Assert.False(OcrSparseWordMerge.WorthASparsePass(page, Automatic));
        // A few specks are not a word.
        for (int i = 0; i < 20; i++) page[i * 401] = 0;
        Assert.False(OcrSparseWordMerge.WorthASparsePass(page, Automatic));
        // A small code's worth of ink is: a 5 by 25 block per digit, four digits.
        for (int digit = 0; digit < 4; digit++)
            for (int y = 300; y < 325; y++)
                for (int x = 0; x < 5; x++) page[y * 400 + 20 + digit * 12 + x] = 0;
        Assert.True(OcrSparseWordMerge.WorthASparsePass(page, Automatic));
    }

    [Fact]
    public void ATwoLetterWordAtTextHeightIsKept()
    {
        PdfOcrResult result = Merge(Word("MK", 600, 300, 30, 18, 0.96f));
        Assert.Contains(result.Words, word => word.Text == "MK");
    }
}
