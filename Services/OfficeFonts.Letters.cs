using System.Globalization;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Fonts;

namespace KillerPDF.Services;

// Document to PDF (#74): which way a piece of text runs and what its letters look like next to each other.

/// <summary>Letters drawn as one, with the text they stand for. The glyphs are placed from the cluster's left edge on the
/// baseline, in points, up being positive.</summary>
internal sealed record OfficeCluster(string Text, IReadOnlyList<PdfPositionedGlyph> Glyphs, double Advance);

/// <summary>A piece of text in one font and one direction, measured. The clusters are in the order they are drawn from left
/// to right, and there are none for text that is simply one letter after the other.</summary>
internal sealed record OfficePiece(string Text, TrueTypeFont Font, int Level, IReadOnlyList<OfficeCluster>? Clusters, double Width);

internal sealed partial class OfficeFonts
{
    private readonly Dictionary<TrueTypeFont, Lazy<ScriptShaper?>> _shapers = [];
    private readonly Dictionary<(string Text, TrueTypeFont Font, double Size, bool RightToLeft), IReadOnlyList<OfficeCluster>> _clusters = [];

    /// <summary>True when the text has a letter or mark that can run from right to left.</summary>
    internal static bool MayRunLeft(string text)
    {
        ReadOnlySpan<char> span = text;
        return span.IndexOfAnyInRange('\u0590', '\u08FF') >= 0 || span.IndexOfAnyInRange('\uFB1D', '\uFEFC') >= 0
            || span.IndexOfAnyInRange('\uD802', '\uD83B') >= 0 || span.Contains('\u200F');
    }

    /// <summary>The direction a cell without one of its own reads in: that of its first letter.</summary>
    internal static bool StartsRightToLeft(string text)
    {
        if (!MayRunLeft(text)) return false;
        int[] levels = PdfBidiText.Levels(text, false);
        for (int index = 0; index < text.Length;)
        {
            Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out int length);
            if (Rune.IsLetter(rune)) return levels[index] == 1;
            index += length;
        }
        return false;
    }

    /// <summary>The text cut where its level changes. <paramref name="start"/> is where it begins in the levels.</summary>
    internal static IEnumerable<(string Text, int Level)> Runs(string text, int[] levels, int start)
    {
        for (int index = 0; index < text.Length;)
        {
            int end = index + 1;
            while (end < text.Length && levels[start + end] == levels[start + index]) end++;
            yield return (text[index..end], levels[start + index]);
            index = end;
        }
    }

    internal OfficePiece Piece(string text, TrueTypeFont font, double size, int level)
    {
        IReadOnlyList<OfficeCluster>? clusters = Clusters(text, font, size, level % 2 == 1);
        return new OfficePiece(text, font, level, clusters, clusters?.Sum(cluster => cluster.Advance) ?? Width(text, font, size));
    }

    /// <summary>One line that is a paragraph of its own, such as a cell's, in the order it is drawn from left to right.</summary>
    internal List<OfficePiece> Line(string text, OfficeRunStyle style, bool rightToLeft, string? context = null)
    {
        var segments = Segments(text, style, context ?? text);
        string whole = string.Concat(segments.Select(segment => segment.Text));
        int[] levels = rightToLeft || MayRunLeft(whole) ? PdfBidiText.Levels(whole, rightToLeft) : new int[whole.Length];
        // The spaces at the end of a line stay at its end.
        for (int index = whole.Length - 1; index >= 0 && whole[index] == ' '; index--) levels[index] = rightToLeft ? 1 : 0;
        var pieces = new List<OfficePiece>();
        int start = 0;
        foreach ((string segment, TrueTypeFont font) in segments)
        {
            foreach ((string piece, int level) in Runs(segment, levels, start)) pieces.Add(Piece(piece, font, style.DrawSize, level));
            start += segment.Length;
        }
        return [.. PdfBidiText.DrawnOrder([.. pieces.Select(piece => piece.Level)]).Select(index => pieces[index])];
    }

    /// <summary>What draws a piece at a place on the page.</summary>
    internal static OfficeDrawOp Op(OfficePiece piece, OfficeRunStyle style, double x, double baseline) => piece.Clusters is null
        ? new OfficeTextOp(x, baseline, piece.Text, piece.Font, style.DrawSize, style.Color)
        : new OfficeGlyphsOp(x, baseline, piece.Clusters, piece.Font, style.DrawSize, style.Color);

    // Null when the letters are drawn one after the other from left to right, as in Latin text.
    private IReadOnlyList<OfficeCluster>? Clusters(string text, TrueTypeFont font, double size, bool rightToLeft)
    {
        if (!rightToLeft && !text.EnumerateRunes().Any(Joins)) return null;
        var key = (text, font, size, rightToLeft);
        if (!_clusters.TryGetValue(key, out IReadOnlyList<OfficeCluster>? clusters))
            _clusters[key] = clusters = _shapers.GetValueOrDefault(font)?.Value?.Shape(text, rightToLeft, size) ?? Letters(text, font, size, rightToLeft);
        return clusters;
    }

    /// <summary>The letters as they are on their own, each with its marks, in the order they are drawn from left to right.</summary>
    internal static List<OfficeCluster> Letters(string text, TrueTypeFont font, double size, bool rightToLeft = false)
    {
        var clusters = new List<OfficeCluster>();
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            string element = elements.GetTextElement(), drawn = rightToLeft ? PdfBidiText.Mirrored(element) : element;
            if (font.GetGlyphId(char.ConvertToUtf32(drawn, 0)) == 0) drawn = element;
            var glyphs = new List<PdfPositionedGlyph>();
            double x = 0;
            foreach (Rune rune in drawn.EnumerateRunes())
            {
                ushort glyph = font.GetGlyphId(rune.Value);
                if (glyph == 0) continue;
                glyphs.Add(new PdfPositionedGlyph(glyph, x, 0));
                x += font.GetPdfAdvanceWidth(glyph) * size / 1000d;
            }
            if (glyphs.Count > 0) clusters.Add(new OfficeCluster(element, glyphs, x));
        }
        if (rightToLeft) clusters.Reverse();
        return clusters;
    }

    /// <summary>True for a cluster that is one glyph on the baseline with the font's own width.</summary>
    internal static bool IsPlain(OfficeCluster cluster, TrueTypeFont font, double size) =>
        cluster.Glyphs is [{ X: > -0.001 and < 0.001, Y: > -0.001 and < 0.001 } only]
        && Math.Abs(cluster.Advance - font.GetPdfAdvanceWidth(only.GlyphId) * size / 1000d) < 0.001 * size;
}
