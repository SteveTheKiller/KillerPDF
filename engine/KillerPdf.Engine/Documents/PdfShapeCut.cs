using KillerPdf.Engine.Authoring;

namespace KillerPdf.Engine.Documents;

/// <summary>Takes the part under a redaction out of a rectangle or a straight line, in page coordinates (issue 576).</summary>
internal static class PdfShapeCut
{
    private const double Flat = 1e-6;

    /// <summary>
    /// The rectangles left of <paramref name="shape"/> outside every region. They touch only at their edges, so
    /// painted as one path they show no seam.
    /// </summary>
    internal static List<PdfContentBounds> Rectangle(PdfContentBounds shape, IEnumerable<PdfContentBounds> regions)
    {
        List<PdfContentBounds> pieces = [shape];
        foreach (PdfContentBounds region in regions)
        {
            var left = new List<PdfContentBounds>();
            foreach (PdfContentBounds piece in pieces)
            {
                if (!PdfContentRedaction.Overlaps(piece, region)) { left.Add(piece); continue; }
                double bottom = Math.Max(piece.Bottom, region.Bottom), top = Math.Min(piece.Top, region.Top);
                if (region.Left > piece.Left) left.Add(piece with { Right = region.Left });
                if (region.Right < piece.Right) left.Add(piece with { Left = region.Right });
                double from = Math.Max(piece.Left, region.Left), to = Math.Min(piece.Right, region.Right);
                if (bottom > piece.Bottom) left.Add(new PdfContentBounds(from, piece.Bottom, to, bottom));
                if (top < piece.Top) left.Add(new PdfContentBounds(from, top, to, piece.Top));
            }
            pieces = left;
        }
        return pieces;
    }

    /// <summary>
    /// Finds the runs left of a stroked line whose edges are all level or upright, null when nothing of its ink is
    /// under a region. <paramref name="reachX"/> and <paramref name="reachY"/> are half the pen across the page.
    /// False when a thick line lies only partly under a region, since a cut would take its ink beside the region too.
    /// </summary>
    internal static bool TryLine(IReadOnlyList<PdfPoint> points, bool closed, double reachX, double reachY,
        bool capped, IReadOnlyList<PdfContentBounds> regions, out List<List<PdfPoint>>? left)
    {
        const double MostInkBeside = 1;
        left = null;
        int edges = closed ? points.Count : points.Count - 1;
        var runs = new List<List<PdfPoint>>();
        List<PdfPoint>? run = null;
        bool changed = false, startsWhole = false;
        for (int edge = 0; edge < edges; edge++)
        {
            PdfPoint from = points[edge], to = points[(edge + 1) % points.Count];
            bool level = Math.Abs(from.Y - to.Y) < Flat;
            double length = level ? to.X - from.X : to.Y - from.Y, sign = length < 0 ? -1 : 1;
            length = Math.Abs(length);
            double along = level ? reachX : reachY, across = level ? reachY : reachX;
            // Past its ends an edge paints the corner it shares with the next one, or its cap.
            double before = edge > 0 || closed || capped ? along : 0;
            double after = edge < edges - 1 || closed || capped ? along : 0;
            double pad = capped ? along : 0, tolerance = PdfContentRedaction.OverlapTolerance;
            var hidden = new List<(double From, double To)>();
            foreach (PdfContentBounds region in regions)
            {
                double side = level ? from.Y : from.X, origin = level ? from.X : from.Y;
                (double low, double high) = level ? (region.Bottom, region.Top) : (region.Left, region.Right);
                if (side + across <= low + tolerance || side - across >= high - tolerance) continue;
                (double near, double far) = level ? (region.Left, region.Right) : (region.Bottom, region.Top);
                double start = sign > 0 ? near - origin : origin - far, end = sign > 0 ? far - origin : origin - near;
                if (end <= -before + tolerance || start >= length + after - tolerance) continue;
                if (low - (side - across) > MostInkBeside || side + across - high > MostInkBeside) return false;
                hidden.Add((start, end));
            }
            hidden.Sort();
            changed |= hidden.Count != 0;
            bool joined = !hidden.Any(part => part.From < 0), leaves = !hidden.Any(part => part.To > length);
            if (edge == 0) startsWhole = joined;
            double cursor = 0;
            foreach ((double start, double end) in hidden)
            {
                Add(cursor, Math.Min(length, start - pad));
                cursor = Math.Max(cursor, end + pad);
            }
            Add(cursor, length);
            if (!leaves) run = null;

            void Add(double begin, double finish)
            {
                if (finish - begin < Flat) { if (hidden.Count != 0) run = null; return; }
                if (begin > 0 || !joined || run is null) runs.Add(run = [At(begin)]);
                run.Add(At(finish));
            }
            PdfPoint At(double distance) => distance >= length ? to
                : level ? new PdfPoint(from.X + sign * distance, from.Y) : new PdfPoint(from.X, from.Y + sign * distance);
        }
        if (!changed) return true;
        // A closed line cut elsewhere still has the corner it started in.
        if (closed && startsWhole && run is not null && runs.Count > 1 && !ReferenceEquals(run, runs[0]))
        {
            run.AddRange(runs[0].Skip(1));
            runs.RemoveAt(0);
        }
        left = runs;
        return true;
    }

