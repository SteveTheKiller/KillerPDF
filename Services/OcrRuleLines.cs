namespace KillerPDF.Services
{
    // Issue #543: Tesseract's page layout loses text inside ruled tables. A row between two heavy rules ("Exit" on a
    // ZoomIt reference), the number column of a boxed coding sheet, and most of a colored country table came back
    // missing or as junk. Removing every long straight run of ink before recognition leaves the text and drops the
    // rules: a letter stroke is never 150 pixels long, a table rule always is.
    internal static class OcrRuleLines
    {
        private const byte Ink = 128;
        private const int ShortestRule = 150;

        /// <summary>The shortest straight run of ink treated as a rule on an image this wide.</summary>
        internal static int ShortestRuleFor(int width) => Math.Max(ShortestRule, width / 16);

        /// <summary>A copy of a grayscale image with its horizontal and vertical rules painted white.</summary>
        internal static byte[] Strip(ReadOnlySpan<byte> gray, int width, int height)
        {
            int shortest = ShortestRuleFor(width);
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
                        if (x - start >= shortest) stripped.AsSpan(y * width + start, x - start).Fill(255);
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
                        if (y - start >= shortest)
                            for (int k = start; k < y; k++) stripped[k * width + x] = 255;
                        start = -1;
                    }
                }
            }
            return stripped;
        }
    }
}
