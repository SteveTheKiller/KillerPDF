// Pictures in memory: the WPF bitmap classes the shared files crop, turn, convert and read pixels from.
// A picture made here IS an Avalonia Bitmap, so it goes anywhere a BitmapSource goes.
//
// Avalonia keeps a bitmap's byte layout and its alpha apart (PixelFormat and AlphaFormat), where WPF
// names both at once (Bgra32 is straight alpha, Pbgra32 premultiplied, Bgr32 opaque). The pictures
// here store BGRA bytes and say which of WPF's names they are, and every conversion between them
// really premultiplies, unpremultiplies or drops alpha, so a halo or a swapped channel cannot sneak in
// as a relabelled buffer.
using System.Runtime.InteropServices;
using AvAlpha = Avalonia.Platform.AlphaFormat;
using AvFormat = Avalonia.Platform.PixelFormat;
using AvFormats = Avalonia.Platform.PixelFormats;
using AvBitmap = Avalonia.Media.Imaging.Bitmap;
using PixelFormats = System.Windows.Media.PixelFormats;

namespace System.Windows.Media
{
    /// <summary>WPF's pixel formats, by name and where WPF keeps them. Each one says the byte layout and the alpha together.</summary>
    public enum PixelFormats { Bgra32, Pbgra32, Bgr32, Gray8 }
}

namespace KillerFamily.Compat
{
    public static class PixelFormatExtensions
    {
        extension(PixelFormats format)
        {
            public int BitsPerPixel => format == PixelFormats.Gray8 ? 8 : 32;
        }
        extension(AvFormat? format)
        {
            public int BitsPerPixel => format?.BitsPerPixel ?? 32;
            // A plain Avalonia bitmap's Format names its bytes but not its alpha, so it never claims to
            // be one of WPF's formats. The caller then converts, which is always right. The pictures made
            // here answer with their own Format, which does name the alpha.
            public static bool operator ==(AvFormat? left, PixelFormats right) => false;
            public static bool operator !=(AvFormat? left, PixelFormats right) => true;
        }
    }

    /// <summary>Reads and converts BGRA pixels between WPF's formats.</summary>
    public static class PixelLayout
    {
        internal static int Bytes(PixelFormats format) => format == PixelFormats.Gray8 ? 1 : 4;

        /// <summary>How a picture is stored: always BGRA, with the alpha its format names. A gray
        /// picture is stored opaque and handed out as one byte a pixel.</summary>
        internal static AvAlpha StoredAlpha(PixelFormats format) => format switch
        {
            PixelFormats.Bgra32 => AvAlpha.Unpremul,
            PixelFormats.Pbgra32 => AvAlpha.Premul,
            _ => AvAlpha.Opaque,
        };

        /// <summary>The WPF format a bitmap answers to.</summary>
        public static PixelFormats Of(AvBitmap bitmap) => bitmap switch
        {
            System.Windows.Media.Imaging.PictureBitmap picture => picture.Format,
            _ when bitmap.Format == AvFormats.Gray8 => PixelFormats.Gray8,
            _ => StoredAs(bitmap.AlphaFormat),
        };

        private static PixelFormats StoredAs(AvAlpha? alpha) => alpha switch
        {
            AvAlpha.Unpremul => PixelFormats.Bgra32,
            AvAlpha.Opaque => PixelFormats.Bgr32,
            _ => PixelFormats.Pbgra32,
        };

