using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Print pages render on white paper, so they go to the spooler as opaque bitmaps. A Bgra32 page was
// written into the XPS job as a transparent PNG, which a printer's print support app has to flatten,
// and Canon's crashed on it with the job reported as printed (issue 557).
public sealed class PrintOpaqueImageTests
{
    [Fact]
    public void PrintJobsHandTheSpoolerOpaquePageBitmaps()
    {
        string window = ShellSource.Read("Controls", "PrintPreviewWindow.cs");
        Assert.Contains("BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4)", window);
        Assert.DoesNotContain("PixelFormats.Bgra32, null, pixels, w * 4", window);

        string cli = ShellSource.Read("Features", "Cli", "CliRunner.cs");
        Assert.Contains("BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, raw, w * 4)", cli);
        Assert.DoesNotContain("PixelFormats.Bgra32, null, raw, w * 4", cli);
    }

    [Fact]
    public void AGrayscalePrintOfAnOpaquePageStaysOpaque()
    {
        byte[] pixels = [0, 0, 255, 255, 255, 128, 0, 255];
        BitmapSource page = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgr32, null, pixels, 8);

        BitmapSource gray = PrintColorConverter.CreateGrayscaleBitmap(page);

        Assert.Equal(PixelFormats.Bgr32, gray.Format);
        byte[] result = new byte[8];
        gray.CopyPixels(result, 8, 0);
        Assert.Equal(result[0], result[1]);
        Assert.Equal(result[1], result[2]);
        Assert.Equal(result[4], result[5]);
    }

    [Fact]
    public void AnOpaquePageGoesIntoTheXpsJobWithoutAnAlphaChannel()
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-print-{Guid.NewGuid():N}.xps");
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var pixels = new byte[64 * 64 * 4];
                Array.Fill(pixels, (byte)200);
                BitmapSource page = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgr32, null, pixels, 64 * 4);
                page.Freeze();
                var fixedPage = new FixedPage { Width = 96, Height = 96 };
                fixedPage.Children.Add(new Image { Source = page, Width = 96, Height = 96 });
                var content = new PageContent();
                ((IAddChild)content).AddChild(fixedPage);
                var document = new FixedDocument();
                document.Pages.Add(content);
                using var xps = new XpsDocument(path, FileAccess.ReadWrite);
                XpsDocument.CreateXpsDocumentWriter(xps).Write(document);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        try
        {
            Assert.Null(failure);
            using ZipArchive archive = ZipFile.OpenRead(path);
            ZipArchiveEntry png = Assert.Single(archive.Entries, entry => entry.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
            using Stream stream = png.Open();
            var header = new byte[26];
            stream.ReadExactly(header);
            Assert.Equal(2, header[25]);   // PNG color type 2 is RGB; 6 would carry alpha
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
