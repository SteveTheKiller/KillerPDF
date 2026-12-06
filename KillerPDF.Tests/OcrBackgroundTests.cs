using System;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue #543: colored cell fills turn white before OCR, and the letters on them stay dark.
public sealed class OcrBackgroundTests
{
    private const int Width = 1600, Height = 400;

    private static byte[] White()
    {
        byte[] gray = new byte[Width * Height];
        Array.Fill(gray, (byte)255);
        return gray;
    }

    private static void Fill(byte[] gray, int left, int top, int right, int bottom, byte value)
    {
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++) gray[y * Width + x] = value;
    }

    [Fact]
    public void ABrownCellTurnsWhiteAndItsTextStaysDark()
    {
        byte[] gray = White();
        Fill(gray, 50, 100, 230, 145, 111);   // the brown cell, as gray
        Fill(gray, 52, 112, 56, 136, 40);     // a letter stroke two pixels from the cell's left edge
        Fill(gray, 120, 112, 124, 136, 40);   // one in the middle
        byte[] flat = OcrBackground.Flatten(gray, Width, Height);
        Assert.True(flat[102 * Width + 50] >= 250);    // the cell's corner
        Assert.True(flat[120 * Width + 150] >= 250);   // its middle
        Assert.True(flat[124 * Width + 54] < 128);
        Assert.True(flat[124 * Width + 122] < 128);
    }

    [Fact]
    public void BlackTextAndThinBordersOnWhiteAreUntouched()
    {
        byte[] gray = White();
        Fill(gray, 300, 100, 304, 140, 0);     // a letter stroke
        Fill(gray, 400, 50, 1400, 52, 60);     // a thin gray border
        byte[] flat = OcrBackground.Flatten(gray, Width, Height);
        Assert.Equal(0, flat[120 * Width + 302]);
        Assert.Equal(60, flat[51 * Width + 900]);
        Assert.Equal(255, flat[300 * Width + 900]);
    }

    [Fact]
    public void AHeavyStrokeAndADarkPanelAreLeftAlone()
    {
        byte[] gray = White();
        Fill(gray, 300, 100, 330, 300, 30);      // a heading stroke 30 pixels wide, wider than the reach
        Fill(gray, 600, 100, 1000, 300, 20);     // a near-black panel
        Fill(gray, 700, 180, 704, 220, 255);     // with white text on it
        byte[] flat = OcrBackground.Flatten(gray, Width, Height);
        Assert.Equal(30, flat[200 * Width + 315]);
        Assert.Equal(20, flat[150 * Width + 800]);
        Assert.Equal(255, flat[200 * Width + 702]);
    }
}
