using KillerPdf.Engine.Fonts;

namespace KillerPDF.Services;

/// <summary>A piece of one line in visual order. Right-to-left text stays in logical order, so the
/// caller places its text elements from the right and draws each one's <see cref="BidiLine.Mirrored"/>
/// glyph while keeping the typed character for copy and search.</summary>
internal readonly record struct BidiRun(string Text, bool RightToLeft);

/// <summary>
/// Orders saved text lines the way the overlay's left-to-right TextBlock shows them (#435). The
/// algorithm lives in the engine (<see cref="PdfBidiText"/>), which also uses it for the form field
/// and annotation text it draws, so both agree on how a line reads.
/// </summary>
internal static class BidiLine
{
    internal static IReadOnlyList<BidiRun> VisualRuns(string line) => VisualRuns(line, 0, line.Length);

    /// <summary>The runs of the wrapped line that starts at <paramref name="start"/> in its hard
    /// paragraph, in visual order.</summary>
    internal static IReadOnlyList<BidiRun> VisualRuns(string paragraph, int start, int length) =>
        [.. PdfBidiText.VisualRuns(paragraph, start, length).Select(run => new BidiRun(run.Text, run.RightToLeft))];

    /// <summary>The glyph a right-to-left run draws for an element: its Bidi_Mirroring_Glyph pair
    /// when it has one (UAX #9 L4), otherwise the element itself.</summary>
    internal static string Mirrored(string element) => PdfBidiText.Mirrored(element);
}
