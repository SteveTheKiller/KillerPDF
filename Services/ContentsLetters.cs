using System.Text;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Services;

/// <summary>Fonts from this computer or phone for what a contents page prints in a script the engine's own font lacks, such as
/// Chinese, Arabic or Hindi.</summary>
internal static class ContentsLetters
{
    /// <summary>One for every document, since the fonts it opens stay in memory with it.</summary>
    internal static PdfLetterLayout Layout()
    {
        var fonts = new OfficeFonts { Shapes = true };
        return (text, size, bold, italic) => Place(fonts, text, size, bold, italic);
    }

    private static PdfPlacedLine Place(OfficeFonts fonts, string text, double size, bool bold, bool italic)
    {
        var style = new OfficeRunStyle("Arial", size, bold, italic);
        fonts.Segments(text, style);
        Rune[] missing = [.. text.EnumerateRunes().Distinct().Intersect(fonts.Missing)];
        string drawn = missing.Length == 0 ? text
            : string.Concat(text.EnumerateRunes().Select(rune => missing.Contains(rune) ? "?" : rune.ToString()));
        var letters = new List<PdfPlacedLetters>();
        foreach (OfficePiece piece in fonts.Line(drawn, style, OfficeFonts.StartsRightToLeft(text), text))
            foreach (OfficeCluster cluster in piece.Clusters ?? OfficeFonts.Letters(piece.Text, piece.Font, size))
                letters.Add(new PdfPlacedLetters(piece.Font, cluster.Text, cluster.Glyphs, cluster.Advance));
        return new PdfPlacedLine(letters, missing);
    }
}
