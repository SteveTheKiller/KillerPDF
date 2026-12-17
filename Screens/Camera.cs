using Avalonia;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Screens
{
    /// <summary>The phone's back camera. Pictures come upright, as blue, green, red and alpha bytes.</summary>
    internal interface ICamera
    {
        /// <summary>Asks for the camera, once, as Android wants. False when it was refused.</summary>
        Task<bool> Allowed();

        /// <summary>Shows what the camera sees, a small picture at a time, on a thread of its own, until Stop.</summary>
        Task Start(Action<Picture> seen);

        /// <summary>A picture as large as the camera takes them.</summary>
        Task<Picture> Take();

        void Stop();
    }

    /// <summary>How a scanned page is kept: as it was photographed, gray, or black and white.</summary>
    internal enum ScanLook { Original, Gray, BlackWhite }

    /// <summary>What a camera scan does to a photo: finds the page in it, flattens the page into a rectangle,
    /// and cleans it up. The Windows app straightens a photographed page by hand in Transform
    /// (Services/PerspectiveWarp.cs); this is the same mapping, on plain bytes.</summary>
    internal static class ScanPictures
    {
        /// <summary>The page's corners, top left, top right, bottom right and bottom left, from 0 to 1 across the
        /// photo. Paper is lighter than what it lies on, so the largest light patch is the page. When there is
        /// none, the whole photo is.</summary>
        internal static Point[] Edges(Picture photo)
        {
            const int side = 256;
            double step = Math.Max(1, Math.Max(photo.Width, photo.Height) / (double)side);
            int w = Math.Max(1, (int)(photo.Width / step)), h = Math.Max(1, (int)(photo.Height / step));
            var light = new byte[w * h];
            var counts = new int[256];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = ((int)(y * step) * photo.Width + (int)(x * step)) * 4;
                    byte l = Luma(photo.Pixels, i);
                    light[y * w + x] = l;
                    counts[l]++;
                }
            int cut = Otsu(counts, w * h);
            // The largest light patch, found by spreading from each light point not yet reached.
            var patch = new int[w * h];
            var stack = new int[w * h];
            int best = 0, bestSize = 0, number = 0;
            for (int start = 0; start < w * h; start++)
            {
                if (patch[start] != 0 || light[start] <= cut) continue;
                number++;
                int size = 0, top = 0;
                stack[top++] = start;
                patch[start] = number;
                while (top > 0)
                {
                    int at = stack[--top];
                    size++;
                    int x = at % w, y = at / w;
                    if (x > 0) Spread(at - 1);
                    if (x < w - 1) Spread(at + 1);
                    if (y > 0) Spread(at - w);
                    if (y < h - 1) Spread(at + w);
                }
                if (size > bestSize) (best, bestSize) = (number, size);

                void Spread(int next)
                {
                    if (patch[next] != 0 || light[next] <= cut) return;
                    patch[next] = number;
                    stack[top++] = next;
                }
            }
            if (bestSize < w * h * 0.15 || bestSize > w * h * 0.97) return Whole;
            // The corners are the patch's points furthest along each diagonal.
            (int X, int Y) tl = (w, h), tr = (0, h), br = (0, 0), bl = (w, 0);
            int tlv = int.MaxValue, trv = int.MinValue, brv = int.MinValue, blv = int.MaxValue;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (patch[y * w + x] != best) continue;
                    if (x + y < tlv) (tlv, tl) = (x + y, (x, y));
                    if (x + y > brv) (brv, br) = (x + y, (x, y));
                    if (x - y > trv) (trv, tr) = (x - y, (x, y));
                    if (x - y < blv) (blv, bl) = (x - y, (x, y));
                }
            Point At((int X, int Y) p) => new((p.X + 0.5) / w, (p.Y + 0.5) / h);
            return [At(tl), At(tr), At(br), At(bl)];
        }

        internal static Point[] Whole => [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

        private static byte Luma(byte[] bgra, int i) => (byte)((bgra[i] * 29 + bgra[i + 1] * 150 + bgra[i + 2] * 77) >> 8);

        // The level that best parts dark from light.
        private static int Otsu(int[] counts, int total)
        {
            double sum = 0;
            for (int i = 0; i < 256; i++) sum += i * (double)counts[i];
            double darkSum = 0, best = -1;
            int dark = 0, cut = 127;
            for (int i = 0; i < 256; i++)
            {
                dark += counts[i];
                if (dark == 0) continue;
                int lightCount = total - dark;
                if (lightCount == 0) break;
                darkSum += i * (double)counts[i];
                double meanDark = darkSum / dark, meanLight = (sum - darkSum) / lightCount;
                double between = (double)dark * lightCount * (meanDark - meanLight) * (meanDark - meanLight);
                if (between > best) (best, cut) = (between, i);
            }
            return cut;
        }

        /// <summary>The page inside the corners, made a rectangle as long as its longer edges. At most
        /// <paramref name="largest"/> pixels on its long side.</summary>
        internal static Picture Flatten(Picture photo, IReadOnlyList<Point> corners, int largest = 3000)
        {
            var c = corners.Select(p => new Point(p.X * photo.Width, p.Y * photo.Height)).ToArray();
            static double Length(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            double width = Math.Max(Length(c[0], c[1]), Length(c[3], c[2])), height = Math.Max(Length(c[0], c[3]), Length(c[1], c[2]));
            double scale = Math.Min(1, largest / Math.Max(width, height));
            int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
            var (a, b, cc, d, e, f, g, hh) = SquareToQuad(c);
            var page = new byte[w * h * 4];
            Parallel.For(0, h, y =>
            {
                double v = (y + 0.5) / h;
                for (int x = 0; x < w; x++)
                {
                    double u = (x + 0.5) / w, z = g * u + hh * v + 1;
                    Sample(photo, (a * u + b * v + cc) / z - 0.5, (d * u + e * v + f) / z - 0.5, page, (y * w + x) * 4);
                }
            });
            return new(page, w, h);
        }

        // The mapping from the unit square onto the four corners (Heckbert, 1989), in the order top left, top
        // right, bottom right, bottom left.
        private static (double, double, double, double, double, double, double, double) SquareToQuad(Point[] p)
        {
            double dx1 = p[1].X - p[2].X, dx2 = p[3].X - p[2].X, dx3 = p[0].X - p[1].X + p[2].X - p[3].X;
            double dy1 = p[1].Y - p[2].Y, dy2 = p[3].Y - p[2].Y, dy3 = p[0].Y - p[1].Y + p[2].Y - p[3].Y;
            double g = 0, h = 0, den = dx1 * dy2 - dx2 * dy1;
            if (Math.Abs(den) > 1e-9 && (Math.Abs(dx3) > 1e-9 || Math.Abs(dy3) > 1e-9))
            {
                g = (dx3 * dy2 - dx2 * dy3) / den;
                h = (dx1 * dy3 - dx3 * dy1) / den;
            }
            return (p[1].X - p[0].X + g * p[1].X, p[3].X - p[0].X + h * p[3].X, p[0].X,
                    p[1].Y - p[0].Y + g * p[1].Y, p[3].Y - p[0].Y + h * p[3].Y, p[0].Y, g, h);
        }

        private static void Sample(Picture from, double x, double y, byte[] into, int at)
        {
            int x0 = Math.Clamp((int)Math.Floor(x), 0, from.Width - 1), y0 = Math.Clamp((int)Math.Floor(y), 0, from.Height - 1);
            int x1 = Math.Min(x0 + 1, from.Width - 1), y1 = Math.Min(y0 + 1, from.Height - 1);
            double fx = Math.Clamp(x - x0, 0, 1), fy = Math.Clamp(y - y0, 0, 1);
            int i00 = (y0 * from.Width + x0) * 4, i10 = (y0 * from.Width + x1) * 4, i01 = (y1 * from.Width + x0) * 4, i11 = (y1 * from.Width + x1) * 4;
            for (int k = 0; k < 3; k++)
            {
                double top = from.Pixels[i00 + k] * (1 - fx) + from.Pixels[i10 + k] * fx;
                double bottom = from.Pixels[i01 + k] * (1 - fx) + from.Pixels[i11 + k] * fx;
                into[at + k] = (byte)Math.Round(top * (1 - fy) + bottom * fy);
            }
            into[at + 3] = 255;
        }

        /// <summary>Turned a quarter clockwise.</summary>
        internal static Picture Turn(Picture from)
        {
            int w = from.Height, h = from.Width;
            var turned = new byte[from.Pixels.Length];
            for (int y = 0; y < from.Height; y++)
                for (int x = 0; x < from.Width; x++)
                    Buffer.BlockCopy(from.Pixels, (y * from.Width + x) * 4, turned, (x * w + (w - 1 - y)) * 4, 4);
            return new(turned, w, h);
        }

        /// <summary>One brightness a pixel, for gray and for black and white. Black and white compares each pixel
        /// with the light around it, so a shadow across the page stays white paper.</summary>
        internal static byte[] Gray(Picture page, ScanLook look)
        {
            int w = page.Width, h = page.Height;
            var gray = new byte[w * h];
            for (int i = 0; i < gray.Length; i++) gray[i] = Luma(page.Pixels, i * 4);
            if (look != ScanLook.BlackWhite) return gray;
            var sums = new long[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                long row = 0;
                for (int x = 0; x < w; x++)
                {
                    row += gray[y * w + x];
                    sums[(y + 1) * (w + 1) + x + 1] = sums[y * (w + 1) + x + 1] + row;
                }
            }
            int r = Math.Max(4, Math.Max(w, h) / 32);
            var ink = new byte[w * h];
            Parallel.For(0, h, y =>
            {
                int y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1);
                    long total = sums[y1 * (w + 1) + x1] - sums[y0 * (w + 1) + x1] - sums[y1 * (w + 1) + x0] + sums[y0 * (w + 1) + x0];
                    double mean = total / (double)((x1 - x0) * (y1 - y0));
                    ink[y * w + x] = gray[y * w + x] < mean * 0.85 ? (byte)0 : (byte)255;
                }
            });
            return ink;
        }

        /// <summary>The page as it looks, for showing it before it is kept.</summary>
        internal static Picture Looked(Picture page, ScanLook look)
        {
            if (look == ScanLook.Original) return page;
            var gray = Gray(page, look);
            var shown = new byte[gray.Length * 4];
            for (int i = 0; i < gray.Length; i++)
            {
                shown[i * 4] = shown[i * 4 + 1] = shown[i * 4 + 2] = gray[i];
                shown[i * 4 + 3] = 255;
            }
            return new(shown, page.Width, page.Height);
        }

        /// <summary>The pages as a PDF, each as long as a Letter page on its long side. Photos go in as JPEG
        /// where the system can make one, black and white as one bit a pixel.</summary>
        internal static byte[] Document(IReadOnlyList<Picture> pages, ScanLook look, Func<byte[], int, int, byte[]>? jpeg)
        {
            var builder = new PdfDocumentBuilder();
            foreach (var page in pages)
            {
                double dpi = Math.Max(page.Width, page.Height) / 11.0;
                double width = page.Width * 72 / dpi, height = page.Height * 72 / dpi;
                builder.AddPage(width, height, new PdfContentStreamBuilder().DrawImage(Image(page, look, jpeg), 0, 0, width, height));
            }
            return builder.Build();
        }

        private static PdfImage Image(Picture page, ScanLook look, Func<byte[], int, int, byte[]>? jpeg)
        {
            if (look == ScanLook.BlackWhite) return PdfImage.FromBitonal(page.Width, page.Height, Gray(page, look));
            if (jpeg != null) return PdfImage.FromJpeg(jpeg(look == ScanLook.Gray ? Looked(page, look).Pixels : page.Pixels, page.Width, page.Height));
            if (look == ScanLook.Gray) return PdfImage.FromGray(page.Width, page.Height, Gray(page, look));
            var rgb = new byte[page.Width * page.Height * 3];
            for (int i = 0, j = 0; j < rgb.Length; i += 4, j += 3) (rgb[j], rgb[j + 1], rgb[j + 2]) = (page.Pixels[i + 2], page.Pixels[i + 1], page.Pixels[i]);
            return PdfImage.FromRgb(page.Width, page.Height, rgb);
        }
    }
}