    /// <summary>
    /// Whether an outline comes within the given reach of a region. A piece is two points, or the four of a curve.
    /// </summary>
    internal static bool Touches(IReadOnlyList<PdfPoint[]> pieces, IReadOnlyList<PdfContentBounds> regions, double reachX, double reachY) =>
        regions.Any(region => pieces.Any(piece => Touches(piece,
            new PdfContentBounds(region.Left - reachX, region.Bottom - reachY, region.Right + reachX, region.Top + reachY), 0)));

    // A line and a curve both stay inside the box of their points, so halving a piece until its box is clear settles it.
    // Whatever still overlaps after the last halving counts as touching.
    private static bool Touches(PdfPoint[] piece, PdfContentBounds region, int depth)
    {
        var box = new PdfContentBounds(piece.Min(point => point.X), piece.Min(point => point.Y),
            piece.Max(point => point.X), piece.Max(point => point.Y));
        if (!PdfContentRedaction.Overlaps(box, region)) return false;
        if (depth == 12 || piece.Length == 2 && IsLevelOrUpright(piece[0], piece[1])) return true;
        if (Within(piece[0], region) || Within(piece[^1], region)) return true;
        if (piece.Length == 2)
        {
            PdfPoint middle = Middle(piece[0], piece[1]);
            return Touches([piece[0], middle], region, depth + 1) || Touches([middle, piece[1]], region, depth + 1);
        }
        PdfPoint a = Middle(piece[0], piece[1]), b = Middle(piece[1], piece[2]), c = Middle(piece[2], piece[3]);
        PdfPoint d = Middle(a, b), e = Middle(b, c), split = Middle(d, e);
        return Touches([piece[0], a, d, split], region, depth + 1) || Touches([split, e, c, piece[3]], region, depth + 1);

        static PdfPoint Middle(PdfPoint one, PdfPoint two) => new((one.X + two.X) / 2, (one.Y + two.Y) / 2);
        static bool Within(PdfPoint point, PdfContentBounds area) => PdfContentRedaction.Overlaps(
            new PdfContentBounds(point.X, point.Y, point.X, point.Y), area);
    }

    /// <summary>
    /// How far the corner between two pieces reaches past the pen's own half width, as a multiple of it: the length of a
    /// miter, or 1 where the limit turns it into a bevel. A direction that can't be told gets the whole limit.
    /// </summary>
    internal static double MiterReach(PdfPoint[] before, PdfPoint[] after, double limit)
    {
        PdfPoint corner = after[0];
        PdfPoint? from = before.Reverse().Cast<PdfPoint?>().FirstOrDefault(point => Apart(point!.Value, corner));
        PdfPoint? to = after.Cast<PdfPoint?>().FirstOrDefault(point => Apart(point!.Value, corner));
        if (from is not { } one || to is not { } two) return Math.Max(1, limit);
        double angle = Math.Abs(Math.Atan2(one.Y - corner.Y, one.X - corner.X) - Math.Atan2(two.Y - corner.Y, two.X - corner.X));
        if (angle > Math.PI) angle = 2 * Math.PI - angle;
        double sine = Math.Sin(angle / 2);
        // A little over the limit still counts, so rounding never hides a point.
        return sine > 0 && 1 / sine <= limit * 1.01 ? 1 / sine : 1;

        static bool Apart(PdfPoint one, PdfPoint two) => Math.Abs(one.X - two.X) > Flat || Math.Abs(one.Y - two.Y) > Flat;
    }

    internal static bool IsLevelOrUpright(PdfPoint from, PdfPoint to) =>
        Math.Abs(from.X - to.X) < Flat || Math.Abs(from.Y - to.Y) < Flat;
}
