using System.Runtime.InteropServices;
using System.Text;
using HarfBuzzSharp;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Services
{
    /// <summary>Gives the letters of one font face the shapes and places they have next to each other: joined Arabic, stacked
    /// Khmer, Thai marks one above the other. HarfBuzz does the work, which Avalonia brings for the text on screen.
    /// Services/ScriptShaper.cs is the same for Windows.</summary>
    internal sealed class ScriptShaper
    {
        private readonly HarfBuzzSharp.Font _font;
        private readonly double _unitsPerEm;

        private ScriptShaper(HarfBuzzSharp.Font font, double unitsPerEm) => (_font, _unitsPerEm) = (font, unitsPerEm);

        /// <summary>The shaper for a face, or null when HarfBuzz finds no letters in it.</summary>
        internal static ScriptShaper? Open(InstalledFontCatalog.FaceSource source)
        {
            // HarfBuzz takes its own copy. Blob.FromStream would let it read an array that is given away again.
            GCHandle bytes = GCHandle.Alloc(source.Bytes, GCHandleType.Pinned);
            using Blob blob = new(bytes.AddrOfPinnedObject(), source.Bytes.Length, MemoryMode.Duplicate);
            bytes.Free();
            var face = new Face(blob, 0);
            if (face.GlyphCount == 0 || face.UnitsPerEm == 0) { face.Dispose(); return null; }
            var font = new HarfBuzzSharp.Font(face);
            font.SetScale(face.UnitsPerEm, face.UnitsPerEm);
            font.SetFunctionsOpenType();
            return new ScriptShaper(font, face.UnitsPerEm);
        }

        /// <summary>The letters in the order they are drawn from left to right, or null when the face can't draw them all.</summary>
        internal List<OfficeCluster>? Shape(string text, bool rightToLeft, double size)
        {
            using var buffer = new HarfBuzzSharp.Buffer { Direction = rightToLeft ? Direction.RightToLeft : Direction.LeftToRight };
            buffer.AddUtf16(text);
            // Latin letters or signs in front of the word don't decide its script.
            foreach (Rune rune in text.EnumerateRunes())
            {
                Script script = UnicodeFunctions.Default.GetScript(rune.Value);
                if (script == Script.Latin || script == Script.Common || script == Script.Inherited || script == Script.Unknown) continue;
                buffer.Script = script;
                break;
            }
            buffer.GuessSegmentProperties();
            _font.Shape(buffer);

            GlyphInfo[] infos = buffer.GlyphInfos;
            GlyphPosition[] positions = buffer.GlyphPositions;
            if (infos.Length == 0 || infos.Any(info => info.Codepoint is 0 or > ushort.MaxValue)) return null;
            double scale = size / _unitsPerEm;
            int[] starts = [.. infos.Select(info => (int)info.Cluster).Distinct().Order()];
            var clusters = new List<OfficeCluster>(starts.Length);
            for (int first = 0; first < infos.Length;)
            {
                int start = (int)infos[first].Cluster, end = first;
                var glyphs = new List<PdfPositionedGlyph>();
                double pen = 0;
                for (; end < infos.Length && infos[end].Cluster == start; end++)
                {
                    glyphs.Add(new PdfPositionedGlyph((ushort)infos[end].Codepoint, (pen + positions[end].XOffset) * scale, positions[end].YOffset * scale));
                    pen += positions[end].XAdvance;
                }
                int next = Array.IndexOf(starts, start) + 1;
                clusters.Add(new OfficeCluster(text[start..(next < starts.Length ? starts[next] : text.Length)], glyphs, pen * scale));
                first = end;
            }
            return clusters;
        }
    }
}
