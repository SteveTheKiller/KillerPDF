using System.Buffers.Binary;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Formats.Epub;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Tests.Fonts;
using Xunit;
using static KillerPdf.Engine.Tests.Fonts.PdfCffGlyphReaderTests;
using static KillerPdf.Engine.Tests.Formats.Epub.EpubCompatibilityTests;

namespace KillerPdf.Engine.Tests.Formats.Epub;

// Chinese, Japanese and Korean letters and emoji stand side by side without joining, so a chapter with them is laid out.
// Every letter of the test faces is 6px wide at 10px, and a box for a missing one is 5px wide.
public sealed class EpubEastAsianTextTests
{
    [Theory]
    [InlineData("\u5929")]       // a Chinese character
    [InlineData("\U00020000")]   // one outside the first 65,536
    [InlineData("\u3042")]       // Hiragana
    [InlineData("\u30A2")]       // Katakana
    [InlineData("\uD55C")]       // Hangul
    [InlineData("\u3105")]       // Bopomofo
    [InlineData("\u3002")]       // the ideographic full stop
    [InlineData("\uFF21")]       // a wide letter
    [InlineData("\U0001F600")]   // an emoji
    [InlineData("\U0001F1E9")]   // one half of a flag
    public void ALetterOrPictureThatNeedsNoShapingIsDrawnAndKeptInThePdf(string character)
    {
        var font = Face("A" + character);
        var book = EpubDocument.Open(new Book { Chapters = { Chapter("<p>A" + character + "A</p>") } }.Build());

        var layout = book.CreateLayout(new EpubLayoutOptions(60, 40, font) { FontSize = 10, Margin = 2, IsolateChapterFailures = true });

        Assert.Empty(layout.ChapterDiagnostics);
        Assert.Empty(layout.ContentDiagnostics);
        Assert.Equal([2d, 8d, 14d], Assert.Single(layout.Pages).TextPlacements.Select(placement => placement.Left));
        var pdf = PdfDocument.Open(book.ConvertToPdf(new EpubPdfConversionOptions(font)));
        Assert.Equal("A" + character + "A", string.Concat(new PdfPageContentReader(pdf).Read(0).Letters.Select(letter => letter.Value)));
    }

    [Theory]
    [InlineData("\u200D")]       // the joiner inside a family
    [InlineData("\uFE0F")]       // "as a picture"
    [InlineData("\U000E0100")]   // a written form of a Chinese character
    [InlineData("\U0001F3FD")]   // a skin tone
    [InlineData("\u20E3")]       // the frame of a key
    [InlineData("\U000E0067")]   // a letter in the flag of England
    public void ASignThatOnlyChangesAnEmojiTakesNoRoom(string sign)
    {
        Assert.Equal(Lefts("<p>\U0001F600A</p>", "A\U0001F600"), Lefts("<p>\U0001F600" + sign + "A</p>", "A\U0001F600"));
    }

    [Fact]
    public void AnIdeographicSpaceIndentsByOneLetterSize()
    {
        Assert.Equal([12d], Lefts("<p>\u3000A</p>", "A"));
    }

    [Fact]
    public void AnEmojiTheUnicodeTablesDoNotKnowYetIsABoxAndCostsNoChapter()
    {
        var layout = Laid("<p>A\U0001FBFAA</p>", Face("A"));

        Assert.Equal([2d, 8d, 13d], Drawn(layout));
        Assert.Contains("U+1FBFA", Assert.Single(layout.ContentDiagnostics).Message);
    }

    // These have to be put together with the letter before them.
    [Theory]
    [InlineData("\u1100")]
    [InlineData("\u3099")]
    [InlineData("\u302A")]
    public void AMarkOrALoosePartOfASyllableStaysRefused(string mark)
    {
        var layout = EpubDocument.Open(new Book { Chapters = { Chapter("<p>A" + mark + "</p>") } }.Build()).CreateLayout(Options());

        Assert.Equal(EpubOmissionReason.UnsupportedScript, Assert.Single(layout.ChapterDiagnostics).Reason);
    }

