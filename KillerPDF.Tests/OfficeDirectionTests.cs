using System.Globalization;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>Hebrew and Arabic in Word and Excel files. The conversion drew them from left to right, so every word came out
/// backwards. The tests go by where the letters stand on the page.</summary>
public sealed class OfficeDirectionTests
{
    private const string Rtl = "<w:rPr><w:rtl/></w:rPr>";

    // In a paragraph of either direction, and in a cell. The checked letters are each in the text once, in typed order.
    [Theory]
    [InlineData("\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD", "\u05E9\u05E2")]   // hello world, in Hebrew
    [InlineData("\u0645\u0631\u062D\u0628\u0627 \u0628\u0627\u0644\u0639\u0627\u0644\u0645", "\u0631\u062D\u0639")]   // and in Arabic
    public void TheFirstLetterStandsFurthestRight(string text, string inOrder)
    {
        foreach (byte[] pdf in new[] { Word($"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>"), Word(Paragraph(text)), Excel(text) })
        {
            PdfPageContent page = Read(pdf);
            double[] places = [.. inOrder.Select(letter => X(page, letter))];
            Assert.Equal(places.OrderDescending(), places);
            Assert.Equal(text, Assert.Single(page.Lines).Text);   // and it is still found and copied as it was typed
        }
    }

    [Fact]
    public void ARightToLeftParagraphStartsAtTheRightMargin()
    {
        PdfPageContent page = Read(Word("<w:p><w:r><w:t>H</w:t></w:r></w:p>" + Paragraph("\u05E9") + Paragraph("\u05D0", "<w:jc w:val=\"right\"/>")
            + Paragraph("\u05D1", "<w:ind w:left=\"1440\"/>")));

        double margin = Letter(page, 'H').StartBaseLine.X;
        Assert.InRange(Letter(page, '\u05E9').EndBaseLine.X, 612 - margin - 1, 612 - margin + 1);
        // In such a paragraph Word's "right" and "left" mean the end and the start of the line.
        Assert.InRange(Letter(page, '\u05D0').StartBaseLine.X, margin - 1, margin + 1);
        Assert.InRange(Letter(page, '\u05D1').EndBaseLine.X, 612 - margin - 73, 612 - margin - 71);
    }

    [Fact]
    public void ANumberAndABracketKeepTheirPlaceInTheSentence()
    {
        PdfPageContent page = Read(Word(Paragraph("\u05E9 128 (\u05E2)")));

        Assert.True(X(page, '1') < X(page, '2') && X(page, '2') < X(page, '8'), "The number runs from left to right.");
        double[] places = [.. "\u05E98(\u05E2)".Select(letter => X(page, letter))];
        Assert.Equal(places.OrderDescending(), places);
    }

    [Fact]
    public void TheListNumberAndTheTabsCountFromTheRight()
    {
        PdfPageContent page = Read(Word(
            "<w:p><w:pPr><w:bidi/><w:tabs><w:tab w:val=\"left\" w:pos=\"2880\"/></w:tabs></w:pPr>"
            + $"<w:r>{Rtl}<w:t>\u05D0</w:t></w:r><w:r>{Rtl}<w:tab/></w:r><w:r>{Rtl}<w:t>\u05D1</w:t></w:r></w:p>"));

        Assert.InRange(Letter(page, '\u05D0').EndBaseLine.X, 539, 541);
        Assert.InRange(Letter(page, '\u05D1').EndBaseLine.X, 540 - 144 - 1, 540 - 144 + 1);
    }

    [Fact]
    public void ALongParagraphBreaksFromItsStart()
    {
        // One letter marks the first word and one the last; the words between them fill more than a line.
        string filler = string.Concat(Enumerable.Repeat("\u05D3\u05D4\u05D5\u05D6 ", 60));

        PdfPageContent page = Read(Word(Paragraph("\u05D0\u05D4 " + filler + "\u05D1\u05D4", "<w:jc w:val=\"both\"/>")));

        Assert.True(page.Lines.Count > 1);
        Assert.InRange(Letter(page, '\u05D0').EndBaseLine.X, 539, 541);
        Assert.True(Letter(page, '\u05D1').StartBaseLine.Y < Letter(page, '\u05D0').StartBaseLine.Y, "The last word is on a lower line.");
        // A line set to both edges reaches the left margin too.
        double top = Letter(page, '\u05D0').StartBaseLine.Y;
        Assert.InRange(page.Letters.Where(letter => letter.Value != " " && Math.Abs(letter.StartBaseLine.Y - top) < 1).Min(letter => letter.StartBaseLine.X), 71, 73);
    }

