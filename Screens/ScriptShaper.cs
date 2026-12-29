using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.TextFormatting;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Services
{
    /// <summary>Gives the letters of one font face the shapes and places they have next to each other, through the text layout
    /// this app draws with on screen. Services/ScriptShaper.cs is the same for Windows, Linux/Platform/ScriptShaper.cs for Linux.</summary>
    internal sealed class ScriptShaper
    {
        // Laid out this large, so that the widths come back exact, and scaled down.
        private const double Em = 1000;
        private readonly GlyphTypeface _face;

        private ScriptShaper(GlyphTypeface face) => _face = face;

        /// <summary>The shaper for a face, or null when Avalonia can't read it.</summary>
        internal static ScriptShaper? Open(InstalledFontCatalog.FaceSource source) =>
            new Faces().TryAddGlyphTypeface(new MemoryStream(source.Bytes, writable: false), out GlyphTypeface? face) && face != null
                ? new ScriptShaper(face) : null;

        /// <summary>The letters in the order they are drawn from left to right, or null when the face can't draw them all.</summary>
        internal List<OfficeCluster>? Shape(string text, bool rightToLeft, double size)
        {
            ShapedBuffer shaped = TextShaper.Current.ShapeText(text.AsMemory(),
                new TextShaperOptions(_face, Em, (sbyte)(rightToLeft ? 1 : 0), CultureInfo.InvariantCulture));
            GlyphInfo[] glyphs = [.. shaped];
            if (glyphs.Length == 0 || glyphs.Any(glyph => glyph.GlyphIndex == 0)) return null;
            double scale = size / Em;
            int[] starts = [.. glyphs.Select(glyph => glyph.GlyphCluster).Distinct().Order()];
            var clusters = new List<OfficeCluster>(starts.Length);
            for (int first = 0; first < glyphs.Length;)
            {
                int start = glyphs[first].GlyphCluster;
                var placed = new List<PdfPositionedGlyph>();
                double pen = 0;
                for (; first < glyphs.Length && glyphs[first].GlyphCluster == start; first++)
                {
                    // Avalonia counts down the screen, a page counts up.
                    placed.Add(new PdfPositionedGlyph(glyphs[first].GlyphIndex, (pen + glyphs[first].GlyphOffset.X) * scale, -glyphs[first].GlyphOffset.Y * scale));
                    pen += glyphs[first].GlyphAdvance;
                }
                int next = Array.IndexOf(starts, start) + 1;
                clusters.Add(new OfficeCluster(text[start..(next < starts.Length ? starts[next] : text.Length)], placed, pen * scale));
            }
            return clusters;
        }

        private sealed class Faces : FontCollectionBase
        {
            public override Uri Key { get; } = new("fonts:KillerPDF-Page");
        }
    }
}
