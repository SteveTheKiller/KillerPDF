using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;
using KillerPdf.Engine.Writing;
using Matrix = KillerPdf.Engine.Parsing.PdfTextContentReader.Matrix;

namespace KillerPdf.Engine.Documents;

/// <summary>Text to move on a page.</summary>
/// <param name="PageIndex">The zero-based page.</param>
/// <param name="Region">The area that holds the text, in page points from the crop box's lower left corner.</param>
/// <param name="OffsetX">How far right the text goes, in points.</param>
/// <param name="OffsetY">How far up the text goes, in points.</param>
public sealed record PdfTextMove(int PageIndex, PdfContentBounds Region, double OffsetX, double OffsetY)
{
    /// <summary>Gets whether everything in the area moves. Without it only the line that fills the area
    /// does, and a glyph of another line that reaches into the area stays.</summary>
    public bool WholeArea { get; init; }
}

/// <summary>The document with the text moved.</summary>
/// <param name="Document">The document with the move as an incremental update.</param>
/// <param name="MovedGlyphs">How many glyphs moved.</param>
public sealed record PdfTextMoveResult(byte[] Document, int MovedGlyphs);

/// <summary>
/// Moves text inside the page content itself. Each glyph is drawn again from its own code in its own
/// font, size, color and spacing, right after the operator that drew it, so the text looks the same,
/// stays selectable and keeps its tags. Everything else on the page stays where it was.
/// </summary>
public static class PdfTextMover
{
    /// <summary>Moves the text in an area and returns the document with an incremental update.</summary>
    /// <exception cref="NotSupportedException">The area holds no text that can be moved, or the page
    /// would hide or cut off the text in its new place.</exception>
    public static PdfTextMoveResult Move(PdfDocument document, PdfTextMove move,
        CancellationToken cancellationToken = default) =>
        PdfContentRedaction.MoveText(document, move, cancellationToken);
}

public static partial class PdfContentRedaction
{
    internal static PdfTextMoveResult MoveText(PdfDocument document, PdfTextMove move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(move);
        if (!double.IsFinite(move.OffsetX) || !double.IsFinite(move.OffsetY))
            throw new ArgumentOutOfRangeException(nameof(move), "The distance must be finite.");
        LineProbe probe = Probe(document, move.PageIndex, move.Region, null, cancellationToken, everyLine: move.WholeArea);
        ThrowIfBlocked(probe.Inspection.Blocker);

        var update = new PdfIncrementalUpdateBuilder(document);
        var relocation = new TextRelocation(move.OffsetX, move.OffsetY, probe.Geometry, Rows(probe.Held));
        PdfPageTreeEntry page = probe.Tree.Pages[move.PageIndex];
        var rewriter = new ContentRewriter(document, update, [move.Region], false,
            new Dictionary<PdfDictionary, PdfExtractionFont?>(ReferenceEqualityComparer.Instance),
            cancellationToken, glyphsOnly: true, relocation: relocation,
            glyphFilter: probe.Line is { } line ? (_, state, text) => line.Holds(state, text) : null);
        List<PdfContentInstruction> content = rewriter.RewritePage(page, probe.Geometry);
        ReplacePageContent(update, page, content, rewriter);
        return new PdfTextMoveResult(update.Build(), rewriter.RemovedGlyphs);
    }

    // Where the upright lines among the glyphs sit, to tell their underlines from other thin shapes.
    private static List<PdfParagraphRowSpan> Rows(ParagraphGlyph[] glyphs)
    {
        var rows = new List<PdfParagraphRowSpan>();
        foreach (ParagraphGlyph glyph in glyphs)
        {
            Matrix device = glyph.Glyph.Then(glyph.State.Ctm);
            if (Math.Abs(device.B) > 1e-6 || device.A <= 0) continue;
            double size = Math.Abs(glyph.State.Size * device.D);
            int index = rows.FindIndex(row => Math.Abs(row.Baseline - device.F) <= Math.Max(row.Size, size) * 0.35);
            if (index < 0) { rows.Add(new PdfParagraphRowSpan(glyph.Bounds.Left, glyph.Bounds.Right, device.F, size)); continue; }
            PdfParagraphRowSpan row = rows[index];
            rows[index] = new PdfParagraphRowSpan(Math.Min(row.Left, glyph.Bounds.Left), Math.Max(row.Right, glyph.Bounds.Right),
                size > row.Size ? device.F : row.Baseline, Math.Max(row.Size, size));
        }
        // Glyph boxes leave out side bearings, and an underline is as wide as the text with them.
        return rows.ConvertAll(row => new PdfParagraphRowSpan(row.Left - row.Size * 0.15, row.Right + row.Size * 0.15,
            row.Baseline, row.Size));
    }