    [Fact]
    public void WhatTheBooksFontsLackComesFromTheFirstFamilyTheHostNamesThatHasIt()
    {
        var latin = Face("A");
        var chinese = Face("\u5929");
        var chineseBold = Face("\u5929");
        var pictures = Face("\u5929\U0001F600");
        var asked = new List<(string Text, string Language)>();
        Func<EpubFontFaceRequest, EpubFontFaceResult?> faces = request => (request.Family?.Name, request.Style, request.Weight) switch
        {
            (null, EpubFontStyle.Normal, 400) => new(latin, 400, EpubFontMatch.Exact),
            ("Chinese", EpubFontStyle.Normal, 400) => new(chinese, 400, EpubFontMatch.Exact),
            ("Chinese", EpubFontStyle.Normal, _) => new(chineseBold, 700, EpubFontMatch.Exact),
            // One weight for all, as an emoji font has.
            ("Pictures", EpubFontStyle.Normal, 400) => new(pictures, 400, EpubFontMatch.Exact),
            _ => null
        };
        Func<string, string, IReadOnlyList<EpubFontFamily>> families = (text, language) =>
        {
            asked.Add((text, language));
            return [new EpubFontFamily("Not installed"), new EpubFontFamily("Chinese"), new EpubFontFamily("Pictures")];
        };
        var book = EpubDocument.Open(new Book { Chapters = { Chapter("<p>A\u5929<em>\u5929</em><b>\u5929\U0001F600</b></p>"), Chapter("<p>A</p>") } }.Build());

        var layout = book.CreateLayout(new EpubLayoutOptions(60, 40, latin)
        { FontSize = 10, Margin = 2, IsolateChapterFailures = true, FontFaceResolver = faces, TextFallbackFamilies = families });

        Assert.Empty(layout.ChapterDiagnostics);
        Assert.Empty(layout.ContentDiagnostics);
        // There is no slanted Chinese face, so the upright one stands in. The picture font has no bold one either.
        Assert.Equal([latin, chinese, chinese, chineseBold, pictures], layout.Pages[0].Clusters.OrderBy(item => item.Key).Select(item => item.Value.Font));
        // Asked only for the chapter that needs it, once, with all its words.
        Assert.Equal(("A\u5929\u5929\u5929\U0001F600", "en"), Assert.Single(asked));
        var pdf = PdfDocument.Open(book.ConvertToPdf(new EpubPdfConversionOptions(latin)
        { IsolateChapterFailures = true, FontFaceResolver = faces, TextFallbackFamilies = families }));
        Assert.Equal("A\u5929\u5929\u5929\U0001F600", string.Concat(new PdfPageContentReader(pdf).Read(0).Letters.Select(letter => letter.Value)));
    }

    // A color emoji font can have only pictures of its characters, which the page can't draw.
    [Fact]
    public void AFallbackFaceWithNothingToDrawIsPassedOver()
    {
        var latin = Face("A");
        var bitmaps = Face("\U0001F600", outlines: false);
        var layout = EpubDocument.Open(new Book { Chapters = { Chapter("<p>A\U0001F600</p>") } }.Build()).CreateLayout(new EpubLayoutOptions(60, 40, latin)
        {
            FontSize = 10, Margin = 2, IsolateChapterFailures = true, TextFallbackFamilies = (_, _) => [new EpubFontFamily("Color")],
            FontFaceResolver = request => request is { Family.Name: "Color", Style: EpubFontStyle.Normal } ? new(bitmaps, request.Weight, EpubFontMatch.Exact) : null
        });

        Assert.Empty(layout.ChapterDiagnostics);
        Assert.Equal(EpubOmissionReason.MissingGlyph, Assert.Single(layout.ContentDiagnostics).Reason);
        Assert.Equal([2d, 8d], Drawn(layout));
    }

