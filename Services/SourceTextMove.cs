using System.Text;
using System.Windows;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>A line or a paragraph of the page's own text picked to be moved. Region is in page points
/// from the crop box's lower left corner; Text is what it held when it was picked.</summary>
internal sealed record SourceTextPick(PdfContentBounds Region, string Text, bool Paragraph)
{
    /// <summary>The same text after it moved.</summary>
    public SourceTextPick Shifted(double x, double y) =>
        this with { Region = new PdfContentBounds(Region.Left + x, Region.Bottom + y, Region.Right + x, Region.Top + y) };
}

/// <summary>Decisions behind dragging the page's own text (#565), kept apart from the viewer so they can be tested.</summary>
internal static class SourceTextMove
{
    // The room around the glyphs the Text tool's line edit uses too.
    private const double Padding = 0.5;

    /// <summary>The line under a page point, or null when the point is not on text.</summary>
    internal static SourceTextPick? LineAt(PageTextRuns runs, double x, double y)
    {
        if (runs.NativeSourceText is not null) return null;
        RunLine? line = runs.Lines.FirstOrDefault(line => Holds(line, 0)) ?? runs.Lines.FirstOrDefault(line => Holds(line, 2));
        return line is null ? null : PickOf(runs, line);

        bool Holds(RunLine line, double slop) => x >= line.Left - slop && x <= line.Right + slop
            && y >= line.Bottom - slop && y <= line.Top + slop;
    }

    /// <summary>The line the keyboard picks after <paramref name="current"/>, going around at the end of the page. With
    /// none picked yet it is the first one in view, or the page's first when no line is. Null on a page without text.</summary>
    internal static SourceTextPick? NextLine(PageTextRuns runs, SourceTextPick? current, Func<PdfContentBounds, bool> inView)
    {
        if (runs.NativeSourceText is not null) return null;
        SourceTextPick[] lines = [.. runs.Lines.Select(line => PickOf(runs, line)).Where(pick => pick.Text.Length > 0)];
        if (lines.Length == 0) return null;
        if (current is null) return lines.FirstOrDefault(pick => inView(pick.Region)) ?? lines[0];
        double x = (current.Region.Left + current.Region.Right) / 2, y = (current.Region.Bottom + current.Region.Top) / 2;
        return lines[(Array.FindIndex(lines, pick => Contains(pick.Region, x, y)) + 1) % lines.Length];
    }

    private static SourceTextPick PickOf(PageTextRuns runs, RunLine line)
    {
        var region = new PdfContentBounds(line.Left - Padding, line.Bottom - Padding, line.Right + Padding, line.Top + Padding);
        return new SourceTextPick(region, TextIn(runs, region), Paragraph: false);
    }

    /// <summary>The paragraph a line belongs to, or null when it is on its own.</summary>
    internal static SourceTextPick? ParagraphAround(PageTextRuns runs, IEnumerable<PdfParagraphCandidate> candidates,
        SourceTextPick line)
    {
        PdfContentBounds at = line.Region;
        double x = (at.Left + at.Right) / 2, y = (at.Bottom + at.Top) / 2;
        PdfParagraphCandidate? found = candidates
            .Where(candidate => Contains(candidate.SourceRegion, x, y) && candidate.SourceRegion.Height > at.Height * 1.2)
            .MinBy(candidate => candidate.SourceRegion.Width * candidate.SourceRegion.Height);
        return found is null ? null
            : new SourceTextPick(found.SourceRegion, TextIn(runs, found.SourceRegion), Paragraph: true);
    }

    /// <summary>The characters whose middle lies in the area, without spaces, to tell whether the text is still the same.</summary>
    internal static string TextIn(PageTextRuns runs, PdfContentBounds region)
    {
        var text = new StringBuilder();
        foreach (RunChar character in runs.Chars)
        {
            if (string.IsNullOrWhiteSpace(character.Value)) continue;
            PdfContentBounds box = TextRunService.CharacterBounds(character, runs.Lines[character.Line]);
            if (Contains(region, (box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2)) text.Append(character.Value);
        }
        return text.ToString();
    }

    /// <summary>A drag on the page as it is shown, in points of the unturned page.</summary>
    internal static (double X, double Y) PageOffset(Vector drag, double pageWidth, double pageHeight,
        double canvasWidth, double canvasHeight, int rotation)
    {
        var from = RedactionGeometry.CanvasPointToPage(new Point(0, 0), pageWidth, pageHeight, canvasWidth, canvasHeight, rotation);
        var to = RedactionGeometry.CanvasPointToPage(new Point(drag.X, drag.Y), pageWidth, pageHeight, canvasWidth, canvasHeight, rotation);
        return (to.X - from.X, to.Y - from.Y);
    }

    /// <summary>Whether the outline still lies on its page after the drag.</summary>
    internal static bool StaysOnPage(Rect frame, Vector drag, double canvasWidth, double canvasHeight) =>
        frame.Left + drag.X >= 0 && frame.Top + drag.Y >= 0
        && frame.Right + drag.X <= canvasWidth && frame.Bottom + drag.Y <= canvasHeight;

    /// <summary>Whether a cover or a redaction mark lies over the text. Moving the text out from under one
    /// would show or keep what it is there to hide or remove.</summary>
    internal static bool IsCovered(PdfContentBounds text, IEnumerable<PdfContentBounds> covers) =>
        covers.Any(cover => cover.Right > text.Left && cover.Left < text.Right && cover.Top > text.Bottom && cover.Bottom < text.Top);

    private static bool Contains(PdfContentBounds area, double x, double y) =>
        x >= area.Left && x <= area.Right && y >= area.Bottom && y <= area.Top;
}