    /// <summary>One clip around the content being drawn, and what has to change for moved text to show.</summary>
    private sealed class ClipLevel(ClipLevel? parent, PdfContentBounds box)
    {
        internal ClipLevel? Parent { get; } = parent;
        internal PdfContentBounds Box { get; } = box;
        // Set when the clip is one rectangle that its own path writes and nothing else uses.
        internal bool CanOpen { get; init; }
        internal Matrix Ctm { get; init; }
        internal int Start { get; init; }
        internal int Count { get; init; }
        // Where moved text needs the clip open, and what the clip cuts off.
        internal List<PdfContentBounds> Openings { get; } = [];
        internal List<PdfContentBounds> Cut { get; } = [];

        // The clip's own rectangle and one for each opening. All turn the same way, so together they
        // clip to their union.
        internal void Open(List<PdfContentInstruction> output)
        {
            if (Openings.Any(opening => Cut.Any(cut => Overlaps(cut, opening))))
                throw new NotSupportedException(MoveCutOff);
            Matrix inverse = Inverse(Ctm);
            var path = new List<PdfContentInstruction>();
            foreach (PdfContentBounds area in Openings.Prepend(Box))
            {
                PdfPoint[] corners = [inverse.Point(area.Left, area.Bottom), inverse.Point(area.Right, area.Top)];
                double left = corners.Min(point => point.X), bottom = corners.Min(point => point.Y);
                path.Add(Op("re", left, bottom, corners.Max(point => point.X) - left, corners.Max(point => point.Y) - bottom));
            }
            path.Add(Op("W"));
            path.Add(Op("n"));
            output.RemoveRange(Start, Count);
            output.InsertRange(Start, path);
        }
    }

    private const string MoveCutOff = "The text would be cut off there by the area it is clipped to.";

