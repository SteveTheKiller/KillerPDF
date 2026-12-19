using System.IO;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue 571: an amount edited in a right-aligned column stays in line with the others.
public sealed class SourceTextAlignmentTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("kp-text-align-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    // Helvetica at 12 points: a digit is 6.672 wide, a comma or a period 3.336.
    private static double Width(string amount) => amount.Sum(letter => char.IsDigit(letter) ? 6.672 : 3.336);

    [Fact]
    public void AnAmountInARightAlignedColumnKeepsItsRightEdge()
    {
        string path = Column(right: true, "1,87,000.00", "50,000.00", "1,87,000.00", "1,87,000.00");

        Assert.True(Aligned(path, 3));
        Assert.True(Aligned(path, 1));
    }

    [Fact]
    public void TheEditedAmountEndsWhereTheOthersEnd()
    {
        string path = Column(right: true, "1,87,000.00", "50,000.00", "1,87,000.00", "1,87,000.00");
        SourceTextPick pick = Pick(path, 3);

        PdfEngineIntegration.ReplaceTextLine(path, new PdfTextLineEdit(0, pick.Region, "50,000.00")
        {
            KeepRightEdge = SourceTextAlignment.KeepsRightEdge(Runs(path), pick.Region)
        });

        RunLine[] lines = [.. Runs(path).Lines.OrderByDescending(line => line.Top)];
        Assert.Equal(lines[1].Right, lines[3].Right, 1);
        Assert.Equal(lines[1].Left, lines[3].Left, 1);
    }

    // The ink of a 1 stops short of where the digit ends, so ink alone does not show the column.
    [Fact]
    public void AnAmountEndingInOneIsStillPartOfItsColumn()
    {
        string[] amounts = ["1,87,000.00", "50,000.01", "1,87,000.00", "12,000.00"];
        string path = Column(right: true, amounts);

        Assert.True(Aligned(path, 1));
        Assert.False(Aligned(Column(right: false, amounts), 1));

        PdfContentBounds region = Pick(path, 1).Region;
        PdfEngineIntegration.ReplaceTextLine(path, new PdfTextLineEdit(0, region, "900.01")
        {
            KeepRightEdge = SourceTextAlignment.KeepsRightEdge(Runs(path), region)
        });
        Assert.Equal(400, End(path, 670), 1);
    }

    [Fact]
    public void AnAmountAmongOthersEndingInOneIsStillPartOfItsColumn()
    {
        string[] amounts = ["1,87,000.01", "50,000.00", "1,87,000.01", "12,000.01"];

        Assert.True(Aligned(Column(right: true, amounts), 1));
        Assert.False(Aligned(Column(right: false, amounts), 1));
    }

    // A page stored turned holds its text turned the other way, so that it reads level on screen.
    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void AColumnOnAPageStoredTurnedKeepsItsRightEdge(int rotation)
    {
        string[] amounts = ["1,87,000.00", "50,000.00", "1,87,000.00", "12,000.01"];

        for (int row = 0; row < amounts.Length; row++)
        {
            Assert.True(AlignedOnTurnedPage(rotation, right: true, amounts, row));
            Assert.False(AlignedOnTurnedPage(rotation, right: false, amounts, row));
        }
    }

    // A level line with words on both sides of a turned column spans it without any text there.
    [Fact]
    public void ATurnedColumnInTheGapOfALevelLineKeepsItsRightEdge()
    {
        string[] amounts = ["1,87,000.00", "50,000.00", "1,87,000.00", "12,000.00"];

        for (int row = 0; row < amounts.Length; row++)
        {
            Assert.True(Crossed(right: true, row));
            Assert.False(Crossed(right: false, row));
        }

        bool Crossed(bool right, int row)
        {
            double Start(int index) => right ? 400 - Width(amounts[index]) : 340;
            // The level line is as high on the page as the middle of every amount.
            string path = Page(content =>
            {
                Show(content, 40, 365, "Page");
                Show(content, 560, 365, "of 9");
                for (int index = 0; index < amounts.Length; index++)
                    content.BeginText().SetFont(PdfStandardFont.Helvetica, 12)
                        .SetTextMatrix(0, 1, -1, 0, 250 + index * 30, Start(index)).ShowLatin1Text(amounts[index]).EndText();
            });
            double baseline = 250 + row * 30;
            return SourceTextAlignment.KeepsRightEdge(Runs(path), new PdfContentBounds(
                baseline - 9.5, Start(row) - 0.5, baseline + 2, Start(row) + Width(amounts[row]) + 0.5));
        }
    }

    // The engine rewrites vertical text from where it starts, so the edit box may not hold its other end.
    [Fact]
    public void AColumnOfVerticalWritingKeepsItsStart()
    {
        int[] lengths = [9, 5, 7, 4];
        var content = new StringBuilder();
        for (int column = 0; column < lengths.Length; column++)
            content.Append($"BT /F1 12 Tf {300 + column * 30} {500 + lengths[column] * 12} Td <{string.Concat(Enumerable.Repeat("0041", lengths[column]))}> Tj ET ");
        string path = Path.Combine(_folder, "vertical.pdf");
        File.WriteAllBytes(path, VerticalPage(content.ToString()));
        PageTextRuns runs = Runs(path);
        PdfContentBounds region = Assert.IsType<SourceTextPick>(SourceTextMove.LineAt(runs, 330, 530)).Region;

        bool vertical = Assert.IsType<PdfTextLineInspection>(PdfEngineIntegration.InspectTextLine(path, 0, region)).Vertical;

        Assert.True(vertical);
        Assert.True(SourceTextAlignment.KeepsRightEdge(runs, region));   // the page looks like a right-aligned column
        Assert.False(SourceTextAlignment.KeepsRightEdge(runs, region, vertical));
    }

    private static byte[] VerticalPage(string content)
    {
        static string Stream(string text) => $"<< /Length {text.Length} >>\nstream\n{text}\nendstream";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 7 0 R >>",
            "<< /Type /Font /Subtype /Type0 /BaseFont /Vertical /Encoding /Identity-V /DescendantFonts [5 0 R] /ToUnicode 6 0 R >>",
            "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Vertical /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /DW 1000 /DW2 [880 -1000] >>",
            Stream("1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfchar <0041> <0041> endbfchar"),
            Stream(content)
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
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    // Rows under a first row that starts further left can end together without being right-aligned.
    [Fact]
    public void ARowOfAHangingIndentKeepsItsLeftEdge()
    {
        string path = Page(content =>
        {
            Show(content, 72, 700, "nnnnnnnnnn nnnnnnnnnn nnnnnnnnnn");
            Show(content, 92, 686, "nnnnnnnnnn nnnnnnnnnn nnnnnnn");
            Show(content, 92, 672, "nnnnnnnnnn nnnnnnnnnn nnnnnnn");
            Show(content, 92, 658, "nnnnnnnnnn");
        });

        for (int row = 0; row < 4; row++) Assert.False(Aligned(path, row));
    }

    [Fact]
    public void AnAmountInALeftAlignedColumnKeepsItsLeftEdge()
    {
        string path = Column(right: false, "1,87,000.00", "50,000.00", "1,87,000.00", "1,87,000.00");

        Assert.False(Aligned(path, 3));
        Assert.False(Aligned(path, 1));
    }

    [Fact]
    public void AnAmountWithNothingToLineUpWithKeepsItsLeftEdge()
    {
        Assert.False(Aligned(Column(right: true, "1,87,000.00"), 0));
        Assert.False(Aligned(Column(right: true, "1,87,000.00", "1,87,000.00"), 1));
    }

    [Fact]
    public void ARowThatAlsoHoldsALabelIsReadCellByCell()
    {
        string path = Page(content =>
        {
            string[] labels = ["Rent", "Electricity and water", "Total"], amounts = ["900.00", "1,250.00", "2,150.00"];
            for (int row = 0; row < amounts.Length; row++)
            {
                Show(content, 72, 700 - row * 20, labels[row]);
                Show(content, 400 - Width(amounts[row]), 700 - row * 20, amounts[row]);
            }
        });
        PageTextRuns runs = Runs(path);

        Assert.True(SourceTextAlignment.KeepsRightEdge(runs, Cell(runs, 400 - Width("900.00"), 400, 700)));
        Assert.False(SourceTextAlignment.KeepsRightEdge(runs, Cell(runs, 72, 98, 700)));
    }

    // Every full row of a justified paragraph shares both edges, and its first row is often indented.
    [Fact]
    public void ARowOfAParagraphKeepsItsLeftEdge()
    {
        string path = Page(content =>
        {
            Show(content, 92, 700, "nnnnnnnnnn nnnnnnnnnn nnnnnnn");
            Show(content, 72, 686, "nnnnnnnnnn nnnnnnnnnn nnnnnnnnnn");
            Show(content, 72, 672, "nnnnnnnnnn nnnnnnnnnn nnnnnnnnnn");
            Show(content, 72, 658, "nnnnnnnnnn");
        });

        for (int row = 0; row < 4; row++) Assert.False(Aligned(path, row));
    }

    [Fact]
    public void RightAlignedWordsKeepTheirRightEdge()
    {
        // At 12 points an n is 6.672 wide, like a digit.
        string path = Page(content =>
        {
            foreach (var (row, count) in new[] { (0, 12), (1, 5), (2, 9) })
                Show(content, 400 - count * 6.672, 700 - row * 14, new string('n', count));
        });

        Assert.True(Aligned(path, 0));
        Assert.True(Aligned(path, 1));
    }

    private bool Aligned(string path, int row) => SourceTextAlignment.KeepsRightEdge(Runs(path), Pick(path, row).Region);

    private bool AlignedOnTurnedPage(int rotation, bool right, string[] amounts, int row)
    {
        // Each row reads toward (a, b) on the page, and the next row lies on its right-hand side.
        (int a, int b) = rotation switch { 90 => (0, 1), 180 => (-1, 0), _ => (0, -1) };
        var content = new PdfContentStreamBuilder();
        (double X, double Y) Start(int index)
        {
            double along = right ? 100 - Width(amounts[index]) : 0, down = index * 30;
            return (300 + a * along + b * down, 400 + b * along - a * down);
        }
        for (int index = 0; index < amounts.Length; index++)
        {
            var (x, y) = Start(index);
            content.BeginText().SetFont(PdfStandardFont.Helvetica, 12).SetTextMatrix(a, b, -b, a, x, y)
                .ShowLatin1Text(amounts[index]).EndText();
        }
        string path = Path.Combine(_folder, $"{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(612, 792, content).SetPageRotation(0, rotation).Build());
        PageTextRuns runs = Runs(path);
        var (fromX, fromY) = Start(row);
        double middle = Width(amounts[row]) / 2;   // half way along the row, a little above its baseline
        SourceTextPick pick = Assert.IsType<SourceTextPick>(
            SourceTextMove.LineAt(runs, fromX + a * middle - b * 4, fromY + b * middle + a * 4));
        return SourceTextAlignment.KeepsRightEdge(runs, pick.Region);
    }

    private static double End(string path, double baseline) =>
        new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path))).Read(0).Letters
            .Where(letter => Math.Abs(letter.EndBaseLine.Y - baseline) < 1).Max(letter => letter.EndBaseLine.X);

    private static SourceTextPick Pick(string path, int row)
    {
        PageTextRuns runs = Runs(path);
        RunLine line = runs.Lines.OrderByDescending(line => line.Top).ElementAt(row);
        return Assert.IsType<SourceTextPick>(SourceTextMove.LineAt(runs, (line.Left + line.Right) / 2, (line.Bottom + line.Top) / 2));
    }

    private static PdfContentBounds Cell(PageTextRuns runs, double left, double right, double baseline)
    {
        RunLine line = runs.Lines.First(line => line.Bottom <= baseline + 2 && line.Top >= baseline + 2);
        return new PdfContentBounds(left - 0.5, line.Bottom - 0.5, right + 0.5, line.Top + 0.5);
    }

    private string Column(bool right, params string[] amounts) => Page(content =>
    {
        for (int row = 0; row < amounts.Length; row++)
            Show(content, right ? 400 - Width(amounts[row]) : 300, 700 - row * 30, amounts[row]);
    });

    private static void Show(PdfContentStreamBuilder content, double x, double y, string text) =>
        content.BeginText().SetFont(PdfStandardFont.Helvetica, 12).MoveText(x, y).ShowLatin1Text(text).EndText();

    private string Page(Action<PdfContentStreamBuilder> draw)
    {
        var content = new PdfContentStreamBuilder();
        draw(content);
        string path = Path.Combine(_folder, $"{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(612, 792, content).Build());
        return path;
    }

    private static PageTextRuns Runs(string path) =>
        Assert.IsType<PageTextRuns>(new TextRunService().GetPage(path, null, 0));
}
