using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Linux.Tests;

/// <summary>Letters that depend on the ones around them, in a converted Word or Excel file. The font is the one the PDF engine
/// brings, so the result is the same on every computer.</summary>
public sealed class OfficeLettersTests
{
    private readonly OfficeFonts _fonts = new();

    [Fact]
    public void ALetterAndItsAccentAreDrawnAsOne()
    {
        var font = _fonts.Primary(new OfficeRunStyle("Liberation Sans", 20));

        OfficeCluster letter = Assert.Single(_fonts.Piece("e\u0301", font, 20, 0).Clusters!);

        Assert.Equal("e\u0301", letter.Text);
        Assert.Equal(font.GetGlyphId(0x00E9), Assert.Single(letter.Glyphs).GlyphId);
        Assert.Equal(font.GetPdfAdvanceWidth(font.GetGlyphId(0x00E9)) * 20 / 1000d, letter.Advance, 1);
    }

    [Fact]
    public void HebrewIsDrawnFromItsLastLetterWithItsMarksInPlace()
    {
        var font = _fonts.Primary(new OfficeRunStyle("Liberation Sans", 20));

        var letters = _fonts.Piece("\u05E9\u05C1\u05DC", font, 20, 1).Clusters!;   // shin with its dot, then lamed

        Assert.Equal(["\u05DC", "\u05E9\u05C1"], letters.Select(letter => letter.Text));
        Assert.All(letters[1].Glyphs, glyph => Assert.InRange(glyph.X, -1, letters[1].Advance));
    }

    // HarfBuzz read the font from memory that was given away again, so later words of a document lost their joins.
    [Fact]
    public void AWordLaterInTheDocumentHasTheLettersOfTheFirst()
    {
        const string Word = "\u05E9\u05C1\u05DC \u05D0";
        var font = _fonts.Primary(new OfficeRunStyle("Liberation Sans", 20));
        var first = _fonts.Piece(Word, font, 20, 1).Clusters!;

        for (int round = 0; round < 3; round++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            var others = Enumerable.Range(0, 40).Select(_ => { var bytes = new byte[500_000]; Array.Fill(bytes, (byte)0x7F); return bytes; }).ToList();
            var later = _fonts.Piece(Word, font, 21 + round, 1).Clusters!;
            Assert.Equal(first.Select(letter => letter.Text), later.Select(letter => letter.Text));
            Assert.Equal(first.SelectMany(letter => letter.Glyphs).Select(glyph => glyph.GlyphId), later.SelectMany(letter => letter.Glyphs).Select(glyph => glyph.GlyphId));
            Assert.Equal(first.Sum(letter => letter.Advance) / 20, later.Sum(letter => letter.Advance) / (21 + round), 6);
            GC.KeepAlive(others);
        }
    }
}