    // Word marks a run as right to left when it has one size and style for such scripts and another one for Latin.
    [Fact]
    public void ARightToLeftRunHasTheSizeAndStyleForItsScript()
    {
        PdfPageContent page = Read(Word("<w:p><w:pPr><w:bidi/></w:pPr><w:r><w:rPr><w:sz w:val=\"20\"/><w:szCs w:val=\"48\"/><w:rtl/></w:rPr><w:t>\u05E9</w:t></w:r>"
            + "<w:r><w:rPr><w:sz w:val=\"20\"/><w:szCs w:val=\"48\"/></w:rPr><w:t>a</w:t></w:r></w:p>"));

        Assert.Equal(24, Letter(page, '\u05E9').PointSize, 1);
        Assert.Equal(10, Letter(page, 'a').PointSize, 1);
    }

    [Fact]
    public void TheFirstColumnOfARightToLeftTableIsOnTheRight()
    {
        static string Cell(char text) => $"<w:tc><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:tc>";
        static string Table(string properties) => $"<w:tbl><w:tblPr>{properties}</w:tblPr><w:tblGrid><w:gridCol w:w=\"1440\"/><w:gridCol w:w=\"2880\"/></w:tblGrid>"
            + $"<w:tr>{Cell('a')}{Cell('b')}</w:tr></w:tbl>";

        PdfPageContent usual = Read(Word(Table(""))), turned = Read(Word(Table("<w:bidiVisual/>")));

        Assert.True(X(usual, 'a') < X(usual, 'b'));
        // The narrow first column ends at the right margin, and the wide second one is left of it.
        Assert.InRange(X(turned, 'a'), 540 - 72, 540 - 60);
        Assert.InRange(X(turned, 'b'), 540 - 216, 540 - 204);
    }

    [Fact]
    public void TheFirstColumnOfARightToLeftSheetIsOnTheRight()
    {
        static string Cell(string place, string text) => $"<c r=\"{place}\" t=\"inlineStr\"><is><t>{text}</t></is></c>";
        string row = $"<row r=\"1\">{Cell("A1", "a")}{Cell("B1", "b")}</row>";

        PdfPageContent page = Read(XlsxConverter.Convert(OfficeConversionTests.Xlsx(row, null, null,
            "<sheetViews><sheetView rightToLeft=\"1\" workbookViewId=\"0\"/></sheetViews>"), CultureInfo.InvariantCulture));

        Assert.True(X(page, 'a') > X(page, 'b'));
        Assert.True(X(page, 'a') > 306, "The sheet starts on the right side of the page.");
    }

    private static string Paragraph(string text, string properties = "") =>
        $"<w:p><w:pPr><w:bidi/>{properties}</w:pPr><w:r>{Rtl}<w:t xml:space=\"preserve\">{text}</w:t></w:r></w:p>";

    private static byte[] Word(string body) => DocxConverter.Convert(OfficeConversionTests.Docx(body));

    private static byte[] Excel(string text) => XlsxConverter.Convert(OfficeConversionTests.Xlsx(
        $"<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>{text}</t></is></c></row>", null, null,
        "<cols><col min=\"1\" max=\"1\" width=\"40\" customWidth=\"1\"/></cols>"), CultureInfo.InvariantCulture);

    private static PdfPageContent Read(byte[] pdf) => new PdfPageContentReader(PdfDocument.Open(pdf)).Read(0);

    private static PdfExtractedLetter Letter(PdfPageContent page, char value) =>
        Assert.Single(page.Letters, letter => letter.Value == value.ToString());

    private static double X(PdfPageContent page, char value) => Letter(page, value).StartBaseLine.X;
}
