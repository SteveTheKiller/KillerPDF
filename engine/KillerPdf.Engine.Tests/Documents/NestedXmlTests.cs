using System.IO.Compression;
using System.Text;
using System.Xml;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Formats.Epub;
using KillerPdf.Engine.Tests.Formats.Epub;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

/// <summary>XML from a file that nests without end is refused at once. Building a tree of it takes time that grows with the
/// square of the depth, so a file of a few kilobytes could hold the app for minutes.</summary>
public sealed class NestedXmlTests
{
    private const int Depth = 100_000;
    private static string Nested(string inside = "") =>
        string.Concat(Enumerable.Repeat("<b>", Depth)) + inside + string.Concat(Enumerable.Repeat("</b>", Depth));

    [Fact]
    public void AnEpubPackageIsRefused() => Soon(() =>
    {
        byte[] book = Replaced(new EpubCompatibilityTests.Book { Chapters = { EpubCompatibilityTests.Chapter("<p>One</p>") } }.Build(),
            "OEBPS/content.opf", "<dc:title>Compat</dc:title>", "<dc:title>" + Nested() + "</dc:title>");
        Assert.ThrowsAny<InvalidDataException>(() => EpubDocument.Open(book));
    });

    [Fact]
    public void PdfMetadataIsRefused() => Soon(() =>
        Assert.Throws<InvalidOperationException>(() => PdfXmpDocumentMetadata.Read(PdfDocument.Open(WithMetadata(Nested())))));

    [Fact]
    public void ThePdfUaCheckStillAnswers() => Soon(() =>
        Assert.NotEmpty(PdfUaValidator.Validate(PdfDocument.Open(WithMetadata(Nested()))).Failures));

    [Fact]
    public void NewDocumentPropertiesReplaceMetadataThatCannotBeRead() => Soon(() =>
    {
        byte[] saved = new PdfIncrementalPageEditor(PdfDocument.Open(WithMetadata(Nested())))
            .SetMetadata(new PdfDocumentMetadata { Title = "Named" }).Build();
        Assert.Equal("Named", PdfXmpDocumentMetadata.Read(PdfDocument.Open(saved))?.Title);
    });

    [Fact]
    public void AnXfaTemplateIsRefused() => Soon(() =>
    {
        var form = new PdfXfaInfo { Packets = [new("template", Encoding.UTF8.GetBytes("<template>" + Nested() + "</template>"))] };
        Assert.Throws<XmlException>(() => PdfXfaTemplate.Read(form));
    });

    [Fact]
    public void AnXfdfFileIsRefused() => Soon(() => Assert.Throws<XmlException>(() =>
        PdfXfdfFormData.Read(Encoding.UTF8.GetBytes("<xfdf xmlns=\"http://ns.adobe.com/xfdf/\">" + Nested() + "</xfdf>"))));

    [Fact]
    public void OrdinaryNestingStillReads()
    {
        string deep = string.Concat(Enumerable.Repeat("<subform>", 200)) + "<field name=\"Kept\"/>" + string.Concat(Enumerable.Repeat("</subform>", 200));
        var form = new PdfXfaInfo { Packets = [new("template", Encoding.UTF8.GetBytes("<template>" + deep + "</template>"))] };
        Assert.Single(PdfXfaTemplate.Read(form).Fields);
    }

    private static void Soon(Action check)
    {
        Task work = Task.Run(check);
        Assert.True(Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult() == work, "It was still reading after 5 seconds.");
        work.GetAwaiter().GetResult();
    }

    private static byte[] WithMetadata(string inside)
    {
        return RawPdfFixtures.RawPdf(
            "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
            RawPdfFixtures.StreamObject("/Type /Metadata /Subtype /XML", "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">" + inside + "</x:xmpmeta>"));
    }

    private static byte[] Replaced(byte[] zip, string path, string old, string with)
    {
        using var stream = new MemoryStream();
        stream.Write(zip);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, true))
        {
            ZipArchiveEntry entry = archive.GetEntry(path)!;
            string text;
            using (var reader = new StreamReader(entry.Open())) text = reader.ReadToEnd();
            Assert.Contains(old, text);
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(path).Open());
            writer.Write(text.Replace(old, with));
        }
        return stream.ToArray();
    }
}
