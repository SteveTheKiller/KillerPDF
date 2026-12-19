using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

internal static class PdfTextEditPlacement
{
    /// <summary>
    /// The letter a replacement line takes its left origin, baseline, size and font from: the
    /// first glyph drawn in the line's leftmost word. Text editing and Find and Replace both use
    /// it, so the two place a replacement the same way. Drawing order, not reading order: Hebrew
    /// drawn left to right reads from its rightmost glyph.
    /// </summary>
    public static PdfExtractedLetter? OriginLetter(PdfExtractedWord word) =>
        word.DrawnLetters.Count > 0 ? word.DrawnLetters[0] : null;

    public static double LeftFromOrigin(
        double sourceOrigin, double borderInset, double paddingLeft, double fallbackLeft)
    {
        if (!double.IsFinite(sourceOrigin)
            || !double.IsFinite(borderInset) || borderInset < 0
            || !double.IsFinite(paddingLeft) || paddingLeft < 0)
        {
            return fallbackLeft;
        }

        return sourceOrigin - borderInset - paddingLeft;
    }

    /// <summary>The right edge of a box whose text is right-aligned and ends where the line ends. That is where the
    /// last letter ends, not its ink: the ink of a 1 stops well short of it.</summary>
    public static double RightFromEnd(
        double sourceEnd, double borderInset, double paddingRight, double fallbackRight)
    {
        if (!double.IsFinite(sourceEnd)
            || !double.IsFinite(borderInset) || borderInset < 0
            || !double.IsFinite(paddingRight) || paddingRight < 0)
        {
            return fallbackRight;
        }

        return sourceEnd + borderInset + paddingRight;
    }

    public static double TopFromBaseline(
        double sourceBaseline, double normalizedFontBaseline, double fontSize,
        double borderInset, double fallbackTop)
    {
        if (!double.IsFinite(sourceBaseline)
            || !double.IsFinite(normalizedFontBaseline) || normalizedFontBaseline <= 0
            || !double.IsFinite(fontSize) || fontSize <= 0
            || !double.IsFinite(borderInset) || borderInset < 0)
        {
            return fallbackTop;
        }

        return sourceBaseline - normalizedFontBaseline * fontSize - borderInset;
    }
}
