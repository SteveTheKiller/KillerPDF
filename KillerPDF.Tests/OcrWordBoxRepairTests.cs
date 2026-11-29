using System;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue #543: on a scanned ZoomIt reference, Tesseract read "Start Drawing (While In Zoom Mode)" but boxed "(While"
// over "hile" only, squashing "(" and "W" into a 1px sliver, so selection and Find highlights skipped them. The
// letter boxes below are the ones Tesseract returned for that word; the page is redrawn as ink blocks at the same spots.
public sealed class OcrWordBoxRepairTests
{
    private const int Width = 800, Height = 50;

    private static byte[] Page(params (int Left, int Right)[] ink)
    {
        byte[] gray = new byte[Width * Height];
        Array.Fill(gray, (byte)255);
        foreach ((int left, int right) in ink)
            for (int y = 8; y < 38; y++)
                for (int x = left; x < right; x++) gray[y * Width + x] = 0;
        return gray;
    }

    private static readonly (int, int)[] WhileLetters = [(646, 647), (646, 647), (646, 656), (646, 667), (670, 690), (694, 711)];
    private static readonly PdfOcrPixelWord While = new("(While", 0.97f, 646, 5, 711, 35);

    [Fact]
    public void TheSquashedLettersAreTheOpeningParenthesisAndTheW()
    {
        Assert.Equal((2, 0), OcrWordBoxRepair.SquashedLetters(WhileLetters));
        Assert.Equal((0, 0), OcrWordBoxRepair.SquashedLetters([(428, 452), (455, 471), (472, 491)]));
    }

    [Fact]
    public void TheBoxGrowsOverTheParenthesisAndTheWButNotTheWordBefore()
    {
        // "Drawing" ends at 576, "(" and "W" sit at 592 to 640, and "hile" starts at 646.
        byte[] gray = Page((428, 576), (592, 600), (606, 640), (646, 711));
        PdfOcrPixelWord repaired = OcrWordBoxRepair.Repair(While, 6, 2, 0, gray, Width, Height, floorLeft: 576, ceilingRight: Width);
        Assert.Equal(592, repaired.Left);
        Assert.Equal(711, repaired.Right);
    }

    [Fact]
    public void TheBoxNeverCrossesThePreviousWord()
    {
        // No blank gap at all: the previous word's edge is the limit.
        byte[] gray = Page((428, 711));
        PdfOcrPixelWord repaired = OcrWordBoxRepair.Repair(While, 6, 2, 0, gray, Width, Height, floorLeft: 600, ceilingRight: Width);
        Assert.Equal(600, repaired.Left);
    }

    [Fact]
    public void AWordWithoutSquashedLettersKeepsItsBox()
    {
        byte[] gray = Page((428, 711));
        PdfOcrPixelWord word = new("hile", 0.97f, 646, 5, 711, 35);
        Assert.Same(word, OcrWordBoxRepair.Repair(word, 4, 0, 0, gray, Width, Height, 0, Width));
    }
}