        /// <summary>Every pixel of a bitmap, in the format asked for, rows packed with no padding.</summary>
        public static byte[] Read(AvBitmap source, PixelFormats want)
        {
            int w = source.PixelSize.Width, h = source.PixelSize.Height;
            byte[] bgra;
            PixelFormats from;
            if (source.Format is { } native && (native == AvFormats.Bgra8888 || native == AvFormats.Rgba8888))
            {
                bgra = Raw(source, w * 4, w * h * 4);
                if (native == AvFormats.Rgba8888) SwapRedBlue(bgra);
                from = StoredAs(source.AlphaFormat);
            }
            else if (source.Format == AvFormats.Gray8)
            {
                var gray = Raw(source, w, w * h);
                if (want == PixelFormats.Gray8) return gray;
                bgra = new byte[w * h * 4];
                for (int i = 0; i < gray.Length; i++) { bgra[i * 4] = bgra[i * 4 + 1] = bgra[i * 4 + 2] = gray[i]; bgra[i * 4 + 3] = 255; }
                from = PixelFormats.Bgr32;
            }
            else
            {
                // Any other layout is drawn once onto a BGRA surface, which Avalonia reads back premultiplied.
                using var surface = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(w, h));
                using (var dc = surface.CreateDrawingContext()) dc.DrawImage(source, new Rect(0, 0, w, h));
                bgra = Raw(surface, w * 4, w * h * 4);
                from = PixelFormats.Pbgra32;
            }
            return Convert(bgra, from, want);
        }

        private static byte[] Raw(AvBitmap source, int stride, int length)
        {
            var bytes = new byte[length];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { source.CopyPixels(new PixelRect(source.PixelSize), pin.AddrOfPinnedObject(), length, stride); }
            finally { pin.Free(); }
            return bytes;
        }

        private static void SwapRedBlue(byte[] px)
        {
            for (int i = 0; i < px.Length; i += 4) (px[i], px[i + 2]) = (px[i + 2], px[i]);
        }

        /// <summary>BGRA pixels in one format, as another. Gray comes out one byte a pixel.</summary>
        public static byte[] Convert(byte[] bgra, PixelFormats from, PixelFormats to)
        {
            if (from == to) return bgra;
            if (from == PixelFormats.Gray8) throw new ArgumentException("Gray pixels are expanded before they convert.", nameof(from));
            var straight = new byte[bgra.Length];
            for (int i = 0; i < bgra.Length; i += 4)
            {
                byte a = from == PixelFormats.Bgr32 ? (byte)255 : bgra[i + 3];
                if (from == PixelFormats.Pbgra32 && a != 255)
                {
                    for (int c = 0; c < 3; c++) straight[i + c] = a == 0 ? (byte)0 : (byte)Math.Min(255, (bgra[i + c] * 255 + a / 2) / a);
                }
                else { straight[i] = bgra[i]; straight[i + 1] = bgra[i + 1]; straight[i + 2] = bgra[i + 2]; }
                straight[i + 3] = a;
            }
            switch (to)
            {
                case PixelFormats.Bgra32:
                    return straight;
                case PixelFormats.Bgr32:
                    for (int i = 3; i < straight.Length; i += 4) straight[i] = 255;
                    return straight;
                case PixelFormats.Pbgra32:
                    for (int i = 0; i < straight.Length; i += 4)
                    {
                        int a = straight[i + 3];
                        if (a == 255) continue;
                        for (int c = 0; c < 3; c++) straight[i + c] = (byte)((straight[i + c] * a + 127) / 255);
                    }
                    return straight;
                default:
                    var gray = new byte[straight.Length / 4];
                    for (int i = 0; i < gray.Length; i++)
                        gray[i] = (byte)((straight[i * 4 + 2] * 299 + straight[i * 4 + 1] * 587 + straight[i * 4] * 114 + 500) / 1000);
                    return gray;
            }
        }
    }

    public static class PictureExtensions
    {
        extension(AvBitmap bitmap)
        {
            public int PixelWidth => bitmap.PixelSize.Width;
            public int PixelHeight => bitmap.PixelSize.Height;
            public double DpiX => bitmap.Dpi.X;
            public double DpiY => bitmap.Dpi.Y;
            /// <summary>Avalonia bitmaps are never changed behind a reader's back, so they count as frozen.</summary>
            public bool IsFrozen => true;
            public bool CanFreeze => true;
            public void Freeze() { }

            /// <summary>The pixels in the bitmap's own WPF format (see PixelLayout.Of).</summary>
            public void CopyPixels(byte[] pixels, int stride, int offset) =>
                bitmap.CopyPixels(new Int32Rect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height), pixels, stride, offset);

            public void CopyPixels(Int32Rect area, byte[] pixels, int stride, int offset)
            {
                var format = PixelLayout.Of(bitmap);
                int bytes = PixelLayout.Bytes(format), width = bitmap.PixelSize.Width;
                var all = PixelLayout.Read(bitmap, format);
                for (int y = 0; y < area.Height; y++)
                    Buffer.BlockCopy(all, ((area.Y + y) * width + area.X) * bytes, pixels, offset + y * stride, area.Width * bytes);
            }
        }
    }
}

