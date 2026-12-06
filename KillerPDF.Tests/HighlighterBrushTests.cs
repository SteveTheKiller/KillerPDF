using System.IO;
using System.Text.Json;
using System.Windows;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using Xunit;

namespace KillerPDF.Tests;

// The Highlight tool's Brush (#514): a freehand highlighter stroke for handwriting, scans and pictures. It is an ink
// stroke marked as a highlighter, so it multiplies like a highlight box and the text under it stays dark at any opacity.
public sealed class HighlighterBrushTests
{
    private static InkAnnotation Stroke(byte alpha, bool highlighter) => new()
    {
        PageIndex = 0, Points = [new Point(0, 5), new Point(10, 5)], StrokeWidth = 10, Highlighter = highlighter,
        ColorR = 255, ColorG = 255, ColorB = 0, ColorA = alpha
    };

    private static byte[] BurnOverHalfBlackPage(InkAnnotation annotation, bool forRasterization)
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-brush-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(10, 10,
                new PdfContentStreamBuilder().SetFillGray(0).Rectangle(0, 0, 5, 10).Fill()).Build());
            PdfEngineBurn.Burn(path, new Dictionary<int, List<PageAnnotation>> { [0] = [annotation] },
                new Dictionary<int, (int w, int h)> { [0] = (10, 10) }, forRasterization: forRasterization);
            var printed = new PdfPageRenderer(PdfDocument.Open(File.ReadAllBytes(path))).Render(0,
                new PdfRenderOptions(10, 10) { ForPrinting = true });
            Assert.Empty(printed.Diagnostics);
            return printed.Pixels.ToArray();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static byte[] Pixel(byte[] pixels, int x) => pixels.AsSpan((5 * 10 + x) * 4, 4).ToArray();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FullOpacityBrushKeepsTextDarkAndTintsThePaper(bool forRasterization)
    {
        byte[] pixels = BurnOverHalfBlackPage(Stroke(255, highlighter: true), forRasterization);

        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(pixels, 2));
        Assert.Equal(new byte[] { 0, 255, 255, 255 }, Pixel(pixels, 7));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HalfOpacityBrushKeepsTextDarkAndTintsThePaperHalfway(bool forRasterization)
    {
        byte[] pixels = BurnOverHalfBlackPage(Stroke(128, highlighter: true), forRasterization);

        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(pixels, 2));
        byte[] paper = Pixel(pixels, 7);
        Assert.InRange(paper[0], 126, 128);
        Assert.Equal(new byte[] { 255, 255, 255 }, paper[1..]);
    }

    [Fact]
    public void APenStrokeStillCoversText()
    {
        byte[] pixels = BurnOverHalfBlackPage(Stroke(255, highlighter: false), forRasterization: false);

        Assert.Equal(new byte[] { 0, 255, 255, 255 }, Pixel(pixels, 2));
    }

    [Fact]
    public void PenJsonHasNoHighlighterFieldSoOlderOverlaysStillMatch()
    {
        Assert.DoesNotContain("Highlighter", JsonSerializer.Serialize(Stroke(255, highlighter: false)));

        string brush = JsonSerializer.Serialize(Stroke(255, highlighter: true));
        Assert.Contains("\"Highlighter\":true", brush);
        Assert.True(JsonSerializer.Deserialize<InkAnnotation>(brush)!.Highlighter);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEditableLayerKeepsTheHighlighterMarkerThroughSaveAndReopen(bool highlighter)
    {
        var blank = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(20, 20).Build());
        byte[] saved = PdfOverlayAnnotations.AppendPageBatch(blank, 0, 20, 20, 0, [Stroke(200, highlighter)],
            new PdfContentStreamBuilder(), null);

        var restored = Assert.IsType<InkAnnotation>(Assert.Single(PdfOverlayAnnotations.Read(PdfDocument.Open(saved))).Annotation);
        Assert.Equal(highlighter, restored.Highlighter);
    }

    [Fact]
    public void ScreenSavePreviewAndCopiesShareTheHighlighterStroke()
    {
        Assert.True(PdfBurn.IsHighlighterStroke(Stroke(255, highlighter: true)));
        Assert.False(PdfBurn.IsHighlighterStroke(Stroke(255, highlighter: false)));
        Assert.True(StampPreviewMarkup.StaysInPage(Stroke(255, highlighter: true)));
        Assert.False(StampPreviewMarkup.StaysInPage(Stroke(255, highlighter: false)));

        Assert.Contains("PdfBurn.IsHighlighterStroke(", Source("Services", "PdfEngineBurn.cs"));
        Assert.Contains("PdfBurn.IsHighlighterStroke(", Source("Controls", "Viewer", "PdfViewer.Annotations.cs"));
        Assert.Contains("Highlighter = ink.Highlighter", Source("Shell", "ContextMenu.cs"));
    }

    [Fact]
    public void TheHighlightBarOffersBoxAndBrushWithASizeForTheBrush()
    {
        string bars = Source("Shell", "AnnotationBars.cs");
        Assert.Contains("\"HighlightKindBox\"", bars);
        Assert.Contains("\"HighlightKindBrush\"", bars);
        Assert.Contains("_highlightWidth = e.NewValue", bars);

        // The brush lays down a highlighter stroke at the brush size in the highlight color.
        string annotations = Source("Controls", "Viewer", "PdfViewer.Annotations.cs");
        Assert.Contains("Highlighter = true, StrokeWidth = _highlightWidth", annotations);
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoRoot(), .. parts]));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
