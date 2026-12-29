using System.Text;
using KillerPdf.Engine.Fonts;

namespace KillerPdf.Engine.Authoring;

/// <summary>Letters drawn as one, with the text they stand for, in a font of the host's choice.</summary>
/// <param name="Font">The font the glyphs are from. Its outlines are drawn as shapes when it can only go into a file whole.</param>
/// <param name="Text">What copying, searching and reading aloud give for these letters.</param>
/// <param name="Glyphs">The glyphs, placed from the letters' left edge on the baseline, in points, up being positive.</param>
/// <param name="Advance">How far the next letters stand to the right, in points.</param>
public sealed record PdfPlacedLetters(TrueTypeFont Font, string Text, IReadOnlyList<PdfPositionedGlyph> Glyphs, double Advance)
{
    /// <summary>True when a font's letters can go on a page: it may be embedded, and it can either be cut down to the letters
    /// used or has outlines that can be read. Those of a variable PostScript font (CFF2) can't.</summary>
    public static bool CanDraw(TrueTypeFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return font.EmbeddingAllowed && (!font.HasCffOutlines || new TrueTypeOutlineReader(font, cff: true).HasReadableOutlines);
    }
}

/// <summary>One line of text in fonts of the host's choice.</summary>
/// <param name="Letters">The letters, in the order they are drawn from left to right.</param>
/// <param name="Missing">The characters no font has. The host puts a question mark in their place.</param>
public sealed record PdfPlacedLine(IReadOnlyList<PdfPlacedLetters> Letters, IReadOnlyList<Rune> Missing)
{
    /// <summary>Gets how wide the line is, in points.</summary>
    public double Width => Letters.Sum(letters => letters.Advance);
}

/// <summary>Chooses fonts for one line of text and places its letters. Null when the host has nothing better than the font the
/// engine carries.</summary>
public delegate PdfPlacedLine? PdfLetterLayout(string text, double fontSize, bool bold, bool italic);

/// <summary>Draws letters a host placed. A font that can be cut down to the letters used goes into the file. The outlines of any
/// other are drawn as shapes, with the text in invisible letters on the same place.</summary>
internal sealed class PdfPlacedLetterWriter
{
    private readonly Dictionary<TrueTypeFont, TrueTypeOutlineReader> _outlines = [];

    // Any letter does, since only the text it stands for is ever read.
    private readonly TrueTypeFont _unseen = PdfStandardFontSubstitutes.Find("Helvetica");

    /// <summary>Draws the letters with their first one's left edge at a place on the baseline, in the current fill color.</summary>
    internal void Draw(PdfContentStreamBuilder content, IReadOnlyList<PdfPlacedLetters> line, double x, double y, double fontSize)
    {
        foreach (PdfPlacedLetters letters in line)
        {
            if (letters.Glyphs.Count > 0 && letters.Text.Length > 0)
            {
                if (letters.Font.HasCffOutlines || !letters.Font.SubsettingAllowed) DrawShapes(content, letters, x, y, fontSize);
                else content.DrawGlyphCluster(letters.Font, fontSize, letters.Text,
                    [.. letters.Glyphs.Select(glyph => glyph with { X = Place(x + glyph.X), Y = Place(y + glyph.Y) })]);
            }
            x += letters.Advance;
        }
    }

    // A thousandth of a point, not seventeen digits per number.
    private static double Place(double value) => Math.Round(value, 3);

    private void DrawShapes(PdfContentStreamBuilder content, PdfPlacedLetters letters, double x, double y, double fontSize)
    {
        ushort glyph = _unseen.GetGlyphId('n');
        double width = _unseen.GetPdfAdvanceWidth(glyph) * fontSize / 1000d;
        content.SaveState().BeginText().SetFont(_unseen, fontSize)
            .SetHorizontalTextScale(letters.Advance > 0 ? Place(letters.Advance / width * 100) : 100)
            .SetTextRenderingMode(PdfTextRenderingMode.Invisible)
            .MoveText(Place(x), Place(y)).ShowGlyph(glyph, letters.Text).EndText().RestoreState();

        if (!_outlines.TryGetValue(letters.Font, out TrueTypeOutlineReader? reader))
            _outlines.Add(letters.Font, reader = new TrueTypeOutlineReader(letters.Font, cff: true));
        bool drawn = false;
        foreach (PdfPositionedGlyph placed in letters.Glyphs)
            foreach (PdfGlyphContour contour in reader.Outline(placed.GlyphId)?.Contours ?? [])
                drawn |= Trace(content, contour, x + placed.X, y + placed.Y, fontSize / 1000d);
        if (drawn) content.Fill();
    }

    // Outlines are given in thousandths. Two quadratic control points in a row have a point of the curve halfway between them.
    private static bool Trace(PdfContentStreamBuilder content, PdfGlyphContour contour, double x, double y, double scale)
    {
        IReadOnlyList<PdfGlyphPoint> points = contour.Points;
        int count = points.Count;
        if (count < 3) return false;
        int first = 0;
        while (first < count && !points[first].OnCurve) first++;
        PdfGlyphPoint start = first < count ? points[first] : Middle(points[^1], points[0]);
        if (first == count) first = -1;
        PdfGlyphPoint current = start;
        content.MoveTo(X(start), Y(start));
        for (int step = 1, last = first < 0 ? count : count - 1; step <= last;)
        {
            PdfGlyphPoint point = At(step);
            if (point.OnCurve)
            {
                content.LineTo(X(point), Y(point));
                (current, step) = (point, step + 1);
            }
            else if (point.IsCubicControl)
            {
                PdfGlyphPoint second = At(step + 1), end = step + 2 <= last ? At(step + 2) : start;
                content.CurveTo(X(point), Y(point), X(second), Y(second), X(end), Y(end));
                (current, step) = (end, step + 3);
            }
            else
            {
                PdfGlyphPoint next = step < last ? At(step + 1) : start;
                PdfGlyphPoint end = next.OnCurve ? next : Middle(point, next);
                content.CurveTo(X(Toward(current, point)), Y(Toward(current, point)), X(Toward(end, point)), Y(Toward(end, point)), X(end), Y(end));
                (current, step) = (end, step + (next.OnCurve ? 2 : 1));
            }
        }
        content.ClosePath();
        return true;

        PdfGlyphPoint At(int step) => points[(first + step) % count];
        double X(PdfGlyphPoint point) => Place(x + point.X * scale);
        double Y(PdfGlyphPoint point) => Place(y + point.Y * scale);
        static PdfGlyphPoint Middle(PdfGlyphPoint a, PdfGlyphPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2, true);
        // The cubic curve with the same shape has its control points two thirds of the way to the quadratic one.
        static PdfGlyphPoint Toward(PdfGlyphPoint from, PdfGlyphPoint control) =>
            new(from.X + (control.X - from.X) * 2 / 3, from.Y + (control.Y - from.Y) * 2 / 3, false);
    }
}
