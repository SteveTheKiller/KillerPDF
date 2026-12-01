using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

public sealed class PdfPageLabelReaderTests
{
    [Fact]
    public void ReadResolvesRangesPrefixesAndDefaultLabels()
    {
        var builder = new PdfDocumentBuilder();
        for (int index = 0; index < 8; index++) builder.AddBlankPage();
        PdfDocument document = PdfDocument.Open(builder
            .AddPageLabelRange(2, PdfPageLabelStyle.LowerRoman, "Intro ", 3)
            .AddPageLabelRange(5, PdfPageLabelStyle.UpperLetters, "A-", 25)
            .Build());

        Assert.Equal(["1", "2", "Intro iii", "Intro iv", "Intro v", "A-Y", "A-Z", "A-AA"],
            PdfPageLabelReader.Read(document));
    }

    [Fact]
    public void ReadUsesDecimalLabelsWhenNumberTreeIsAbsent()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage().AddBlankPage().Build());

        Assert.Equal(["1", "2"], PdfPageLabelReader.Read(document));
    }

    // ISO 32000-1 12.4.2: /S and /P are both optional; a range with neither has empty labels.
    [Fact]
    public void ReadGivesEmptyLabelsToARangeWithNeitherStyleNorPrefix()
    {
        PdfDocument document = PdfDocument.Open(LabelledFourPages());

        Assert.Equal(["i", "", "", "2"], PdfPageLabelReader.Read(document));
    }

    private static byte[] LabelledFourPages() => RawPdfFixtures.RawPdf(
        "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /r >> 1 << >> 3 << /S /D /St 2 >>] >> >>",
        "<< /Type /Pages /Count 4 /Kids [3 0 R 4 0 R 5 0 R 6 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>");
}