namespace System.Windows.Media.Imaging
{
    using KillerFamily.Compat;

    /// <summary>A picture held in memory with one of WPF's pixel formats.</summary>
    public abstract class PictureBitmap : Avalonia.Media.Imaging.WriteableBitmap
    {
        protected PictureBitmap(int width, int height, Vector dpi, PixelFormats format)
            : base(new PixelSize(Math.Max(1, width), Math.Max(1, height)), dpi, AvFormats.Bgra8888, PixelLayout.StoredAlpha(format)) => Format = format;

        /// <summary>The WPF format: what CopyPixels hands out and WritePixels takes.</summary>
        public new PixelFormats Format { get; }

        /// <summary>Writes pixels given in this picture's format, gray ones spread over BGR.</summary>
        protected void Fill(byte[] pixels, int stride, int offset, Int32Rect area)
        {
            using var buffer = base.Lock();
            if (Format == PixelFormats.Gray8)
            {
                var row = new byte[area.Width * 4];
                for (int y = 0; y < area.Height; y++)
                {
                    for (int x = 0; x < area.Width; x++)
                    {
                        byte g = pixels[offset + y * stride + x];
                        row[x * 4] = row[x * 4 + 1] = row[x * 4 + 2] = g;
                        row[x * 4 + 3] = 255;
                    }
                    Marshal.Copy(row, 0, buffer.Address + (area.Y + y) * buffer.RowBytes + area.X * 4, row.Length);
                }
                return;
            }
            for (int y = 0; y < area.Height; y++)
                Marshal.Copy(pixels, offset + y * stride, buffer.Address + (area.Y + y) * buffer.RowBytes + area.X * 4, area.Width * 4);
        }

        protected void Fill(byte[] packed) => Fill(packed, PixelSize.Width * PixelLayout.Bytes(Format), 0, new Int32Rect(0, 0, PixelSize.Width, PixelSize.Height));
    }

    /// <summary>A picture whose pixels the code writes, row by row or straight into the buffer.</summary>
    public sealed class WriteableBitmap : PictureBitmap
    {
        private Avalonia.Platform.ILockedFramebuffer? _locked;

        public WriteableBitmap(int width, int height, double dpiX, double dpiY, PixelFormats format, object? palette)
            : base(width, height, new Vector(dpiX, dpiY), format) { }

        public WriteableBitmap(AvBitmap source) : base(source.PixelSize.Width, source.PixelSize.Height, source.Dpi, PixelLayout.Of(source)) =>
            Fill(PixelLayout.Read(source, Format));

        public void WritePixels(Int32Rect area, byte[] pixels, int stride, int offset) => Fill(pixels, stride, offset, area);

        /// <summary>Opens the buffer for BackBuffer writes until Unlock. The buffer is BGRA: a gray picture's too.</summary>
        public new void Lock() => _locked ??= base.Lock();
        public IntPtr BackBuffer => (_locked ?? throw new InvalidOperationException("Lock the bitmap first.")).Address;
        public int BackBufferStride => (_locked ?? throw new InvalidOperationException("Lock the bitmap first.")).RowBytes;
        public void AddDirtyRect(Int32Rect area) { }
        public void Unlock()
        {
            _locked?.Dispose();
            _locked = null;
        }
    }

    /// <summary>A picture in another pixel format, with its alpha really converted.</summary>
    public sealed class FormatConvertedBitmap : PictureBitmap
    {
        public FormatConvertedBitmap(AvBitmap source, PixelFormats destinationFormat, object? palette, double alphaThreshold)
            : base(source.PixelSize.Width, source.PixelSize.Height, source.Dpi, destinationFormat) =>
            Fill(PixelLayout.Read(source, destinationFormat));
    }

