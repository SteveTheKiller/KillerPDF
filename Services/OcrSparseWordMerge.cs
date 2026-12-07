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

        // Before the first word on the same line that starts to its right, else after the line's last word, else at the end.
        private static int InsertionIndex(List<PdfOcrPixelWord> words, PdfOcrPixelWord extra)
        {
            int lastOnLine = -1;
            for (int i = 0; i < words.Count; i++)
            {
                if (!SameLine(words[i], extra)) continue;
                if (words[i].Left >= extra.Right) return i;
                lastOnLine = i;
            }
            return lastOnLine >= 0 ? lastOnLine + 1 : words.Count;
        }

        private static string JoinLines(IReadOnlyList<PdfOcrPixelWord> words)
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0) text.Append(SameLine(words[i - 1], words[i]) ? " " : Environment.NewLine);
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