    // Windows' Chinese, Japanese and Korean fonts have 13 to 21 MB each, and as much again in bold.
    [Fact]
    public void LargeFontsForSeveralLanguagesFitInOneBook()
    {
        string[] letters = ["\u5929", "\u3042", "\uD55C", "\u3105"];
        var latin = Face("A");
        var faces = letters.ToDictionary(letter => letter, letter => Face(letter, padding: 20 << 20));

        var layout = EpubDocument.Open(new Book { Chapters = { Chapter("<p>A" + string.Concat(letters) + "</p>") } }.Build()).CreateLayout(new EpubLayoutOptions(60, 40, latin)
        {
            FontSize = 10, Margin = 2, IsolateChapterFailures = true, TextFallbackFamilies = (_, _) => [.. letters.Select(letter => new EpubFontFamily(letter))],
            FontFaceResolver = request => request.Family is { } family ? new(faces[family.Name], request.Weight, EpubFontMatch.Exact) : null
        });

        Assert.Empty(layout.ContentDiagnostics);
        Assert.Equal([latin, .. letters.Select(letter => faces[letter])], layout.Pages[0].Clusters.OrderBy(item => item.Key).Select(item => item.Value.Font));
    }

    // Noto Sans CJK, the usual Chinese font on Linux, has PostScript outlines, and numbers its letters apart from its glyphs.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFaceWithPostScriptOutlinesIsDrawnAndKeptInThePdf(bool numbered)
    {
        byte[] square = [.. Numbers(0, 0), 21, .. Numbers(500), 6, .. Numbers(700), 7, .. Numbers(-500), 6, 14];
        var latin = Face("A");
        var chinese = Face("\u5929", cff: numbered ? BuildCid((42, [14]), (43, square)) : BuildNamed(("A", [14]), ("f", square)));
        Func<EpubFontFaceRequest, EpubFontFaceResult?> faces = request => request.Family is null ? null : new(chinese, request.Weight, EpubFontMatch.Exact);
        Func<string, string, IReadOnlyList<EpubFontFamily>> families = (_, _) => [new EpubFontFamily("Chinese")];
        var book = EpubDocument.Open(new Book { Css = "body { margin: 0 } p { margin: 0 }", Chapters = { Chapter("<p>\u5929</p>") } }.Build());

        var layout = book.CreateLayout(new EpubLayoutOptions(60, 40, latin)
        { FontSize = 20, Margin = 2, IsolateChapterFailures = true, FontFaceResolver = faces, TextFallbackFamilies = families });

        Assert.Empty(layout.ContentDiagnostics);
        Assert.Same(chinese, Assert.Single(layout.Pages[0].Clusters).Value.Font);
        Assert.InRange(layout.RenderPage(0).Pixels.ToArray().Chunk(4).Count(pixel => pixel[0] < .5), 100, 200);   // 10 by 14 pixels
        var pdf = PdfDocument.Open(book.ConvertToPdf(new EpubPdfConversionOptions(latin)
        { PageWidthPoints = 60, PageHeightPoints = 40, MarginPoints = 2, FontSizePoints = 20, FontFaceResolver = faces, TextFallbackFamilies = families }));
        Assert.Equal("\u5929", Assert.Single(new PdfPageContentReader(pdf).Read(0).Letters).Value);
        Assert.InRange(new PdfPageRenderer(pdf).Render(0, new PdfRenderOptions(60, 40)).Pixels.ToArray().Chunk(4).Count(pixel => pixel[0] < 128), 100, 200);
    }

    // Without a Chinese font a chapter can lack thousands of characters.
    [Fact]
    public void AChapterNamesOnlyTheFirstTwentyMissingCharacters()
    {
        string text = string.Concat(Enumerable.Range(0x4E00, 50).Select(char.ConvertFromUtf32));

        var notices = Laid("<p>" + text + "</p>", Face("A"), 400, 400).ContentDiagnostics;

        Assert.Equal(21, notices.Count);
        Assert.All(notices, notice => Assert.Equal(EpubOmissionReason.MissingGlyph, notice.Reason));
        Assert.Contains("U+4E13", notices[19].Message);
        Assert.Equal("No available font has a glyph for 30 more characters, so missing-glyph boxes are shown.", notices[20].Message);
    }

