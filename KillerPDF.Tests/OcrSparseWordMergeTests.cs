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
    public void ATwoLetterWordAtTextHeightIsKept()
    {
        PdfOcrResult result = Merge(Word("MK", 600, 300, 30, 18, 0.96f));
        Assert.Contains(result.Words, word => word.Text == "MK");
    }
}
