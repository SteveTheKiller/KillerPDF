using KillerPDF.Services;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Formats.Epub;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>The installed fonts a book's chapter gets for the characters its own fonts don't have.</summary>
public sealed class BookFontsTests
{
    [Theory]
    [InlineData("Plain words, caf\u00E9.", "en", "")]
    [InlineData("\u5929\u5730\u3002", "zh", "Microsoft YaHei")]
    [InlineData("\u5929\u5730\u3002", "zh-Hant-TW", "Microsoft JhengHei")]
    [InlineData("\u5929\u5730\u3002", "ja-JP", "Yu Gothic UI")]
    [InlineData("\u5929\u5730\u3002", "ko", "Malgun Gothic")]
    [InlineData("\u5929\u5730 \u3042\u3044", "", "Yu Gothic UI")]          // no language, but the text has kana
    [InlineData("\u5929\u5730 \u3042\u3044", "zh-CN", "Microsoft YaHei")]   // a Japanese word in a Chinese book
    [InlineData("\u5929\u5730 \uD55C\uAE00", "zh-CN", "Microsoft YaHei, Malgun Gothic")]
    [InlineData("Fun \U0001F600 \U0001FAF6", "en", "Segoe UI Emoji")]
    [InlineData("\uD83D alone", "en", "")]                                  // half a character
    public void AChapterGetsTheFamiliesOfItsLanguage(string text, string language, string families) =>
        Assert.Equal(families, string.Join(", ", PdfEngineIntegration.EpubTextFamilies("Segoe UI")(text, language).Select(family => family.Name)));

    [Fact]
    public void AChapterInChineseWithEmojiIsLaidOutWhole()
    {
        var face = PdfEngineIntegration.LoadTextFont("Segoe UI", "A", bold: false, italic: false)!.Value;
        const string words = "\u7B2C\u4E00\u7AE0 \u5929\u5730\u7384\u9EC4\uFF0C\u5B87\u5B99\u6D2A\u8352\u3002 \U0001F600";
        var book = EpubDocument.Open(NativeDiagnosticsTests.Book($"<h1>{words}</h1><p>{words} <em>{words}</em></p>"));

        byte[] pdf = book.ConvertToPdf(NativePdfConversion.EpubOptions(face.Font, PdfEngineIntegration.EpubFontFaceResolver(face.Family),
            595, 842, 42, "Not shown", face.Family) with { DiagnosticReported = notice => Assert.Fail(notice.Message) });

        string text = string.Concat(new PdfPageContentReader(PdfDocument.Open(pdf)).Read(0).Letters.Select(letter => letter.Value));
        Assert.Equal(string.Concat(Enumerable.Repeat(words.Replace(" ", ""), 3)), text.Replace(" ", ""));
    }
}
