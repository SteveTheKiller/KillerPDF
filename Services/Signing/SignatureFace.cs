using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Rendering;

namespace KillerPDF.Services.Signing
{
    /// <summary>A part of a page as it is shown, in points from its top left corner.</summary>
    internal readonly record struct SignaturePart(double X, double Y, double Width, double Height);

    /// <summary>A handwritten signature: its own size, and how it is drawn from its lower left corner.</summary>
    internal sealed record SignatureHand(double Width, double Height, Action<PdfContentStreamBuilder> Draw);

    /// <summary>What a visible signature shows. <paramref name="Font"/> gives a font that has a line's letters.
    /// <paramref name="Shaped"/> gives a picture of the whole text, its size and the room it has, for scripts whose
    /// letters change with their neighbors, which only the system can write.</summary>
    internal sealed record VisibleLook(string Text, double FontSize, Func<string, TrueTypeFont?> Font,
        SignatureHand? Hand = null, Func<string, double, double, double, PdfImage?>? Shaped = null);

    /// <summary>Draws a visible signature. The picture shown while it is placed and the signature in the file are
    /// the same drawing, on every system.</summary>
    internal static class SignatureFace
    {
        internal const double MinWidth = 72, MinHeight = 36, Margin = 36, MinFontSize = 6, MaxFontSize = 72;
        private const double Pad = 8, LineHeight = 1.25;

        // ---- Where it goes ----

        /// <summary>A page's size in points as it is shown, turned the way the page says.</summary>
        internal static (double Width, double Height) Shown(PdfPageInformation page) => page.Rotation is 90 or 270
            ? (page.PhysicalHeight, page.PhysicalWidth) : (page.PhysicalWidth, page.PhysicalHeight);

        /// <summary>The part moved and sized so that it is on the page and big enough to read.</summary>
        internal static SignaturePart Keep(PdfPageInformation page, SignaturePart part)
        {
            var (across, down) = Shown(page);
            double width = Math.Min(Math.Max(part.Width, MinWidth), across), height = Math.Min(Math.Max(part.Height, MinHeight), down);
            return new(Math.Clamp(part.X, 0, across - width), Math.Clamp(part.Y, 0, down - height), width, height);
        }

        /// <summary>The part of this size in a corner of the page, half an inch from its edges.</summary>
        internal static SignaturePart Corner(PdfPageInformation page, bool right, bool top, double width, double height)
        {
            var (across, down) = Shown(page);
            width = Math.Min(width, Math.Max(MinWidth, across - 2 * Margin));
            height = Math.Min(height, Math.Max(MinHeight, down - 2 * Margin));
            return Keep(page, new(right ? across - Margin - width : Margin, top ? Margin : down - Margin - height, width, height));
        }

