namespace KillerPDF.Services
{
    // Issue #543: dark text on a mid-dark fill, such as the brown "Affiliate" cells on a colored country table, came
    // back missing. Tesseract's threshold for a cell is pulled up by the white cells beside it, so the fill turns to
    // ink along with the letters. Dividing each pixel by its local background makes every fill white before
    // recognition and leaves the letters dark. The background is a grayscale closing: the brightest pixel nearby,
    // then the darkest of those, which wipes out letters and thin borders but keeps a cell's edges where they are.
    internal static class OcrBackground
    {
        // Darker than this, the "background" is a heavy letter stroke or an inverted panel, and is left alone.
        private const int DarkestBackground = 80;
        // Lighter than this, the background is already white.
        private const int LightestFill = 250;

        /// <summary>How far the background estimate reaches on an image this wide. A letter stroke up to
        /// twice this wide is never mistaken for background.</summary>
        internal static int ReachFor(int width) => OcrRuleLines.ShortestRuleFor(width) / 8;

        /// <summary>A copy of a grayscale image with colored and gray fills brought up to white.</summary>
        internal static byte[] Flatten(ReadOnlySpan<byte> gray, int width, int height)
        {
            byte[] result = gray.ToArray();
            if (width <= 0 || height <= 0) return result;
            int reach = ReachFor(width);
            byte[] background = Close(gray, width, height, reach);
            for (int i = 0; i < result.Length; i++)
            {
                int fill = background[i];
                if (fill < DarkestBackground || fill > LightestFill) continue;
                result[i] = (byte)Math.Min(255, gray[i] * 255 / fill);
            }
            return result;
        }

        private static byte[] Close(ReadOnlySpan<byte> gray, int width, int height, int reach)
        {
            byte[] a = gray.ToArray();
            byte[] b = new byte[a.Length];
            Rows(a, b, width, height, reach, brightest: true);
            Columns(b, a, width, height, reach, brightest: true);
            Rows(a, b, width, height, reach, brightest: false);
            Columns(b, a, width, height, reach, brightest: false);
            return a;
        }

        // The brightest or darkest value within reach of each pixel, in linear time (van Herk and Gil-Werman): running
        // extremes forward and backward inside blocks one window long, read off at the window's two ends. A window cut
        // short at the image's edge no longer lines up with the blocks, so those few pixels are scanned directly.
        private static void Rows(byte[] source, byte[] target, int width, int height, int reach, bool brightest)
        {
            int window = 2 * reach + 1;
            var forward = new byte[width];
            var backward = new byte[width];
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                    forward[x] = x % window == 0 ? source[row + x] : Pick(forward[x - 1], source[row + x], brightest);
                for (int x = width - 1; x >= 0; x--)
                    backward[x] = x == width - 1 || (x + 1) % window == 0
                        ? source[row + x] : Pick(backward[x + 1], source[row + x], brightest);
                for (int x = 0; x < width; x++)
                {
                    int left = x - reach, right = x + reach;
                    if (left >= 0 && right < width)
                    {
                        target[row + x] = Pick(backward[left], forward[right], brightest);
                        continue;
                    }
                    byte value = source[row + x];
                    for (int j = Math.Max(0, left); j <= Math.Min(width - 1, right); j++)
                        value = Pick(value, source[row + j], brightest);
                    target[row + x] = value;
                }
            }
        }

        // The same filter down each column, swept a whole row at a time so memory is read in order.
        private static void Columns(byte[] source, byte[] target, int width, int height, int reach, bool brightest)
        {
            int window = 2 * reach + 1;
            var forward = new byte[source.Length];
            var backward = new byte[source.Length];
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                bool starts = y % window == 0;
                for (int x = 0; x < width; x++)
                    forward[row + x] = starts ? source[row + x] : Pick(forward[row - width + x], source[row + x], brightest);
            }
            for (int y = height - 1; y >= 0; y--)
            {
                int row = y * width;
                bool starts = y == height - 1 || (y + 1) % window == 0;
                for (int x = 0; x < width; x++)
                    backward[row + x] = starts ? source[row + x] : Pick(backward[row + width + x], source[row + x], brightest);
            }
            for (int y = 0; y < height; y++)
            {
                int row = y * width, top = y - reach, bottom = y + reach;
                if (top >= 0 && bottom < height)
                {
                    int above = top * width, below = bottom * width;
                    for (int x = 0; x < width; x++)
                        target[row + x] = Pick(backward[above + x], forward[below + x], brightest);
                    continue;
                }
                for (int x = 0; x < width; x++)
                {
                    byte value = source[row + x];
                    for (int j = Math.Max(0, top); j <= Math.Min(height - 1, bottom); j++)
                        value = Pick(value, source[j * width + x], brightest);
                    target[row + x] = value;
                }
            }
        }

        private static byte Pick(byte a, byte b, bool brightest) => brightest ? Math.Max(a, b) : Math.Min(a, b);
    }
}
