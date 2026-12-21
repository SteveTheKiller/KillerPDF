// The photo JPEG encoder for DjVu photo pages and PDF images: Services/NativeWicJpegEncoder.cs for Linux, through Skia.
using SkiaSharp;

namespace KillerPDF.Services;

internal static class PhotoJpeg
{
    /// <summary>Encodes tightly packed 8-bit gray or RGB samples at the given quality with full color resolution (4:4:4),
    /// as the Windows encoder is set to, so thin colored text and rules stay sharp.</summary>
    internal static byte[] EncodePhoto(ReadOnlySpan<byte> samples, int width, int height, int components, int quality,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (components is not (1 or 3)) throw new ArgumentOutOfRangeException(nameof(components));
        if ((long)width * height * components != samples.Length)
            throw new ArgumentException("JPEG samples do not match the image dimensions.", nameof(samples));
        if (quality is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(quality));
        // Skia has no packed RGB type, and its JPEG encoder refuses RGBX, so RGB goes in as opaque RGBA; gray goes in as it is.
        var info = new SKImageInfo(width, height, components == 1 ? SKColorType.Gray8 : SKColorType.Rgba8888, SKAlphaType.Opaque);
        byte[] pixels;
        if (components == 1) pixels = samples.ToArray();
        else
        {
            long size = (long)width * height * 4;
            if (size > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(width), "The image is too large to encode as JPEG.");
            pixels = new byte[size];
            for (int from = 0, to = 0; from < samples.Length; from += 3, to += 4)
            {
                if ((from & 0xFFFFF) == 0) cancellationToken.ThrowIfCancellationRequested();
                pixels[to] = samples[from]; pixels[to + 1] = samples[from + 1]; pixels[to + 2] = samples[from + 2]; pixels[to + 3] = 255;
            }
        }
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            using var pixmap = new SKPixmap(info, pin.AddrOfPinnedObject(), info.RowBytes);
            using var data = pixmap.Encode(new SKJpegEncoderOptions(quality, SKJpegEncoderDownsample.Downsample444, SKJpegEncoderAlphaOption.Ignore))
                ?? throw new InvalidOperationException("The JPEG encoder made no image.");
            cancellationToken.ThrowIfCancellationRequested();
            return data.ToArray();
        }
        finally { pin.Free(); }
    }
}
