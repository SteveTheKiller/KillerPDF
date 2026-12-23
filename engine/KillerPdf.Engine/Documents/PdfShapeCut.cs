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

    internal static bool IsLevelOrUpright(PdfPoint from, PdfPoint to) =>
        Math.Abs(from.X - to.X) < Flat || Math.Abs(from.Y - to.Y) < Flat;
}
