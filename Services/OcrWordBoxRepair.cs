using KillerPdf.Engine.Documents;

namespace KillerPDF.Services
{
    // Issue #543: Tesseract's LSTM reader sometimes reads a word's first letters right but squashes their boxes into a
    // sliver at the word's left edge. "(While" came back as a box over "hile" only, so selection and Find highlights
    // skipped "(W". When a word starts with squashed letters, its box grows left over the ink next to it, up to the
    // first blank gap, the previous word on the line, or the width those letters could take. The same goes for
    // squashed letters at the end.
    internal static class OcrWordBoxRepair
    {
        private const int SquashedWidth = 2;
        private const byte Ink = 128;
        private const double GapRatio = 0.35;
        // A W is about twice a typical letter, so squashed letters may reach twice the word's average letter width.
        private const double ReachRatio = 2.0;

        /// <summary>How many letters at the start and end of a word have squashed boxes.</summary>
        internal static (int Leading, int Trailing) SquashedLetters(IReadOnlyList<(int Left, int Right)> letters)
        {
            int leading = 0;
            while (leading < letters.Count && letters[leading].Right - letters[leading].Left <= SquashedWidth) leading++;
            if (leading == letters.Count) return (0, 0);
            int trailing = 0;
            while (trailing < letters.Count - leading
                && letters[letters.Count - 1 - trailing].Right - letters[letters.Count - 1 - trailing].Left <= SquashedWidth) trailing++;
            return (leading, trailing);
        }

        /// <summary>
        /// Grows a word's box over the ink its squashed letters stand for. floorLeft and ceilingRight are the nearest
        /// neighbors' edges on the same line, so the box never takes another word's ink.
        /// </summary>
        internal static PdfOcrPixelWord Repair(PdfOcrPixelWord word, int letterCount, int leading, int trailing,
            ReadOnlySpan<byte> gray, int width, int height, int floorLeft, int ceilingRight)
        {
            if (leading == 0 && trailing == 0) return word;
            int readable = Math.Max(1, letterCount - leading - trailing);
            double letterWidth = (double)(word.Right - word.Left) / readable;
            int gap = Math.Max(2, (int)Math.Round((word.Bottom - word.Top) * GapRatio));
            int top = Math.Max(0, word.Top), bottom = Math.Min(height, word.Bottom);
            int left = word.Left, right = word.Right;
            if (leading > 0)
            {
                int stop = Math.Max(Math.Max(0, floorLeft), word.Left - (int)Math.Ceiling(leading * letterWidth * ReachRatio));
                int blank = 0;
                for (int x = word.Left - 1; x >= stop && blank < gap; x--)
                {
                    if (HasInk(gray, width, x, top, bottom)) { left = x; blank = 0; }
                    else blank++;
                }
            }
            if (trailing > 0)
            {
                int stop = Math.Min(Math.Min(width, ceilingRight), word.Right + (int)Math.Ceiling(trailing * letterWidth * ReachRatio));
                int blank = 0;
                for (int x = word.Right; x < stop && blank < gap; x++)
                {
                    if (HasInk(gray, width, x, top, bottom)) { right = x + 1; blank = 0; }
                    else blank++;
                }
            }
            if (left == word.Left && right == word.Right) return word;
            return word with { Left = left, Right = right };
        }

        private static bool HasInk(ReadOnlySpan<byte> gray, int width, int x, int top, int bottom)
        {
            for (int y = top; y < bottom; y++)
                if (gray[y * width + x] < Ink) return true;
            return false;
        }
    }
}
