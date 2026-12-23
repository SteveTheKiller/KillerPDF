using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// The pictures the file picker's icon view shows, read by ShellIcons.
public sealed class PickerPictureTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("kp-picker-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    // Opening a file that OneDrive keeps online downloads it.
    [Fact]
    public void AnOnlineOnlyPictureIsNotReadUntilItIsHere() => OnSta(() =>
    {
        string file = Path.Combine(_folder, "online.png");
        SaveRedSquare(file);
        File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.Offline);
        Assert.Null(ShellIcons.Thumbnail(file, 96));
        // Downloading it leaves its time and size as they were.
        File.SetAttributes(file, FileAttributes.Normal);
        Assert.NotNull(ShellIcons.Thumbnail(file, 96));
    });

    // OneDrive marks its files with the two recall attributes, which ordinary code can't set on a real file.
    [Theory]
    [InlineData(0x1000, true)]
    [InlineData(0x40000, true)]
    [InlineData(0x400000, true)]
    [InlineData(0x20, false)]      // a plain file
    [InlineData(0x80000, false)]   // one kept on this PC
    public void TheAttributesOfAnOnlineOnlyFile(int bits, bool online) =>
        Assert.Equal(online, ShellIcons.IsOnlineOnly((FileAttributes)bits));

    // A phone stores a portrait photo on its side, red half left, with a tag that says to turn it clockwise.
    [Fact]
    public void APortraitPhotoStandsUpright() => OnSta(() =>
    {
        string file = Path.Combine(_folder, "portrait.jpg");
        SavePhoto(file, 6);
        var picture = Assert.IsAssignableFrom<BitmapSource>(ShellIcons.Thumbnail(file, 96));
        Assert.Equal((48, 96), (picture.PixelWidth, picture.PixelHeight));
        byte[] top = Pixel(picture, 24, 12), bottom = Pixel(picture, 24, 84);
        Assert.True(top[2] > 200 && top[0] < 60 && bottom[0] > 200 && bottom[2] < 60, "The photo is turned the wrong way.");
    });

    [Theory]
    [InlineData(false, 64)]   // made larger, a small picture is only soft
    [InlineData(true, 96)]
    public void APictureIsShrunkButNeverMadeLarger(bool photo, int width) => OnSta(() =>
    {
        string file = Path.Combine(_folder, photo ? "large.jpg" : "small.png");
        if (photo) SavePhoto(file, 1); else SaveRedSquare(file);
        Assert.Equal(width, Assert.IsAssignableFrom<BitmapSource>(ShellIcons.Thumbnail(file, 96)).PixelWidth);
    });

    private static byte[] Pixel(BitmapSource picture, int x, int y)
    {
        var pixel = new byte[4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel;
    }

    private static void SaveRedSquare(string file)
    {
        byte[] red = [.. Enumerable.Repeat(new byte[] { 0, 0, 255, 255 }, 64 * 64).SelectMany(pixel => pixel)];
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, red, 64 * 4)));
        using var output = File.Create(file);
        encoder.Save(output);
    }

    /// <summary>A 400 by 200 photo as stored, its left half red and its right half blue, with a camera's orientation tag.</summary>
    private static void SavePhoto(string file, ushort orientation)
    {
        const int width = 400, height = 200;
        var pixels = new byte[width * height * 3];
        for (int i = 0; i < width * height; i++) pixels[i * 3 + (i % width < width / 2 ? 2 : 0)] = 255;
        var tags = new BitmapMetadata("jpg");
        tags.SetQuery("/app1/ifd/{ushort=274}", orientation);
        var encoder = new JpegBitmapEncoder { QualityLevel = 100 };
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3), null, tags, null));
        using var output = File.Create(file);
        encoder.Save(output);
    }

    private static void OnSta(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { body(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
