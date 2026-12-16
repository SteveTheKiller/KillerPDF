using KillerPdf.Engine.Fonts;
using Xunit;

namespace KillerPdf.Engine.Tests.Fonts;

// Text the engine draws on a page goes left to right, so a line with Hebrew in it is put in the order
// it is seen before its glyphs are written. What a reader copies stays what was typed.
public sealed class PdfBidiTextTests
{
    private const string Shalom = "שלום";
    private const string Olam = "עולם";

    private static string Drawn(string line) => string.Concat(PdfBidiText.VisualOrder(line).Select(e => e.Drawn));
    private static string Typed(string line) => string.Concat(PdfBidiText.VisualOrder(line).Select(e => e.Typed));

    [Fact]
    public void LatinIsDrawnAsTyped() => Assert.Equal("Invoice 2026", Drawn("Invoice 2026"));

    [Fact]
    public void HebrewIsDrawnFromItsLastLetter() => Assert.Equal("םולש", Drawn(Shalom));

    [Fact]
    public void TwoHebrewWordsSwapPlaces() => Assert.Equal("םלוע םולש", Drawn(Shalom + " " + Olam));

    [Fact]
    public void ANumberInsideHebrewKeepsItsOwnOrder() => Assert.Equal("123 םולש", Drawn(Shalom + " 123"));

    [Fact]
    public void LatinAroundHebrewStaysInPlace() => Assert.Equal("abc םולש def", Drawn("abc " + Shalom + " def"));

    [Fact]
    public void ABracketInsideHebrewIsDrawnMirroredAndCopiesAsTyped()
    {
        string line = Shalom + " (" + Olam + ")";
        // The closing bracket ends the line at the left-to-right paragraph's level, as the desktop's text box shows it.
        Assert.Equal("םלוע) םולש)", Drawn(line));
        var bracket = PdfBidiText.VisualOrder(line).First(e => e.Typed == "(");
        Assert.Equal(")", bracket.Drawn);
    }

    [Fact]
    public void PointsStayOnTheirLetter()
    {
        string pointed = "שָׁלוֹם";
        var elements = PdfBidiText.VisualOrder(pointed);
        Assert.Equal("ם", elements[0].Drawn);
        Assert.Equal("שָׁ", elements[^1].Drawn);
    }

    [Fact]
    public void EveryTypedCharacterIsKept()
    {
        string line = "abc " + Shalom + " (12) " + Olam;
        Assert.Equal(line.OrderBy(c => c), Typed(line).OrderBy(c => c));
    }

    [Fact]
    public void ALineWithoutHebrewIsOneElementPerLetterInOrder() =>
        Assert.Equal(["a", "b"], PdfBidiText.VisualOrder("ab").Select(e => e.Drawn));
}
