using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Syntax;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

public sealed class PdfTableOfContentsWriterTests
{
    // The dots fill the line, so the page numbers stand one below the other at the right margin.
    [Theory]
    [InlineData("Introduction")]
    [InlineData("ill")]
    [InlineData("WWWWWWWW MMMMMM")]
    [InlineData("Глава первая")]
    [InlineData("שלום")]
    public void ThePageNumberStandsAtTheRightMargin(string title)
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark(title, 0).Build();

        byte[] written = PdfTableOfContentsWriter.Write(PdfDocument.Open(source), new PdfTableOfContentsWriteOptions()).Document;

        PdfPageContent page = new PdfPageContentReader(PdfDocument.Open(written)).Read(0);
        double end = page.Letters.Last(letter => letter.Value == "2").BoundingBox.Right;
        Assert.InRange(end, page.Width - 54 - 5, page.Width - 54 + 0.5);
    }

    [Fact]
    public void WriteInsertsStyledPaginatedContentsWithShiftedLinks()
    {
        PdfDocument source = PdfDocument.Open(new PdfDocumentBuilder()
            .AddBlankPage().AddBlankPage().AddBlankPage()
            .AddPageLabelRange(0, PdfPageLabelStyle.LowerRoman)
            .AddPageLabelRange(2, PdfPageLabelStyle.Decimal, "A-", 3)
            .AddBookmark("Chapter", 0, options: new PdfBookmarkOptions
            {
                Style = PdfBookmarkStyle.Bold,
                Color = new PdfRgbColor(0.2, 0.3, 0.4),
                Destination = PdfDestination.FitWidth(700)
            })
            .AddBookmark("Section", 2, level: 1)
            .AddBookmark("Next", 1)
            .Build());

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(source,
            new PdfTableOfContentsWriteOptions
            {
                Title = "Contents",
                PageWidth = 300,
                PageHeight = 150,
                TopMargin = 20,
                BottomMargin = 20,
                LeftMargin = 20,
                RightMargin = 20,
                TitleFontSize = 14,
                TitleGap = 15,
                EntryFontSize = 10,
                RowHeight = 35,
                IndentWidth = 12
            });
        PdfDocument output = PdfDocument.Open(result.Document);

        Assert.Equal(2, result.InsertedPageCount);
        Assert.Equal(3, result.EntryCount);
        Assert.Equal(5, new PdfIncrementalPageEditor(output).PageCount);
        string text = PdfStructuredExport.ToPlainText(output, [0, 1]);
        Assert.Contains("Contents", text);
        Assert.Contains("Chapter", text);
        Assert.Contains("A-3", text);
        Assert.Equal([2, 4], PdfLinkReader.ReadPage(output, 0)
            .Select(link => link.DestinationPageIndex));
        Assert.Equal(3, Assert.Single(PdfLinkReader.ReadPage(output, 1))
            .DestinationPageIndex);
        Assert.All(PdfLinkReader.ReadPage(output, 0), link =>
            Assert.False(string.IsNullOrWhiteSpace(link.Description)));
    }

    // A document without page labels is counted again from the new first page. One with labels keeps them.
    [Theory]
    [InlineData(false, 1, new[] { "2", "4" })]
    [InlineData(false, 2, new[] { "3", "5" })]
    [InlineData(true, 1, new[] { "i", "A-3" })]
    public void PrintedNumbersAreTheOnesTheReaderSeesAfterwards(bool labeled, int contentsPages, string[] expected)
    {
        var builder = new PdfDocumentBuilder().AddBlankPage().AddBlankPage().AddBlankPage();
        if (labeled)
            builder.AddPageLabelRange(0, PdfPageLabelStyle.LowerRoman)
                .AddPageLabelRange(2, PdfPageLabelStyle.Decimal, "A-", 3);
        PdfDocument source = PdfDocument.Open(builder
            .AddBookmark("Chapter", 0).AddBookmark("Section", 2).Build());

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(source,
            new PdfTableOfContentsWriteOptions { RowHeight = contentsPages == 1 ? 16 : 400 });
        PdfDocument output = PdfDocument.Open(result.Document);

        Assert.Equal(contentsPages, result.InsertedPageCount);
        int[] pages = [.. Enumerable.Range(0, contentsPages)];
        string[] printed = [.. System.Text.RegularExpressions.Regex.Matches(
            PdfStructuredExport.ToPlainText(output, pages), @"\.{3,} (\S+)").Select(match => match.Groups[1].Value)];
        Assert.Equal(expected, printed);
        IReadOnlyList<string> labels = PdfPageLabelReader.Read(output);
        Assert.Equal(expected, pages.SelectMany(page => PdfLinkReader.ReadPage(output, page))
            .Select(link => labels[link.DestinationPageIndex!.Value]));
    }

    [Fact]
    public void ContentsPagesTakeTheDocumentsOwnPageSize()
    {
        // #512: an A4, A6 or 210 x 240 mm document got Letter contents pages.
        static PdfPageInformation FirstPage(PdfTableOfContentsWriteResult result) =>
            PdfPageInformation.Read(PdfDocument.Open(result.Document))[0];

        PdfTableOfContentsWriteResult a4 = PdfTableOfContentsWriter.Write(PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(595.28, 841.89).AddBlankPage(595.28, 841.89).Build()));
        Assert.Equal(595.28, FirstPage(a4).Width, 2);
        Assert.Equal(841.89, FirstPage(a4).Height, 2);

        // A landscape-displayed page (portrait media, /Rotate 90) gets an upright landscape contents page.
        PdfTableOfContentsWriteResult rotated = PdfTableOfContentsWriter.Write(PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(298, 420).SetPageRotation(0, 90).Build()));
        Assert.Equal(420, FirstPage(rotated).Width, 2);
        Assert.Equal(298, FirstPage(rotated).Height, 2);
        Assert.Equal(0, FirstPage(rotated).Rotation);

        // An explicit size still wins.
        PdfTableOfContentsWriteResult explicitSize = PdfTableOfContentsWriter.Write(PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(595.28, 841.89).Build()),
            new PdfTableOfContentsWriteOptions { PageWidth = 612, PageHeight = 792 });
        Assert.Equal(612, FirstPage(explicitSize).Width, 2);
        Assert.Equal(792, FirstPage(explicitSize).Height, 2);

        // A page too small for the margins and one row falls back to Letter instead of failing.
        PdfTableOfContentsWriteResult card = PdfTableOfContentsWriter.Write(PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(252, 144).Build()));
        Assert.Equal(612, FirstPage(card).Width, 2);
        Assert.Equal(792, FirstPage(card).Height, 2);
    }

    [Fact]
    public void WriteCreatesAnEmptyContentsPageAndRejectsImpossibleLayout()
    {
        PdfDocument source = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage().Build());

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(source);

        Assert.Equal(1, result.InsertedPageCount);
        Assert.Equal(0, result.EntryCount);
        Assert.Equal(2, new PdfIncrementalPageEditor(
            PdfDocument.Open(result.Document)).PageCount);
        Assert.Throws<ArgumentException>(() => PdfTableOfContentsWriter.Write(source,
            new PdfTableOfContentsWriteOptions
            {
                PageHeight = 100,
                TopMargin = 40,
                BottomMargin = 40,
                TitleFontSize = 18,
                TitleGap = 22
            }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATabOrWideSpaceInABookmarkPrintsAsASpace(bool tagged)
    {
        const string title = "1\tFirst\u2003part";
        byte[] source = tagged ? Tagged(Tagging.Ua1, title)
            : new PdfDocumentBuilder().AddBlankPage().AddBookmark(title, 0).Build();

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source));

        Assert.Contains("1 First part", PdfStructuredExport.ToPlainText(PdfDocument.Open(result.Document), [0]));
    }

    // Every letter outside Latin-1 used to print as a question mark.
    [Theory]
    [InlineData("Вступление", "Содержание")]
    [InlineData("Příloha", "Obsah")]
    [InlineData("Εισαγωγή", "Περιεχόμενα")]
    [InlineData("\u05de\u05d1\u05d5\u05d0", "\u05ea\u05d5\u05db\u05df")]
    public void AnUntaggedDocumentPrintsTitlesInOtherAlphabets(string bookmark, string heading)
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark(bookmark, 0).AddBookmark("Plain", 0).Build();

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source),
            new PdfTableOfContentsWriteOptions { Title = heading });

        PdfDocument output = PdfDocument.Open(result.Document);
        string text = PdfStructuredExport.ToPlainText(output, [0]);
        Assert.Contains(heading, text);
        Assert.Contains(bookmark, text);
        Assert.Contains("Plain", text);
        Assert.DoesNotContain("?", text);
        Assert.Equal(2, PdfLinkReader.ReadPage(output, 0).Count);
    }

    public enum Tagging { Ua1, Ua2, WithoutDocumentElement }

    // A tagged document used to be refused, because its new pages had no place in the structure.
    [Theory]
    [InlineData(Tagging.Ua1, 16, 1)]
    [InlineData(Tagging.Ua1, 400, 3)]
    [InlineData(Tagging.Ua2, 16, 1)]
    [InlineData(Tagging.WithoutDocumentElement, 16, 1)]
    public void ATaggedDocumentKeepsItsPdfUaChecksAndReadsItsContentsFirst(Tagging tagging, double rowHeight, int contentsPages)
    {
        byte[] source = Tagged(tagging);
        Assert.Empty(PdfUaValidator.Validate(PdfDocument.Open(source)).Failures);

        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source),
            new PdfTableOfContentsWriteOptions { Title = "Contents", RowHeight = rowHeight });

        PdfDocument output = PdfDocument.Open(result.Document);
        Assert.Equal(contentsPages, result.InsertedPageCount);
        Assert.Empty(PdfUaValidator.Validate(output).Failures);
        int[] pages = [.. Enumerable.Range(0, contentsPages)];
        Assert.Equal([contentsPages, contentsPages + 1, contentsPages + 1], pages
            .SelectMany(page => PdfLinkReader.ReadPage(output, page)).Select(link => link.DestinationPageIndex!.Value));
        Assert.Contains("Første", PdfStructuredExport.ToPlainText(output, pages));

        var catalog = (PdfDictionary)output.Resolve((PdfIndirectReference)output.Trailer[Name("Root")]);
        PdfObject root = catalog[Name("StructTreeRoot")];
        PdfObject top = tagging == Tagging.WithoutDocumentElement ? root : Kids(output, root)[0];
        PdfObject[] kids = Kids(output, top);
        Assert.Equal(["TOC", "H1", "P", "P"], kids.Select(kid => Type(output, kid)));
        PdfObject[] contents = Kids(output, kids[0]);
        Assert.Equal(["Caption", "TOCI", "TOC", "TOCI"], contents.Select(kid => Type(output, kid)));
        Assert.Equal(["TOCI"], Kids(output, contents[2]).Select(kid => Type(output, kid)));
        PdfObject reference = Assert.Single(Kids(output, contents[1]));
        Assert.Equal("Reference", Type(output, reference));
        Assert.Equal("Link", Type(output, Assert.Single(Kids(output, reference))));
    }

    // The structure called an added link an ordinary annotation, which PDF/UA refuses.
    [Theory]
    [InlineData(Tagging.Ua1)]
    [InlineData(Tagging.Ua2)]
    public void ALinkAddedToATaggedDocumentKeepsItsPdfUaChecks(Tagging tagging)
    {
        PdfDocument source = PdfDocument.Open(Tagged(tagging));

        byte[] output = new KillerPdf.Engine.Editing.PdfIncrementalAnnotationEditor(source)
            .AddPageLink(0, 60, 600, 100, 20, 1, contents: "Go to the second page").Build();

        Assert.Empty(PdfUaValidator.Validate(PdfDocument.Open(output)).Failures);
    }

    [Fact]
    public void ATitleTheContentsFontCannotDrawIsStillReadAloud()
    {
        PdfTableOfContentsWriteResult result = PdfTableOfContentsWriter.Write(
            PdfDocument.Open(Tagged(Tagging.Ua1, "\u4f60\u597d")));

        PdfDocument output = PdfDocument.Open(result.Document);
        Assert.Empty(PdfUaValidator.Validate(output).Failures);
        Assert.Contains("\u4f60\u597d", PdfLinkReader.ReadPage(output, 0)[0].Description);
        Assert.Equal("\u4f60\u597d 2", ReadAloud(output));
    }

    /// <summary>The words the structure gives a screen reader for the first entry.</summary>
    internal static string ReadAloud(PdfDocument output)
    {
        var catalog = (PdfDictionary)output.Resolve((PdfIndirectReference)output.Trailer[Name("Root")]);
        PdfObject contents = Kids(output, Kids(output, catalog[Name("StructTreeRoot")])[0])[0];
        PdfObject link = Kids(output, Kids(output, Kids(output, contents)[1])[0])[0];
        var text = (PdfString)((PdfDictionary)Resolve(output, link))[Name("ActualText")];
        return PdfUnicodeEncoding.DecodeTextString(text.Bytes.Span, "ActualText");
    }

    internal static byte[] Tagged(Tagging tagging, string firstTitle = "Første")
    {
        TrueTypeFont font = PdfStandardFontSubstitutes.Find("Helvetica");
        PdfContentStreamBuilder Page(PdfStructureType type, string text, string? second) 
        {
            var content = new PdfContentStreamBuilder().BeginMarkedContent(type, 0)
                .BeginText().SetFont(font, 14).MoveText(60, 700).ShowUnicodeText(text).EndText().EndMarkedContent();
            return second is null ? content : content.BeginMarkedContent(PdfStructureType.Paragraph, 1)
                .BeginText().SetFont(font, 11).MoveText(60, 660).ShowUnicodeText(second).EndText().EndMarkedContent();
        }
        bool ua2 = tagging == Tagging.Ua2;
        PdfDocumentBuilder builder = new PdfDocumentBuilder(ua2 ? PdfVersion.Pdf20 : PdfVersion.Pdf17)
            .SetMetadata(new PdfDocumentMetadata { Language = "en-US", Title = "Report" })
            .SetViewerPreferences(new PdfViewerPreferences { DisplayDocumentTitle = true })
            .AddPage(612, 792, Page(PdfStructureType.Heading1, "Report", "First page."))
            .AddPage(612, 792, Page(PdfStructureType.Paragraph, "Second page.", null))
            .AddBookmark(firstTitle, 0).AddBookmark("Section", 1, level: 1).AddBookmark("Last", 1);
        if (ua2) builder.EnablePdfUa2Conformance();
        int level = 0;
        if (tagging != Tagging.WithoutDocumentElement)
        {
            builder.AddStructureContainer(PdfStructureType.Document);
            level = 1;
        }
        byte[] pdf = builder.AddStructureElement(PdfStructureType.Heading1, 0, 0, level)
            .AddStructureElement(PdfStructureType.Paragraph, 0, 1, level)
            .AddStructureElement(PdfStructureType.Paragraph, 1, 0, level).Build();
        return ua2 ? pdf : DeclarePdfUa1(pdf);
    }

    private static byte[] DeclarePdfUa1(byte[] pdf)
    {
        PdfDocument document = PdfDocument.Open(pdf);
        var reference = (PdfIndirectReference)document.Trailer[Name("Root")];
        var catalog = ((PdfDictionary)document.Resolve(reference)).ToDictionary(item => item.Key, item => item.Value);
        var update = new PdfIncrementalUpdateBuilder(document);
        byte[] data = System.Text.Encoding.UTF8.GetBytes("<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>"
            + "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
            + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\">"
            + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title><pdfuaid:part>1</pdfuaid:part>"
            + "</rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>");
        catalog[Name("Metadata")] = update.AddObject(new PdfStream(new PdfDictionary([
            new(Name("Type"), Name("Metadata")), new(Name("Subtype"), Name("XML")),
            new(Name("Length"), new PdfInteger(data.Length))]), data));
        update.ReplaceObject(reference.ObjectNumber, new PdfDictionary(catalog));
        return update.Build();
    }

    private static PdfObject Resolve(PdfDocument document, PdfObject value) =>
        value is PdfIndirectReference reference ? document.Resolve(reference) : value;

    private static PdfObject[] Kids(PdfDocument document, PdfObject element)
    {
        PdfObject kids = ((PdfDictionary)Resolve(document, element))[Name("K")];
        return Resolve(document, kids) is PdfArray array ? [.. array] : [kids];
    }

    private static string Type(PdfDocument document, PdfObject element) =>
        ((PdfName)((PdfDictionary)Resolve(document, element))[Name("S")]).ValueAsLatin1();

    private static PdfName Name(string value) => new(System.Text.Encoding.ASCII.GetBytes(value));
}
