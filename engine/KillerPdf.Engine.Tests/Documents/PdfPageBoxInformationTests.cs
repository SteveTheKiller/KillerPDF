using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

public sealed class PdfPageBoxInformationTests
{
    [Fact]
    public void ReadReturnsExplicitAndDefaultedPageBoundaries()
    {
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddPage(612, 792, ReadOnlyMemory<byte>.Empty).Build());
        (PdfIndirectReference pageReference, PdfDictionary page) = Page(source);
        PdfDictionary replacement = new(page.Append(
            new KeyValuePair<PdfName, PdfObject>(Name("CropBox"), Box(10, 20, 602, 772))).Append(
            new KeyValuePair<PdfName, PdfObject>(Name("BleedBox"), Box(5, 10, 607, 782))).Append(
            new KeyValuePair<PdfName, PdfObject>(Name("TrimBox"), Box(18, 28, 594, 764))));
        PdfDocument document = PdfDocument.Open(new PdfIncrementalUpdateBuilder(source)
            .ReplaceObject(pageReference.ObjectNumber, replacement).Build());

        PdfPageBoxInformation info = Assert.Single(PdfPageBoxInformation.Read(document));

        Assert.Equal(new PdfPageBoxBounds(0, 0, 612, 792), info.MediaBox);
        Assert.Equal(new PdfPageBoxBounds(10, 20, 602, 772), info.CropBox);
        Assert.Equal(new PdfPageBoxBounds(5, 10, 607, 782), info.BleedBox);
        Assert.Equal(new PdfPageBoxBounds(18, 28, 594, 764), info.TrimBox);
        Assert.Equal(info.CropBox, info.ArtBox);
        Assert.True(info.HasExplicitCropBox);
        Assert.True(info.HasExplicitBleedBox);
        Assert.True(info.HasExplicitTrimBox);
        Assert.False(info.HasExplicitArtBox);
        Assert.Equal(576, info.TrimBox.Width);
        Assert.Equal(736, info.TrimBox.Height);
    }

    [Fact]
    public void ReadRejectsDegenerateExplicitBoxes()
    {
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddBlankPage().Build());
        (PdfIndirectReference pageReference, PdfDictionary page) = Page(source);
        PdfDictionary replacement = new(page.Append(
            new KeyValuePair<PdfName, PdfObject>(Name("ArtBox"), Box(20, 20, 10, 30))));
        PdfDocument document = PdfDocument.Open(new PdfIncrementalUpdateBuilder(source)
            .ReplaceObject(pageReference.ObjectNumber, replacement).Build());

        Assert.Throws<InvalidOperationException>(() => PdfPageBoxInformation.Read(document));
    }

    [Fact]
    public void Read_CompatibilityRecoveryUsesLetterPageForMissingMediaBox()
    {
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddBlankPage(200, 300).Build());
        (PdfIndirectReference pageReference, PdfDictionary page) = Page(source);
        PdfDictionary replacement = new(page.Where(entry =>
            !entry.Key.Equals(Name("MediaBox"))));
        PdfDocument strict = PdfDocument.Open(new PdfIncrementalUpdateBuilder(source)
            .ReplaceObject(pageReference.ObjectNumber, replacement).Build());

        Assert.Throws<InvalidOperationException>(() => PdfPageBoxInformation.Read(strict));

        PdfPageBoxInformation pageInfo = Assert.Single(PdfPageBoxInformation.Read(
            PdfDocument.OpenWithCompatibilityRecovery(strict.Source)));

        Assert.Equal(new PdfPageBoxBounds(0, 0, 612, 792), pageInfo.MediaBox);
        Assert.Equal(pageInfo.MediaBox, pageInfo.CropBox);
    }

    [Fact]
    public void ReadingOnePageReadsThatPageAloneAndAgreesWithTheWholeDocument()
    {
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddBlankPage(200, 300).AddBlankPage(400, 500).AddBlankPage(600, 700).Build());
        (PdfIndirectReference firstReference, PdfDictionary first) = Page(source, 0);
        (PdfIndirectReference secondReference, PdfDictionary second) = Page(source, 1);
        byte[] edited = new PdfIncrementalUpdateBuilder(source)
            .ReplaceObject(firstReference.ObjectNumber, new PdfDictionary(first.Append(
                new KeyValuePair<PdfName, PdfObject>(Name("ArtBox"), Box(20, 20, 10, 30)))))
            .ReplaceObject(secondReference.ObjectNumber, new PdfDictionary(second.Append(
                new KeyValuePair<PdfName, PdfObject>(Name("CropBox"), Box(10, 20, 390, 480)))))
            .Build();
        PdfDocument document = PdfDocument.Open(edited);

        PdfPageBoxInformation middle = PdfPageBoxInformation.Read(document, 1);

        Assert.Equal(1, middle.PageIndex);
        Assert.Equal(new PdfPageBoxBounds(0, 0, 400, 500), middle.MediaBox);
        Assert.Equal(new PdfPageBoxBounds(10, 20, 390, 480), middle.CropBox);
        Assert.True(middle.HasExplicitCropBox);
        Assert.Equal(new PdfPageBoxBounds(0, 0, 600, 700), PdfPageBoxInformation.Read(document, 2).CropBox);
        // The first page's broken box belongs to that page alone.
        Assert.Throws<InvalidOperationException>(() => PdfPageBoxInformation.Read(document, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfPageBoxInformation.Read(document, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfPageBoxInformation.Read(document, -1));

        PdfDocument recovered = PdfDocument.OpenWithCompatibilityRecovery(edited);
        var whole = PdfPageBoxInformation.Read(recovered);
        for (int index = 0; index < whole.Count; index++)
            Assert.Equal(whole[index], PdfPageBoxInformation.Read(recovered, index));
    }

    private static (PdfIndirectReference Reference, PdfDictionary Dictionary) Page(
        PdfDocument document, int index)
    {
        PdfDictionary catalog = Assert.IsType<PdfDictionary>(document.Resolve(
            Assert.IsType<PdfIndirectReference>(document.Trailer[Name("Root")])));
        PdfDictionary pages = Assert.IsType<PdfDictionary>(document.Resolve(
            Assert.IsType<PdfIndirectReference>(catalog[Name("Pages")])));
        PdfIndirectReference pageReference = Assert.IsType<PdfIndirectReference>(
            Assert.IsType<PdfArray>(pages[Name("Kids")])[index]);
        return (pageReference, Assert.IsType<PdfDictionary>(document.Resolve(pageReference)));
    }

    private static PdfArray Box(long left, long bottom, long right, long top) =>
        new([new PdfInteger(left), new PdfInteger(bottom),
            new PdfInteger(right), new PdfInteger(top)]);

    private static (PdfIndirectReference Reference, PdfDictionary Dictionary) Page(
        PdfDocument document)
    {
        PdfIndirectReference catalogReference = Assert.IsType<PdfIndirectReference>(
            document.Trailer[Name("Root")]);
        PdfDictionary catalog = Assert.IsType<PdfDictionary>(
            document.Resolve(catalogReference));
        PdfIndirectReference pagesReference = Assert.IsType<PdfIndirectReference>(
            catalog[Name("Pages")]);
        PdfDictionary pages = Assert.IsType<PdfDictionary>(document.Resolve(pagesReference));
        PdfArray kids = Assert.IsType<PdfArray>(pages[Name("Kids")]);
        PdfIndirectReference pageReference = Assert.IsType<PdfIndirectReference>(
            Assert.Single(kids));
        return (pageReference,
            Assert.IsType<PdfDictionary>(document.Resolve(pageReference)));
    }

    private static PdfName Name(string value) =>
        new(System.Text.Encoding.ASCII.GetBytes(value));
}
