using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using Xunit;

namespace KillerPdf.Engine.Tests.Rendering;

// A calculator function runs for every pixel, so what a page's functions may cost together is limited. The page
// itself still shows, with a note, and closing it stops the work at once.
public sealed class PdfFunctionWorkTests
{
    private const string WorkNote = "The page's functions need more work than one page may use.";

    [Theory]
    [InlineData(5_000)]
    [InlineData(80_000)]
    public void AShadingWithALongFunctionIsDrawn(int instructions)
    {
        const int size = 40;
        PdfDocument document = Page("/Paint sh", "{ " + Padding(instructions) + "}");

        PdfRenderedPage page = new PdfPageRenderer(document).Render(0, new PdfRenderOptions(size, size));

        Assert.Empty(page.Diagnostics);
        // Red grows to the right and green to the top.
        Assert.InRange(page.Pixels.Span[(size / 2 * size + size * 3 / 4) * 4 + 2], 186, 196);
        Assert.InRange(page.Pixels.Span[(size / 4 * size + size / 2) * 4 + 1], 186, 196);
    }

    // Reading the 300 KB program costs 9.6 million and running it once 0.1 million, so the limits end the work
    // while the program is read, at its second run, and somewhere among the pixels.
    [Theory]
    [InlineData("/Paint sh", 100, 30_000_000)]
    [InlineData("/Paint sh", 600, 30_000_000)]
    [InlineData("/Paint sh", 100, 5_000_000)]
    [InlineData("/Spots cs 0.5 0.5 scn 0 0 50 100 re f", 100, 5_000_000)]
    [InlineData("/Spots cs 0.1 0.5 scn 0.2 0.5 scn 0 0 50 100 re f", 100, 9_750_000)]
    [InlineData("q 100 0 0 100 0 0 cm BI /W 100 /H 100 /BPC 8 /CS /Spots /F /AHx ID SAMPLES> EI Q", 100, 30_000_000)]
    [InlineData("q 100 0 0 100 0 0 cm BI /W 100 /H 100 /BPC 8 /CS /Spots /F /AHx ID SAMPLES> EI Q", 100, 5_000_000)]
    public void APageWhoseFunctionsNeverEndStillShowsTheRest(string content, int size, long limit)
    {
        var samples = new StringBuilder();
        // Nearly every pixel has a color of its own, because equal ones are converted once.
        var random = new Random(7);
        for (int index = 0; index < 20_000; index++) samples.Append(random.Next(256).ToString("X2"));
        PdfDocument document = Page(content.Replace("SAMPLES", samples.ToString(), StringComparison.Ordinal)
            + "\n0 0 1 rg 90 0 10 10 re f", "{ " + Padding(100_000) + "}");
        var renderer = new PdfPageRenderer(document) { FunctionWorkLimit = limit };

        PdfRenderedPage page = renderer.Render(0, Options(size));

        Assert.Contains(WorkNote, page.Diagnostics);
        // The blue square painted after it.
        int corner = ((size - 3) * size + size - 3) * 4;
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, page.Pixels.Slice(corner, 4).ToArray());
    }

    private const string ShadingContent = "/Paint sh";
    private const string ColorContent = "/Spots cs 0.5 0.5 scn 0 0 50 100 re f";
    private const string ImageContent =
        "q 100 0 0 100 0 0 cm BI /W 2 /H 2 /BPC 8 /CS /Spots /F /AHx ID 0010203040506070> EI Q";

    // The first runs out of numbers, the second meets an if without a procedure, and the third isn't a program.
    [Theory]
    [InlineData(ShadingContent, 100, "{ pop pop pop }")]
    [InlineData(ShadingContent, 600, "{ pop pop pop }")]
    [InlineData(ShadingContent, 600, "{ { dup true exch if } dup true exch if }")]
    [InlineData(ShadingContent, 100, "{ nonsense }")]
    [InlineData(ColorContent, 100, "{ pop pop pop }")]
    [InlineData(ColorContent, 100, "{ nonsense }")]
    [InlineData(ImageContent, 100, "{ pop pop pop }")]
    [InlineData(ImageContent, 600, "{ pop pop pop }")]
    [InlineData(ImageContent, 100, "{ nonsense }")]
    public void APageWithABrokenFunctionStillShowsTheRest(string content, int size, string function)
    {
        PdfDocument document = Page(content + "\n0 0 1 rg 90 0 10 10 re f", function);

        PdfRenderedPage page = new PdfPageRenderer(document).Render(0, Options(size));

        Assert.NotEmpty(page.Diagnostics);
        int corner = ((size - 3) * size + size - 3) * 4;
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, page.Pixels.Slice(corner, 4).ToArray());
    }

    [Fact]
    public void SettingTheSameColorSpaceAgainCostsNothingMore()
    {
        var content = new StringBuilder();
        for (int index = 0; index < 500; index++) content.Append("/Spots cs ");
        PdfDocument document = Page(content + "0 0 1 rg 0 0 100 100 re f", "{ " + Padding(20_000) + "}");
        var renderer = new PdfPageRenderer(document) { FunctionWorkLimit = 20_000_000 };

        Assert.Empty(renderer.Render(0, new PdfRenderOptions(10, 10)).Diagnostics);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(600)]
    public async Task ClosingThePageStopsItsFunctions(int size)
    {
        PdfDocument document = Page("/Paint sh", "{ " + Padding(100_000) + "}");
        var renderer = new PdfPageRenderer(document) { FunctionWorkLimit = long.MaxValue };
        using var cancellation = new CancellationTokenSource(200);

        Task render = Task.Run(() => renderer.Render(0, Options(size), cancellation.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => render.WaitAsync(TimeSpan.FromSeconds(20)));
    }

    // 600 x 600 is painted on four threads, 100 x 100 is too small for that.
    private static PdfRenderOptions Options(int size) => new(size, size) { MaximumParallelism = 4 };

    // Takes and gives the two inputs back unchanged, for a color of x, y and 0.
    private static string Padding(int instructions) =>
        string.Concat(Enumerable.Repeat("1 add 1 sub ", instructions / 4)) + "0 ";

    private static PdfDocument Page(string content, string function)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << "
                + "/Shading << /Paint << /ShadingType 1 /ColorSpace /DeviceRGB /Matrix [100 0 0 100 0 0] /Function 5 0 R >> >> "
                + "/ColorSpace << /Spots [/DeviceN [/One /Two] /DeviceRGB 5 0 R] >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] "
                + $"/Length {function.Length} >>\nstream\n{function}\nendstream"
        ];
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        foreach (string value in objects)
        {
            offsets.Add(text.Length);
            text.Append($"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }
        int xref = text.Length;
        text.Append($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        // As the app opens a file.
        return PdfDocument.OpenWithCompatibilityRecovery(Encoding.ASCII.GetBytes(text.ToString()));
    }
}
