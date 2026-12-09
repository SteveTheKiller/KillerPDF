using System.IO;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Writing;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// A render session sizes a page when it is drawn, not every page when the document opens, so each
// page has to come out the same size it always did.
public sealed class RenderSessionPageSizeTests
{
    [Fact]
    public void EachPageIsSizedByItsOwnCropTurnAndUnit()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            File.WriteAllBytes(path, Document());
            var document = PdfPageRenderSession.OpenDocument(path, null);
            using var session = PdfPageRenderSession.OpenEngineFirst(path, 1000, 1000, null);
            var pages = PdfPageRenderSession.SizedPages(document);

            Assert.Equal(4, session.PageCount);
            Assert.Equal(4, pages.Count);
            // An inset crop box.
            Assert.Equal((10d, 20d, 180d, 260d, 0), Shape(pages[2]));
            // A quarter turn and a two-point unit keep the media box as it is.
            Assert.Equal((0d, 0d, 400d, 500d, 90), Shape(pages[1]));
            Assert.Equal(2d, pages[1].UserUnit);
            Assert.Equal((1000, 800), session.FittedDimensions(1, 1000, 1000));
            // A crop box that misses the media box entirely is shown alone.
            Assert.Equal((400d, 400d, 100d, 100d, 0), Shape(pages[3]));
            Assert.Equal((0d, 0d, 300d, 300d, 0), Shape(pages[0]));
            Assert.Equal((692, 1000), session.FittedDimensions(2, 1000, 1000));
            Assert.Throws<ArgumentOutOfRangeException>(() => pages[4]);
            Assert.Equal([0d, 0d, 10d, 400d], pages.Select(page => page.Left));
        }
        finally { PdfPageRenderSession.ForgetDocument(path); File.Delete(path); }
    }

    private static (double Left, double Bottom, double Width, double Height, int Rotation) Shape(PdfPageInformation page)
        => (page.Left, page.Bottom, page.Width, page.Height, page.Rotation);

    private static byte[] Document()
    {
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddBlankPage(300, 300).AddBlankPage(400, 500).AddBlankPage(200, 300).AddBlankPage(300, 300).Build());
        var update = new PdfIncrementalUpdateBuilder(source);
        Replace(source, update, 1, ("Rotate", new PdfInteger(90)), ("UserUnit", new PdfInteger(2)));
        Replace(source, update, 2, ("CropBox", Box(10, 20, 190, 280)));
        Replace(source, update, 3, ("CropBox", Box(400, 400, 500, 500)));
        return update.Build();
    }

    private static void Replace(PdfDocument document, PdfIncrementalUpdateBuilder update, int index,
        params (string Key, PdfObject Value)[] entries)
    {
        PdfDictionary catalog = (PdfDictionary)document.Resolve((PdfIndirectReference)document.Trailer[Name("Root")]);
        PdfDictionary tree = (PdfDictionary)document.Resolve((PdfIndirectReference)catalog[Name("Pages")]);
        var reference = (PdfIndirectReference)((PdfArray)tree[Name("Kids")])[index];
        var page = (PdfDictionary)document.Resolve(reference);
        update.ReplaceObject(reference.ObjectNumber, new PdfDictionary(page.Concat(
            entries.Select(entry => new KeyValuePair<PdfName, PdfObject>(Name(entry.Key), entry.Value)))));
    }

    private static PdfArray Box(long left, long bottom, long right, long top) =>
        new([new PdfInteger(left), new PdfInteger(bottom), new PdfInteger(right), new PdfInteger(top)]);

    private static PdfName Name(string value) => new(System.Text.Encoding.ASCII.GetBytes(value));
}