    /// <summary>A rectangle cut from a picture, in the picture's own format.</summary>
    public sealed class CroppedBitmap : PictureBitmap
    {
        public CroppedBitmap(AvBitmap source, Int32Rect sourceRect) : base(sourceRect.Width, sourceRect.Height, source.Dpi, PixelLayout.Of(source))
        {
            int bytes = PixelLayout.Bytes(Format), width = source.PixelSize.Width;
            var all = PixelLayout.Read(source, Format);
            var cut = new byte[sourceRect.Width * sourceRect.Height * bytes];
            for (int y = 0; y < sourceRect.Height; y++)
                Buffer.BlockCopy(all, ((sourceRect.Y + y) * width + sourceRect.X) * bytes, cut, y * sourceRect.Width * bytes, sourceRect.Width * bytes);
            Fill(cut);
        }
    }

    /// <summary>A picture turned, flipped or scaled. Quarter turns and flips move whole pixels, so a
    /// capture stays sharp; only scaling and odd angles are drawn.</summary>
    public sealed class TransformedBitmap : PictureBitmap
    {
        public TransformedBitmap(AvBitmap source, Avalonia.Media.Transform newTransform) : this(source, newTransform.Value)
        {
            Source = source;
            Transform = newTransform;
        }

        /// <summary>The picture before the transform, so a second turn can start from it instead of stacking.</summary>
        public AvBitmap Source { get; } = null!;
        public Avalonia.Media.Transform Transform { get; } = null!;

        private TransformedBitmap(AvBitmap source, Matrix m) : this(source, m, Bounds(source, m)) { }

