using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

// A page tree can be as deep as it has pages. Its depth is the file's business, so it must neither be refused nor
// take the stack with it, while a loop, a repeated node and a wrong /Count are still caught.
public sealed class PdfDeepPageTreeTests
{
    private const int Levels = 20_000;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryPageOfADeepTreeIsFoundInOrder(bool recovery)
    {
        PdfDocument document = Open(Chain(Levels), recovery);

        IReadOnlyList<PdfPageInformation> pages = PdfPageInformation.Read(document);

        Assert.Equal(Levels, pages.Count);
        // The width tells the pages apart, and the rotation comes from a node half way down.
        Assert.All(new[] { 0, Levels / 2, Levels - 1 }, index => Assert.Equal(100 + index % 500, pages[index].Width));
        Assert.Equal(90, pages[Levels - 1].Rotation);
        var renderer = new PdfPageRenderer(document);
        Assert.All(new[] { 0, Levels / 2, Levels - 1 }, index =>
            Assert.Empty(renderer.Render(index, new PdfRenderOptions(20, 20)).Diagnostics));
    }

    [Fact]
    public void ADeepTreeThatLoopsBackEndsCleanly()
    {
        byte[] source = Chain(Levels, lastKid: $"{Node(Levels / 2)} 0 R");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => PdfPageInformation.Read(PdfDocument.Open(source)));
        Assert.Contains("cycle", error.Message, StringComparison.Ordinal);
        Assert.Equal(Levels, PdfPageInformation.Read(PdfDocument.OpenWithCompatibilityRecovery(source)).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1_000_000)]
    [InlineData(2_147_483_647)]
    public void ADeepTreeWithALyingCountIsRefusedOrRecovered(int count)
    {
        byte[] source = Chain(Levels, deepestCount: count);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => PdfPageInformation.Read(PdfDocument.Open(source)));
        Assert.Contains("/Count", error.Message, StringComparison.Ordinal);
        Assert.Equal(Levels, PdfPageInformation.Read(PdfDocument.OpenWithCompatibilityRecovery(source)).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1_500)]
    [InlineData(2_999)]
    public void OnePageIsFoundByTheCountsWithoutReadingTheOthers(int index)
    {
        PdfDocument document = PdfDocument.Open(Chain(3_000));
        int walks = PdfPageTree.WalkCountOnThisThread;

        PdfPageBoxInformation page = PdfPageBoxInformation.Read(document, index);

        Assert.Equal(walks, PdfPageTree.WalkCountOnThisThread);
        Assert.Equal((index, 100d + index % 500), (page.PageIndex, page.MediaBox.Width));
        Assert.Equal(PdfPageBoxInformation.Read(document)[index], page);
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfPageBoxInformation.Read(PdfDocument.Open(Chain(3)), index + 3));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(1_000_000)]
    public void OnePageIsNotTakenFromATreeWhoseCountsDisagree(int count)
    {
        byte[] source = Chain(50, deepestCount: count);

        Assert.Throws<InvalidOperationException>(() => PdfPageBoxInformation.Read(PdfDocument.Open(source), 49));
        Assert.Equal(149, PdfPageBoxInformation.Read(PdfDocument.OpenWithCompatibilityRecovery(source), 49).MediaBox.Width);
    }

    [Fact]
    public void OnePageOfATreeThatLoopsBackEndsCleanly() => Assert.Throws<InvalidOperationException>(() =>
        PdfPageBoxInformation.Read(PdfDocument.Open(Chain(50, lastKid: $"{Node(20)} 0 R", deepestCount: 31)), 49));

    [Fact]
    public void ARepeatedPageInADeepTreeIsRepaired()
    {
        const int levels = 1_500;
        byte[] source = Chain(levels, lastKid: "3 0 R");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => PdfPageInformation.Read(PdfDocument.Open(source)));
        Assert.Contains("more than once", error.Message, StringComparison.Ordinal);
        IReadOnlyList<PdfPageInformation> pages = PdfPageInformation.Read(PdfDocument.OpenWithCompatibilityRecovery(source));
        Assert.Equal(levels + 1, pages.Count);
        Assert.Equal((100, 100 + (levels - 1) % 500, 100),
            ((int)pages[0].Width, (int)pages[levels - 1].Width, (int)pages[levels].Width));
    }

    // The depth limit used to stand in front of everything below, so none of it may recurse along the tree.
    [Fact]
    public void ADeepTreeCanBeEditedMergedAndOptimized()
    {
        byte[] source = Chain(Levels);

        byte[] edited = new PdfIncrementalPageEditor(PdfDocument.Open(source)).RemovePage(1).Build();
        Assert.Equal(Levels - 1, PdfPageInformation.Read(PdfDocument.Open(edited)).Count);

        byte[] merged = new PdfIncrementalPageEditor(PdfDocument.Open(Chain(2)))
            .AddImportedPage(PdfDocument.Open(source), Levels - 1).Build();
        PdfPageInformation last = PdfPageInformation.Read(PdfDocument.Open(merged))[2];
        Assert.Equal((100 + (Levels - 1) % 500, 90), ((int)last.Width, last.Rotation));

        PdfOptimizationResult optimized = PdfOptimizer.CreatePlan(PdfDocument.Open(source), new PdfOptimizationOptions()).Apply();
        Assert.Equal(Levels, PdfPageInformation.Read(PdfDocument.Open(optimized.Data)).Count);
    }

    private static PdfDocument Open(byte[] source, bool recovery) =>
        recovery ? PdfDocument.OpenWithCompatibilityRecovery(source) : PdfDocument.Open(source);

    private static int Node(int level) => 2 + level * 2;

    /// <summary>Each node holds one page and the next node, and the deepest one a page alone.</summary>
    private static byte[] Chain(int levels, string? lastKid = null, long? deepestCount = null)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        void Add(string value)
        {
            offsets.Add(text.Length);
            text.Append($"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        for (int level = 0; level < levels; level++)
        {
            bool deepest = level == levels - 1;
            string next = deepest ? lastKid ?? "" : $"{Node(level + 1)} 0 R";
            string parent = level == 0 ? "" : $"/Parent {Node(level - 1)} 0 R";
            string rotate = level == levels / 2 ? "/Rotate 90" : "";
            long count = deepest ? deepestCount ?? 1 : levels - level;
            Add($"<< /Type /Pages {parent} {rotate} /Count {count} /Kids [{Node(level) + 1} 0 R {next}] >>");
            Add($"<< /Type /Page /Parent {Node(level)} 0 R /MediaBox [0 0 {100 + level % 500} 100] >>");
        }
        int xref = text.Length;
        text.Append($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
