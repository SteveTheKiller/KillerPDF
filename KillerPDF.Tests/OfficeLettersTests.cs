using KillerPdf.Engine.Fonts;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>Letters whose shape or place depends on the ones around them, as the Word and Excel converters draw them. They
/// came out as single letters side by side, with marks on top of each other.</summary>
public sealed class OfficeLettersTests
{
    private readonly OfficeFonts fonts = new();

    [Fact]
    public void ArabicLettersJoin()
    {
        // The same letter three times takes the shape for the start, the middle and the end of a word.
        IReadOnlyList<OfficeCluster> letters = Draw("\u0628\u0628\u0628", rightToLeft: true);

        Assert.Equal(["\u0628", "\u0628", "\u0628"], letters.Select(letter => letter.Text));
        Assert.Equal(3, letters.Select(letter => Assert.Single(letter.Glyphs).GlyphId).Distinct().Count());
        Assert.True(letters.Sum(letter => letter.Advance) < 3 * Draw("\u0628", rightToLeft: true)[0].Advance, "Joined letters are narrower.");
    }

    [Fact]
    public void LettersThatBecomeOneShapeKeepTheirText()
    {
        Assert.Equal("\u0644\u0627", Assert.Single(Draw("\u0644\u0627", rightToLeft: true)).Text);   // Arabic lam and alef
        OfficeCluster hindi = Assert.Single(Draw("\u0915\u094D\u0937"));   // Hindi k, joiner, sh
        Assert.Equal("\u0915\u094D\u0937", hindi.Text);
        Assert.Single(hindi.Glyphs);
    }

    [Fact]
    public void AHindiVowelSignStandsBeforeItsConsonant()
    {
        (TrueTypeFont font, OfficeCluster syllable) = (Font("\u0939\u093F"), Assert.Single(Draw("\u0939\u093F")));

        double consonant = syllable.Glyphs.Single(glyph => glyph.GlyphId == font.GetGlyphId(0x0939)).X;
        Assert.True(syllable.Glyphs.Single(glyph => glyph.GlyphId != font.GetGlyphId(0x0939)).X < consonant);
    }

    [Theory]
    [InlineData("\u0E17\u0E35\u0E48")]   // Thai: a consonant with a vowel sign and a tone mark above it
    [InlineData("\u0E97\u0EB5\u0EC8")]   // Lao
    public void AToneMarkStandsAboveTheVowelSign(string syllable)
    {
        OfficeCluster cluster = Assert.Single(Draw(syllable));

        ushort alone = Font(syllable).GetGlyphId(syllable[2]);
        Assert.True(cluster.Glyphs[2].Y > 1 || cluster.Glyphs[2].GlyphId != alone, "The mark is higher than it is without the vowel sign.");
    }

    [Fact]
    public void MarksStayOnTheirLetterFromRightToLeft()
    {
        // Hebrew shin with its dot and a vowel, then lamed.
        IReadOnlyList<OfficeCluster> letters = Draw("\u05E9\u05C1\u05B8\u05DC", rightToLeft: true);

        Assert.Equal(["\u05DC", "\u05E9\u05C1\u05B8"], letters.Select(letter => letter.Text));
        Assert.All(letters[1].Glyphs, glyph => Assert.InRange(glyph.X, -1, letters[1].Advance));
    }

    // At twice the size everything is twice as far apart.
    [Fact]
    public void TheSizeScalesTheLetters()
    {
        const string Word = "\u0628\u064E\u062D";
        IReadOnlyList<OfficeCluster> small = Draw(Word, true, 10), large = Draw(Word, true, 20);

        Assert.Equal(small.Select(letter => Math.Round(letter.Advance * 2, 3)), large.Select(letter => Math.Round(letter.Advance, 3)));
        Assert.Equal(small.SelectMany(letter => letter.Glyphs).Select(glyph => Math.Round(glyph.Y * 2, 3)),
            large.SelectMany(letter => letter.Glyphs).Select(glyph => Math.Round(glyph.Y, 3)));
    }

    // Every letter has a place of its own on the page, which made such a file twenty times the size of an English one.
    [Fact]
    public void ALongTextStaysASmallFile()
    {
        string[] words = ["\u0645\u0631\u062D\u0628\u0627", "\u0628\u0627\u0644\u0639\u0627\u0644\u0645", "\u0627\u0644\u0643\u0631\u0627\u0645\u0629",
            "\u0648\u0627\u0644\u062D\u0642\u0648\u0642", "\u064A\u064F\u0648\u0644\u064E\u062F", "\u062C\u0645\u064A\u0639"];
        string[] paragraphs = [.. Enumerable.Range(0, 220).Select(seed => { var random = new Random(seed); return string.Join(' ', Enumerable.Range(0, 40).Select(_ => words[random.Next(words.Length)])); })];
        int Size(int count) => DocxConverter.Convert(OfficeConversionTests.Docx(string.Concat(paragraphs.Take(count).Select(
            text => $"<w:p><w:pPr><w:bidi/></w:pPr><w:r><w:rPr><w:rtl/></w:rPr><w:t>{text}</w:t></w:r></w:p>")))).Length;

        double perLetter = (Size(220) - Size(20)) / (double)paragraphs.Skip(20).Sum(text => text.Length);

        Assert.InRange(perLetter, 0, 10);
    }

    private static OfficeRunStyle Style => new("Calibri", 20);

    private TrueTypeFont Font(string text) => Assert.Single(fonts.Segments(text, Style)).Font;

    private IReadOnlyList<OfficeCluster> Draw(string text, bool rightToLeft = false, double size = 20) =>
        fonts.Piece(text, Font(text), size, rightToLeft ? 1 : 0).Clusters!;
}
