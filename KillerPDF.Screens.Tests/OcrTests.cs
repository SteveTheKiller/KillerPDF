using Avalonia.Controls;
using Avalonia.Input.Platform;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Reading the words on scanned pages: the languages, downloaded when first wanted, and the two
    /// things the words are for, a searchable document and the text of a page.</summary>
    public sealed class OcrTests
    {
        private static async Task OpenOcr(Phone phone, Disk? disk = null)
        {
            await phone.Open((disk ?? new Disk("Scan.pdf", Fixtures.Sized(2), "key-scan")).Picked);
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["Lbl_Ocr"]);
        }

        private static OcrPage Page(Phone phone) => Assert.IsType<OcrPage>(phone.App.Front);

        private static void Install(Phone phone, string code)
        {
            Directory.CreateDirectory(OcrLanguages.Folder(phone.Host));
            File.WriteAllText(OcrLanguages.File(phone.Host, code), "model");
        }

        private static string Text(byte[] pdf, int page) => new PdfPageContentReader(PdfDocument.Open(pdf)).Read(page).Text;

        private static async Task Until(Phone phone, Func<bool> done)
        {
            for (int i = 0; i < 400 && !done(); i++) { await Task.Delay(25); phone.Settle(); }
            Assert.True(done());
        }

        [Fact]
        public Task WithoutTesseractThereIsNoRow() => Phone.Run(async phone =>
        {
            phone.Host.CanRead = false;
            await phone.Open(new Disk("Scan.pdf", Fixtures.Sized(2), "key-scan").Picked);
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            Assert.Null(phone.Named(phone.App.Kit.W["Lbl_Ocr"]));
        });

        [Fact]
        public Task ALanguageIsDownloadedWhenItIsTapped() => Phone.Run(async phone =>
        {
            await OpenOcr(phone);
            phone.Tap(OcrLanguages.NameOf("deu"));
            await Page(phone).Downloading;
            phone.Settle();
            Assert.Equal([OcrCatalog.LanguageDataUrl("deu", highQuality: false)], phone.Host.Downloaded);
            Assert.True(OcrLanguages.Has(phone.Host, "deu"));
            Assert.Contains("deu", OcrLanguages.Chosen(phone.App.Kit.W));
            Assert.Equal(phone.App.Kit.W["Phone_Chosen"], Avalonia.Automation.AutomationProperties.GetItemStatus(phone.Find(OcrLanguages.NameOf("deu"))));
        });

        [Fact]
        public Task AFailedDownloadSaysSoAndLeavesNothing() => Phone.Run(async phone =>
        {
            phone.Host.DownloadFails = new HttpRequestException("offline");
            await OpenOcr(phone);
            phone.Tap(OcrLanguages.NameOf("deu"));
            await Page(phone).Downloading;
            phone.Settle();
            Assert.False(OcrLanguages.Has(phone.Host, "deu"));
            Assert.DoesNotContain("deu", OcrLanguages.Chosen(phone.App.Kit.W));
            Assert.True(phone.Shows(phone.App.Kit.W.Of("Err_LangDataFailed", OcrLanguages.NameOf("deu"))));
        });

        [Fact]
        public Task TheLanguageStartsAsTheAppsOwn() => Phone.Run(async phone =>
        {
            await OpenOcr(phone);
            Assert.Equal(["heb"], OcrLanguages.Chosen(phone.App.Kit.W));
        }, language: "HeIL");

        [Fact]
        public Task MakingTheDocumentSearchableWritesTheWordsAndSavesIt() => Phone.Run(async phone =>
        {
            Install(phone, "eng");
            var disk = new Disk("Scan.pdf", Fixtures.Sized(2), "key-scan");
            await OpenOcr(phone, disk);
            phone.Tap(phone.App.Kit.W.Short("Ocr_SearchablePdf"));
            await Page(phone).Reading;
            await phone.App.Saving;
            phone.Settle();
            Assert.Equal(["eng"], phone.Host.ReadIn);
            Assert.Equal(2, phone.Host.PagesRead);
            Assert.Equal(0, phone.Host.ReadersLeft);
            byte[] bytes = phone.App.Reading!.File.Bytes;
            Assert.Contains("Hello", Text(bytes, 0));
            Assert.Contains("Hello", Text(bytes, 1));
            Assert.Equal(bytes, disk.Bytes);
            Assert.False(phone.App.Reading.Changed);
            Assert.Null(phone.App.Front);
            Assert.True(phone.Shows(phone.App.Kit.W.Of("St_SearchableSaved", 2, 2)));
        });

        [Fact]
        public Task TheWordsOfAPageGoToTheClipboard() => Phone.Run(async phone =>
        {
            Install(phone, "eng");
            await OpenOcr(phone);
            phone.Tap(phone.App.Kit.W["Ctx_OcrPage"]);
            await Page(phone).Reading;
            phone.Settle();
            Assert.Equal(1, phone.Host.PagesRead);
            Assert.Equal("Hello", await TopLevel.GetTopLevel(phone.App)!.Clipboard!.TryGetTextAsync());
            Assert.False(phone.App.Reading!.Changed);
        });

        [Fact]
        public Task AMissingLanguageIsDownloadedFirstWhenThePersonAgrees() => Phone.Run(async phone =>
        {
            await OpenOcr(phone);
            phone.Tap(phone.App.Kit.W.Short("Ocr_SearchablePdf"));
            await Until(phone, () => phone.Named(phone.App.Kit.W["Btn_OK"]) != null);
            phone.Picture("ocr-ask");
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await Page(phone).Reading;
            await phone.App.Saving;
            Assert.Equal([OcrCatalog.LanguageDataUrl("eng", highQuality: false)], phone.Host.Downloaded);
            Assert.Equal(2, phone.Host.PagesRead);
        });

        [Fact]
        public Task SayingNoToTheDownloadReadsNothing() => Phone.Run(async phone =>
        {
            await OpenOcr(phone);
            phone.Tap(phone.App.Kit.W.Short("Ocr_SearchablePdf"));
            await Until(phone, () => phone.Named(phone.App.Kit.W["Btn_Cancel"]) != null);
            phone.Tap(phone.App.Kit.W["Btn_Cancel"]);
            await Page(phone).Reading;
            Assert.Empty(phone.Host.Downloaded);
            Assert.Equal(0, phone.Host.PagesRead);
            Assert.False(phone.App.Reading!.Changed);
        });

        [Fact]
        public Task BackStopsTheReadingAndChangesNothing() => Phone.Run(async phone =>
        {
            Install(phone, "eng");
            phone.Host.Hold = new TaskCompletionSource();
            await OpenOcr(phone);
            var page = Page(phone);
            phone.Tap(phone.App.Kit.W.Short("Ocr_SearchablePdf"));
            phone.Picture("ocr-reading");
            Assert.True(phone.Shows(phone.App.Kit.W.Of("PageOf", 1, 2)));
            Assert.True(phone.App.Back());
            await page.Reading;
            phone.Settle();
            Assert.Null(phone.App.Front);
            Assert.Equal(0, phone.Host.PagesRead);
            Assert.Equal(0, phone.Host.ReadersLeft);
            Assert.False(phone.App.Reading!.Changed);
        });

        [Fact]
        public Task HighQualityFetchesTheLargerModelsOfTheChosenLanguages() => Phone.Run(async phone =>
        {
            Install(phone, "eng");
            await OpenOcr(phone);
            phone.Tap(phone.App.Kit.W["Ocr_HighQuality"]);
            await Page(phone).Downloading;
            Assert.True(OcrLanguages.Best);
            Assert.Equal([OcrCatalog.LanguageDataUrl("eng", highQuality: true)], phone.Host.Downloaded);
            Assert.Contains("eng", OcrLanguages.KeptBest());
        });

        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task TheOcrPage(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            Install(phone, "eng");
            Install(phone, "deu");
            OcrLanguages.Choose(["eng", "deu"]);
            await OpenOcr(phone);
            phone.Picture($"ocr-{theme}-{language ?? "en"}-{width}x{height}");
            Assert.True(phone.Shows(phone.App.Kit.W["Ocr_Language"]));
        }, width, height, language);
    }
}
