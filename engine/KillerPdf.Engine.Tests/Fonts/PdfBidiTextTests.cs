using KillerPdf.Engine.Fonts;
using Xunit;

namespace KillerPdf.Engine.Tests.Fonts;

// Text the engine draws on a page goes left to right, so a line with Hebrew in it is put in the order
// it is seen before its glyphs are written. What a reader copies stays what was typed.
public sealed class PdfBidiTextTests
{
    private const string Shalom = "שלום";
    private const string Olam = "עולם";
    private const string Marhaba = "\u0645\u0631\u062D\u0628\u0627";   // hello, in Arabic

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

    // The levels are worked out by hand from the rules of UAX #9: an even one runs left to right, an odd one right to left.
    [Theory]
    [InlineData("abc " + Shalom + " 12", false, "0000" + "1111" + "1" + "22")]
    [InlineData("abc", true, "222")]
    [InlineData(Shalom + " abc 12.", true, "1111" + "1" + "222" + "2" + "22" + "1")]
    [InlineData(Marhaba + " 123", false, "11111" + "1" + "222")]
    [InlineData(Marhaba + " abc", true, "11111" + "1" + "222")]
    [InlineData(Shalom + " 10-12", true, "1111" + "1" + "22222")]   // a hyphen joins two numbers after Hebrew
    [InlineData(Marhaba + " 10-12", true, "11111" + "1" + "22" + "1" + "22")]   // and parts them after Arabic
    [InlineData(Marhaba + " 1.5", true, "11111" + "1" + "222")]
    [InlineData("\u0627\u064E \u0661\u066B\u0665\u066A", true, "11" + "1" + "222" + "1")]   // a letter with a mark, Arabic digits
    [InlineData("a\t" + Shalom, true, "2" + "1" + "1111")]
    [InlineData(Shalom + " (" + Olam + ")", false, "1111" + "1" + "1" + "1111" + "1")]   // a pair of brackets goes together
    [InlineData("abc (def)", true, "222" + "2" + "2" + "222" + "2")]
    [InlineData("a (" + Shalom + ")", false, "0" + "0" + "0" + "1111" + "0")]
    [InlineData("a (" + Shalom + ") " + Olam, false, "0" + "0" + "0" + "1111" + "0" + "0" + "1111")]
    [InlineData(Shalom + " (" + Olam + "]", false, "1111" + "1" + "1" + "1111" + "0")]   // these two are not a pair
    public void AParagraphInAGivenDirectionHasTheLevelsOfTheRules(string paragraph, bool rightToLeft, string levels) =>
        Assert.Equal(levels, string.Concat(PdfBidiText.Levels(paragraph, rightToLeft)));

    // A space a document marks as right to left parts two English words, so the second one stands left of the first.
    [Fact]
    public void ASpaceMarkedRightToLeftIsRightToLeft()
    {
        Assert.Equal("222222", string.Concat(PdfBidiText.Levels("ab cde", true)));
        Assert.Equal("221222", string.Concat(PdfBidiText.Levels("ab cde", true, index => index == 2)));
    }

    [Fact]
    public void ALineIsPutInDrawnOrderByItsLevels()
    {
        Assert.Equal([0, 1, 6, 4, 5, 3, 2], PdfBidiText.DrawnOrder([0, 0, 1, 1, 2, 2, 1]));
        Assert.Equal([1, 2, 0], PdfBidiText.DrawnOrder([1, 2, 2]));
        Assert.Empty(PdfBidiText.DrawnOrder([]));
    }

    // Where the engine draws the text itself, nothing joins Arabic letters, so they stay as they were.
    [Fact]
    public void ArabicTheEngineDrawsItselfIsStillLeftToRight() =>
        Assert.Equal([new PdfBidiRun(Marhaba + " 1", false)], PdfBidiText.VisualRuns(Marhaba + " 1"));
}
