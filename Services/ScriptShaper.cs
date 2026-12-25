using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Services;

/// <summary>Gives the letters of one font face the shapes and places they have next to each other: joined Arabic, stacked
/// Khmer, Thai marks one above the other. Windows does the work, through the text layout this app draws with on screen.
/// Linux/Platform/ScriptShaper.cs is the same for Linux.</summary>
internal sealed class ScriptShaper
{
    // Laid out this large, so that the widths come back exact, and scaled down.
    private const double Em = 1000;
    private readonly Typeface _typeface;
    private readonly GlyphTypeface _glyphs;

    private ScriptShaper(Typeface typeface, GlyphTypeface glyphs) => (_typeface, _glyphs) = (typeface, glyphs);

    /// <summary>The shaper for a face, or null when Windows can't read it as it is in the file.</summary>
    internal static ScriptShaper? Open(InstalledFontCatalog.FaceSource face)
    {
        if (face.Path is null) return null;
        try
        {
            foreach (Typeface typeface in Fonts.GetTypefaces(face.Path))
                if (typeface.TryGetGlyphTypeface(out GlyphTypeface glyphs) && glyphs.StyleSimulations == StyleSimulations.None
                    && (int.TryParse(glyphs.FontUri.Fragment.TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out int index) ? index : 0) == face.Index)
                    return new ScriptShaper(typeface, glyphs);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or FormatException) { }
        return null;
    }

    /// <summary>The letters in the order they are drawn from left to right, or null when the text can't be laid out in this
    /// face alone.</summary>
    internal List<OfficeCluster>? Shape(string text, bool rightToLeft, double size)
    {
        var properties = new RunProperties(_typeface);
        using TextFormatter formatter = TextFormatter.Create(TextFormattingMode.Ideal);
        using TextLine line = formatter.FormatLine(new Source(text, properties), 0, 0, new ParagraphProperties(properties, rightToLeft), null);
        var clusters = new List<OfficeCluster>();
        var shaped = new StringBuilder();
        foreach (IndexedGlyphRun indexed in line.GetIndexedGlyphRuns())
        {
            GlyphRun run = indexed.GlyphRun;
            // Another face stepped in for a letter, or part of the text runs the other way.
            if (run.GlyphTypeface.FontUri != _glyphs.FontUri || run.GlyphIndices.Contains((ushort)0) || run.BidiLevel % 2 == 1 != rightToLeft) return null;
            string characters = string.Concat(run.Characters);
            shaped.Append(characters);
            for (int first = 0; first < characters.Length;)
            {
                int end = first + 1;
                while (end < characters.Length && Glyph(run, end) == Glyph(run, first)) end++;
                clusters.Add(Cluster(run, characters[first..end], Glyph(run, first), end < characters.Length ? Glyph(run, end) : run.GlyphIndices.Count,
                    rightToLeft, size / Em));
                first = end;
            }
        }
        if (shaped.ToString() != text) return null;
        if (rightToLeft) clusters.Reverse();
        return clusters;
    }

    private static int Glyph(GlyphRun run, int character) => run.ClusterMap is { Count: > 0 } map ? map[character] : character;

    // Offsets count in the direction the text runs, and a letter that runs from right to left ends where the last one began.
    private static OfficeCluster Cluster(GlyphRun run, string text, int first, int end, bool rightToLeft, double scale)
    {
        double advance = 0;
        for (int index = first; index < end; index++) advance += run.AdvanceWidths[index];
        double pen = rightToLeft ? advance : 0;
        var glyphs = new List<PdfPositionedGlyph>(end - first);
        for (int index = first; index < end; index++)
        {
            Point offset = run.GlyphOffsets is { Count: > 0 } offsets ? offsets[index] : default;
            if (rightToLeft) pen -= run.AdvanceWidths[index];
            glyphs.Add(new PdfPositionedGlyph(run.GlyphIndices[index], (rightToLeft ? pen - offset.X : pen + offset.X) * scale, offset.Y * scale));
            if (!rightToLeft) pen += run.AdvanceWidths[index];
        }
        return new OfficeCluster(text, glyphs, advance * scale);
    }

    private sealed class RunProperties(Typeface typeface) : TextRunProperties
    {
        public override Typeface Typeface => typeface;
        public override double FontRenderingEmSize => Em;
        public override double FontHintingEmSize => Em;
        public override TextDecorationCollection? TextDecorations => null;
        public override Brush ForegroundBrush => Brushes.Black;
        public override Brush? BackgroundBrush => null;
        public override CultureInfo CultureInfo => CultureInfo.InvariantCulture;
        public override TextEffectCollection? TextEffects => null;
    }

    private sealed class ParagraphProperties(TextRunProperties run, bool rightToLeft) : TextParagraphProperties
    {
        public override FlowDirection FlowDirection => rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => true;
        public override TextRunProperties DefaultTextRunProperties => run;
        public override TextWrapping TextWrapping => TextWrapping.NoWrap;
        public override TextMarkerProperties? TextMarkerProperties => null;
        public override double Indent => 0;
    }

    private sealed class Source(string text, TextRunProperties run) : TextSource
    {
        public override TextRun GetTextRun(int index) =>
            index >= text.Length ? new TextEndOfParagraph(1) : new TextCharacters(text, index, text.Length - index, run);
        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int index) =>
            new(0, new CultureSpecificCharacterBufferRange(CultureInfo.InvariantCulture, CharacterBufferRange.Empty));
        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int index) => index;
    }
}
