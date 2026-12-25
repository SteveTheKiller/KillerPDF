using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The pictures of the Killer icons (Resources\icons). A small icon goes soft or crooked when it is scaled, so every one is
    /// drawn once for each size in <see cref="Drawn"/>, the usual ones in small and those for 98SE in 98. A size in between has
    /// the next smaller drawing in its middle. For larger ones the usual icons have one large picture that is shrunk, and
    /// 98SE's have a drawing with every pixel doubled, tripled and so on. <see cref="PixelImage"/> shows them.
    ///
    /// An icon is named after its file without the size, such as folder_icon, blue_folder_icon or 98/folder_icon.
    /// </summary>
    internal static class PixelArt
    {
        internal static readonly int[] Drawn = [16, 20, 24, 30, 32, 36, 40, 48];

        /// <summary>What the names of 98SE's icons start with.</summary>
        internal const string For98SE = "98/";

        // The large picture is kept in two sizes. The whole one takes ten times the memory, and only very large tiles need it.
        private const int Tile = 160, Whole = 512;

        private static readonly Dictionary<(string Name, int Pixels), BitmapSource?> Made = [];
        private static readonly Dictionary<ImageSource, string> Names = [];

        /// <summary>The icon for a square of this many pixels, or null when there is none by that name. Above the drawn sizes a
        /// usual icon is larger than that, to be shrunk by whoever shows it.</summary>
        internal static ImageSource? Picture(string name, int pixels)
        {
            bool enlarged = name.StartsWith(For98SE, StringComparison.Ordinal), small = pixels <= Drawn[Drawn.Length - 1];
            pixels = Math.Max(pixels, Drawn[0]);
            if (!enlarged && !small) pixels = pixels <= Tile ? Tile : Whole;
            lock (Made)
            {
                if (Made.TryGetValue((name, pixels), out var known)) return known;
                BitmapSource? made = null;
                if (enlarged || small)
                {
                    var (drawn, times) = Fit(pixels);
                    if (Load($"{(enlarged ? "" : "small/")}{name}_{drawn}") is { } art) made = Compose(art, drawn, times, pixels);
                }
                if (made == null && !enlarged) made = Load(name, small ? Tile : pixels);          // it has no drawings of its own
                if (made != null) Names[made] = name;
                return Made[(name, pixels)] = made;
            }
        }

        /// <summary>The icon a picture shows, or null for one that isn't from here.</summary>
        internal static string? NameOf(ImageSource? picture)
        {
            if (picture == null) return null;
            lock (Made) return Names.TryGetValue(picture, out string? name) ? name : null;
        }

        /// <summary>The drawing for a size, and how many times larger it is shown. From 32 up only the detailed drawings
        /// are enlarged, so a large icon never comes out of a 16. When two fit, the finer one is taken.</summary>
        internal static (int Drawn, int Times) Fit(int pixels)
        {
            var best = (Drawn: Drawn[0], Times: 1);
            foreach (int size in Drawn)
            {
                if (size > pixels || (pixels >= 32 && size < 30)) continue;
                int times = pixels / size;
                if (size * times >= best.Drawn * best.Times) best = (size, times);
            }
            return best;
        }

        /// <summary>Makes the pictures an app keeps in another form, such as its icons in a color. It gets the name of the file
        /// without its ending, such as small/blue_folder_icon_16, and returns the whole picture, or null for one it doesn't make.
        /// Each is asked for once and kept, and any thread may ask.</summary>
        internal static Func<string, BitmapSource?>? Maker { get; set; }

        private static BitmapSource? Load(string file, int widest = int.MaxValue)
        {
            if (Maker?.Invoke(file) is not { } made) return Read(file, widest);
            if (made.PixelWidth > widest)
            {
                double part = (double)widest / made.PixelWidth;
                var shrunk = new TransformedBitmap(new FormatConvertedBitmap(made, PixelFormats.Pbgra32, null, 0), new ScaleTransform(part, part));
                var pixels = new byte[widest * widest * 4];          // copied, because the shrunk one holds on to the large one
                shrunk.CopyPixels(pixels, widest * 4, 0);
                made = BitmapSource.Create(widest, widest, 96, 96, PixelFormats.Pbgra32, null, pixels, widest * 4);
            }
            made.Freeze();
            return made;
        }

        /// <summary>A picture file of the app, frozen, so a list's background thread can ask for one. It is shrunk to the widest
        /// that is needed, or left as it is.</summary>
        internal static BitmapSource? Read(string file, int widest = int.MaxValue)
        {
            System.IO.Stream? stream;
            try { stream = Application.GetResourceStream(new Uri($"/Resources/icons/{file}.png", UriKind.Relative))?.Stream; }
            catch (System.IO.IOException) { return null; }          // the app has no picture by that name
            if (stream == null) return null;
            using (stream)
            {
                BitmapSource picture = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (picture.PixelWidth > widest)
                {
                    stream.Position = 0;
                    var shrunk = new BitmapImage();
                    shrunk.BeginInit();
                    shrunk.StreamSource = stream;
                    shrunk.CacheOption = BitmapCacheOption.OnLoad;
                    shrunk.DecodePixelWidth = widest;
                    shrunk.EndInit();
                    picture = shrunk;
                }
                picture.Freeze();
                return picture;
            }
        }

        private static BitmapSource Compose(BitmapSource art, int drawn, int times, int pixels)
        {
            var from = new byte[drawn * drawn * 4];
            new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0).CopyPixels(from, drawn * 4, 0);
            var to = new byte[pixels * pixels * 4];
            int start = (pixels - drawn * times) / 2;
            for (int y = 0; y < drawn * times; y++)
                for (int x = 0; x < drawn * times; x++)
                    Buffer.BlockCopy(from, (y / times * drawn + x / times) * 4, to, ((start + y) * pixels + start + x) * 4, 4);
            var made = BitmapSource.Create(pixels, pixels, 96, 96, PixelFormats.Bgra32, null, to, pixels * 4);
            made.Freeze();
            return made;
        }
    }
}
