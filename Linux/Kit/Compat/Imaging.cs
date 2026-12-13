// Off-screen pictures: what the shared export files ask of WPF's bitmap classes.
using System.Windows;
namespace System.Windows.Media
{
    /// <summary>A drawing made in code, kept until a bitmap renders it.</summary>
    public sealed class DrawingVisual
    {
        private readonly DrawingGroup _group = new();
        internal DrawingGroup Drawing => _group;
        public KillerFamily.Compat.DrawingScope RenderOpen() => new(_group.Open());
    }
}
namespace System.Windows.Media.Imaging
{
    /// <summary>The app icon draws itself from its own file, so a decoded icon is only a mark that there is one.</summary>
    public sealed class BitmapDecoder
    {
        public object[] Frames { get; } = [KillerPDF.Controls.AppIcon.Main];
        public static BitmapDecoder Create(Uri _, BitmapCreateOptions create, BitmapCacheOption cache) => new();
    }
    public enum PngInterlaceOption { Off }
    public enum BitmapCreateOptions { None, IgnoreImageCache }
    public enum BitmapCacheOption { OnLoad }
    /// <summary>A picture read from a file, no wider than asked.</summary>
    public sealed class BitmapImage : IImage
    {
        private Avalonia.Media.Imaging.Bitmap? _bitmap;
        public BitmapCacheOption CacheOption { get; set; }
        public BitmapCreateOptions CreateOptions { get; set; }
        public int DecodePixelWidth { get; set; }
        public Uri? UriSource { get; set; }
        public void BeginInit() { }
        public void EndInit()
        {
            using var file = File.OpenRead(UriSource!.LocalPath);
            _bitmap = new(file);
            if (DecodePixelWidth <= 0 || _bitmap.PixelSize.Width <= DecodePixelWidth) return;
            file.Position = 0; _bitmap.Dispose(); _bitmap = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(file, DecodePixelWidth);
        }
        public void Freeze() { }
        public Size Size => _bitmap!.Size;
        public void Draw(Avalonia.Media.DrawingContext context, Rect source, Rect target) => ((IImage)_bitmap!).Draw(context, source, target);
    }
    public sealed class BitmapFrame
    {
        internal Avalonia.Media.Imaging.Bitmap Picture { get; private init; } = null!;
        public static BitmapFrame Create(Avalonia.Media.Imaging.Bitmap picture) => new() { Picture = picture };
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
        public override void Save(Stream to) => Frames[0].Picture.Save(to);
    }
    public sealed class JpegBitmapEncoder : BitmapEncoder
    {
        public int QualityLevel { get; set; } = 75;
        public override void Save(Stream to) => Frames[0].Picture.Save(to, new Avalonia.Media.Imaging.JpegBitmapEncoderOptions { Quality = QualityLevel });
    }
    public sealed class RenderTargetBitmap(int width, int height, double dpiX, double dpiY, KillerFamily.Compat.PixelFormats format)
    {
        private readonly Avalonia.Media.Imaging.RenderTargetBitmap _bitmap = new(new PixelSize(width, height), new Avalonia.Vector(dpiX, dpiY));
        public KillerFamily.Compat.PixelFormats Format => format;
        public static implicit operator Avalonia.Media.Imaging.Bitmap(RenderTargetBitmap b) => b._bitmap;
        public void Render(DrawingVisual visual) { using var dc = _bitmap.CreateDrawingContext(false); visual.Drawing.Draw(dc); }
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
        private readonly DrawingContext _dc = new(dc);
        public static implicit operator DrawingContext(DrawingScope scope) => scope._dc;
        public void DrawDrawing(Drawing drawing) => drawing.Draw(dc);
        public void DrawRectangle(IBrush? fill, Pen? pen, Rect area) => _dc.DrawRectangle(fill, pen, area);
        public void Dispose() => dc.Dispose();
    }
    public static class ImagingExtensions
    {
        extension(Avalonia.Media.Imaging.Bitmap)
        {
            public static Avalonia.Media.Imaging.Bitmap Create(int width, int height, double dpiX, double dpiY, PixelFormats format, object? palette, byte[] pixels, int stride)
            {
                var made = new WriteableBitmap(width, height, dpiX, dpiY, format, palette);
                made.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
                return made;
            }
        }
    }
}
