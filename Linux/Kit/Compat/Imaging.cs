// Off-screen pictures: what the shared export files ask of WPF's bitmap classes.
using System.Windows;
namespace System.Windows.Media
{
    /// <summary>A drawing made in code, kept until a bitmap renders it.</summary>
    public sealed class DrawingVisual : Avalonia.AvaloniaObject
    {
        private readonly DrawingGroup _group = new();
        internal DrawingGroup Drawing => _group;
        /// <summary>Set through RenderOptions.SetBitmapScalingMode; a bitmap rendering this pushes it.</summary>
        internal BitmapScalingMode? Scaling { get; set; }
        public KillerFamily.Compat.DrawingScope RenderOpen() => new(_group.Open());
    }
}
namespace System.Windows.Media.Imaging
{
    /// <summary>An icon draws itself from its file (AppIcon), so a decoded one only says which file that is.</summary>
    public sealed class BitmapDecoder
    {
        public object[] Frames { get; private init; } = [];
        public static BitmapDecoder Create(Uri file, BitmapCreateOptions create, BitmapCacheOption cache) => new() { Frames = [file] };
        /// <summary>A stream holds a picture to read, so its frames are real pictures (Pictures.cs).</summary>
        public static PictureDecoder Create(Stream stream, BitmapCreateOptions create, BitmapCacheOption cache) => PictureDecoder.For(BitmapFrame.ReadAll(stream), create, cache);
    }
    public enum PngInterlaceOption { Off }
    [Flags] public enum BitmapCreateOptions { None = 0, IgnoreImageCache = 1, PreservePixelFormat = 2, DelayCreation = 4, IgnoreColorProfile = 8 }
    public enum BitmapCacheOption { OnLoad, None, Default, OnDemand }
    /// <summary>A picture read from a file or a stream, no wider or taller than asked.</summary>
    public sealed class BitmapImage : IImage
    {
        private Avalonia.Media.Imaging.Bitmap? _bitmap;
        public BitmapCacheOption CacheOption { get; set; }
        public BitmapCreateOptions CreateOptions { get; set; }
        public int DecodePixelWidth { get; set; }
        public int DecodePixelHeight { get; set; }
        public Uri? UriSource { get; set; }
        public Stream? StreamSource { get; set; }
        public void BeginInit() { }
        public void EndInit()
        {
            // The whole file is read before EndInit returns, as WPF's OnLoad does, so the caller may close its stream.
            byte[] bytes = StreamSource is { } stream ? BitmapFrame.ReadAll(stream) : File.ReadAllBytes(UriSource!.LocalPath);
            var file = new MemoryStream(bytes);
            var converted = PictureColors.InSrgb(bytes, CreateOptions);
            _bitmap = converted ?? new(file);
            int width = _bitmap.PixelSize.Width, height = _bitmap.PixelSize.Height;
            bool wide = DecodePixelWidth > 0 && width > DecodePixelWidth, high = DecodePixelWidth <= 0 && DecodePixelHeight > 0 && height > DecodePixelHeight;
            if (!wide && !high) return;
            using var whole = _bitmap;
            file.Position = 0;
            // One whose colors were converted is in hand already, so it is made smaller instead of read again.
            _bitmap = converted != null ? converted.CreateScaledBitmap(wide ? new PixelSize(DecodePixelWidth, Math.Max(1, (int)((long)height * DecodePixelWidth / width)))
                    : new PixelSize(Math.Max(1, (int)((long)width * DecodePixelHeight / height)), DecodePixelHeight), Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality)
                : wide ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(file, DecodePixelWidth) : Avalonia.Media.Imaging.Bitmap.DecodeToHeight(file, DecodePixelHeight);
        }
        public void Freeze() { }
        public bool IsFrozen => true;
        public int PixelWidth => _bitmap!.PixelSize.Width;
        public int PixelHeight => _bitmap!.PixelSize.Height;
        public Size Size => _bitmap!.Size;
        public void Draw(Avalonia.Media.DrawingContext context, Rect source, Rect target) => ((IImage)_bitmap!).Draw(context, source, target);
        public static implicit operator Avalonia.Media.Imaging.Bitmap(BitmapImage image) => image._bitmap!;
    }
    public abstract class BitmapEncoder
    {
        public List<BitmapFrame> Frames { get; } = [];
        public abstract void Save(Stream to);
    }
    public sealed class PngBitmapEncoder : BitmapEncoder
    {
        public PngInterlaceOption Interlace { get; set; }
        public override void Save(Stream to) => Frames[0].Picture.Save(to, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
    public sealed class JpegBitmapEncoder : BitmapEncoder
    {
        public int QualityLevel { get; set; } = 75;
        public override void Save(Stream to) => Frames[0].Picture.Save(to, new Avalonia.Media.Imaging.JpegBitmapEncoderOptions { Quality = QualityLevel });
    }
    public sealed class RenderTargetBitmap(int width, int height, double dpiX, double dpiY, PixelFormats format)
    {
        private readonly Avalonia.Media.Imaging.RenderTargetBitmap _bitmap = new(new PixelSize(width, height), new Avalonia.Vector(dpiX, dpiY));
        public PixelFormats Format => format;
        public int PixelWidth => width;
        public int PixelHeight => height;
        public static implicit operator Avalonia.Media.Imaging.Bitmap(RenderTargetBitmap b) => b._bitmap;
        public void Render(DrawingVisual visual)
        {
            using var dc = _bitmap.CreateDrawingContext(false);
            if (visual.Scaling is not { } scaling) { visual.Drawing.Draw(dc); return; }
            using (dc.PushRenderOptions(new Avalonia.Media.RenderOptions
            {
                BitmapInterpolationMode = scaling == BitmapScalingMode.NearestNeighbor ? Avalonia.Media.Imaging.BitmapInterpolationMode.None : Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality,
            }))
                visual.Drawing.Draw(dc);
        }
        public void Render(Visual visual) => _bitmap.Render(visual);
        public void Freeze() { }
        public void Clear() { using var dc = _bitmap.CreateDrawingContext(true); }
        public void CopyPixels(byte[] to, int stride, int offset) => CopyPixels(new Int32Rect(0, 0, width, height), to, stride, offset);
        /// <summary>The drawn pixels, premultiplied BGRA, as Pbgra32 hands them out in WPF.</summary>
        public void CopyPixels(Int32Rect area, byte[] to, int stride, int offset)
        {
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(to, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { _bitmap.CopyPixels(new PixelRect(area.X, area.Y, area.Width, area.Height), pin.AddrOfPinnedObject() + offset, to.Length - offset, stride); }
            finally { pin.Free(); }
        }
    }
}
namespace KillerFamily.Compat
{
    /// <summary>A drawing being recorded: the shared calls go through the compat context, and Dispose ends the recording.</summary>
    public sealed class DrawingScope(Avalonia.Media.DrawingContext dc) : IDisposable
    {
        private readonly DrawingContext _dc = new(dc) { Recorded = true };
        public static implicit operator DrawingContext(DrawingScope scope) => scope._dc;
        public void DrawDrawing(Drawing drawing) => drawing.Draw(dc);
        public void DrawRectangle(IBrush? fill, Pen? pen, Rect area) => _dc.DrawRectangle(fill, pen, area);
        public void DrawRoundedRectangle(IBrush? fill, Pen? pen, Rect area, double rx, double ry) => _dc.DrawRoundedRectangle(fill, pen, area, rx, ry);
        public void DrawEllipse(IBrush? fill, Pen? pen, Point at, double rx, double ry) => _dc.DrawEllipse(fill, pen, at, rx, ry);
        public void DrawGeometry(IBrush? fill, Pen? pen, Geometry geometry) => _dc.DrawGeometry(fill, pen, geometry);
        public void DrawLine(Pen pen, Point a, Point b) => _dc.DrawLine(pen, a, b);
        public void DrawText(Avalonia.Media.FormattedText text, Point at) => _dc.DrawText(text, at);
        public void DrawImage(IImage image, Rect area) => _dc.DrawImage(image, area);
        public void PushTransform(Transform transform) => _dc.PushTransform(transform);
        public void PushOpacity(double opacity) => _dc.PushOpacity(opacity);
        public void PushClip(Geometry clip) => _dc.PushClip(clip);
        public void Pop() => _dc.Pop();
        /// <summary>Like WPF's close, this ends whatever is still pushed before the drawing is done.</summary>
        public void Dispose() => _dc.Dispose();
    }
    /// <summary>A picture that ships inside the app, as a translated page's resources name it.</summary>
    public sealed class PackagedPicture : IImage
    {
        private Avalonia.Media.Imaging.Bitmap? _bitmap;
        public Uri? UriSource { get; set; }
        private Avalonia.Media.Imaging.Bitmap Bitmap
        {
            get
            {
                if (_bitmap != null) return _bitmap;
                using var file = Avalonia.Platform.AssetLoader.Open(UriSource!);
                return _bitmap = new(file);
            }
        }
        public Size Size => Bitmap.Size;
        public void Draw(Avalonia.Media.DrawingContext context, Rect source, Rect target) => ((IImage)Bitmap).Draw(context, source, target);
    }
    public static class ImagingExtensions
    {
        extension(Avalonia.Media.DrawingGroup group)
        {
            /// <summary>WPF's Append: draws after what the group already holds. Avalonia's Open starts the
            /// group over, so the new drawing goes into a group of its own at the end.</summary>
            public DrawingContext Append()
            {
                var added = new Avalonia.Media.DrawingGroup();
                group.Children.Add(added);
                return new DrawingContext(added.Open()) { Recorded = true };
            }
        }
        extension(Avalonia.Media.Imaging.Bitmap)
        {
            public static Avalonia.Media.Imaging.Bitmap Create(int width, int height, double dpiX, double dpiY, System.Windows.Media.PixelFormats format, object? palette, byte[] pixels, int stride)
            {
                // The picture keeps the format it was given, so premultiplied pixels stay premultiplied.
                var made = new System.Windows.Media.Imaging.WriteableBitmap(width, height, dpiX, dpiY, format, palette);
                made.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
                return made;
            }
        }
    }
}
