using System.IO;
using System.Text;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Syntax;
using Xunit;

namespace KillerPDF.Tests;

// #552 and #553: files that open and read fine but break the engine's strict rules, a dictionary with the
// same key twice and an update that gives an object a new generation without freeing it first. The viewer
// reads them through recovery, so printing and redacting them must too, instead of failing on the copy.
public sealed class DamagedPrintTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerPDF-damagedprint-" + Guid.NewGuid().ToString("N"));

    public DamagedPrintTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private const string Font = "/Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>";

    // An order confirmation whose trailer names /Size twice, as some producers write it.
    internal static byte[] DuplicateKey() => Pdf(
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] {Font} /Contents 4 0 R >>",
        Stream("BT /F1 12 Tf 20 150 Td (Order confirmation) Tj ET BT /F1 12 Tf 20 100 Td (Account 12345) Tj ET")
    ], "/Size 5 ");

    // A file whose incremental update rewrites the page's content as generation 1 while it was never freed.
    internal static byte[] GenerationJump()
    {
        byte[] first = Pdf(
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] {Font} /Contents 4 0 R >>",
            Stream("BT /F1 12 Tf 20 150 Td (First draft) Tj ET")
        ]);
        string text = Encoding.ASCII.GetString(first);
        int previous = int.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0]);
        var update = new StringBuilder(text);
        int pageOffset = update.Length;
        update.Append($"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] {Font} /Contents 4 1 R >>\nendobj\n");
        int contentOffset = update.Length;
        update.Append($"4 1 obj\n{Stream("BT /F1 12 Tf 20 150 Td (Order confirmation) Tj ET BT /F1 12 Tf 20 100 Td (Account 12345) Tj ET")}\nendobj\n");
        int xref = update.Length;
        update.Append($"xref\n3 2\n{pageOffset:0000000000} 00000 n \n{contentOffset:0000000000} 00001 n \n");
        update.Append($"trailer\n<< /Size 5 /Root 1 0 R /Prev {previous} >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(update.ToString());
    }

    public static TheoryData<string> Kinds => new() { "duplicate-key", "generation-jump" };

    private string Original(string kind)
    {
        byte[] bytes = kind == "duplicate-key" ? DuplicateKey() : GenerationJump();
        // The strict parser refuses the file, and recovery reads it, as the reporters saw.
        Assert.ThrowsAny<PdfSyntaxException>(() => PdfDocument.Open(bytes));
        Assert.Contains("Account 12345", new PdfPageContentReader(PdfDocument.OpenWithCompatibilityRecovery(bytes)).Read(0).Text);
        string path = Path.Combine(_folder, kind + ".pdf");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AFileOnlyRecoveryReadsStillPrints(string kind)
    {
        string path = Original(kind);
        using PdfWorkingDocument document = PdfWorkingDocument.Open(path, OpenedProtection.None);
        string clean = Path.Combine(_folder, "printclean.pdf");
        string print = Path.Combine(_folder, "print.pdf");

        // The print flow's steps: the marks and measurements go on once the copy is repaired.
        PrintCopy.Write(document, clean);
        File.Copy(clean, print, true);
        PrintCopy.Ready(print, null, NoFormValues(), new Dictionary<int, int>(), path =>
        {
            PdfEngineIntegration.WriteRedactionMarks(path, []);
            PdfEngineIntegration.WriteMeasurements(path, []);
        });

        using var session = PdfPageRenderSession.OpenEngineFirst(print, 300, 300, null, forPrinting: true);
        Assert.Equal(1, session.PageCount);
        Assert.True(session.RenderPage(0, requireComplete: false).Width > 0);
        Assert.Contains("Account 12345", new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(print))).Read(0).Text);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AFileOnlyRecoveryReadsStillRedacts(string kind)
    {
        string original = Original(kind);
        PdfDocument before = PdfDocument.OpenWithCompatibilityRecovery(File.ReadAllBytes(original));
        var account = new PdfPageContentReader(before).Read(0).Words.Single(word => word.Text == "12345").BoundingBox;
        // The steps SaveTempAndReload takes before the redaction finalizes its working file.
        string serialized = Path.Combine(_folder, "serialized.pdf"), path = Path.Combine(_folder, "temp.pdf");
        File.Copy(original, serialized);
        PdfEngineIntegration.RepairHarmlessSaveArtifacts(serialized);
        PdfEngineIntegration.CreateZeroRotationCopy(serialized, path);

        PdfEngineIntegration.ApplyRedaction(path, [new PdfRedactionRegion(0,
            new PdfContentBounds(account.Left - 1, account.Bottom - 1, account.Right + 1, account.Top + 1))], [0]);

        string after = new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path))).Read(0).Text;
        Assert.DoesNotContain("12345", after);
        Assert.Contains("Order confirmation", after);
    }

    // #559: a catalog that names /PageMode twice. The strict parser only meets the catalog once
    // something reads it, so the file opens strictly and the damage waits for the crop's own edit.
    internal static byte[] DuplicateCatalogKey() => Pdf(
    [
        "<< /Type /Catalog /Pages 2 0 R /PageMode /UseNone /PageMode /UseOutlines >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] {Font} /Contents 4 0 R >>",
        Stream("BT /F1 12 Tf 20 150 Td (Order confirmation) Tj ET")
    ]);

    [Fact]
    public void AFileWithADuplicateCatalogKeyStillCrops()
    {
        string original = Path.Combine(_folder, "catalog.pdf");
        File.WriteAllBytes(original, DuplicateCatalogKey());
        // The steps SaveTempAndReload takes before the crop finalizes its working file.
        string serialized = Path.Combine(_folder, "serialized.pdf"), path = Path.Combine(_folder, "temp.pdf");
        File.Copy(original, serialized);
        PdfEngineIntegration.RepairHarmlessSaveArtifacts(serialized);
        PdfEngineIntegration.CreateZeroRotationCopy(serialized, path);

        PdfEngineIntegration.ApplyCropBoxes(path, new Dictionary<int, PdfEngineIntegration.PageRectangle?>
        {
            [0] = new PdfEngineIntegration.PageRectangle(10, 10, 200, 150)
        });

        PdfPageContent page = new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path))).Read(0);
        Assert.Contains("Order confirmation", page.Text);
        Assert.Equal(200, page.Width, 3);
    }

    [Fact]
    public void ThePrintFlowWritesMarksOnlyAfterTheCopyIsRepaired()
    {
        string print = ShellSource.Between(ShellSource.Read("Shell", "FileOperations.cs"),
            "private async void RunPrintFlow(double printDpi)", "static void DeletePrintTemp");
        Assert.DoesNotContain("WriteRedactionMarksToDocument(", print);
        Assert.DoesNotContain("WriteMeasurementsToDocument(", print);
        Assert.Contains("PrintCopy.Ready(printPath, burn, formSnap, finalRotations, markup);", print);

        string ready = ShellSource.Read("Services", "PrintCopy.cs");
        Assert.True(ready.IndexOf("PdfEngineIntegration.PrepareThrowawayCopy(path);", StringComparison.Ordinal)
            < ready.IndexOf("markup?.Invoke(path);", StringComparison.Ordinal));
    }

    private static PdfEngineIntegration.FormEdits NoFormValues() => new(
        new Dictionary<string, string>(), new Dictionary<string, string>(),
        new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, bool>(),
        new Dictionary<string, string>(), new Dictionary<string, double>());

    private static string Stream(string content) => $"<< /Length {content.Length} >>\nstream\n{content}\nendstream";

    private static byte[] Pdf(string[] objects, string extraTrailer = "")
    {
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R {extraTrailer}>>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