        /// <summary>The part in the page's own space, from its lower left corner.</summary>
        internal static (double Left, double Bottom, double Width, double Height) OnPage(PdfPageInformation page, SignaturePart part)
        {
            var (across, down) = Shown(page);
            var a = Own(part.X / across, part.Y / down);
            var b = Own((part.X + part.Width) / across, (part.Y + part.Height) / down);
            return (Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

            // The page is shown turned clockwise by its rotation. Undone, from its lower left corner.
            (double X, double Y) Own(double x, double y)
            {
                var (right, up) = page.Rotation switch
                {
                    90 => (y, x),
                    180 => (1 - x, y),
                    270 => (1 - y, 1 - x),
                    _ => (x, 1 - y),
                };
                return (page.Left + right * page.Width, page.Bottom + up * page.Height);
            }
        }

        /// <summary>Where a place in the page's own space is shown, the other way around.</summary>
        internal static SignaturePart PartOf(PdfPageInformation page, double left, double bottom, double width, double height)
        {
            var (across, down) = Shown(page);
            var a = Seen(left, bottom);
            var b = Seen(left + width, bottom + height);
            return new(Math.Min(a.X, b.X) * across, Math.Min(a.Y, b.Y) * down, Math.Abs(a.X - b.X) * across, Math.Abs(a.Y - b.Y) * down);

            (double X, double Y) Seen(double x, double y)
            {
                double right = (x - page.Left) / page.Width, up = (y - page.Bottom) / page.Height;
                return page.Rotation switch
                {
                    90 => (up, right),
                    180 => (1 - right, up),
                    270 => (1 - up, 1 - right),
                    _ => (right, 1 - up),
                };
            }
        }

        // ---- What it says ----

        /// <summary>The text with its placeholders filled in. A line that would show nothing but a label, such as
        /// "Reason:" with no reason, is left out. One with other words stays.</summary>
        internal static string Words(string template, string name, string date, string? reason, string? location)
        {
            var values = new (string Mark, string Value)[]
                { ("{name}", name.Trim()), ("{date}", date.Trim()), ("{reason}", reason?.Trim() ?? ""), ("{location}", location?.Trim() ?? "") };
            var lines = new List<string>();
            foreach (string line in template.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var shown = new StringBuilder();
                bool filled = false, empty = false;
                for (int at = 0; at < line.Length;)
                {
                    var (mark, value) = values.FirstOrDefault(v => string.Compare(line, at, v.Mark, 0, v.Mark.Length, StringComparison.OrdinalIgnoreCase) == 0);
                    if (mark is null) { shown.Append(line[at++]); continue; }
                    shown.Append(value);
                    if (value.Length > 0) filled = true; else empty = true;
                    at += mark.Length;
                }
                string left = shown.ToString().TrimEnd();
                if (empty && !filled && (left.Length == 0 || left[^1] is ':' or '\uFF1A')) continue;
                lines.Add(empty ? left : shown.ToString());
            }
            return string.Join("\n", lines);
        }

        // ---- What it looks like ----

        /// <summary>The drawing for a part of a page, turned onto the page's own space, so it is upright however the
        /// page is shown.</summary>
        internal static PdfFormXObject Form(PdfPageInformation page, SignaturePart part, VisibleLook look)
        {
            var (_, _, width, height) = OnPage(page, part);
            double w = part.Width, h = part.Height;
            var content = new PdfContentStreamBuilder().SaveState();
            _ = page.Rotation switch
            {
                90 => content.Transform(0, height / w, -width / h, 0, width, 0),
                180 => content.Transform(-width / w, 0, 0, -height / h, width, height),
                270 => content.Transform(0, -height / w, width / h, 0, 0, height),
                _ => content.Transform(width / w, 0, 0, height / h, 0, 0),
            };
            Draw(content, w, h, look);
            return new PdfFormXObject(width, height, content.RestoreState());
        }

        /// <summary>The signature by itself, as a page of its own size.</summary>
        internal static PdfDocument Document(double width, double height, VisibleLook look)
        {
            var content = new PdfContentStreamBuilder();
            Draw(content, width, height, look);
            return PdfDocument.Open(new PdfDocumentBuilder().AddPage(width, height, content).Build());
        }

        /// <summary>A picture of the signature, this many pixels wide.</summary>
        internal static KillerPdf.Engine.Rendering.PdfRenderedPage Picture(double width, double height, VisibleLook look, int pixels) =>
            new PdfPageRenderer(Document(width, height, look)).Render(0, new PdfRenderOptions(Math.Max(1, pixels),
                Math.Max(1, (int)Math.Round(pixels * height / width))) { CacheResult = false });

        private static void Draw(PdfContentStreamBuilder content, double width, double height, VisibleLook look)
        {
            content.SaveState().SetFillRgb(1, 1, 1).Rectangle(0, 0, width, height).Fill()
                .SetStrokeRgb(0.16, 0.68, 0.38).SetLineWidth(1.5)
                .Rectangle(0.75, 0.75, Math.Max(0.1, width - 1.5), Math.Max(0.1, height - 1.5)).Stroke().RestoreState();
            double x = Pad, y = Pad / 2, w = Math.Max(1, width - 2 * Pad), h = Math.Max(1, height - Pad);
            bool words = !string.IsNullOrWhiteSpace(look.Text);
            if (look.Hand is { Width: > 0, Height: > 0 } hand)
            {
                // Beside the words in a wide signature, over them in a tall one, and all of it without words.
                bool beside = width >= height * 1.6;
                double handWidth = words && beside ? w * 0.42 : w, handHeight = words && !beside ? h * 0.45 : h;
                double scale = Math.Min(handWidth / hand.Width, handHeight / hand.Height);
                content.SaveState().Transform(scale, 0, 0, scale, x + (handWidth - hand.Width * scale) / 2,
                    y + h - handHeight + (handHeight - hand.Height * scale) / 2);
                hand.Draw(content);
                content.RestoreState();
                if (beside) (x, w) = (x + handWidth + Pad, Math.Max(1, w - handWidth - Pad));
                else h = Math.Max(1, h - handHeight - Pad / 2);
            }
            if (!words) return;
            string text = look.Text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd();
            if (look.Shaped is { } shaped && text.Any(NeedsShaping) && shaped(text, look.FontSize, w, h) is { } picture)
                content.DrawImage(picture, x, y, w, h);
            else Write(content, text, look, x, y, w, h);
        }

        // Arabic, the scripts of India and Southeast Asia: a letter's form depends on the ones around it.
        private static bool NeedsShaping(char letter) =>
            letter is >= '\u0600' and <= '\u109F' or >= '\u1780' and <= '\u17FF' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC';

        // Every line is shown. A text that doesn't fit gets smaller, and a word is only broken when it still doesn't.
        private static void Write(PdfContentStreamBuilder content, string text, VisibleLook look, double x, double y, double w, double h)
        {
            var paragraphs = text.Split('\n').Select(p => (Text: p, Font: p.Length == 0 ? null : Usable(look.Font(p))))
                .Select(p => (Text: Drawable(p.Text, p.Font), p.Font)).ToList();
            double size = Math.Clamp(look.FontSize, MinFontSize, MaxFontSize);
            List<(string Paragraph, int Start, int Length, TrueTypeFont? Font)> lines;
            while (true)
            {
                lines = [];
                bool broken = false;
                foreach (var (paragraph, font) in paragraphs)
                    foreach (var (start, length) in Wrap(paragraph, font, size, w, ref broken)) lines.Add((paragraph, start, length, font));
                if ((lines.Count * size * LineHeight <= h && (!broken || size <= 5)) || size <= 1) break;
                size = Math.Max(1, size * 0.95);
            }
            double baseline = y + h - size;
            content.SaveState().SetFillRgb(0.1, 0.1, 0.1).BeginText();
            foreach (var (paragraph, start, length, font) in lines)
            {
                if (length > 0) Line(content, paragraph, start, length, font, size, x, baseline);
                baseline -= size * LineHeight;
            }
            content.EndText().RestoreState();
        }

        private static TrueTypeFont? Usable(TrueTypeFont? font) => font is { EmbeddingAllowed: true } ? font : null;

        // The text with a question mark for every letter the font lacks, because a font can't draw those at all. Marks
        // that show nothing by themselves are left out instead.
        private static string Drawable(string text, TrueTypeFont? font)
        {
            if (font is null) return text;
            var shown = new StringBuilder(text.Length);
            bool kept = false;
            foreach (Rune letter in text.EnumerateRunes())
            {
                // It picks a form of the letter before it and needs no glyph of its own.
                if (letter.Value is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF)
                {
                    if (kept) shown.Append(letter);
                    continue;
                }
                kept = font.GetGlyphId(letter.Value) != 0;
                if (kept) shown.Append(letter);
                else if (Rune.IsWhiteSpace(letter)) shown.Append(' ');
                else if (Rune.GetUnicodeCategory(letter) is not (UnicodeCategory.Format or UnicodeCategory.Control
                    or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)) shown.Append('?');
            }
            return shown.ToString();
        }

        private static void Line(PdfContentStreamBuilder content, string paragraph, int start, int length, TrueTypeFont? font,
            double size, double x, double baseline)
        {
            if (font is null)
            {
                // No font of the system's may be put into a file, so one every reader has.
                string plain = Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(paragraph.Substring(start, length)));
                content.SetFont(PdfStandardFont.Helvetica, size).SetTextMatrix(1, 0, 0, 1, x, baseline).ShowLatin1Text(plain);
                return;
            }
            content.SetFont(font, size);
            foreach (BidiRun run in BidiLine.VisualRuns(paragraph, start, length))
            {
                if (!run.RightToLeft)
                {
                    content.SetTextMatrix(1, 0, 0, 1, x, baseline).ShowUnicodeText(run.Text);
                    x += Measure(font, run.Text, size);
                    continue;
                }
                // Hebrew is written in reading order from its right edge. A turned bracket still copies as it was typed.
                var letters = Elements(run.Text).Select(typed => (Typed: typed, Drawn: BidiLine.Mirrored(typed) is var turned
                    && turned != typed && font.GetGlyphId(turned[0]) != 0 ? turned : typed)).ToList();
                double width = letters.Sum(letter => Measure(font, letter.Drawn, size)), at = x + width;
                foreach (var (typed, drawn) in letters)
                {
                    at -= Measure(font, drawn, size);
                    content.SetTextMatrix(1, 0, 0, 1, at, baseline);
                    if (drawn == typed) content.ShowUnicodeText(typed); else content.ShowUnicodeText(drawn, typed);
                }
                x += width;
            }
        }

