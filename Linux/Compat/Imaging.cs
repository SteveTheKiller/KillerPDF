// Off-screen pictures: what the shared export files ask of WPF's bitmap classes.
using System.Windows;
namespace System.Windows.Media
{
    /// <summary>A drawing made in code, kept until a bitmap renders it.</summary>
    public sealed class DrawingVisual
    {
        private readonly DrawingGroup _group = new();
        internal DrawingGroup Drawing => _group;
        internal bool Smooth { get; set; }
        public KillerFamily.Compat.DrawingScope RenderOpen() => new(_group.Open());
    }
}
namespace System.Windows.Media.Imaging
{
    public sealed class BitmapDecoder
    {
        public List<BitmapFrame> Frames { get; } = [];
        public static BitmapDecoder Create(Stream from, BitmapCreateOptions create, BitmapCacheOption cache) => new() { Frames = { BitmapFrame.Create(from, create, cache) } };
    }
    public enum PngInterlaceOption { Off }
    [Flags] public enum BitmapCreateOptions { None = 0, PreservePixelFormat = 1, DelayCreation = 2, IgnoreColorProfile = 4, IgnoreImageCache = 8 }
    public enum BitmapCacheOption { OnLoad, None }
    /// <summary>A picture read from a file, no wider than asked.</summary>
    public sealed class BitmapImage : IImage
    {
        private Avalonia.Media.Imaging.Bitmap? _bitmap;
        public BitmapCacheOption CacheOption { get; set; }
        public BitmapCreateOptions CreateOptions { get; set; }
        public int DecodePixelWidth { get; set; }
        public Uri? UriSource { get; set; }
        public Stream? StreamSource { get; set; }
        public static implicit operator Avalonia.Media.Imaging.Bitmap(BitmapImage image) => image._bitmap!;
        public BitmapImage() { }
        public BitmapImage(Uri file) { UriSource = file; EndInit(); }
        private Avalonia.Vector _dpi;
        public double DpiX => _dpi.X;
        public double DpiY => _dpi.Y;
        public void BeginInit() { }
        public void EndInit()
        {
            using var file = StreamSource ?? File.OpenRead(UriSource!.LocalPath);
            (_bitmap, _dpi) = KillerFamily.Compat.PictureFrames.LoadWithResolution(file, DecodePixelWidth);
        }
        public void Freeze() { }
        public Size Size => _bitmap!.Size;
        public int PixelWidth => _bitmap!.PixelSize.Width;
        public int PixelHeight => _bitmap!.PixelSize.Height;
        /// <summary>The caller asks in this picture's size, which its resolution sets, and the bitmap wants pixels.</summary>
        public void Draw(Avalonia.Media.DrawingContext context, Rect source, Rect target) => ((IImage)_bitmap!).Draw(context, source * new Vector(PixelWidth / Size.Width, PixelHeight / Size.Height), target);
    }
    public sealed class BitmapFrame
    {
        internal Avalonia.Media.Imaging.Bitmap Picture { get; private init; } = null!;
        private Avalonia.Vector Dpi { get; init; }
        public static BitmapFrame Create(Avalonia.Media.Imaging.Bitmap picture) => new() { Picture = picture, Dpi = picture.Dpi };
        public static BitmapFrame Create(Stream from, BitmapCreateOptions create, BitmapCacheOption cache)
        {
            try { var (picture, dpi) = KillerFamily.Compat.PictureFrames.LoadWithResolution(from); return new() { Picture = picture, Dpi = dpi }; }
            catch (Exception error) when (error is not OutOfMemoryException) { throw new NotSupportedException(error.Message, error); }   // as WPF reports a picture it cannot read
        }
        public int PixelWidth => Picture.PixelSize.Width;
        public int PixelHeight => Picture.PixelSize.Height;
        public double DpiX => Dpi.X;
        public double DpiY => Dpi.Y;
        public void Freeze() { }
        public static implicit operator Avalonia.Media.Imaging.Bitmap(BitmapFrame frame) => frame.Picture;
    }
    public abstract class BitmapEncoder
    {
        public List<BitmapFrame> Frames { get; } = [];
        public abstract void Save(Stream to);
    }
    public sealed class PngBitmapEncoder : BitmapEncoder
    {
        public PngInterlaceOption Interlace { get; set; }
        public override void Save(Stream to) => Frames[0].Picture.Save(to, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    public sealed class JpegBitmapEncoder : BitmapEncoder
    {
        public int QualityLevel { get; set; } = 75;
        public override void Save(Stream to)
        {
            var picture = Frames[0].Picture;
            using var made = new MemoryStream();
            picture.Save(made, new Avalonia.Media.Imaging.JpegBitmapEncoderOptions { Quality = QualityLevel });
            byte[] file = made.ToArray();
            // The toolkit leaves the resolution out. It goes in the file's opening JFIF block: dots per inch, then across and down.
            if (file.Length > 18 && file.AsSpan(2, 2).SequenceEqual((ReadOnlySpan<byte>)[0xFF, 0xE0]) && file.AsSpan(6, 4).SequenceEqual("JFIF"u8))
            {
                file[13] = 1;
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(14), (ushort)Math.Clamp(Math.Round(Frames[0].DpiX), 1, ushort.MaxValue));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(16), (ushort)Math.Clamp(Math.Round(Frames[0].DpiY), 1, ushort.MaxValue));
            }
            to.Write(file);
        }
    }
    public sealed class RenderTargetBitmap(int width, int height, double dpiX, double dpiY, KillerFamily.Compat.PixelFormats format)
    {
        private readonly Avalonia.Media.Imaging.RenderTargetBitmap _bitmap = new(new PixelSize(width, height), new Avalonia.Vector(dpiX, dpiY));
        public KillerFamily.Compat.PixelFormats Format => format;
        public void Freeze() { }
        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(b))]
        public static implicit operator Avalonia.Media.Imaging.Bitmap?(RenderTargetBitmap? b) => b?._bitmap;
        public int PixelWidth => width;
        public int PixelHeight => height;
        public void Render(DrawingVisual visual)
        {
            using var dc = _bitmap.CreateDrawingContext(false);
            using (dc.PushRenderOptions(visual.Smooth ? new() { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality } : default)) visual.Drawing.Draw(dc);
        }
        public void Clear() { using var dc = _bitmap.CreateDrawingContext(true); }
        public void CopyPixels(byte[] to, int stride, int offset)
        {
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(to, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { _bitmap.CopyPixels(new PixelRect(0, 0, width, height), pin.AddrOfPinnedObject() + offset, to.Length - offset, stride); }
            finally { pin.Free(); }
        }
    }
}
namespace KillerFamily.Compat
{
    /// <summary>A drawing being recorded: the shared calls go through the compat context, and Dispose ends the recording.</summary>
    public sealed class DrawingScope(Avalonia.Media.DrawingContext dc) : IDisposable
    {
        private readonly DrawingContext _dc = new(dc, recording: true);
        public static implicit operator DrawingContext(DrawingScope scope) => scope._dc;
        public void DrawImage(IImage picture, Rect area) => _dc.DrawImage(picture, area);
        public void PushTransform(Transform transform) => _dc.PushTransform(transform);
        public void Pop() => _dc.Pop();
        public void DrawDrawing(Drawing drawing) => drawing.Draw(dc);
        public void DrawRectangle(IBrush? fill, Pen? pen, Rect area) => _dc.DrawRectangle(fill, pen, area);
        public void Dispose() => dc.Dispose();
    }
    public static class ImagingExtensions
    {
        extension(RenderOptions) { public static void SetBitmapScalingMode(System.Windows.Media.DrawingVisual visual, BitmapScalingMode mode) => visual.Smooth = mode == BitmapScalingMode.HighQuality; }
        extension(Avalonia.Media.Imaging.Bitmap)
        {
            public static Avalonia.Media.Imaging.Bitmap Create(int width, int height, double dpiX, double dpiY, PixelFormats format, object? palette, byte[] pixels, int stride)
            {
                if (format is PixelFormats.Gray8 or PixelFormats.Rgb24) (pixels, stride) = (Pixels.ToBgra(pixels, width, height, stride, format), width * 4);
                var made = new WriteableBitmap(width, height, dpiX, dpiY, format == PixelFormats.Pbgra32 ? format : PixelFormats.Bgra32, palette);
                made.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
                return made;
            }
        }
    }
}
