// What the shared files ask of GDI+, which only Windows has: reading a picture file frame by frame and writing a PNG.
// Skia reads every format but TIFF, which is in Tiff.cs. Pixels are straight BGRA throughout, as Format32bppArgb is.
using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing
{
    public class Image : IDisposable
    {
        private readonly KillerFamily.Compat.PictureFrames? _frames;
        private KillerFamily.Compat.PictureFrame _frame;
        private byte[]? _pixels;

        private Image(byte[] file)
        {
            _frames = KillerFamily.Compat.PictureFrames.Read(file);
            _frame = _frames[0];
        }
        private protected Image(int width, int height, byte[] pixels)
        {
            _frame = new(width, height, 0, 0);
            _pixels = pixels;
        }
        public static Image FromFile(string path) => new(File.ReadAllBytes(path));
        public static Image FromStream(Stream from, bool useEmbeddedColorManagement = false, bool validateImageData = true)
        {
            using var all = new MemoryStream();
            from.CopyTo(all);
            return new(all.ToArray());
        }
        public int Width => _frame.Width;
        public int Height => _frame.Height;
        /// <summary>96 for a picture that stores none; <see cref="Flags"/> says which it is.</summary>
        public float HorizontalResolution => _frame.DpiX > 0 ? (float)_frame.DpiX : 96;
        public float VerticalResolution => _frame.DpiY > 0 ? (float)_frame.DpiY : 96;
        public int Flags => _frame.DpiX > 0 ? (int)ImageFlags.HasRealDpi : 0;
        public Guid[] FrameDimensionsList => [FrameDimension.Page.Guid];
        public int GetFrameCount(FrameDimension dimension) => _frames?.Count ?? 1;
        public int SelectActiveFrame(FrameDimension dimension, int index)
        {
            if (_frames is null || (_pixels is not null && _frame == _frames[index] && index == _index)) return 0;
            _index = index; _frame = _frames[index]; _pixels = null;
            return 0;
        }
        private int _index;
        internal byte[] Pixels => _pixels ??= _frames!.Decode(_index);

        public void SetResolution(float dpiX, float dpiY) => _frame = _frame with { DpiX = dpiX, DpiY = dpiY };
        public void Save(Stream to, ImageCodecInfo encoder, EncoderParameters? parameters) => Save(to, ImageFormat.Png);
        public void Save(Stream to, ImageFormat format)
        {
            var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            using var picture = SKImage.FromPixelCopy(info, Pixels, info.RowBytes);
            using var data = picture.Encode(SKEncodedImageFormat.Png, 100);
            var png = data.AsSpan();
            const int header = 33;   // the signature and the IHDR chunk, after which the resolution may come
            to.Write(png[..header]);
            if (_frame.DpiX > 0) to.Write(Resolution(_frame.DpiX, _frame.DpiY));
            to.Write(png[header..]);
        }
        private static byte[] Resolution(double dpiX, double dpiY)
        {
            byte[] chunk = new byte[21];
            BinaryPrimitives.WriteInt32BigEndian(chunk, 9);
            "pHYs"u8.CopyTo(chunk.AsSpan(4));
            BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(8), (int)Math.Round(dpiX / 0.0254));
            BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(12), (int)Math.Round(dpiY / 0.0254));
            chunk[16] = 1;   // dots per meter
            uint crc = uint.MaxValue;
            foreach (byte value in chunk.AsSpan(4, 13))
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
            BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(17), ~crc);
            return chunk;
        }
        public void Dispose() { _pixels = null; GC.SuppressFinalize(this); }
    }

    public sealed class Bitmap : Image
    {
        private GCHandle _pin;
        public Bitmap(int width, int height, PixelFormat format) : base(width, height, new byte[checked(width * height * 4)]) { }
        public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr pixels) : base(width, height, Copy(width, height, stride, pixels)) { }
        private static byte[] Copy(int width, int height, int stride, IntPtr from)
        {
            byte[] pixels = new byte[checked(width * height * 4)];
            for (int y = 0; y < height; y++) Marshal.Copy(from + y * stride, pixels, y * width * 4, width * 4);
            return pixels;
        }
        public BitmapData LockBits(Rectangle area, ImageLockMode mode, PixelFormat format)
        {
            if (area != new Rectangle(0, 0, Width, Height)) throw new NotSupportedException("Only a whole picture can be locked.");
            _pin = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
            return new() { Scan0 = _pin.AddrOfPinnedObject(), Stride = Width * 4, Width = Width, Height = Height };
        }
        public void UnlockBits(BitmapData data) => _pin.Free();
    }

    /// <summary>The shared files only copy a whole picture into a bitmap of its own size.</summary>
    public sealed class Graphics : IDisposable
    {
        private readonly Bitmap _to;
        private Graphics(Bitmap to) => _to = to;
        public static Graphics FromImage(Bitmap to) => new(to);
        public void DrawImage(Image from, int x, int y, int width, int height)
        {
            if ((x, y, width, height) != (0, 0, from.Width, from.Height) || (width, height) != (_to.Width, _to.Height)) throw new NotSupportedException("Only a whole picture at its own size can be drawn.");
            from.Pixels.CopyTo(_to.Pixels, 0);
        }
        public void Dispose() { }
    }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Format32bppArgb }
    public enum ImageLockMode { ReadOnly }
    [Flags] public enum ImageFlags { None = 0, HasRealDpi = 0x1000 }
    public sealed class EncoderParameters;
    public sealed class FrameDimension(Guid guid) { public Guid Guid => guid; public static FrameDimension Page { get; } = new(new("7462dc86-6180-4c7e-8e3f-ee7333a7a483")); }
    public sealed class BitmapData { public IntPtr Scan0 { get; init; } public int Stride { get; init; } public int Width { get; init; } public int Height { get; init; } }
    public sealed class ImageFormat(Guid guid) { public Guid Guid => guid; public static ImageFormat Png { get; } = new(new("b96b3caf-0728-11d3-9d7b-0000f81ef32e")); }
    public sealed class ImageCodecInfo
    {
        public Guid FormatID { get; private init; }
        public static ImageCodecInfo[] GetImageEncoders() => [new() { FormatID = ImageFormat.Png.Guid }];
    }
}

