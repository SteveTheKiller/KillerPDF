using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Syntax;
using KillerPdf.Engine.Tests.Fonts;
using KillerPdf.Engine.Tests.Formats.Epub;
using Xunit;
using static KillerPdf.Engine.Tests.Documents.PdfTableOfContentsWriterTests;
using static KillerPdf.Engine.Tests.Fonts.PdfCffGlyphReaderTests;

namespace KillerPdf.Engine.Tests.Documents;

/// <summary>Titles with letters the engine's own font lacks, in fonts the app gives it.</summary>
public sealed class PdfTableOfContentsLetterTests
{
    private const string Chinese = "\u5929\u5929\u5929";

    // The font's one letter is a black square of 500 by 700 units, 5.5 by 7.7 points at the size of an entry.
    private static TrueTypeFont Font(bool postScript) => EpubEastAsianTextTests.Face("\u5929", cff: !postScript ? null
        : BuildCid((42, [14]), (43, [.. Numbers(0, 0), 21, .. Numbers(500), 6, .. Numbers(700), 7, .. Numbers(-500), 6, 14])));

    private static PdfLetterLayout Layout(TrueTypeFont font, List<string>? asked = null) => (text, size, _, _) =>
    {
        asked?.Add(text);
        return new([.. text.EnumerateRunes().Select(rune => new PdfPlacedLetters(font, rune.ToString(),
            [new PdfPositionedGlyph(font.GetGlyphId(rune.Value), 0, 0)], size * 0.6))], []);
    };

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, Tagging.Ua1)]
    [InlineData(true, Tagging.Ua1)]
    [InlineData(true, Tagging.Ua2)]
    public void ATitleIsDrawnInTheFontTheAppGives(bool postScript, Tagging? tagging)
    {
        byte[] source = tagging is { } tagged ? Tagged(tagged, Chinese)
            : new PdfDocumentBuilder().AddPage(612, 792, new PdfContentStreamBuilder()).AddBookmark(Chinese, 0).Build();

        byte[] result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source), new PdfTableOfContentsWriteOptions
        { Title = "Contents", PageWidth = 612, PageHeight = 792, Letters = Layout(Font(postScript)) }).Document;

        PdfDocument output = PdfDocument.Open(result);
        string text = PdfStructuredExport.ToPlainText(output, [0]);
        Assert.Contains(Chinese, text);
        Assert.DoesNotContain("?", text);
        Assert.Equal(1, PdfLinkReader.ReadPage(output, 0)[0].DestinationPageIndex);
        if (tagging is not null) Assert.Empty(PdfUaValidator.Validate(output).Failures);
        // A font that can only go into a file whole stays out of it.
        Assert.DoesNotContain("FontFile3", Encoding.Latin1.GetString(result));
        var page = new PdfPageRenderer(output).Render(0, new PdfRenderOptions(612, 792));
        int dark = 0;
        // The row's baseline is 105 points down. Its title begins at the left margin.
        for (int y = 95; y < 107; y++) for (int x = 54; x < 74; x++) if (page.Pixels.Span[(y * page.Width + x) * 4] < 128) dark++;
        if (postScript) Assert.InRange(dark, 90, 150);   // three squares of about 40 pixels
        else Assert.True(dark > 20, $"{dark} dark pixels");
    }

    [Fact]
    public void OnlyWhatTheOwnFontLacksIsAskedFor()
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark("Plain", 0).AddBookmark("Вступление", 0).AddBookmark(Chinese, 0).Build();
        var asked = new List<string>();

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source),
            new PdfTableOfContentsWriteOptions { Title = "\u5929", Letters = Layout(Font(true), asked) });

        Assert.Equal(["\u5929", Chinese], asked);
        string text = PdfStructuredExport.ToPlainText(PdfDocument.Open(result.Document), [0]);
        Assert.Contains("Plain", text);
        Assert.Contains("Вступление", text);
        Assert.Empty(result.MissingCharacters);
    }

    // Joined letters are drawn from left to right, so a screen reader gets the words from the structure instead.
    [Fact]
    public void ATaggedTitleFromRightToLeftIsReadInItsOwnOrder()
    {
        const string title = "\u0628\u062A";
        TrueTypeFont font = EpubEastAsianTextTests.Face(title);
        PdfLetterLayout backwards = (text, size, bold, italic) => new([.. Layout(font)(text, size, bold, italic)!.Letters.Reverse()], []);

        byte[] result = PdfTableOfContentsWriter.Write(PdfDocument.Open(Tagged(Tagging.Ua1, title)),
            new PdfTableOfContentsWriteOptions { Letters = backwards }).Document;

        Assert.Empty(PdfUaValidator.Validate(PdfDocument.Open(result)).Failures);
        Assert.Equal(title + " 2", ReadAloud(PdfDocument.Open(result)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CharactersWithoutAnyFontAreReported(bool asksTheApp)
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark(Chinese + "\u5730", 0).Build();
        TrueTypeFont font = PdfStandardFontSubstitutes.Find("Helvetica");
        PdfLetterLayout layout = (text, size, bold, italic) => new(Layout(font)(new string('?', text.Length), size, bold, italic)!.Letters,
            [new Rune(0x5929), new Rune(0x5730)]);

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source),
            new PdfTableOfContentsWriteOptions { Letters = asksTheApp ? layout : null });

        Assert.Equal([new Rune(0x5929), new Rune(0x5730)], result.MissingCharacters);
        Assert.Contains("????", PdfStructuredExport.ToPlainText(PdfDocument.Open(result.Document), [0]));
    }

    [Fact]
    public void AMacroGivesItsContentsPageTheSameLetters()
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark(Chinese, 0).Build();
        var macro = new PdfMacro("Contents", [PdfNavigationMacro.TableOfContentsStep()]);

        PdfMacroFileResult drawn = new PdfMacroDispatcher { Letters = Layout(Font(true)) }.RunReport(macro, [source]).Results[0];
        PdfMacroFileResult without = new PdfMacroDispatcher().RunReport(macro, [source]).Results[0];

        Assert.Contains(Chinese, PdfStructuredExport.ToPlainText(PdfDocument.Open(drawn.Data!.Value), [0]));
        Assert.Empty(drawn.MissingCharacters);
        Assert.Equal([new Rune(0x5929)], without.MissingCharacters);
    }

    // Outlines the engine can't read would leave an empty place on the page.
    [Fact]
    public void AFontWithOutlinesNobodyCanReadIsNotUsed()
    {
        Assert.True(PdfPlacedLetters.CanDraw(Font(false)));
        Assert.True(PdfPlacedLetters.CanDraw(Font(true)));
        Assert.False(PdfPlacedLetters.CanDraw(EpubEastAsianTextTests.Face("\u5929", cff: [1, 0, 4, 1])));
    }

    [Fact]
    public void AFaceTakenOutOfACollectionIsAFontOfItsOwn()
    {
        byte[] first = TrueTypeFontTests.BuildTestFont(format12: false), second = TrueTypeFontTests.BuildTestFont(format12: true);
        TrueTypeFontTests.RenameFace(second, "OtherTests");
        byte[] collection = TrueTypeFontTests.BuildCollection(first, second);

        Assert.Equal(0, TrueTypeCollection.FaceCount(first));
        Assert.Equal(2, TrueTypeCollection.FaceCount(collection));
        Assert.Equal("OtherTests", TrueTypeFont.Load(TrueTypeCollection.Face(collection, 1)!).PostScriptName);
        Assert.Null(TrueTypeCollection.Face(collection, 2));
        Assert.Null(TrueTypeCollection.Face(collection.AsSpan(0, collection.Length / 2), 1));
    }
}
