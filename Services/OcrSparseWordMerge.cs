using KillerPdf.Engine.Documents;

namespace KillerPDF.Services
{
    // Issue #543: Tesseract's automatic page layout reads prose in the right order, but it throws away narrow columns of
    // numbers beside their descriptions, such as account codes on a coding sheet. Rule stripping saves most of them;
    // a struck-through row in a shaded table still cost every code below it. A sparse text pass finds those words
    // without layout analysis. A sparse word joins the result only when it looks like text (see LooksLikeText) and
    // covers no word the automatic pass already read; it goes in beside the words on its own line, so the text layer
    // and the extracted text read the code before its description.
    internal static class OcrSparseWordMerge
    {
        private const float SparseWordConfidence = 0.6f;
        private const double DuplicateOverlap = 0.3;

        internal static PdfOcrResult Merge(string text, float confidence,
            IReadOnlyList<PdfOcrPixelWord> words, IReadOnlyList<PdfOcrPixelWord> sparse)
        {
            var merged = new List<PdfOcrPixelWord>(words);
            int tallest = TallestText(words);
            bool added = false;
            foreach (PdfOcrPixelWord extra in sparse)
            {
                if (!LooksLikeText(extra, tallest)) continue;
                if (merged.Any(word => Overlap(word, extra) > DuplicateOverlap)) continue;
                merged.Insert(InsertionIndex(merged, extra), extra);
                added = true;
            }
            if (!added) return new PdfOcrResult(text, confidence, words);
            return new PdfOcrResult(JoinLines(merged), confidence, merged);
        }

        // The sparse pass only pays off when ink is left after the automatic words are painted out. Less than two
        // letters' worth at the page's text height (two letters half a line wide, a quarter inked) cannot make a word
        // LooksLikeText keeps, so a clean prose page skips the pass.
        private const byte Ink = 128;

        internal static bool WorthASparsePass(ReadOnlySpan<byte> leftover, IReadOnlyList<PdfOcrPixelWord> words)
        {
            if (words.Count == 0) return true;
            int[] heights = [.. words.Select(word => word.Bottom - word.Top).Order()];
            int height = heights[heights.Length / 2];
            long needed = Math.Max(1L, (long)height * height / 4);
            long dark = 0;
            foreach (byte pixel in leftover)
                if (pixel < Ink && ++dark >= needed) return true;
            return false;
        }

        // On a table with colored cells the sparse pass also reads junk: a whole cell as one word far taller than the
        // page's text, cell borders as bars and unmatched brackets, and stray single letters. None of that is kept.
        private const double TallestTextRatio = 1.5;

        private static bool LooksLikeText(PdfOcrPixelWord word, int tallest)
        {
            if (word.Confidence < SparseWordConfidence) return false;
            if (word.Text.Count(char.IsLetterOrDigit) < 2) return false;
            if (word.Text.Contains('|') || word.Text.Count(c => c == '[') != word.Text.Count(c => c == ']')) return false;
            return tallest == 0 || word.Bottom - word.Top <= tallest;
        }

        // The tallest a sparse word may be: half again the median height of the words the automatic pass read.
        private static int TallestText(IReadOnlyList<PdfOcrPixelWord> words)
        {
            if (words.Count == 0) return 0;
            int[] heights = [.. words.Select(word => word.Bottom - word.Top).Order()];
            return (int)Math.Round(heights[heights.Length / 2] * TallestTextRatio);
        }

        // Before the first word on the same line that comes after it in reading order, else after the line's last word,
        // else at the end. Tesseract gives a right-to-left line (Arabic, Hebrew, Persian, Urdu) in reading order, so
        // there "after" means further left.
        private static int InsertionIndex(List<PdfOcrPixelWord> words, PdfOcrPixelWord extra)
        {
            bool rightToLeft = ReadsRightToLeft(words, extra);
            int lastOnLine = -1;
            for (int i = 0; i < words.Count; i++)
            {
                if (!SameLine(words[i], extra)) continue;
                if (rightToLeft ? words[i].Right <= extra.Left : words[i].Left >= extra.Right) return i;
                lastOnLine = i;
            }
            return lastOnLine >= 0 ? lastOnLine + 1 : words.Count;
        }

        // A line reads right to left when most of its neighboring words step leftward. A line with one word or a tied
        // vote says nothing, so the steps between neighbors on every line of the page decide.
        private static bool ReadsRightToLeft(List<PdfOcrPixelWord> words, PdfOcrPixelWord extra)
        {
            int leftward = 0, rightward = 0;
            PdfOcrPixelWord? previous = null;
            foreach (PdfOcrPixelWord word in words)
            {
                if (!SameLine(word, extra)) continue;
                if (previous is not null) Step(previous, word);
                previous = word;
            }
            if (leftward != rightward) return leftward > rightward;
            for (int i = 1; i < words.Count; i++)
                if (SameLine(words[i - 1], words[i])) Step(words[i - 1], words[i]);
            return leftward > rightward;

            void Step(PdfOcrPixelWord from, PdfOcrPixelWord to)
            {
                if (to.Left < from.Left) leftward++;
                else if (to.Left > from.Left) rightward++;
            }
        }

        // A gap of more than a line's height between two lines is a paragraph break, which the automatic pass's own
        // text marks with a blank line; rebuilding the text keeps it.
        private static string JoinLines(IReadOnlyList<PdfOcrPixelWord> words)
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0)
                {
                    PdfOcrPixelWord before = words[i - 1], word = words[i];
                    if (SameLine(before, word)) text.Append(' ');
                    else
                    {
                        text.Append(Environment.NewLine);
                        int lineHeight = Math.Min(before.Bottom - before.Top, word.Bottom - word.Top);
                        if (word.Top - before.Bottom > lineHeight) text.Append(Environment.NewLine);
                    }
                }
                text.Append(words[i].Text);
            }
            return text.ToString();
        }

        private static bool SameLine(PdfOcrPixelWord a, PdfOcrPixelWord b)
        {
            int shared = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            return shared * 2 > Math.Min(a.Bottom - a.Top, b.Bottom - b.Top);
        }

        // Shared area over the smaller box, so a sparse "HA:" covering an automatic ":" counts as the same word.
        private static double Overlap(PdfOcrPixelWord a, PdfOcrPixelWord b)
        {
            long width = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
            long height = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            if (width <= 0 || height <= 0) return 0;
            long smaller = Math.Min((long)(a.Right - a.Left) * (a.Bottom - a.Top), (long)(b.Right - b.Left) * (b.Bottom - b.Top));
            return (double)(width * height) / smaller;
        }
    }
}