    // The number is how many letters fit on a line. "|" is where the line has to end.
    [Theory]
    [InlineData(3, "\u5929\u5730\u7384|\u9EC4")]
    [InlineData(3, "\u5929\u5730|\u7384\u3002")]                 // a full stop never starts a line
    [InlineData(3, "\u5929\u5730|\u7384\uFF01\uFF1F")]           // nor do two signs in a row
    [InlineData(3, "\u5929\u5730|\u300C\u7384\u300D")]           // an opening bracket never ends one
    [InlineData(3, "\u30B7\u30B9|\u30E0\u30FC")]                 // the long vowel sign stays with its letter
    [InlineData(3, "\u304D\u308A|\u3057\u3083")]                 // as a small letter does
    [InlineData(5, "AA A\u5929|\u5730\u7384")]                   // a line can end between Latin and Chinese letters
    [InlineData(3, "\u5929\u5730|AAA")]                          // but not inside the Latin word
    [InlineData(3, "\u5929\u5730|\u7384\u2060\u9EC4")]           // the joiner of words
    [InlineData(5, "AA \U0001F600\U0001F600|\U0001F600\U0001F600")]
    [InlineData(3, "A|\U0001F468\u200D\U0001F469\u200D\U0001F467")]                                 // a family
    [InlineData(3, "\U0001F1E9\U0001F1EA|\U0001F1EB\U0001F1F7")]                                    // two flags
    [InlineData(3, "AA|\U0001F1E9\U0001F1EA")]
    [InlineData(3, "\u5929\U0001F44D\U0001F3FD|\U0001F44D\U0001F3FD\u3002")]                        // a skin tone and a full stop
    public void ALineEndsWhereTheScriptAllowsIt(int letters, string text)
    {
        string plain = text.Replace("|", "");
        var page = Assert.Single(Laid("<p>" + plain + "</p>", Face("A" + plain), 4 + 6 * letters, 60).Pages);

        // Each placement is a whole character, so the lines are read back from where they stand.
        var lines = page.TextPlacements.OrderBy(placement => placement.Start).GroupBy(placement => placement.Top)
            .Select(line => string.Concat(line.Select(placement => page.Text.Substring(placement.Start, placement.Length))).Trim());
        Assert.Equal(text, string.Join("|", lines));
    }

    [Fact]
    public void AColumnOfChineseIsAsNarrowAsOneLetter()
    {
        const string eight = "\u5929\u5730\u7384\u9EC4\u5929\u5730\u7384\u9EC4";
        var layout = Laid("<table><tr><td>" + eight + "</td><td>" + eight + "</td></tr></table>", Face(eight), 64, 80);

        var page = Assert.Single(layout.Pages);
        Assert.Equal(16, page.TextPlacements.Count);
        Assert.True(page.TextPlacements.Max(placement => placement.Left + placement.Width) <= 62);
        Assert.Equal(2, page.TextPlacements.Where(placement => placement.Start is 0 or 9).Select(placement => placement.Left).Distinct().Count());
        // Both columns wrap at the same number of letters.
        Assert.Equal(page.TextPlacements.Count(placement => placement.Start < 8 && placement.Top == page.TextPlacements[0].Top),
            page.TextPlacements.Count(placement => placement.Start > 8 && placement.Top == page.TextPlacements[0].Top));
    }

