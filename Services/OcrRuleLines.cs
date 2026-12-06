namespace KillerPDF.Services
{
    // Issue #543: Tesseract's page layout loses text inside ruled tables. A row between two heavy rules ("Exit" on a
    // ZoomIt reference), the number column of a boxed coding sheet, and most of a colored country table came back
    // missing or as junk. Removing every long straight run of ink before recognition leaves the text and drops the
    // rules: a letter stroke is never 150 pixels long, a table rule always is.
    // A rule is also thin. A dark filled cell, such as the brown "Affiliate" cells on that country table, is a long
    // run of ink on every row it covers, so a run only counts as a rule where most of it is thin across.
    internal static class OcrRuleLines
    {
        private const byte Ink = 128;
        private const int ShortestRule = 150;

        /// <summary>The shortest straight run of ink treated as a rule on an image this wide.</summary>
        internal static int ShortestRuleFor(int width) => Math.Max(ShortestRule, width / 16);

        /// <summary>The thickest band of ink still treated as a rule rather than a filled cell.</summary>
        internal static int ThickestRuleFor(int width) => ShortestRuleFor(width) / 8;

        /// <summary>A copy of a grayscale image with its horizontal and vertical rules painted white.</summary>
        internal static byte[] Strip(ReadOnlySpan<byte> gray, int width, int height)
        {
            int shortest = ShortestRuleFor(width);
            int thickest = ThickestRuleFor(width);
            byte[] stripped = gray.ToArray();
            for (int y = 0; y < height; y++)
            {
                int start = -1;
                for (int x = 0; x <= width; x++)
                {
                    bool ink = x < width && gray[y * width + x] < Ink;
                    if (ink && start < 0) start = x;
                    else if (!ink && start >= 0)
                    {
                        if (x - start >= shortest && MostlyThin(gray, width, height, start, y, x - start, false, thickest))
                            stripped.AsSpan(y * width + start, x - start).Fill(255);
                        start = -1;
                    }
                }
            }
            for (int x = 0; x < width; x++)
            {
                int start = -1;
                for (int y = 0; y <= height; y++)
                {
                    bool ink = y < height && gray[y * width + x] < Ink;
                    if (ink && start < 0) start = y;
                    else if (!ink && start >= 0)
                    {
                        if (y - start >= shortest && MostlyThin(gray, width, height, x, start, y - start, true, thickest))
                            for (int k = start; k < y; k++) stripped[k * width + x] = 255;
                        start = -1;
                    }
                }
            }
            return stripped;
        }

        // Whether at least half of a run's pixels sit in a band of ink no thicker than a rule, measured across the run.
        // Where a horizontal rule crosses a column rule the crossing is thick, but it is a small share of the run.
        private static bool MostlyThin(ReadOnlySpan<byte> gray, int width, int height,
            int x, int y, int length, bool vertical, int thickest)
        {
            int thin = 0;
            for (int i = 0; i < length; i++)
            {
                int px = vertical ? x : x + i, py = vertical ? y + i : y;
                if (Across(gray, width, height, px, py, vertical, thickest) <= thickest) thin++;
                if (thin * 2 >= length) return true;
                if ((i + 1 - thin) * 2 > length) return false;
            }
            return false;
        }

        // The ink band's thickness through one pixel, across the run, counted only as far as one past the limit.
        private static int Across(ReadOnlySpan<byte> gray, int width, int height, int x, int y, bool vertical, int limit)
        {
            int count = 1;
            for (int step = 1; count <= limit; step++)
            {
                int px = vertical ? x - step : x, py = vertical ? y : y - step;
                if (px < 0 || py < 0 || gray[py * width + px] >= Ink) break;
                count++;
            }
            for (int step = 1; count <= limit; step++)
            {
                int px = vertical ? x + step : x, py = vertical ? y : y + step;
                if (px >= width || py >= height || gray[py * width + px] >= Ink) break;
                count++;
            }
            return count;
        }
    }
}