        // The lines a paragraph is wrapped into, each with where it starts. Chinese, Japanese and Korean break
        // anywhere; broken says that a word of another script had to.
        private static List<(int Start, int Length)> Wrap(string paragraph, TrueTypeFont? font, double size, double width, ref bool broken)
        {
            if (paragraph.Length == 0) return [(0, 0)];
            var lines = new List<(int, int)>();
            for (int start = 0; start < paragraph.Length;)
            {
                int end = start, space = -1;
                double used = 0;
                foreach (string element in Elements(paragraph[start..]))
                {
                    double wide = Measure(font, element, size);
                    if (used + wide > width && end > start && element != " ") break;
                    if (element == " ") space = end;
                    end += element.Length;
                    used += wide;
                }
                bool anywhere = end < paragraph.Length && paragraph[end] >= '\u2E80';
                if (end < paragraph.Length && !anywhere && space > start)
                {
                    lines.Add((start, space - start));
                    start = space + 1;
                    continue;
                }
                broken |= end < paragraph.Length && !anywhere;
                lines.Add((start, end - start));
                start = end;
            }
            return lines;
        }

        private static IEnumerable<string> Elements(string text)
        {
            var enumerator = StringInfo.GetTextElementEnumerator(text);
            while (enumerator.MoveNext()) yield return enumerator.GetTextElement();
        }

        // Helvetica's letters are at most this wide on average, for the lines that have no font of their own.
        private static double Measure(TrueTypeFont? font, string text, double size) => font is null ? text.Length * size * 0.56
            : text.EnumerateRunes().Sum(rune => font.GetPdfAdvanceWidth(font.GetGlyphId(rune.Value))) * size / 1000;
    }
}