    /// <summary>Draws the glyphs a pass takes out again, each at the same distance from its old place.</summary>
    private sealed class TextRelocation(double offsetX, double offsetY, PageGeometry geometry,
        List<PdfParagraphRowSpan> rows)
    {
        private readonly List<(PdfContentBounds Source, PdfContentBounds Target)> _placed = [];
        private PdfContentBounds? _source;

        // Called for each glyph that moves and leaves a mark.
        internal void Take(TextState state, PdfContentBounds bounds)
        {
            if (state.SoftMasked || state.RenderMode > 3)
                throw new NotSupportedException("The text is part of a mask or a clip, so moving it would change the page around it.");
            _source = _source is { } taken ? PdfContentBounds.Union([taken, bounds]) : bounds;
        }

        // Called after each text-showing operator that lost glyphs. The items hold that operator's own
        // strings and spacing, with a gap of the same width wherever a glyph stayed behind, so one
        // matrix places all of them. The text position is put back for whatever follows.
        internal void Write(List<PdfContentInstruction> output, TextState state, Matrix start, Matrix text, Matrix line,
            List<PdfObject> items)
        {
            if (_source is { } source) Place(state, source);
            _source = null;
            (double x, double y) = Distance(state);
            output.Add(Op("Tm", start.A, start.B, start.C, start.D, start.E + x, start.F + y));
            output.Add(new PdfContentInstruction("TJ", 0, [new PdfArray(items)]));
            RestorePosition(output, state, text, line);
        }

        // An underline or a strikethrough drawn as its own thin shape goes with the line it belongs to.
        internal bool TryMoveRule(List<PdfContentInstruction> output, TextState state, List<PdfContentInstruction> path,
            PdfContentInstruction paint, PdfContentBounds area)
        {
            if (!IsUnderline(area, rows) && !rows.Any(row => area.Height < row.Size * 0.15
                && area.Bottom >= row.Baseline + row.Size * 0.15 && area.Top <= row.Baseline + row.Size * 0.5
                && area.Left >= row.Left - 1 && area.Right <= row.Right + 1)) return false;
            Place(state, area);
            (double x, double y) = Distance(state);
            output.Add(Op("q"));
            output.Add(Op("cm", 1, 0, 0, 1, x, y));
            output.AddRange(path);
            output.Add(paint);
            output.Add(Op("Q"));
            return true;
        }

        private (double X, double Y) Distance(TextState state)
        {
            Matrix inverse = Inverse(state.Ctm);
            return (inverse.A * offsetX + inverse.C * offsetY, inverse.B * offsetX + inverse.D * offsetY);
        }

        private void Place(TextState state, PdfContentBounds source)
        {
            PdfContentBounds target = new(source.Left + offsetX, source.Bottom + offsetY,
                source.Right + offsetX, source.Top + offsetY);
            if (!ClipHolds(new PdfContentBounds(0, 0, geometry.Width, geometry.Height), target))
                throw new NotSupportedException("The text would leave the page.");
            _placed.Add((source, target));
            // Glyph boxes leave out side bearings and slants, so an opening reaches a little past them.
            double reach = 0.5 + target.Height * 0.1;
            for (ClipLevel? clip = state.ClipLevel; clip is not null; clip = clip.Parent)
            {
                if (ClipHolds(clip.Box, target)) continue;
                if (!clip.CanOpen) throw new NotSupportedException(MoveCutOff);
                clip.Openings.Add(new PdfContentBounds(target.Left - reach, target.Bottom - reach,
                    target.Right + reach, target.Top + reach));
            }
        }

        // Called for everything that stays, with its full area, so a clip that has to open can tell
        // whether it would show something it was hiding.
        internal static void Keep(TextState state, PdfContentBounds? area)
        {
            PdfContentBounds shown = area ?? new PdfContentBounds(-1e9, -1e9, 1e9, 1e9);
            for (ClipLevel? clip = state.ClipLevel; clip is not null; clip = clip.Parent)
            {
                if (!ClipHolds(clip.Box, shown)) clip.Cut.Add(shown);
                shown = new PdfContentBounds(Math.Max(shown.Left, clip.Box.Left), Math.Max(shown.Bottom, clip.Box.Bottom),
                    Math.Min(shown.Right, clip.Box.Right), Math.Min(shown.Top, clip.Box.Top));
                if (shown.Width <= 0 || shown.Height <= 0) return;
            }
        }

        // Called for each fill, stroke, image and shading with the part that shows. One drawn after the
        // text can hide it in its new place. One that already lay over the old place let the text show,
        // and neither a thin rule nor a marker's see-through color hides letters.
        internal void Paint(TextState state, PdfContentBounds area)
        {
            if (state.BlendMode is "Multiply" or "Darken" || state.NonstrokingAlpha <= 0.5) return;
            foreach ((PdfContentBounds source, PdfContentBounds target) in _placed)
            {
                if (!Overlaps(area, target) || Inside(source, area)) continue;
                double width = Math.Min(area.Right, target.Right) - Math.Max(area.Left, target.Left);
                double height = Math.Min(area.Top, target.Top) - Math.Max(area.Bottom, target.Bottom);
                if (height < target.Height * 0.15 || width < target.Height * 0.4) continue;
                throw new NotSupportedException("Something drawn later on the page would cover the text there.");
            }
        }
    }

    // Puts the line matrix and the position along it back, for the content that follows in a text object.
    private static void RestorePosition(List<PdfContentInstruction> output, TextState state, Matrix text, Matrix line)
    {
        output.Add(Op("Tm", line.A, line.B, line.C, line.D, line.E, line.F));
        bool vertical = state.Font?.IsVertical == true;
        double axisX = vertical ? line.C : line.A, axisY = vertical ? line.D : line.B;
        double length = axisX * axisX + axisY * axisY;
        double moved = length > 0 ? ((text.E - line.E) * axisX + (text.F - line.F) * axisY) / length : 0;
        if (Math.Abs(moved) <= 1e-9) return;
        double scale = vertical ? state.Size : state.Size * state.Scale;
        if (scale == 0) throw new NotSupportedException("The text position cannot be restored at a zero font size.");
        output.Add(new PdfContentInstruction("TJ", 0, [new PdfArray([new PdfReal(-moved * 1000 / scale)])]));
    }
}
