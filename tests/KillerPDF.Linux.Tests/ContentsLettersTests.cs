using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Linux.Tests;

/// <summary>What a table of contents prints in a script the engine's own font lacks, with the fonts this computer has.</summary>
public sealed class ContentsLettersTests
{
    // A Linux system may have no font for a script. Then the letters are named, never just printed as question marks.
    [Theory]
    [InlineData("第一章")]
    [InlineData("목차")]
    [InlineData("جدول المحتويات")]
    [InlineData("विषय सूची")]
    [InlineData("\U0001FBFA")]   // belongs to no character yet
    public void EveryLetterIsPrintedOrNamed(string title)
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark(title, 0).Build();
        var result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source),
            new PdfTableOfContentsWriteOptions { Title = "Contents", Letters = ContentsLetters.Layout() });

        string text = string.Concat(new PdfPageContentReader(PdfDocument.Open(result.Document)).Read(0).Letters.Select(letter => letter.Value));
        string missing = string.Concat(result.MissingCharacters);
        foreach (var letter in title.EnumerateRunes().Where(letter => letter.Value != ' '))
            Assert.True(text.Contains(letter.ToString()) != missing.Contains(letter.ToString()), $"U+{letter.Value:X}: \"{text}\", missing \"{missing}\"");
        Assert.Equal(missing.Length > 0, text.Contains('?'));
    }
}
