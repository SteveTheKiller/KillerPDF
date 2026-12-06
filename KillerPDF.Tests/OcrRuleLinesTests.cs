using System;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue #543: table rules are removed before OCR, and the text between them is left alone.
public sealed class OcrRuleLinesTests
{
    private const int Width = 1600, Height = 400;

    private static byte[] White()
    {
        byte[] gray = new byte[Width * Height];
        Array.Fill(gray, (byte)255);
        return gray;
    }

    private static void Fill(byte[] gray, int left, int top, int right, int bottom)
    {
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++) gray[y * Width + x] = 0;
    }

    [Fact]
    public void HorizontalAndVerticalRulesArePaintedWhite()
    {
        byte[] gray = White();
        Fill(gray, 50, 100, 1550, 104);   // a heavy rule above the row
        Fill(gray, 50, 180, 1550, 184);   // and below it
        Fill(gray, 800, 20, 803, 380);    // the column rule
        byte[] stripped = OcrRuleLines.Strip(gray, Width, Height);
        Assert.Equal(255, stripped[102 * Width + 400]);
        Assert.Equal(255, stripped[182 * Width + 1200]);
        Assert.Equal(255, stripped[300 * Width + 801]);
    }

    [Fact]
    public void LettersBetweenTheRulesStay()
    {
        byte[] gray = White();
        Fill(gray, 50, 100, 1550, 104);
        Fill(gray, 60, 120, 64, 160);     // the upright of an E, 40 pixels tall
        Fill(gray, 60, 120, 90, 124);     // its top bar
        Fill(gray, 100, 120, 240, 160);   // a solid bold blot 140 pixels wide, still short of a rule
        byte[] stripped = OcrRuleLines.Strip(gray, Width, Height);
        Assert.Equal(0, stripped[140 * Width + 62]);
        Assert.Equal(0, stripped[122 * Width + 80]);
        Assert.Equal(0, stripped[140 * Width + 200]);
    }

    [Fact]
    public void ADarkFilledCellKeepsItsText()
    {
        byte[] gray = White();
        // A brown cell 180 pixels wide and 45 tall, darker than the ink cutoff, with dark text inside it.
        for (int y = 200; y < 245; y++)
            for (int x = 50; x < 230; x++) gray[y * Width + x] = 111;
        Fill(gray, 60, 212, 64, 236);     // the upright of an A
        Fill(gray, 60, 212, 80, 215);     // its top bar
        Fill(gray, 50, 100, 1550, 104);   // a real rule elsewhere on the page
        byte[] stripped = OcrRuleLines.Strip(gray, Width, Height);
        Assert.Equal(0, stripped[224 * Width + 62]);
        Assert.Equal(0, stripped[213 * Width + 70]);
        Assert.Equal(111, stripped[205 * Width + 150]);
        Assert.Equal(255, stripped[102 * Width + 400]);
    }

    [Fact]
    public void ARuleCrossingColumnRulesIsStillStripped()
    {
        byte[] gray = White();
        Fill(gray, 50, 100, 1550, 103);
        for (int x = 100; x < 1550; x += 120) Fill(gray, x, 20, x + 3, 380);
        byte[] stripped = OcrRuleLines.Strip(gray, Width, Height);
        Assert.Equal(255, stripped[101 * Width + 160]);
        Assert.Equal(255, stripped[300 * Width + 221]);
    }

    [Fact]
    public void TheShortestRuleGrowsWithTheImage()
    {
        Assert.Equal(150, OcrRuleLines.ShortestRuleFor(1885));
        Assert.Equal(162, OcrRuleLines.ShortestRuleFor(2600));
    }
}
