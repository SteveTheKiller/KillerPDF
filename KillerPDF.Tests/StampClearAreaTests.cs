using System.IO;
using System.Text;
using System.Windows;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using Xunit;

namespace KillerPDF.Tests;

// Stamp's Remove content in area (#541): one rectangle, placed like the stamps, whose content comes off the pages
// with no box before the page numbers and watermark go on, so a stamp can replace old numbers, a logo or a footer.
public sealed class StampClearAreaTests
{
    [Fact]
    public void PresetsSitInsideTheStampMargins()
    {
        Rect bottom = StampClearArea.Fractions(new StampSpec());
        Assert.Equal(0.35, bottom.X, 6);
        Assert.Equal(0.90, bottom.Y, 6);
        Assert.Equal(0.30, bottom.Width, 6);
        Assert.Equal(0.06, bottom.Height, 6);

        Rect topRight = StampClearArea.Fractions(new StampSpec { ClrPosH = 2, ClrPosV = 0, ClrWidth = 0.2, ClrHeight = 0.1 });
        Assert.Equal(0.75, topRight.X, 6);
        Assert.Equal(0.04, topRight.Y, 6);
    }

    [Fact]
    public void ACustomAreaStaysOnThePage()
    {
        Rect area = StampClearArea.Fractions(new StampSpec { ClrPosH = -1, ClrCustomX = 0.99, ClrCustomY = 0.01, ClrWidth = 0.4, ClrHeight = 0.2 });

        Assert.Equal(0.6, area.X, 6);
        Assert.Equal(0, area.Y, 6);
    }

    [Fact]
    public void AnUprightPageClearsTheBottomOfItsPoints()
    {
        PdfContentBounds bounds = StampClearArea.PageBounds(new Rect(0.25, 0.9, 0.5, 0.1), 600, 800, 0);

        Assert.Equal(150, bounds.Left, 6);
        Assert.Equal(0, bounds.Bottom, 6);
        Assert.Equal(450, bounds.Right, 6);
        Assert.Equal(80, bounds.Top, 6);
    }

    [Fact]
    public void AQuarterTurnedPageClearsTheCornerShownOnScreen()
    {
        // A 600 by 800 page turned 90 degrees shows 800 wide and 600 tall. The bottom strip of the screen is the
        // page's right edge in its own points.
        PdfContentBounds bounds = StampClearArea.PageBounds(new Rect(0, 0.9, 1, 0.1), 600, 800, 90);

        Assert.Equal(540, bounds.Left, 6);
        Assert.Equal(0, bounds.Bottom, 6);
        Assert.Equal(600, bounds.Right, 6);
        Assert.Equal(800, bounds.Top, 6);
    }

    [Fact]
    public void ClearingAFooterRemovesItWithoutABoxAndKeepsTheBody()
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-clear-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, Pdf("BT /F1 12 Tf 20 150 Td (Body stays) Tj ET BT /F1 10 Tf 95 8 Td (7) Tj ET"));
            PdfContentBounds footer = StampClearArea.PageBounds(new Rect(0.3, 0.9, 0.4, 0.1), 200, 200, 0);

            PdfEngineIntegration.ApplyRedaction(path, [new PdfRedactionRegion(0, footer)], [], removeOnly: true);

            PdfDocument output = PdfDocument.Open(File.ReadAllBytes(path));
            string text = new PdfPageContentReader(output).Read(0).Text;
            Assert.Contains("Body stays", text);
            Assert.DoesNotContain("7", text);
            KillerPdf.Engine.Rendering.PdfRenderedPage page = new PdfPageRenderer(output).Render(0, new PdfRenderOptions(200, 200));
            Assert.Equal(new byte[] { 255, 255, 255, 255 }, page.Pixels.Slice((195 * 200 + 100) * 4, 4).ToArray());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ApplyClearsOnceBeforeTheStampsAndOneUndoBringsBothBack()
    {
        string stamps = ShellSource.Read("Shell", "Stamps.cs");
        string apply = ShellSource.Between(stamps, "private void ApplyStampSpec(StampSpec spec)", "private void RebuildStamps()");
        Assert.True(apply.IndexOf("spec.ClrEnabled = false", StringComparison.Ordinal)
            < apply.IndexOf("ActiveViewer.ClearStampArea(spec, out cleared)", StringComparison.Ordinal));
        Assert.True(apply.IndexOf("ActiveViewer.ClearStampArea(spec, out cleared)", StringComparison.Ordinal)
            < apply.IndexOf("_docStampSpec = (spec.NumbersEnabled", StringComparison.Ordinal));
        Assert.Contains("if (cleared == 0)", apply);

        string history = ShellSource.Read("Controls", "Viewer", "PdfViewer.Annotations.cs");
        Assert.Contains("StampSnapshot: _docStampSpec?.Clone(),", history);
        Assert.Contains("_docStampSpec = entry.StampSnapshot?.Clone();", history);

        string redaction = ShellSource.Read("Controls", "Viewer", "PdfViewer.Redaction.cs");
        Assert.Contains("removeOnly: true", redaction);
        Assert.Contains("ApproveRasterPages(RasterReasons.Pages(plan), approved, skipped, clearing: true)", redaction);
    }

    // Skipping a page in the clearing prompt skips only the removal; the stamps still go on, so the button says so.
    [Fact]
    public void TheClearingPromptSkipsTheRemovalNotThePage()
    {
        string redaction = ShellSource.Read("Controls", "Viewer", "PdfViewer.Redaction.cs");
        Assert.Contains("string skip = Loc(clearing ? \"Str_Stamp_SkipRemoval\" : \"Str_Redact_SkipPage\");", redaction);
        Assert.DoesNotContain("Loc(\"Str_Redact_SkipPage\"), Loc(\"Str_Btn_Cancel\")", redaction);

        string english = ShellSource.Read("Strings", "en-US.xaml");
        Assert.Contains("<sys:String x:Key=\"Str_Stamp_SkipRemoval\">Skip removal on this page</sys:String>", english);
        foreach (string locale in Directory.GetFiles(Path.Combine(ShellSource.Root(), "Strings"), "*.xaml"))
            Assert.Contains("x:Key=\"Str_Stamp_SkipRemoval\"", File.ReadAllText(locale));
    }

    [Fact]
    public void TheStampWindowHasTheSectionAndPreviewsTheArea()
    {
        string window = ShellSource.Read("Controls", "StampWindow.cs");
        Assert.Contains("\"StampClearArea\"", window);
        Assert.Contains("\"StampClearAreaPreview\"", window);
        Assert.Contains("|| _clrEnable?.IsChecked == true", window);
        // The preview fills the area with the color Apply measures around it, not plain white.
        Assert.Contains("Background = ClearAreaFill(area)", window);
        Assert.Contains("PdfContentRedaction.SurroundingColor(", window);
    }

    private static byte[] Pdf(string content)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"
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