        private TransformedBitmap(AvBitmap source, Matrix m, PixelRect bounds)
            : base(bounds.Width, bounds.Height, source.Dpi, PixelLayout.Of(source))
        {
            int w = source.PixelSize.Width, h = source.PixelSize.Height, bytes = PixelLayout.Bytes(Format);
            if (IsUnit(m.M11) && IsUnit(m.M12) && IsUnit(m.M21) && IsUnit(m.M22) && Math.Abs(m.M11 * m.M22 - m.M12 * m.M21) == 1)
            {
                var all = PixelLayout.Read(source, Format);
                var turned = new byte[bounds.Width * bounds.Height * bytes];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var at = m.Transform(new Point(x + .5, y + .5));
                        int tx = (int)Math.Floor(at.X) - bounds.X, ty = (int)Math.Floor(at.Y) - bounds.Y;
                        if ((uint)tx >= (uint)bounds.Width || (uint)ty >= (uint)bounds.Height) continue;
                        Buffer.BlockCopy(all, (y * w + x) * bytes, turned, (ty * bounds.Width + tx) * bytes, bytes);
                    }
                Fill(turned);
                return;
            }
            // Scaling and odd angles are drawn, smoothly. Avalonia's own resize takes only decoded files, not written pictures.
            using var surface = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(bounds.Width, bounds.Height));
            using (var dc = surface.CreateDrawingContext())
            using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality }))
            using (dc.PushTransform(m * Matrix.CreateTranslation(-bounds.X, -bounds.Y)))
                dc.DrawImage(source, new Rect(0, 0, w, h));
            Fill(PixelLayout.Read(surface, Format));
        }

        private static bool IsUnit(double v) => v is 0 or 1 or -1;

        private static PixelRect Bounds(AvBitmap source, Matrix m)
        {
            var box = new Rect(0, 0, source.PixelSize.Width, source.PixelSize.Height).TransformToAABB(m);
            int x = (int)Math.Round(box.X), y = (int)Math.Round(box.Y);
            return new PixelRect(x, y, Math.Max(1, (int)Math.Round(box.Right) - x), Math.Max(1, (int)Math.Round(box.Bottom) - y));
        }
    }

    /// <summary>A picture read from a file or stream. Its size, format and orientation come from the
    /// file's header at once; the pixels are decoded the first time something draws or reads them.</summary>
    public sealed class BitmapFrame
    {
        private readonly byte[]? _file;
        private readonly BitmapCreateOptions _create;
        private AvBitmap? _picture;

        private BitmapFrame(byte[] file, BitmapCreateOptions create, BitmapCacheOption cache)
        {
            (_file, _create) = (file, create);
            var header = PictureHeader.Read(file);
            Format = header.Format;
            Metadata = header.Orientation is { } turn ? new BitmapMetadata(turn) : null;
            if (header.Width > 0 && cache != BitmapCacheOption.OnLoad) { PixelWidth = header.Width; PixelHeight = header.Height; return; }
            _ = Picture;
        }

        private BitmapFrame(AvBitmap picture)
        {
            _picture = picture;
            Format = PixelLayout.Of(picture);
            PixelWidth = picture.PixelSize.Width;
            PixelHeight = picture.PixelSize.Height;
        }

        /// <summary>The decoded picture, in this frame's format.</summary>
        internal AvBitmap Picture
        {
            get
            {
                if (_picture != null) return _picture;
                using var decoded = PictureColors.InSrgb(_file!, _create) ?? new AvBitmap(new MemoryStream(_file!));
                _picture = new FormatConvertedBitmap(decoded, Format, null, 0);
                PixelWidth = _picture.PixelSize.Width;
                PixelHeight = _picture.PixelSize.Height;
                return _picture;
            }
        }

        public int PixelWidth { get; private set; }
        public int PixelHeight { get; private set; }
        public PixelFormats Format { get; }
        public double DpiX => 96;
        public double DpiY => 96;
        public object? Metadata { get; }
        /// <summary>The decoder that made it. Each frame read here is a file's only picture, so there is none to list.</summary>
        public BitmapDecoder? Decoder => null;
        public bool IsFrozen => true;
        public void Freeze() { }
        public void CopyPixels(byte[] pixels, int stride, int offset) => Picture.CopyPixels(pixels, stride, offset);
        public void CopyPixels(Int32Rect area, byte[] pixels, int stride, int offset) => Picture.CopyPixels(area, pixels, stride, offset);

        public static implicit operator AvBitmap(BitmapFrame frame) => frame.Picture;

        public static BitmapFrame Create(AvBitmap picture) => new(picture);
        public static BitmapFrame Create(Stream stream, BitmapCreateOptions create, BitmapCacheOption cache) => new(ReadAll(stream), create, cache);
        public static BitmapFrame Create(Uri file, BitmapCreateOptions create, BitmapCacheOption cache) => new(File.ReadAllBytes(file.LocalPath), create, cache);
        internal static BitmapFrame FromFile(byte[] file, BitmapCreateOptions create, BitmapCacheOption cache) => new(file, create, cache);

        internal static byte[] ReadAll(Stream stream)
        {
            if (stream is MemoryStream memory && memory.Position == 0 && memory.TryGetBuffer(out var whole) && whole.Offset == 0 && whole.Count == memory.Length)
                return whole.Array!.Length == whole.Count ? whole.Array : whole.ToArray();
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    /// <summary>A picture file can name a color profile, as a phone's wide-gamut photo does. WPF turns its colors into sRGB as it
    /// decodes, unless it is told to ignore the profile. Avalonia never looks at it, and the colors would come out dull.</summary>
    internal static class PictureColors
    {
        /// <summary>The picture in sRGB, or null when Avalonia's decoder shows the right colors: it has no other profile, one that
        /// can't be read, or the caller wants them as they are. A TIFF, which that decoder can't read, always comes from here.</summary>
        internal static AvBitmap? InSrgb(byte[] file, BitmapCreateOptions create)
        {
            bool stay = (create & BitmapCreateOptions.IgnoreColorProfile) != 0;
            if (TiffReader.Is(file)) return Tiff(file, stay);
            if (stay) return null;
            using var data = SkiaSharp.SKData.CreateCopy(file);
            using var codec = SkiaSharp.SKCodec.Create(data);
            if (codec?.Info is not { ColorSpace: { IsSrgb: false } } stored) return null;
            bool solid = stored.AlphaType == SkiaSharp.SKAlphaType.Opaque;
            using var srgb = SkiaSharp.SKColorSpace.CreateSrgb();
            var info = new SkiaSharp.SKImageInfo(stored.Width, stored.Height, SkiaSharp.SKColorType.Bgra8888,
                solid ? SkiaSharp.SKAlphaType.Opaque : SkiaSharp.SKAlphaType.Premul, srgb);
            using var pixels = new SkiaSharp.SKBitmap(info);
            // A file that was cut short still shows what there is of it, as Avalonia's own decoder does.
            if (codec.GetPixels(info, pixels.GetPixels()) is not (SkiaSharp.SKCodecResult.Success or SkiaSharp.SKCodecResult.IncompleteInput)) return null;
            return Made(pixels);
        }

        private static AvBitmap? Tiff(byte[] file, bool stay)
        {
            if (TiffReader.Read(file) is not { } picture) return null;
            using var srgb = SkiaSharp.SKColorSpace.CreateSrgb();
            using var profile = stay || picture.Profile == null ? null : SkiaSharp.SKColorSpace.CreateIcc(picture.Profile);
            var stored = new SkiaSharp.SKImageInfo(picture.Width, picture.Height, SkiaSharp.SKColorType.Bgra8888,
                picture.Solid ? SkiaSharp.SKAlphaType.Opaque : SkiaSharp.SKAlphaType.Unpremul, profile ?? srgb);
            using var pixels = new SkiaSharp.SKBitmap(stored.WithAlphaType(picture.Solid ? SkiaSharp.SKAlphaType.Opaque : SkiaSharp.SKAlphaType.Premul).WithColorSpace(srgb));
            var pin = GCHandle.Alloc(picture.Bgra, GCHandleType.Pinned);
            try
            {
                using var from = new SkiaSharp.SKPixmap(stored, pin.AddrOfPinnedObject(), stored.RowBytes);
                return from.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes) ? Made(pixels) : null;
            }
            finally { pin.Free(); }
        }

        private static AvBitmap Made(SkiaSharp.SKBitmap pixels) =>
            new(AvFormat.Bgra8888, pixels.AlphaType == SkiaSharp.SKAlphaType.Opaque ? AvAlpha.Opaque : AvAlpha.Premul, pixels.GetPixels(),
                new PixelSize(pixels.Width, pixels.Height), new Vector(96, 96), pixels.RowBytes);
    }

    /// <summary>The EXIF tags a JPEG or TIFF states, read by WPF's query names: "/app1/ifd/{ushort=N}"
    /// for a JPEG and "/ifd/{ushort=N}" for a TIFF. Only the orientation tag (274) is kept.</summary>
    public sealed class BitmapMetadata
    {
        private readonly ushort _orientation;
        internal BitmapMetadata(ushort orientation) => _orientation = orientation;
        public bool ContainsQuery(string query) => query is "/app1/ifd/{ushort=274}" or "/ifd/{ushort=274}";
        public object? GetQuery(string query) => ContainsQuery(query) ? _orientation : null;
    }

    /// <summary>Reads a picture file and lists its one frame. A stream is read whole and decoded on first use.
    /// A PNG or JPEG comes back as PngBitmapDecoder or JpegBitmapDecoder, so "decoder is PngBitmapDecoder"
    /// asks what the file really is, as in WPF.</summary>
    public class PictureDecoder
    {
        private protected PictureDecoder(BitmapFrame frame) => Frames = [frame];
        public IReadOnlyList<BitmapFrame> Frames { get; }

        internal static PictureDecoder For(byte[] file, BitmapCreateOptions create, BitmapCacheOption cache)
        {
            var frame = BitmapFrame.FromFile(file, create, cache);
            return file switch
            {
                [0x89, (byte)'P', (byte)'N', (byte)'G', ..] => new PngBitmapDecoder(frame),
                [0xFF, 0xD8, ..] => new JpegBitmapDecoder(frame),
                _ => new PictureDecoder(frame),
            };
        }
    }

    public sealed class PngBitmapDecoder : PictureDecoder
    {
        internal PngBitmapDecoder(BitmapFrame frame) : base(frame) { }
        public PngBitmapDecoder(Stream stream, BitmapCreateOptions create, BitmapCacheOption cache) : base(BitmapFrame.Create(stream, create, cache)) { }
    }

    public sealed class JpegBitmapDecoder : PictureDecoder
    {
        internal JpegBitmapDecoder(BitmapFrame frame) : base(frame) { }
        public JpegBitmapDecoder(Stream stream, BitmapCreateOptions create, BitmapCacheOption cache) : base(BitmapFrame.Create(stream, create, cache)) { }
    }

    /// <summary>Width, height, WPF format and EXIF orientation from the first bytes of a PNG, JPEG, GIF, BMP or TIFF.</summary>
    internal readonly record struct PictureHeader(int Width, int Height, PixelFormats Format, ushort? Orientation)
    {
        internal static PictureHeader Read(byte[] f)
        {
            try
            {
                if (f.Length > 26 && f[0] == 0x89 && f[1] == 'P' && f[2] == 'N' && f[3] == 'G')
                {
                    // IHDR: width, height, bit depth, colour type (0 gray, 2 RGB, 3 palette, 4 gray and alpha, 6 RGBA).
                    var format = f[25] switch { 0 => PixelFormats.Gray8, 2 => PixelFormats.Bgr32, _ => PixelFormats.Bgra32 };
                    return new(Be32(f, 16), Be32(f, 20), format, null);
                }
                if (f.Length > 4 && f[0] == 0xFF && f[1] == 0xD8) return Jpeg(f);
                if (f.Length > 10 && f[0] == 'G' && f[1] == 'I' && f[2] == 'F')
                    return new(f[6] | f[7] << 8, f[8] | f[9] << 8, PixelFormats.Bgra32, null);
                if (f.Length > 26 && f[0] == 'B' && f[1] == 'M')
                    return new(BitConverter.ToInt32(f, 18), Math.Abs(BitConverter.ToInt32(f, 22)), f[28] == 32 ? PixelFormats.Bgra32 : PixelFormats.Bgr32, null);
                if (TiffReader.Is(f))
                {
                    var (width, height) = TiffReader.Size(f);
                    return new(width, height, PixelFormats.Bgra32, ExifOrientation(f, 0, f.Length));
                }
            }
            catch (IndexOutOfRangeException) { }
            catch (ArgumentException) { }
            return new(0, 0, PixelFormats.Bgra32, null);
        }

        private static PictureHeader Jpeg(byte[] f)
        {
            ushort? orientation = null;
            int i = 2;
            while (i + 4 <= f.Length && f[i] == 0xFF)
            {
                byte marker = f[i + 1];
                int length = f[i + 2] << 8 | f[i + 3];
                if (marker == 0xE1 && length > 8 && f[i + 4] == 'E' && f[i + 5] == 'x' && f[i + 6] == 'i' && f[i + 7] == 'f')
                    orientation ??= ExifOrientation(f, i + 10, i + 2 + length);
                // Start of frame (C0 to CF, less C4, C8 and CC): precision, height, width, components.
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    return new(f[i + 7] << 8 | f[i + 8], f[i + 5] << 8 | f[i + 6], f[i + 9] == 1 ? PixelFormats.Gray8 : PixelFormats.Bgr32, orientation);
                i += 2 + length;
            }
            return new(0, 0, PixelFormats.Bgr32, orientation);
        }

        /// <summary>Tag 274 of the first IFD of the TIFF block that starts at <paramref name="tiff"/>.</summary>
        private static ushort? ExifOrientation(byte[] f, int tiff, int end)
        {
            bool little = f[tiff] == 'I';
            int Read16(int at) => little ? f[at] | f[at + 1] << 8 : f[at] << 8 | f[at + 1];
            int Read32(int at) => little ? f[at] | f[at + 1] << 8 | f[at + 2] << 16 | f[at + 3] << 24 : f[at] << 24 | f[at + 1] << 16 | f[at + 2] << 8 | f[at + 3];
            int ifd = tiff + Read32(tiff + 4);
            if (ifd + 2 > end) return null;
            int count = Read16(ifd);
            for (int n = 0; n < count; n++)
            {
                int entry = ifd + 2 + n * 12;
                if (entry + 12 > end) break;
                if (Read16(entry) == 274) return (ushort)Read16(entry + 8);
            }
            return null;
        }

        private static int Be32(byte[] f, int at) => f[at] << 24 | f[at + 1] << 16 | f[at + 2] << 8 | f[at + 3];
    }
}