    // Pages are laid out again one at a time when somebody turns to them. The fonts and line ends have to be the same then.
    [Fact]
    public void APageLaidOutAgainIsTheSame()
    {
        const string sentence = "\u5929\u5730\u7384\u9EC4\uFF0CA\U0001F468\u200D\U0001F469 AA\u300C\u5B87\u5B99\u300D\u6D2A\u8352\u3002\U0001F1E9\U0001F1EA\U0001F1EB\U0001F1F7";
        var latin = Face("A");
        var chinese = Face("\u5929\u5730\u7384\u9EC4\uFF0C\u5B87\u5B99\u300C\u300D\u6D2A\u8352\u3002");
        var pictures = Face("\U0001F468\U0001F469\U0001F1E9\U0001F1EA\U0001F1EB\U0001F1F7");
        // One paragraph over several pages, then many short ones.
        string body = "<p>" + string.Concat(Enumerable.Repeat(sentence, 400)) + "</p>" + string.Concat(Enumerable.Repeat("<p>" + sentence + "</p>", 200));
        var book = new Book();
        for (int chapter = 0; chapter < 5; chapter++) book.Chapters.Add(Chapter(body));
        var options = new EpubLayoutOptions(200, 200, latin)
        {
            FontSize = 10, Margin = 2, IsolateChapterFailures = true,
            TextFallbackFamilies = (_, _) => [new EpubFontFamily("Chinese"), new EpubFontFamily("Pictures")],
            FontFaceResolver = request => request.Family?.Name switch
            {
                "Chinese" => new(chinese, 400, EpubFontMatch.Exact),
                "Pictures" => new(pictures, 400, EpubFontMatch.Exact),
                _ => null
            }
        };
        static string Look(EpubLayoutPage page) => page.Text + string.Join("|", page.TextPlacements.Select(placement =>
            $"{placement.Start},{placement.Length},{placement.Left},{placement.Top},{page.Clusters[placement.Start].Font.GlyphCount}{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(page.Clusters[placement.Start].Font)}"));
        var first = new Dictionary<int, string>();

        var layout = EpubDocument.Open(book.Build()).CreateLayout(options, (page, index) => first.Add(index, Look(page)), CancellationToken.None);

        Assert.Empty(layout.ChapterDiagnostics);
        Assert.Empty(layout.ContentDiagnostics);
        Assert.True(layout.Pages.Count > 50);
        foreach (int index in Enumerable.Range(0, layout.Pages.Count).Reverse()) Assert.Equal(first[index], Look(layout.Pages[index]));
    }

    private static EpubLayoutDocument Laid(string body, TrueTypeFont font, double width = 60, double height = 40)
    {
        var layout = EpubDocument.Open(new Book { Chapters = { Chapter(body) } }.Build())
            .CreateLayout(new EpubLayoutOptions(width, height, font) { FontSize = 10, Margin = 2, IsolateChapterFailures = true });
        Assert.Empty(layout.ChapterDiagnostics);
        return layout;
    }

    private static double[] Drawn(EpubLayoutDocument layout) => [.. Assert.Single(layout.Pages).TextPlacements
        .Where(placement => placement.Width > 0 && layout.Pages[0].Text[placement.Start] != '\u3000').Select(placement => placement.Left)];

    private static double[] Lefts(string body, string characters)
    {
        var layout = Laid(body, Face(characters));
        Assert.Empty(layout.ContentDiagnostics);
        return Drawn(layout);
    }

    // A face whose characters all have the same square, with a space of the same width.
    internal static TrueTypeFont Face(string characters, bool outlines = true, byte[]? cff = null, int padding = 0)
    {
        int[] scalars = [.. characters.EnumerateRunes().Select(rune => rune.Value).Append(' ').Distinct().Order()];
        byte[] cmap = new byte[28 + 12 * scalars.Length];
        void U16(int offset, int value) => BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(offset), (ushort)value);
        void U32(int offset, int value) => BinaryPrimitives.WriteInt32BigEndian(cmap.AsSpan(offset), value);
        U16(2, 1); U16(4, 3); U16(6, 10); U32(8, 12);
        U16(12, 12); U32(16, 16 + 12 * scalars.Length); U32(24, scalars.Length);
        for (int at = 0; at < scalars.Length; at++)
        {
            U32(28 + 12 * at, scalars[at]);
            U32(32 + 12 * at, scalars[at]);
            U32(36 + 12 * at, scalars[at] == ' ' ? 1 : 2);
        }
        byte[] font = TrueTypeFontTests.BuildTestFont(true, includeOutlines: outlines && cff is null, cffOutlines: cff is not null, includeCompound: true, cmap: cmap, cff: cff);
        Array.Resize(ref font, font.Length + padding);
        return TrueTypeFont.Load(font);
    }
}
