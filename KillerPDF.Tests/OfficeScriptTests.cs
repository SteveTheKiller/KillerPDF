using System.Globalization;
using System.Text;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>Word and Excel text in scripts the document's own font doesn't have. The conversion left such characters out
/// and still reported success.</summary>
public sealed class OfficeScriptTests
{
    // Whole sentences with their own punctuation, in a document whose font is a Latin one.
    public static TheoryData<string, string> Sentences => new()
    {
        { "Japanese", "「東京」、大阪。価格は１，２００円（税込）です！" },
        { "Chinese", "你好，世界。“价格”：１２３元；是吗？" },
        { "Korean", "안녕하세요, 세계! 가격은 1,200원입니다." },
        { "Lao", "ສະບາຍດີ ຊາວໂລກ" },
        { "Khmer", "សួស្តី ពិភពលោក" },
        { "Thai", "สวัสดี ชาวโลก ที่นี่" },
        { "Hindi", "नमस्ते दुनिया, हिन्दी" },
        { "Arabic", "مرحبا بالعالم 123" },
        { "Hebrew", "שלום עולם 123" },
        { "Greek and Russian", "Καλημέρα κόσμε. Привет, мир!" },
        { "Signs", "→ ✓ ★ ≤ ∑ €" },
    };

    [Theory]
    [MemberData(nameof(Sentences))]
    public void EveryCharacterOfASentenceIsInThePdf(string script, string sentence)
    {
        string word = PageText(DocxConverter.Convert(OfficeConversionTests.Docx($"<w:p><w:r><w:t>{sentence}</w:t></w:r></w:p>")));
        string excel = PageText(XlsxConverter.Convert(OfficeConversionTests.Xlsx(
            $"<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>{sentence}</t></is></c></row>", null, null,
            "<cols><col min=\"1\" max=\"1\" width=\"80\" customWidth=\"1\"/></cols>"), CultureInfo.InvariantCulture));

        Assert.True(Missing(sentence, word) is "" && Missing(sentence, excel) is "",
            $"{script}: Word lost \"{Missing(sentence, word)}\", Excel lost \"{Missing(sentence, excel)}\"");
    }

    // U+0378 is not a character, so no font has it. The others are, and the PDF has them.
    [Fact]
    public void ACharacterNoFontHasIsNamedAndTheRestIsKept()
    {
        List<Rune> word = [], excel = [];

        string page = PageText(DocxConverter.Convert(OfficeConversionTests.Docx("<w:p><w:r><w:t>Price\u0378 12\u0378</w:t></w:r></w:p>"), word));
        string sheet = PageText(XlsxConverter.Convert(OfficeConversionTests.Xlsx(
            "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Price\u0378 12</t></is></c></row>", null, null), CultureInfo.InvariantCulture, excel));

        Assert.Contains("Price 12", page);
        Assert.Contains("Price 12", sheet);
        Assert.Equal([new Rune(0x0378)], word);
        Assert.Equal([new Rune(0x0378)], excel);
    }

    // What only steers the text (joiners, direction and line break marks, picture selectors) has nothing to draw.
    [Fact]
    public void AnOrdinaryDocumentNamesNothing()
    {
        List<Rune> missing = [];
        string bullets = $"<w:numbering xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:abstractNum w:abstractNumId=\"0\"><w:lvl w:ilvl=\"0\">"
            + "<w:numFmt w:val=\"bullet\"/><w:lvlText w:val=\"\uF0B7\"/><w:rPr><w:rFonts w:ascii=\"Symbol\" w:hAnsi=\"Symbol\"/></w:rPr></w:lvl></w:abstractNum>"
            + "<w:num w:numId=\"1\"><w:abstractNumId w:val=\"0\"/></w:num></w:numbering>";

        DocxConverter.Convert(OfficeConversionTests.Docx(
            "<w:p><w:pPr><w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr></w:pPr><w:r><w:t>Milk \u201Cfresh\u201D \u2013 2 \u20AC</w:t></w:r></w:p>"
            + "<w:p><w:r><w:t>a\u200Bb\u200Cc\u200Dd\u200Ee\u200Ff\u2060g\uFEFFh\u2764\uFE0F\u061C\u202A\u202C\u2067\u2069</w:t></w:r></w:p>", bullets), missing);

        Assert.Empty(missing);
    }

    /// <summary>The characters of the sentence that aren't in the text, as often as they are missing.</summary>
    private static string Missing(string sentence, string text)
    {
        var left = text.EnumerateRunes().ToList();
        return string.Concat(sentence.EnumerateRunes().Where(rune => !Rune.IsWhiteSpace(rune) && !left.Remove(rune)));
    }

    private static string PageText(byte[] pdf) => new PdfPageContentReader(PdfDocument.Open(pdf)).Read(0).Text;
}
