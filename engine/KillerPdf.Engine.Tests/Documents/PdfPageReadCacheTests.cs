using System.Text;
using System.Text.RegularExpressions;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// Opening a long document read its whole page tree about seven times: once each for the page
// sizes, the page boxes, the renderer's own tree, and again for every reader built on top.
// A document's page tree and the page information read from it are read once and shared.
public sealed partial class PdfPageReadCacheTests
{
    [Fact]
    public void ThePageTreeIsWalkedOnceForEveryPageReadOfADocument()
    {
        PdfDocument document = PdfDocument.Open(ThreePages());
        PdfPageTree.WalkCountOnThisThread = 0;

        IReadOnlyList<PdfPageInformation> pages = PdfPageInformation.Read(document);
        IReadOnlyList<PdfPageBoxInformation> boxes = PdfPageBoxInformation.Read(document);
        PdfPageTree tree = PdfPageTree.Read(document, allowCycleRecovery: true);
        Assert.Equal(pages, PdfPageInformation.Read(document));
        Assert.Equal(boxes, PdfPageBoxInformation.Read(document));
        Assert.Same(tree, PdfPageTree.Read(document, allowCycleRecovery: true));

        Assert.Equal(1, PdfPageTree.WalkCountOnThisThread);
        Assert.Equal([100, 200, 300], pages.Select(page => page.Width));
        Assert.Equal(3, boxes.Count);
    }

    // A tolerated cycle can be read first, and a strict read can then repair the document.
    // Every read after the repair sees the repaired tree, never the one cached before it.
    [Fact]
    public void ARepairedPageTreeReplacesTheTreeReadBeforeTheRepair()
    {
        byte[] original = new PdfDocumentBuilder().AddPage(32, 32, "0 0 16 16 re f"u8.ToArray()).Build();
        PdfPageTree clean = PdfPageTree.Read(PdfDocument.Open(original));
        int root = clean.RootReference.ObjectNumber, page = clean.Pages[0].Reference.ObjectNumber;
        string source = Regex.Replace(Encoding.Latin1.GetString(original),
            $@"(?m)^{root} 0 obj\b[\s\S]*?endobj",
            match => KidsRegex().Replace(match.Value, $"/Kids [{root} 0 R]"));
        PdfDocument document = PdfDocument.OpenWithCompatibilityRecovery(Encoding.Latin1.GetBytes(source));

        PdfPageTree tolerated = PdfPageTree.Read(document, allowCycleRecovery: true);
        PdfPageTree strict = PdfPageTree.Read(document);
        PdfPageTree after = PdfPageTree.Read(document, allowCycleRecovery: true);

        Assert.Equal(page, Assert.Single(strict.Pages).Reference.ObjectNumber);
        Assert.Equal(page, Assert.Single(after.Pages).Reference.ObjectNumber);
        Assert.Equal(PdfPageInformation.Read(document).Count, after.Pages.Count);
        _ = tolerated;
    }

    // Another thread can repair the tree or reset the object cache while a read is running. What
    // that read saw came from before the change, so the next read must not reuse it.
    [Fact]
    public void AReadOverlappedByAnInvalidationIsNotReused()
    {
        PdfDocument document = PdfDocument.Open(ThreePages());
        IReadOnlyList<PdfPageInformation> stale = new List<PdfPageInformation>(), fresh = new List<PdfPageInformation>();

        document.CachedPageInformation(() =>
        {
            document.InvalidatePageReads();
            return stale;
        });

        Assert.Same(fresh, document.CachedPageInformation(() => fresh));
        Assert.Same(fresh, document.CachedPageInformation(() => stale));
    }

    [GeneratedRegex(@"/Kids\s*\[[^\]]*\]")]
    private static partial Regex KidsRegex();

    private static byte[] ThreePages()
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 100] >>"
        ];
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
