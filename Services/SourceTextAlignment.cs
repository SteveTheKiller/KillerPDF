using System.Text;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>Tells from the text above and below a line whether it belongs to a right-aligned column, so an
/// edit that changes its length keeps the edge the column lines up on (#571).</summary>
internal static class SourceTextAlignment
{
    // Left and Right are where the ink lies. End is where the last letter ends, which is what a column lines up
    // on: the ink of a 1 stops well short of it.
    private sealed record Cell(double Left, double Right, double Bottom, double Top, double End, string Text)
    {
        public double Height => Top - Bottom;
    }

    private const int Reach = 4;   // rows looked at each way

    /// <summary>Whether new text in the area should end where the old text ended. Text in a vertical font, as the
    /// engine's inspection reports it, is always rewritten from where it starts.</summary>
    internal static bool KeepsRightEdge(PageTextRuns runs, PdfContentBounds region, bool verticalFont = false)
    {
        if (verticalFont || runs.NativeSourceText is not null) return false;
        // The area has a little room around its glyphs, so its own cell is the one its middle falls on.
        double x = (region.Left + region.Right) / 2, y = (region.Bottom + region.Top) / 2;
        List<Cell> cells = [];
        Cell? edited = null;
        // Turned text is compared as its reader sees it, with the lines that read the same way. A line with a wide
        // gap can span text that reads another way, so the direction is one with a cell there, not only a line.
        foreach (PdfWritingDirection direction in runs.Lines.Where(line => ReadsForward(line) && x >= line.Left
            && x <= line.Right && y >= line.Bottom && y <= line.Top).Select(line => line.WritingDirection).Distinct())
        {
            cells = Cells(runs, direction);
            PdfContentBounds turned = ToReading(region, direction);
            double along = (turned.Left + turned.Right) / 2, up = (turned.Bottom + turned.Top) / 2;
            edited = cells.FirstOrDefault(cell => along >= cell.Left && along <= cell.Right && up >= cell.Bottom && up <= cell.Top);
            if (edited is null) continue;
            region = turned;
            break;
        }
        if (edited is null || edited.Height <= 0) return false;
        double same = Math.Max(1, edited.Height * 0.12), apart = Math.Max(2, edited.Height * 0.3);
        // An area that takes in more or less than its cell has no column to follow.
        if (Math.Abs(region.Left - edited.Left) > apart || Math.Abs(region.Right - edited.Right) > apart) return false;

        bool amount = IsAmount(edited.Text);
        int leftOnly = 0, both = 0;
        var rightOnly = new List<double>();   // where the cells that share only the right edge start
        foreach (Cell other in Neighbors(cells, edited))
        {
            if (IsAmount(other.Text) != amount) continue;
            double left = Math.Abs(other.Left - edited.Left), right = Math.Abs(other.End - edited.End);
            if (right <= same && left > apart) rightOnly.Add(other.Left);
            else if (left <= same && right > apart) leftOnly++;
            else if (left <= same && right <= same) both++;
        }
        // Amounts of the same length share both edges and say nothing. Rows of words that share both, or that all
        // start together, are a justified paragraph, whose indented first row only looks right-aligned.
        return amount ? rightOnly.Count > leftOnly
            : leftOnly == 0 && both == 0 && rightOnly.Count >= 2 && rightOnly.Max() - rightOnly.Min() > apart;
    }

    private static IEnumerable<Cell> Neighbors(List<Cell> cells, Cell edited)
    {
        Cell[] column = [.. cells.Where(cell => cell != edited && cell.Right > edited.Left && cell.Left < edited.Right)];
        foreach (bool above in new[] { true, false })
        {
            Cell last = edited;
            for (int row = 0; row < Reach; row++)
            {
                Cell from = last;
                Cell? next = above
                    ? column.Where(cell => cell.Bottom >= from.Top - from.Height * 0.3).MinBy(cell => cell.Bottom)
                    : column.Where(cell => cell.Top <= from.Bottom + from.Height * 0.3).MaxBy(cell => cell.Top);
                if (next is null || (above ? next.Bottom - from.Top : from.Bottom - next.Top) > edited.Height * 4) break;
                yield return next;
                last = next;
            }
        }
    }

    // A row of a table can be one line of the page, so a wide gap starts a new cell.
    private static List<Cell> Cells(PageTextRuns runs, PdfWritingDirection direction)
    {
        var cells = new List<Cell>();
        foreach (RunLine line in runs.Lines)
        {
            if (line.WritingDirection != direction || !ReadsForward(line)) continue;
            PdfContentBounds band = ToReading(new PdfContentBounds(line.Left, line.Bottom, line.Right, line.Top), direction);
            var text = new StringBuilder();
            double left = 0, right = 0, end = 0, gap = band.Top - band.Bottom;
            foreach (var (character, box) in runs.Chars.Skip(line.Start).Take(line.Count)
                .Where(character => !string.IsNullOrWhiteSpace(character.Value))
                .Select(character => (character, ToReading(TextRunService.CharacterBounds(character, line), direction)))
                .OrderBy(item => item.Item2.Left))
            {
                if (text.Length > 0 && box.Left - right > gap) Close();
                if (text.Length == 0) left = box.Left;
                text.Append(character.Value);
                right = box.Right;
                end = character.PenEnd is { } pen ? ToReading(pen.X, pen.Y, direction).X : right;
            }
            Close();

            void Close()
            {
                if (text.Length > 0) cells.Add(new Cell(left, right, band.Bottom, band.Top, end, text.ToString()));
                text.Clear();
            }
        }
        return cells;
    }

    // Upside-down text runs leftward across the page too, but only a right-to-left script does so for its reader.
    private static bool ReadsForward(RunLine line) =>
        line.RightToLeft == (line.WritingDirection == PdfWritingDirection.RightToLeft);

    // The page turned so that text of this direction reads from left to right.
    private static (double X, double Y) ToReading(double x, double y, PdfWritingDirection direction) => direction switch
    {
        PdfWritingDirection.BottomToTop => (y, -x),
        PdfWritingDirection.TopToBottom => (-y, x),
        PdfWritingDirection.RightToLeft => (-x, -y),
        _ => (x, y)
    };

    private static PdfContentBounds ToReading(PdfContentBounds bounds, PdfWritingDirection direction)
    {
        var (x1, y1) = ToReading(bounds.Left, bounds.Bottom, direction);
        var (x2, y2) = ToReading(bounds.Right, bounds.Top, direction);
        return new PdfContentBounds(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
    }

    // A number with its separators, sign and at most a short currency or CR after or before it.
    private static bool IsAmount(string text) => text.Any(char.IsDigit) && text.Count(char.IsLetter) <= 3;
}
