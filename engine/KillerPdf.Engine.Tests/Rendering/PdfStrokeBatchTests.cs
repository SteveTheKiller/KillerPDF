using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPdf.Engine.Tests.Rendering;

public sealed class PdfStrokeBatchTests
{
    // Overlapping antialiased strokes in changing colors make paint order visible in every pixel
    // they share. Between runs of strokes the page changes everything a stroke run can meet:
    // fills, fill-and-stroke, fractional and whole-pixel clips, a clip narrowed in place, stroke opacity, stroke adjustment,
    // dashes, caps and joins, an unequal transform, a pattern stroke and a form.
    private static string StrokeHeavyContent()
    {
        var random = new Random(20261209);
        var content = new StringBuilder("1 J 1 j ");
        string[] colors = ["0.9 0.1 0.1 RG", "0.1 0.6 0.2 RG", "0.1 0.2 0.9 RG", "0 0 0 RG"];
        string[] breaks =
        [
            "0.95 0.8 0.2 rg 30.3 30.3 40.4 20.2 re f",
            "q 10.3 10.3 60.25 60.25 re W n",
            "15.2 15.2 m 70.4 20.1 l 35.3 75.8 l h W n",
            // The same clip moved reuses the buffers the last one returned.
            "Q q 35.2 25.2 m 90.4 30.1 l 55.3 85.8 l h W n",
            "Q",
            "q 0 0 50 50 re W n",
            "Q",
            "/Half gs",
            "/Whole gs",
            "/Adjust gs",
            "/Plain gs",
            "[1.5 0.75] 0.3 d",
            "[] 0 d",
            "0 J 0 j",
            "2 J 2 j",
            "1 J 1 j",
            "q 1.5 0 0 0.7 3 4 cm",
            "Q",
            "0.3 0.3 0.8 rg 5 5 m 95 20 l 50 90 l h B",
            "q /Pattern CS /P SCN 2 w 10 50 m 90 52 l S Q",
            "/Fm Do",
        ];
        for (int index = 0; index < 2400; index++)
        {
            if (index % 40 == 0) content.Append(colors[index / 40 % colors.Length]).Append(' ');
            if (index % 97 == 13) content.Append(breaks[index / 97 % breaks.Length]).Append(' ');
            if (index % 150 == 0) content.Append(N(0.1 + random.NextDouble() * 1.5)).Append(" w ");
            double x = random.NextDouble() * 100, y = random.NextDouble() * 100;
            content.Append(N(x)).Append(' ').Append(N(y)).Append(" m ");
            if (index % 5 == 4)
                content.Append(N(x + 6)).Append(' ').Append(N(y + 9)).Append(' ')
                    .Append(N(x - 4)).Append(' ').Append(N(y + 12)).Append(' ')
                    .Append(N(x + 3)).Append(' ').Append(N(y + 2)).Append(" c ");
            else
                content.Append(N(x + random.NextDouble() * 16 - 8)).Append(' ')
                    .Append(N(y + random.NextDouble() * 16 - 8)).Append(" l ");
            content.Append(index % 11 == 0 ? "s " : "S ");
        }
        // A clip left open at the end of the stream must still see its strokes painted.
        content.Append("q 20 20 40 40 re W n 0 0 0 RG 1 w 0 0 m 100 100 l S");
        return content.ToString();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void StrokeRunsPaintTheSerialPixelsAtAnyWorkerCount(int workers)
    {
        PdfDocument document = Document(StrokeHeavyContent());
        var serial = new PdfRenderOptions(1200, 1200, includeAnnotations: false, includeFormFields: false)
            { CacheResult = false, MaximumParallelism = 1 };

        PdfRenderedPage expected = new PdfPageRenderer(document).Render(0, serial);
        PdfRenderedPage actual = new PdfPageRenderer(document).Render(0, serial with { MaximumParallelism = workers });

        Assert.Empty(expected.Diagnostics);
        Assert.Equal(expected.Pixels.ToArray(), actual.Pixels.ToArray());
    }

    // A zoomed viewer tile renders a region, whose surface starts away from the page origin.
    [Fact]
    public void StrokeRunsPaintTheSerialPixelsInARegion()
    {
        PdfDocument document = Document(StrokeHeavyContent());
        var options = new PdfRenderOptions(1200, 1200, includeAnnotations: false, includeFormFields: false)
            { CacheResult = false, MaximumParallelism = 1 };

        PdfRenderedPage expected = new PdfPageRenderer(document).RenderRegion(0, options, 230, 170, 610, 700);
        PdfRenderedPage actual = new PdfPageRenderer(document)
            .RenderRegion(0, options with { MaximumParallelism = 4 }, 230, 170, 610, 700);

        Assert.Equal(expected.Pixels.ToArray(), actual.Pixels.ToArray());
    }

    [Fact]
    public void StrokeRunsPaintTheSerialPixelsOnATransparentPage()
    {
        PdfDocument document = Document(StrokeHeavyContent());
        var options = new PdfRenderOptions(1200, 1200, transparentBackground: true, includeAnnotations: false,
            includeFormFields: false) { CacheResult = false, MaximumParallelism = 1 };

        PdfRenderedPage expected = new PdfPageRenderer(document).Render(0, options);
        PdfRenderedPage actual = new PdfPageRenderer(document).Render(0, options with { MaximumParallelism = 4 });

        Assert.Equal(expected.Pixels.ToArray(), actual.Pixels.ToArray());
    }

    // Serial strokes take the single-stroke route, whose rasterizing and painting change for speed
    // only. These hashes were taken from the renderer before that work, so any pixel that moves
    // fails here. The tail adds round dots from zero-length dashes, an antialiased clip across
    // most of the page, and strokes inside a transparency group, which keeps group alpha.
    [Theory]
    [InlineData(false, false, "959A8E3CD9038D7B9492FF3E00D44C7FB024EC3137381515C98D86085E29E149")]
    [InlineData(true, false, "FCB3794EB4BADCF3A0494F4F379FD510A6578B3B4014F271C12D33D85DFB1108")]
    [InlineData(false, true, "C3B90B30E773D7C72457484420733588D075C0A4C6FF6CD91C0D63A0722AE478")]
    public void SerialStrokesKeepTheirPixels(bool transparent, bool region, string expected)
    {
        string tail = " Q Q Q 1 J 1 j 0 0 0 RG 0.4 w [0 1.7] 0 d 3 3 m 97 40 l S 5 97 m 60 3 l S [] 0 d"
            + " q 2.3 4.1 m 97.6 9.2 l 51.7 98.3 l h W n 0.2 0.5 0.7 RG 0.6 w"
            + " 0 50 m 100 51 l S 50 0 m 49 100 l S 10 10 m 90 85 l S Q /Grp Do";
        PdfDocument document = Document(StrokeHeavyContent() + tail);
        var options = new PdfRenderOptions(1200, 1200, transparentBackground: transparent,
            includeAnnotations: false, includeFormFields: false) { CacheResult = false, MaximumParallelism = 1 };
        var renderer = new PdfPageRenderer(document);

        PdfRenderedPage page = region ? renderer.RenderRegion(0, options, 230, 170, 610, 700)
            : renderer.Render(0, options);

        string actual = Convert.ToHexString(SHA256.HashData(page.Pixels.ToArray()));
        Assert.True(actual == expected, $"The serial stroke pixels changed; their hash is now {actual}.");
    }

    private static PdfDocument Document(string content)
    {
        var source = PdfDocument.Open(new PdfDocumentBuilder().AddPage(100, 100,
            Encoding.ASCII.GetBytes(content)).Build());
        var catalog = (PdfDictionary)source.Resolve((PdfIndirectReference)source.Trailer[Name("Root")]);
        var pages = (PdfDictionary)source.Resolve((PdfIndirectReference)catalog[Name("Pages")]);
        var reference = (PdfIndirectReference)((PdfArray)pages[Name("Kids")])[0];
        var page = (PdfDictionary)source.Resolve(reference);
        var update = new PdfIncrementalUpdateBuilder(source);
        var states = new PdfDictionary([
            Entry("Half", new PdfDictionary([Entry("CA", new PdfReal(0.5)), Entry("ca", new PdfReal(0.5))])),
            Entry("Whole", new PdfDictionary([Entry("CA", new PdfReal(1)), Entry("ca", new PdfReal(1))])),
            Entry("Adjust", new PdfDictionary([Entry("SA", new PdfBoolean(true))])),
            Entry("Plain", new PdfDictionary([Entry("SA", new PdfBoolean(false))]))]);
        var form = new PdfStream(new PdfDictionary([Entry("Type", Name("XObject")), Entry("Subtype", Name("Form")),
                Entry("BBox", Box(0, 0, 100, 100)), Entry("Resources", new PdfDictionary([]))]),
            "0.5 0 0.5 RG 0.8 w 5 95 m 95 5 l S 0.2 0.2 0.2 RG 10 90 m 90 10 l S"u8.ToArray());
        var pattern = new PdfStream(new PdfDictionary([Entry("Type", Name("Pattern")),
                Entry("PatternType", new PdfInteger(1)), Entry("PaintType", new PdfInteger(1)),
                Entry("TilingType", new PdfInteger(1)), Entry("BBox", Box(0, 0, 2, 2)),
                Entry("XStep", new PdfInteger(2)), Entry("YStep", new PdfInteger(2)),
                Entry("Resources", new PdfDictionary([]))]),
            "1 0 0 rg 0 0 1 2 re f"u8.ToArray());
        var group = new PdfStream(new PdfDictionary([Entry("Type", Name("XObject")), Entry("Subtype", Name("Form")),
                Entry("BBox", Box(0, 0, 100, 100)), Entry("Resources", new PdfDictionary([])),
                Entry("Group", new PdfDictionary([Entry("S", Name("Transparency")), Entry("K", new PdfBoolean(false))]))]),
            "0.7 0.2 0.1 RG 1.2 w 1 J 8 8 m 92 60 l S 0 0.4 0.4 RG 0.3 w 8 92 m 92 30 l S"u8.ToArray());
        var resources = new PdfDictionary([
            Entry("ExtGState", states),
            Entry("XObject", new PdfDictionary([Entry("Fm", update.AddObject(form)), Entry("Grp", update.AddObject(group))])),
            Entry("Pattern", new PdfDictionary([Entry("P", update.AddObject(pattern))]))]);
        var pageEntries = page.Where(pair => !pair.Key.Equals(Name("Resources")))
            .Append(Entry("Resources", resources));
        return PdfDocument.Open(update.ReplaceObject(reference.ObjectNumber, new PdfDictionary(pageEntries)).Build());
    }

    private static PdfArray Box(int left, int bottom, int right, int top) => new([new PdfInteger(left),
        new PdfInteger(bottom), new PdfInteger(right), new PdfInteger(top)]);
    private static PdfName Name(string value) => new(Encoding.ASCII.GetBytes(value));
    private static KeyValuePair<PdfName, PdfObject> Entry(string key, PdfObject value) => new(Name(key), value);
    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