namespace KillerFamily.Compat
{
    /// <summary>A frame's size in pixels and the resolution it stores, zero when it stores none.</summary>
    internal readonly record struct PictureFrame(int Width, int Height, double DpiX, double DpiY);

    /// <summary>The frames of a picture file. Sizes are known at once; pixels are only decoded for the frame that is asked for.</summary>
    internal abstract class PictureFrames
    {
        internal abstract int Count { get; }
        internal abstract PictureFrame this[int index] { get; }
        internal abstract byte[] Decode(int index);

        internal static PictureFrames Read(byte[] file) => TiffFile.Is(file) ? new TiffFile(file) : new SkiaPicture(file);

        /// <summary>The first frame as the toolkit's own bitmap, TIFF included; no wider than asked, when a width is asked for.</summary>
        internal static Avalonia.Media.Imaging.Bitmap Load(Stream from, int width = 0) => LoadWithResolution(from, width).Picture;

        /// <summary>The same, with the resolution the file stores, which the toolkit's bitmap leaves behind; 96 when it stores none.</summary>
        internal static (Avalonia.Media.Imaging.Bitmap Picture, Avalonia.Vector Dpi) LoadWithResolution(Stream from, int width = 0)
        {
            using var all = new MemoryStream();
            from.CopyTo(all);
            var (x, y) = StoredResolution(all.GetBuffer().AsSpan(0, (int)all.Length));
            var picture = Load(all, width);
            return (picture, x > 0 && y > 0 ? new(x, y) : picture.Dpi);
        }
        private static Avalonia.Media.Imaging.Bitmap Load(MemoryStream all, int width)
        {
            all.Position = 0;
            if (!TiffFile.Is(all.GetBuffer().AsSpan(0, (int)all.Length)))
            {
                var whole = new Avalonia.Media.Imaging.Bitmap(all);
                if (width <= 0 || whole.PixelSize.Width <= width) return whole;
                whole.Dispose(); all.Position = 0;
                return Avalonia.Media.Imaging.Bitmap.DecodeToWidth(all, width);
            }
            var tiff = new TiffFile(all.ToArray());
            var (across, down, dpiX, dpiY) = tiff[0];
            var made = BitmapSource.Create(across, down, dpiX > 0 ? dpiX : 96, dpiY > 0 ? dpiY : 96, PixelFormats.Bgra32, null, tiff.Decode(0), across * 4);
            if (width <= 0 || across <= width) return made;
            using (made) return made.CreateScaledBitmap(new(width, Math.Max(1, (int)((long)down * width / across))));
        }

