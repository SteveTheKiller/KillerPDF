using System.IO.Compression;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's Save menu tiles that make other files, and Import, on the phone.</summary>
    public sealed class FilePageTests
    {
        private static async Task Open(Phone phone)
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.ThreePages(), "key-doc").Picked);
            phone.Settle();
        }

        private static byte[] Png()
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize(300, 200), new Vector(96, 96));
            using (var context = bitmap.CreateDrawingContext())
                context.FillRectangle(Brushes.SteelBlue, new Rect(20, 20, 260, 160));
            using var into = new MemoryStream();
            bitmap.Save(into, new PngBitmapEncoderOptions());
            return into.ToArray();
        }

        [Fact]
        public Task TheZipHoldsTheFile() => Phone.Run(async phone =>
        {
            await Open(phone);
            var target = new Disk("Doc.zip", [], "key-zip");
            phone.Host.SaveTo = target;
            await FileTiles.Zip(phone.App);
            Assert.Equal("Doc.zip", phone.Host.Suggested);
            using var archive = new ZipArchive(new MemoryStream(target.Bytes));
            var entry = Assert.Single(archive.Entries);
            Assert.Equal("Doc.pdf", entry.Name);
            using var read = new MemoryStream();
            entry.Open().CopyTo(read);
            Assert.Equal(phone.App.Reading!.File.Bytes, read.ToArray());
        });

        [Fact]
        public Task PagesBecomePicturesInAFolder() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new ExportImagesPage(phone.App);
            phone.App.Show(page);
            phone.Settle();
            phone.Picture("export-images");
            page.Choose(false, 72, "1-2");
            await page.Export();
            Assert.Equal(["Doc-page-001.png", "Doc-page-002.png"], phone.Host.InFolder.Keys.Order());
            using var picture = new Bitmap(new MemoryStream(phone.Host.InFolder["Doc-page-001.png"].Bytes));
            Assert.True(picture.PixelSize.Width > 100);
        });

        [Fact]
        public Task TheContentIsExportedAsText() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new ExportDocumentPage(phone.App);
            phone.App.Show(page);
            phone.Settle();
            phone.Picture("export-document");
            page.Choose(PdfStructuredExportFormat.PlainText);
            var target = new Disk("Doc.txt", [], "key-txt");
            phone.Host.SaveTo = target;
            var exporting = page.Export();
            // Plain text leaves the drawn lines out, so the review lists them and asks first, as on the desktop.
            for (int i = 0; i < 200 && phone.Named(phone.App.Kit.W["Crash_Continue"]) == null; i++) { phone.Settle(); await Task.Delay(20); }
            Assert.True(phone.Shows(phone.App.Kit.W["ExportLoss_Vector"]));
            phone.Picture("export-losses");
            phone.Tap(phone.App.Kit.W["Crash_Continue"]);
            await exporting;
            Assert.Equal("Doc.txt", phone.Host.Suggested);
            Assert.NotEmpty(target.Bytes);
        });

        [Fact]
        public Task PicturesAreImportedAsANewDocument() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.App.PickPictures = () => Task.FromResult<IReadOnlyList<Picked>>(
                [new Picked("One.png", () => Task.FromResult<Stream>(new MemoryStream(Png())), null),
                 new Picked("Two.png", () => Task.FromResult<Stream>(new MemoryStream(Png())), null)]);
            await FileTiles.Import(phone.App);
            await phone.App.Opening;
            phone.Settle();
            Assert.Equal("Imported.pdf", phone.App.Reading!.File.Name);
            Assert.Equal(2, phone.App.Reading.File.Pages.Count);
            Assert.True(phone.App.Reading.Changed);
        });
    }
}
