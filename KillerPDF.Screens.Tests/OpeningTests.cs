using Avalonia;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The first screen: the sign, opening a document, scanning one, and the copyright line.</summary>
    public sealed class OpeningTests
    {
        [Fact]
        public Task TheFirstScreenHasTheSignOpenScanAndTheCopyright() => Phone.Run(phone =>
        {
            Assert.NotNull(phone.Named("KillerPDF"));
            phone.Find("Open");
            phone.Find("Scan");
            phone.Find("© 2026 Steve the Killer");
            phone.Picture("opening");
        });

        [Fact]
        public Task OpenAsksForADocument() => Phone.Run(phone =>
        {
            phone.Tap("Open");
            Assert.Equal(1, phone.Host.Picks);
        });

        [Fact]
        public Task ScanStartsTheCamera() => Phone.Run(phone =>
        {
            phone.Tap("Scan");
            Assert.IsType<ScanPage>(phone.App.Front);
        });

        [Fact]
        public Task WithoutACameraThereIsNoScan() => Phone.Run(phone =>
        {
            phone.Host.Lens = null;
            phone.App.Restyle();
            phone.Settle();
            Assert.Null(phone.Named("Scan"));
            phone.Find("Open");
        });

        [Fact]
        public Task TheCopyrightOpensTheSite() => Phone.Run(phone =>
        {
            phone.Tap("© 2026 Steve the Killer");
            Assert.Equal(["thekiller.net"], phone.Host.Browsed);
        });

        // The sign shrinks to fit and is never cut off.
        [Theory]
        [InlineData(320, 640)]
        [InlineData(360, 720)]
        [InlineData(720, 360)]
        public Task TheSignIsNeverCropped(double width, double height) => Phone.Run(phone =>
        {
            var sign = phone.Bounds(phone.Named("KillerPDF")!);
            Assert.True(sign.Width > 40, $"The sign is {sign.Width} wide.");
            Assert.True(new Rect(0, 0, width, height).Contains(sign), $"The sign {sign} is outside the screen.");
            phone.Picture($"opening-{width}x{height}");
        }, width, height);

        // Held sideways the whole screen is in sight without scrolling.
        [Fact]
        public Task SidewaysOpenAndScanAreInSight() => Phone.Run(phone =>
        {
            var screen = new Rect(0, 0, 720, 360);
            foreach (string name in new[] { "Open", "Scan", "© 2026 Steve the Killer" })
                Assert.True(screen.Contains(phone.Bounds(phone.Find(name))), name + " is outside the screen.");
        }, 720, 360);

        [Fact]
        public Task HebrewHasNoEnglishOnTheFirstScreen() => Phone.Run(phone =>
        {
            Assert.False(phone.Shows("Scan"));
            Assert.False(phone.Shows("Open"));
        }, language: "HeIL");

        [Fact]
        public Task RightToLeftKeepsTheSignAsItIs() => Phone.Run(phone =>
        {
            Assert.Equal(Avalonia.Media.FlowDirection.RightToLeft, phone.App.FlowDirection);
            Assert.Equal(Avalonia.Media.FlowDirection.LeftToRight, phone.Named("KillerPDF")!.FlowDirection);
            phone.Picture("opening-hebrew");
        }, language: "HeIL");

        [Theory]
        [InlineData("98SE")]
        [InlineData("TrashPolka")]
        [InlineData("Light")]
        public Task EveryThemeDrawsTheFirstScreen(string theme) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            // Trash Polka's ink is drawn on another thread and comes a moment later.
            for (int i = 0; i < 40; i++) { await Task.Delay(50); phone.Settle(); }
            phone.Find("Open");
            phone.Picture("opening-" + theme);
        });
    }
}
