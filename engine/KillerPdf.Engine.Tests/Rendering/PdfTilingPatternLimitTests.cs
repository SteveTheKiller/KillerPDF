using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using Xunit;

namespace KillerPdf.Engine.Tests.Rendering;

public sealed class PdfTilingPatternLimitTests
{
    [Theory]
    [InlineData("0.000000001", "0.000000001")]
    [InlineData("1", "0.000000001")]
    public void ACellCountBeyondTheIntegerRangeIsTheOrdinaryTooManyCellsRefusal(string xStep, string yStep)
    {
        PdfDocument document = PdfDocument.Open(Pdf(xStep, yStep));
        FormatException error = Assert.Throws<FormatException>(() =>
            new PdfPageRenderer(document).Render(0, new PdfRenderOptions(10, 10)));
        Assert.Contains("too many cells", error.Message, StringComparison.Ordinal);
    }

    // An empty axis used to slip past the product check and leave a loop that never ended.
    [Fact]
    public async Task AnInvertedBoxWithAHugeCellRangeFinishes()
    {
        PdfDocument document = PdfDocument.Open(Pdf("1", "0.000000000001", "100 0 0 0"));
        await Task.Run(() => new PdfPageRenderer(document).Render(0, new PdfRenderOptions(10, 10)))
            .WaitAsync(TimeSpan.FromSeconds(10));
    }

    // Issue 558: a thin frame painted with a small tiling pattern spans more cells than the
    // limit across its bounding box, but only the cells along the frame are ever painted.
    [Fact]
    public void AThinFrameOverManyCellsPaintsOnlyTheFrame()
    {
        PdfDocument document = PdfDocument.Open(Pdf("1", "1", "0 0 1 1",
            "/Pattern cs /P1 scn 0 0 600 600 re 4 4 592 592 re f*", "0 0 600 600"));
        PdfRenderedPage frame = new PdfPageRenderer(document).Render(0, new PdfRenderOptions(120, 120));

        Assert.True(IsRed(frame, 0, 60), "The frame's left edge should be painted.");
        Assert.True(IsRed(frame, 60, 119), "The frame's bottom edge should be painted.");
        Assert.False(IsRed(frame, 60, 60), "The middle inside the frame should stay unpainted.");
    }

    // Issue 570: a frame whose box holds fewer cells than the limit visited every cell of the box,
    // the empty inside too, so it drew far slower than the bigger frame of issue 558. It only
    // visits the cells along the frame now, so the smaller frame is no slower than the bigger one.
    [Fact]
    public void AThinFrameUnderTheCellLimitIsNoSlowerThanOneOverIt()
    {
        PdfDocument small = PdfDocument.Open(Pdf("1", "1", "0 0 1 1",
            "/Pattern cs /P1 scn 0 0 290 290 re 4 4 282 282 re f*", "0 0 290 290"));
        PdfDocument big = PdfDocument.Open(Pdf("1", "1", "0 0 1 1",
            "/Pattern cs /P1 scn 0 0 600 600 re 4 4 592 592 re f*", "0 0 600 600"));
        double smallTime = Fastest(small), bigTime = Fastest(big);

        Assert.True(smallTime <= bigTime * 1.5,
            $"The frame under the limit took {smallTime:0} ms and the one over it {bigTime:0} ms.");
        PdfRenderedPage frame = new PdfPageRenderer(small).Render(0, new PdfRenderOptions(290, 290));
        Assert.True(IsRed(frame, 1, 145), "The frame's left edge should be painted.");
        Assert.True(IsRed(frame, 145, 288), "The frame's bottom edge should be painted.");
        Assert.False(IsRed(frame, 145, 145), "The middle inside the frame should stay unpainted.");

        static double Fastest(PdfDocument document)
        {
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                new PdfPageRenderer(document).Render(0, new PdfRenderOptions(120, 120));
                best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
            }
            return best;
        }
    }

    [Fact]
    public void AFilledAreaOverTooManyCellsIsStillRefused()
    {
        PdfDocument document = PdfDocument.Open(Pdf("1", "1", "0 0 1 1",
            "/Pattern cs /P1 scn 0 0 600 600 re f", "0 0 600 600"));
        FormatException error = Assert.Throws<FormatException>(() =>
            new PdfPageRenderer(document).Render(0, new PdfRenderOptions(120, 120)));
        Assert.Contains("too many cells", error.Message, StringComparison.Ordinal);
    }

    private static bool IsRed(PdfRenderedPage frame, int x, int y)
    {
        int offset = (y * frame.Width + x) * 4;
        ReadOnlySpan<byte> bgra = frame.Pixels.Span;
        return bgra[offset + 2] > 150 && bgra[offset + 1] < 120 && bgra[offset] < 120 && bgra[offset + 3] > 150;
    }

    private static byte[] Pdf(string xStep, string yStep, string box = "0 0 1 1",
        string content = "/Pattern cs /P1 scn 0 0 10 10 re f", string mediaBox = "0 0 10 10")
    {
        const string cell = "1 0 0 rg 0 0 1 1 re f";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [{mediaBox}] /Contents 4 0 R /Resources << /Pattern << /P1 5 0 R >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            $"<< /Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [{box}] /XStep {xStep} /YStep {yStep} " +
                $"/Resources << >> /Length {cell.Length} >>\nstream\n{cell}\nendstream"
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
        foreach (int offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
