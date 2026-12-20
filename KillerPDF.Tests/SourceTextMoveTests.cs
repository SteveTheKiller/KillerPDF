using System.IO;
using System.Text;
using System.Windows;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue 565: the page's own text picked with the Select tool and dragged somewhere else.
public sealed class SourceTextMoveTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("kp-text-move-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private const string TwoLines =
        "BT /F1 12 Tf 1 0 0 1 72 700 Tm (First line here) Tj ET BT /F1 12 Tf 1 0 0 1 72 600 Tm (Second line here) Tj ET";
    private const string Paragraph =
        "BT /F1 12 Tf 14 TL 72 700 Td (The first row of a paragraph that runs on) Tj T* (and goes over to a second row of words) Tj "
        + "T* (before it ends on the third row.) Tj ET BT /F1 12 Tf 1 0 0 1 72 400 Tm (Elsewhere on the page) Tj ET";

    [Fact]
    public void ADraggedLineLandsWhereItWasDroppedAndTheOtherLineStays()
    {
        string path = Write(TwoLines);
        SourceTextPick pick = Pick(path, 90, 703);

        PdfEngineIntegration.MoveText(path, 0, pick, 100, -50);

        PageTextRuns after = Runs(path);
        Assert.Equal("First line here", TextOf(after, 190, 653));
        Assert.Equal("Second line here", TextOf(after, 90, 603));
        Assert.Null(SourceTextMove.LineAt(after, 90, 703));
    }

    // Alt+T picks a line with no mouse: the first one in view, then the one after it, and around again.
    [Fact]
    public void TheKeyboardStepsThroughTheLinesInView()
    {
        PageTextRuns runs = Runs(Write(TwoLines));

        SourceTextPick first = Assert.IsType<SourceTextPick>(SourceTextMove.NextLine(runs, null, _ => true));
        Assert.Equal("Firstlinehere", first.Text);
        SourceTextPick second = Assert.IsType<SourceTextPick>(SourceTextMove.NextLine(runs, first, _ => true));
        Assert.Equal("Secondlinehere", second.Text);
        Assert.Equal(first, SourceTextMove.NextLine(runs, second, _ => true));

        // Scrolled down, the first line in view is the second one. With none in view, the page's first line will do.
        Assert.Equal(second, SourceTextMove.NextLine(runs, null, region => region.Top < 650));
        Assert.Equal(first, SourceTextMove.NextLine(runs, null, _ => false));
        Assert.Null(SourceTextMove.NextLine(Runs(Write("0 0 10 10 re f", "empty.pdf")), null, _ => true));
    }

    [Fact]
    public void APressBesideTheTextPicksNothing()
    {
        PageTextRuns runs = Runs(Write(TwoLines));

        Assert.Null(SourceTextMove.LineAt(runs, 90, 650));
        Assert.Null(SourceTextMove.LineAt(runs, 400, 703));
    }

    [Fact]
    public void AMovedLineCanBeMovedAgainFromItsNewPlace()
    {
        string path = Write(TwoLines);
        SourceTextPick pick = Pick(path, 90, 703);

        PdfEngineIntegration.MoveText(path, 0, pick, 100, -50);
        PdfEngineIntegration.MoveText(path, 0, pick.Shifted(100, -50), 0, -20);

        Assert.Equal("First line here", TextOf(Runs(path), 190, 633));
    }

    [Fact]
    public void AParagraphMovesWhole()
    {
        string path = Write(Paragraph);
        SourceTextPick line = Pick(path, 90, 689);
        SourceTextPick pick = Assert.IsType<SourceTextPick>(PdfEngineIntegration.FindParagraph(path, 0, Runs(path), line));
        Assert.True(pick.Paragraph);

        PdfEngineIntegration.MoveText(path, 0, pick, 60, -100);

        PageTextRuns after = Runs(path);
        Assert.StartsWith("The first row", TextOf(after, 150, 603));
        Assert.StartsWith("and goes over", TextOf(after, 150, 589));
        Assert.StartsWith("before it ends", TextOf(after, 150, 575));
        Assert.Equal("Elsewhere on the page", TextOf(after, 90, 403));
        Assert.Null(SourceTextMove.LineAt(after, 90, 703));
    }

    [Fact]
    public void TextThatChangedSinceItWasPickedIsLeftAlone()
    {
        SourceTextPick pick = Pick(Write(TwoLines), 90, 703);
        string changed = Write(TwoLines.Replace("First line here", "Other words now", StringComparison.Ordinal), "changed.pdf");
        byte[] before = File.ReadAllBytes(changed);

        Assert.Throws<InvalidOperationException>(() => PdfEngineIntegration.MoveText(changed, 0, pick, 100, -50));

        Assert.Equal(before, File.ReadAllBytes(changed));
    }

    [Fact]
    public void ARefusedMoveLeavesTheFileAlone()
    {
        string path = Write(TwoLines);
        SourceTextPick pick = Pick(path, 90, 703);
        byte[] before = File.ReadAllBytes(path);

        Assert.Throws<NotSupportedException>(() => PdfEngineIntegration.MoveText(path, 0, pick, 0, 500));

        Assert.Equal(before, File.ReadAllBytes(path));
    }

    // A 612 by 792 page shown at two canvas units per point. Turned clockwise, the page's up points right.
    [Theory]
    [InlineData(0, 10, -15)]
    [InlineData(90, 15, 10)]
    [InlineData(180, -10, 15)]
    [InlineData(270, -15, -10)]
    public void ADragOnATurnedPageGoesTheWayThePointerWent(int rotation, double x, double y)
    {
        bool side = rotation is 90 or 270;
        var moved = SourceTextMove.PageOffset(new Vector(20, 30), 612, 792, side ? 1584 : 1224, side ? 1224 : 1584, rotation);

        Assert.Equal(x, moved.X, 6);
        Assert.Equal(y, moved.Y, 6);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(500, 0, true)]
    [InlineData(501, 0, false)]
    [InlineData(-11, 0, false)]
    [InlineData(0, 901, false)]
    [InlineData(0, -11, false)]
    public void ADropOffThePageIsRefused(double x, double y, bool stays) =>
        Assert.Equal(stays, SourceTextMove.StaysOnPage(new Rect(10, 10, 90, 20), new Vector(x, y), 600, 930));

    [Fact]
    public void TextUnderARedactionMarkIsHeldInPlace()
    {
        var text = new PdfContentBounds(72, 690, 200, 710);

        Assert.True(SourceTextMove.IsCovered(text, [new PdfContentBounds(150, 700, 300, 720)]));
        Assert.False(SourceTextMove.IsCovered(text, [new PdfContentBounds(72, 720, 200, 740), new PdfContentBounds(201, 690, 300, 710)]));
    }

    private static SourceTextPick Pick(string path, double x, double y) =>
        Assert.IsType<SourceTextPick>(SourceTextMove.LineAt(Runs(path), x, y));

    private static PageTextRuns Runs(string path) =>
        Assert.IsType<PageTextRuns>(new TextRunService().GetPage(path, null, 0));

    private static string TextOf(PageTextRuns runs, double x, double y)
    {
        RunLine line = Assert.Single(runs.Lines, line => x >= line.Left && x <= line.Right && y >= line.Bottom && y <= line.Top);
        return TextRunService.TextForRange(runs, line.Start, line.End, out _);
    }

    private string Write(string content, string name = "page.pdf")
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        ];
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(file.Length);
            file.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int table = file.Length;
        file.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) file.Append($"{offset:D10} 00000 n \n");
        file.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, file.ToString(), Encoding.Latin1);
        return path;
    }
}
