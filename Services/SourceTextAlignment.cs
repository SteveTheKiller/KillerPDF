using System.Text;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>Tells from the text above and below a line whether it belongs to a right-aligned column, so an
/// edit that changes its length keeps the edge the column lines up on (#571).</summary>
internal static class SourceTextAlignment
{
    private sealed record Cell(double Left, double Right, double Bottom, double Top, string Text)
    {
        public double Height => Top - Bottom;
    }

    private const int Reach = 4;   // rows looked at each way

    /// <summary>Whether new text in the area should end where the old text ended.</summary>
    internal static bool KeepsRightEdge(PageTextRuns runs, PdfContentBounds region)
    {
        if (runs.NativeSourceText is not null) return false;
        List<Cell> cells = Cells(runs);
        // The area has a little room around its glyphs, so its own cell is the one its middle falls on.
        double x = (region.Left + region.Right) / 2, y = (region.Bottom + region.Top) / 2;
        Cell? edited = cells.FirstOrDefault(cell => x >= cell.Left && x <= cell.Right && y >= cell.Bottom && y <= cell.Top);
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
            double left = Math.Abs(other.Left - edited.Left), right = Math.Abs(other.Right - edited.Right);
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
    private static List<Cell> Cells(PageTextRuns runs)
    {
        var cells = new List<Cell>();
        foreach (RunLine line in runs.Lines)
        {
            if (line.Vertical || line.RightToLeft) continue;
            var text = new StringBuilder();
            double left = 0, right = 0, gap = line.Top - line.Bottom;
            foreach (RunChar character in runs.Chars.Skip(line.Start).Take(line.Count).OrderBy(character => character.Left))
            {
                if (string.IsNullOrWhiteSpace(character.Value)) continue;
                if (text.Length > 0 && character.Left - right > gap) Close();
                if (text.Length == 0) left = character.Left;
                text.Append(character.Value);
                right = character.Right;
            }
            Close();

            void Close()
            {
                if (text.Length > 0) cells.Add(new Cell(left, right, line.Bottom, line.Top, text.ToString()));
                text.Clear();
            }
        }
        return cells;
    }

    // A number with its separators, sign and at most a short currency or CR after or before it.
    private static bool IsAmount(string text) => text.Any(char.IsDigit) && text.Count(char.IsLetter) <= 3;
}