        private sealed class SkiaPicture : PictureFrames
        {
            private readonly byte[] _file;
            private readonly PictureFrame _frame;
            internal SkiaPicture(byte[] file)
            {
                using var codec = Open(file);
                var (dpiX, dpiY) = StoredResolution(file);
                _file = file; _frame = new(codec.Info.Width, codec.Info.Height, dpiX, dpiY); Count = Math.Max(1, codec.FrameCount);
            }
            private static SKCodec Open(byte[] file)
            {
                using var data = SKData.CreateCopy(file);
                return SKCodec.Create(data) ?? throw new ArgumentException("This file is not a picture that can be read.");
            }
            internal override int Count { get; }
            internal override PictureFrame this[int index] => _frame;
            internal override byte[] Decode(int index)
            {
                using var codec = Open(_file);
                var info = new SKImageInfo(_frame.Width, _frame.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
                byte[] pixels = new byte[checked(info.Width * info.Height * 4)];
                var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    var result = Count > 1 ? codec.GetPixels(info, pin.AddrOfPinnedObject(), info.RowBytes, new SKCodecOptions(index)) : codec.GetPixels(info, pin.AddrOfPinnedObject());
                    // A file that was cut short still shows what it has, as everywhere else in the app.
                    if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new ArgumentException($"This picture cannot be read ({result}).");
                }
                finally { pin.Free(); }
                return pixels;
            }
        }

        private static (double X, double Y) StoredResolution(ReadOnlySpan<byte> file)
        {
            if (file.Length > 8 && file[0] == 0x89 && file[1..].StartsWith("PNG"u8)) return Png(file);
            if (file.StartsWith(new byte[] { 0xFF, 0xD8 })) return Jpeg(file);
            if (file.StartsWith("BM"u8) && file.Length >= 46) return PerMeter(BinaryPrimitives.ReadInt32LittleEndian(file[38..]), BinaryPrimitives.ReadInt32LittleEndian(file[42..]));
            return default;
        }
        private static (double, double) PerMeter(int x, int y) => x > 0 && y > 0 ? (x * 0.0254, y * 0.0254) : default;
        private static (double, double) Png(ReadOnlySpan<byte> file)
        {
            for (int at = 8; at + 12 <= file.Length;)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
                var kind = file.Slice(at + 4, 4);
                if (length < 0 || length > file.Length - at - 12 || kind.SequenceEqual("IDAT"u8)) break;
                var body = file.Slice(at + 8, length);
                if (kind.SequenceEqual("pHYs"u8) && length >= 9) return body[8] == 1 ? PerMeter(BinaryPrimitives.ReadInt32BigEndian(body), BinaryPrimitives.ReadInt32BigEndian(body[4..])) : default;
                at += length + 12;
            }
            return default;
        }
        private static (double, double) Jpeg(ReadOnlySpan<byte> file)
        {
            (double, double) camera = default;
            for (int at = 2; at + 4 <= file.Length && file[at] == 0xFF;)
            {
                byte marker = file[at + 1];
                if (marker == 0xFF) { at++; continue; }
                int length = BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]);
                if (marker == 0xDA || length < 2 || at + 2 + length > file.Length) break;
                var body = file.Slice(at + 4, length - 2);
                if (marker == 0xE0 && body.Length >= 12 && body.StartsWith("JFIF\0"u8) && body[7] is 1 or 2)
                {
                    double unit = body[7] == 2 ? 2.54 : 1;
                    double x = BinaryPrimitives.ReadUInt16BigEndian(body[8..]) * unit, y = BinaryPrimitives.ReadUInt16BigEndian(body[10..]) * unit;
                    if (x > 0 && y > 0) return (x, y);
                }
                if (marker == 0xE1 && body.StartsWith("Exif\0\0"u8) && TiffFile.Is(body[6..]))
                    try { camera = TiffFile.ResolutionOf(body[6..].ToArray()); }
                    catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException or OverflowException) { }   // a camera's damaged notes say nothing about the picture
                at += 2 + length;
            }
            return camera;
        }
    }
}
