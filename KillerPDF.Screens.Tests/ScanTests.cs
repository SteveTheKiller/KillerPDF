using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The camera scan's three views, drawn for a look: the camera with the page it finds, the list
    /// of pages, and one page with its corners.</summary>
    public sealed class ScanTests
    {
        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task TheScanViews(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Letter.pdf", Fixtures.Sized(2), "key-letter").Picked);
            phone.App.Scan();
            var scan = Assert.IsType<ScanPage>(phone.App.Front);
            await scan.Starting;
            phone.Settle();
            string name = $"{theme}-{language ?? "en"}-{width}x{height}";
            phone.Picture($"scan-camera-{name}");
            phone.Tap(phone.App.Kit.W["Phone_TakePicture"]);
            await scan.Taking;
            phone.Tap(phone.App.Kit.W["Phone_TakePicture"]);
            await scan.Taking;
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            phone.Settle();
            phone.Picture($"scan-list-{name}");
            phone.Tap(phone.App.Kit.W.Of("PageOf", 1, 2));
            phone.Settle();
            phone.Picture($"scan-page-{name}");
            Assert.True(phone.Shows(phone.App.Kit.W["Phone_ScanEdgesHint"]));
        }, width, height, language);
    }
}
