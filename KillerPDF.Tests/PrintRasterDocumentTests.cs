using System.IO;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class PrintRasterDocumentTests
{
    [Fact]
    public void SerializedPrintKeepsDistinctPageImagesAndCopies()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), "killerpdf-print-" + Guid.NewGuid().ToString("N") + ".xps");
            try
            {
                using (var document = new PrintRasterDocument(copies: 2) { PageSize = new Size(100, 100) })
                {
                    foreach (byte[] pixel in new byte[][] { [0, 0, 255, 255], [0, 255, 0, 255], [255, 0, 0, 255] })
                    {
                        var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixel, 4);
                        bitmap.Freeze();
                        document.Add(bitmap);
                    }
                    Assert.Equal(6, document.PageCount);
                    using var xps = new XpsDocument(path, FileAccess.Write);
                    XpsDocument.CreateXpsDocumentWriter(xps).Write(document);
                }
                using var archive = ZipFile.OpenRead(path);
                Assert.Equal(6, archive.Entries.Count(entry => entry.FullName.EndsWith(".fpage", StringComparison.Ordinal)));
                Assert.True(archive.Entries.Count(entry => entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) == 3,
                    string.Join("\n", archive.Entries.Select(entry => entry.FullName)));
            }
            catch (Exception exception) { error = exception; }
            finally { if (File.Exists(path)) File.Delete(path); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Print serialization timed out.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    // Two-sided, an odd page count left the next copy starting on the back of the last one's final sheet.
    [Theory]
    [InlineData(3, 2, true, "0 1 2 blank 0 1 2")]
    [InlineData(3, 2, false, "0 1 2 0 1 2")]
    [InlineData(2, 2, true, "0 1 0 1")]
    [InlineData(1, 3, true, "0 blank 0 blank 0")]
    [InlineData(3, 1, true, "0 1 2")]
    public void EveryTwoSidedCopyStartsOnAFreshSheet(int pages, int copies, bool twoSided, string expected)
    {
        Exception? error = null;
        string printed = "";
        var thread = new Thread(() =>
        {
            try
            {
                using var document = new PrintRasterDocument(copies) { PageSize = new Size(100, 100), TwoSided = twoSided };
                for (int page = 0; page < pages; page++)
                {
                    // Each page is one row of a different width, so its drawing tells which page it is.
                    var bitmap = BitmapSource.Create(page + 1, 4, 96, 96, PixelFormats.Bgra32, null, new byte[(page + 1) * 16], (page + 1) * 4);
                    bitmap.Freeze();
                    document.Add(bitmap);
                }
                printed = string.Join(" ", Enumerable.Range(0, document.PageCount).Select(index =>
                {
                    var page = document.GetPage(index);
                    Assert.Equal(new Size(100, 100), page.Size);
                    Rect drawn = ((DrawingVisual)page.Visual).Drawing?.Bounds ?? Rect.Empty;
                    return drawn.IsEmpty ? "blank" : (Math.Round(drawn.Width / 25) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }));
            }
            catch (Exception exception) { error = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Print page composition timed out.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();

        Assert.Equal(expected, printed);
    }

    // #482: the command line prints a landscape page in a portrait job turned to fill the sheet.
    [Fact]
    public void LandscapePageTurnsToFillAPortraitSheet()
    {
        Exception? error = null;
        Rect bounds = Rect.Empty;
        var thread = new Thread(() =>
        {
            try
            {
                using var document = new PrintRasterDocument(copies: 1) { PageSize = new Size(100, 200) };
                byte[] pixels = [0, 0, 255, 255, 255, 0, 0, 255];
                var bitmap = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
                bitmap.Freeze();
                document.Add(bitmap);
                bounds = ((DrawingVisual)document.GetPage(0).Visual).Drawing.Bounds;
            }
            catch (Exception exception) { error = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Print page composition timed out.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();

        Assert.Equal(new Rect(0, 0, 100, 200), bounds);
    }
}
