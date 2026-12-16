using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using KillerPdf.Engine.Security;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Opening a document, reading it, and the panel beside it.</summary>
    public sealed class ViewerTests
    {
        private static readonly byte[] Three = Fixtures.ThreePages();

        private static bool IsInk(Color? color) => color is { } c && c.R + c.G + c.B < 200;
        private static bool IsRed(Color? color) => color is { } c && c.R > 180 && c.G < 80 && c.B < 80;

        [Fact]
        public Task OpeningShowsTheFirstPageItsNameAndWhereYouAre() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Report.pdf", Three));
            var viewer = phone.App.Viewer;
            Assert.NotNull(viewer);
            Assert.True(phone.Shows("Report.pdf"));
            Assert.True(phone.Shows("Page 1 of 3"));
            Assert.Null(phone.Named("Open"));
            var first = viewer.Slots[0];
            Assert.True(first.IsDrawn);
            // The red square sits in the upper left of the letter page.
            Assert.True(IsRed(first.PixelAt(172 / 612.0, 1 - 660 / 792.0)));
            phone.Picture("viewer");
        });

        // Helvetica is not in the file. The engine has a face of its own for it, so the letters show.
        [Fact]
        public Task TextInAFontTheFileLacksStillShows() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Fonts.pdf", Three));
            var first = phone.App.Viewer!.Slots[0];
            int inked = 0;
            for (double x = 80; x < 400; x += 4)
                if (IsInk(first.PixelAt(x / 612.0, 1 - 415 / 792.0))) inked++;
            Assert.True(inked > 10, $"Only {inked} dark pixels where the text should be.");
        });

        [Fact]
        public Task EachPageKeepsItsShapeAndATurnedPageLiesOnItsSide() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Shapes.pdf", Three));
            var slots = phone.App.Viewer!.Slots;
            Assert.True(slots[0].Height > slots[0].Width);
            Assert.True(slots[1].Width > slots[1].Height);
            Assert.True(slots[2].Width > slots[2].Height);
            Assert.True(slots[1].Width < slots[0].Width);   // A5 is smaller than letter
        });

        [Fact]
        public Task APickCalledOffStaysOnTheFirstScreen() => Phone.Run(async phone =>
        {
            await phone.Open(null);
            Assert.Null(phone.App.Viewer);
            Assert.NotNull(phone.Named("Open"));
        });

        [Fact]
        public Task SomethingThatIsNotAPdfSaysSoAndNothingBreaks() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Holiday.jpg", "not a PDF at all"u8.ToArray()));
            Assert.Null(phone.App.Viewer);
            Assert.True(phone.Shows("Could not open “Holiday.jpg”."));
            Assert.NotNull(phone.Named("Open"));
        });

        [Fact]
        public Task ALockedDocumentOpensWithItsPassword() => Phone.Run(async phone =>
        {
            phone.Host.Next = Fixtures.Hand("Locked.pdf", Fixtures.ThreePages(password: Fixtures.Locked));
            phone.Tap("Open");
            await WaitFor(phone, () => phone.Named("Password") is TextBox);
            Assert.True(phone.Shows("“Locked.pdf” is password protected."));
            ((Avalonia.Controls.TextBox)phone.Named("Password")!).Text = "hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await phone.Done();
            Assert.NotNull(phone.App.Viewer);
            Assert.True(phone.App.Viewer!.Slots[0].IsDrawn);
        });

        // Locked only against changes, as bank statements often are. Anyone may read it, so nobody is asked.
        [Fact]
        public Task AFileLockedOnlyAgainstChangesOpensWithoutAPassword() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Statement.pdf", Fixtures.File("restricted-noedit.pdf")));
            Assert.Null(phone.Named("Password"));
            Assert.NotNull(phone.App.Viewer);
            Assert.True(phone.App.Viewer!.Slots[0].IsDrawn);
        });

        [Fact]
        public Task AnEmptyUserPasswordOpensWithoutAsking() => Phone.Run(async phone =>
        {
            var owner = new PdfPasswordEncryptionOptions { UserPassword = "", OwnerPassword = "owner-only", AllowDocumentModification = false };
            await phone.Open(Fixtures.Hand("Owner.pdf", Fixtures.ThreePages(password: owner)));
            Assert.Null(phone.Named("Password"));
            Assert.True(phone.App.Viewer!.Slots[0].IsDrawn);
        });

        // Scans are what people open most on a phone. Their pages are JPEG pictures, which the engine
        // decodes itself where Windows lends it a decoder.
        [Fact]
        public Task AScannedPageShowsItsPicture() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Scan.pdf", Fixtures.File("scan-realocr.pdf")));
            phone.Picture("viewer-scan");
            var first = phone.App.Viewer!.Slots[0];
            Assert.True(first.IsDrawn);
            int inked = 0;
            // The lines of text are thin, near the top left of a cream page.
            for (double y = 0.15; y < 0.40; y += 0.002)
                for (double x = 0.10; x < 0.55; x += 0.004)
                    if (first.PixelAt(x, y) is { } c && c.R + c.G + c.B < 450) inked++;
            Assert.True(inked > 20, $"Only {inked} dark samples on the scanned page; center is {first.PixelAt(0.5, 0.5)}, problems {phone.Host.Problems.Count}.");
        });

        [Fact]
        public Task AWrongPasswordIsSaidAndAskedAgain() => Phone.Run(async phone =>
        {
            phone.Host.Next = Fixtures.Hand("Locked.pdf", Fixtures.ThreePages(password: Fixtures.Locked));
            phone.Tap("Open");
            await WaitFor(phone, () => phone.Named("Password") is TextBox);
            ((Avalonia.Controls.TextBox)phone.Named("Password")!).Text = "wrong";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await WaitFor(phone, () => phone.Shows("The password does not open this PDF."));
            Assert.Null(phone.App.Viewer);
            phone.Picture("viewer-password-wrong");
            phone.Tap(phone.App.Kit.W["Btn_Cancel"]);
            await phone.Done();
            Assert.Null(phone.App.Viewer);
            Assert.NotNull(phone.Named("Open"));
        });

        [Fact]
        public Task TheOutlineGoesToItsPages() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Book.pdf", Three));
            phone.Tap("Expand sidebar");
            phone.Tap("Outline");
            Assert.True(phone.Shows("Introduction"));
            Assert.True(phone.Shows("Part two"));
            Assert.False(phone.Find("Part two").IsEffectivelyEnabled);
            phone.Picture("panel-outline");
            phone.Tap("Turned page");
            await phone.Done();
            Assert.False(phone.App.Viewer!.Panel.IsVisible);
            Assert.True(phone.App.Viewer.Page == 2, phone.App.Viewer.Describe());
            Assert.True(phone.Shows("Page 3 of 3"));
            Assert.True(phone.App.Viewer.Slots[2].IsDrawn);
        });

        [Fact]
        public Task ADocumentWithoutAnOutlineSaysSo() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Plain.pdf", Fixtures.ThreePages(outline: false)));
            phone.Tap("Expand sidebar");
            phone.Tap("Outline");
            Assert.True(phone.Shows("This document has no outline."));
        });

        [Fact]
        public Task ThePagesSmallGoToTheirPage() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Book.pdf", Three));
            phone.Tap("Expand sidebar");
            Assert.Equal(PanelMode.Pages, phone.App.Viewer!.Panel.Mode);
            await phone.Done();
            Assert.All(phone.App.Viewer.Panel.Thumbs, t => Assert.True(t.IsDrawn));
            phone.Picture("panel-pages");
            phone.Tap("Page 2 of 3");
            await phone.Done();
            Assert.False(phone.App.Viewer.Panel.IsVisible);
            Assert.Equal(1, phone.App.Viewer.Page);
            Assert.True(phone.Shows("Page 2 of 3"));
        });

        [Fact]
        public Task RecentDocumentsOpenAgain() => Phone.Run(async phone =>
        {
            phone.Host.Kept["first"] = Three;
            phone.Host.Kept["second"] = Fixtures.Many(5);
            await phone.Open(Fixtures.Hand("first", Three, "first"));
            await phone.Open(Fixtures.Hand("second", Fixtures.Many(5), "second"));
            Assert.True(phone.Shows("Page 1 of 5"));
            phone.Tap("Expand sidebar");
            phone.Tap("Recent files");
            phone.Picture("panel-recent");
            phone.Tap("first");
            await phone.Done();
            Assert.True(phone.Shows("Page 1 of 3"));
        });

        [Fact]
        public Task ARecentDocumentThatIsGoneLeavesTheList() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("gone", Three, "gone"));
            await phone.Open(Fixtures.Hand("here", Three, "here"));
            phone.Tap("Expand sidebar");
            phone.Tap("Recent files");
            phone.Tap("gone");
            await phone.Done();
            Assert.True(phone.Shows("Could not open “gone”."));
            Assert.DoesNotContain(Recents.All, r => r.Bookmark == "gone");
        });

        [Fact]
        public Task ToolsHoldOnlyWhatWorks() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Tools.pdf", Three));
            phone.Tap("Expand sidebar");
            phone.Tap("Document tools");
            phone.Picture("panel-tools");
            foreach (string name in new[] { "Open", "Scan", "Theme", "Language", "Close File" }) phone.Find(name);
            phone.Tap("Close File");
            Assert.Null(phone.App.Viewer);
            Assert.NotNull(phone.Named("Open"));
        });

        [Fact]
        public Task BackClosesThePanelThenTheDocumentThenLeavesTheApp() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Back.pdf", Three));
            phone.Tap("Expand sidebar");
            Assert.True(phone.App.Back());
            Assert.False(phone.App.Viewer!.Panel.IsVisible);
            Assert.True(phone.App.Back());
            Assert.Null(phone.App.Viewer);
            phone.Settle();
            Assert.False(phone.App.Back());
        });

        [Fact]
        public Task KeysZoomAndTurnPages() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Keys.pdf", Three));
            var viewer = phone.App.Viewer!;
            double width = viewer.Slots[0].Width;
            phone.Key(Key.OemPlus, RawInputModifiers.Control);
            await phone.Done();
            Assert.True(viewer.Slots[0].Width > width * 1.2);
            Assert.True(viewer.Slots[0].DrawnWidth >= viewer.Slots[0].Width);
            phone.Key(Key.D0, RawInputModifiers.Control);
            Assert.Equal(width, viewer.Slots[0].Width);
            phone.Key(Key.PageDown);
            Assert.Equal(1, viewer.Page);
        });

        // Zoomed all the way in, a page is drawn no wider than twice the screen. A phone has no room for more.
        [Fact]
        public Task ZoomedInAPageIsDrawnNoBiggerThanTheCap() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Deep.pdf", Three));
            var viewer = phone.App.Viewer!;
            viewer.Zoom(5);
            await phone.Done();
            var slot = viewer.Slots[viewer.Page];
            Assert.True(slot.Width > 1000,$"zoom {viewer.ZoomLevel}, page {viewer.Page}, width {slot.Width}");
            Assert.True(slot.IsDrawn);
            Assert.InRange(slot.DrawnWidth, 1, 720);
            Assert.Equal(viewer.MostPixels(slot.Index, 1), slot.DrawnWidth);
        });

        // Only the pages near what is in sight are drawn, and far ones are let go of again.
        [Fact]
        public Task ALongDocumentDrawsOnlyWhatIsNear() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Long.pdf", Fixtures.Many(60)));
            var viewer = phone.App.Viewer!;
            Assert.True(viewer.Slots.Count(s => s.IsDrawn) <= 6);
            viewer.GoTo(40);
            await phone.Done();
            Assert.True(viewer.Slots[40].IsDrawn);
            Assert.False(viewer.Slots[0].IsDrawn);
            Assert.True(phone.Shows("Page 41 of 60"));
        });

        [Fact]
        public Task TheDocumentStaysOpenThroughAChangeOfTheme() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Theme.pdf", Three));
            phone.App.Viewer!.GoTo(1);
            await phone.Done();
            Assert.True(phone.App.Viewer.Page == 1, "before: " + phone.App.Viewer.Describe());
            Settings.Set("Theme", "Light");
            phone.App.Restyle();
            await phone.Done();
            Assert.True(phone.App.Viewer!.Page == 1, "after: " + phone.App.Viewer.Describe());
            Assert.True(phone.App.Viewer.Slots[1].IsDrawn);
        });

        [Theory]
        [InlineData("Pages"), InlineData("Recent"), InlineData("Outline"), InlineData("Tools")]
        public Task HebrewHasNoEnglishInTheViewerOrThePanel(string mode) => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("ספר.pdf", Fixtures.ThreePages(outline: mode != "Outline"), "ספר"));
            Assert.True(phone.App.Viewer != null, string.Join(" | ", phone.Texts()));
            phone.App.Viewer!.ShowPanel(true);
            phone.App.Viewer.Panel.Choose(Enum.Parse<PanelMode>(mode));
            await phone.Done();
            foreach (string english in new[] { "Page", "Pages", "Outline", "Recent", "Document tools", "Close", "Open", "Theme", "Language", "outline" })
                Assert.DoesNotContain(phone.Texts(), t => t.Contains(english, StringComparison.Ordinal));
            phone.Picture("panel-hebrew-" + mode.ToLowerInvariant());
        }, language: "HeIL");

        [Theory]
        [InlineData("TrashPolka"), InlineData("98SE"), InlineData("Light")]
        public Task EveryThemeDrawsTheViewerAndPanel(string theme) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(Fixtures.Hand("Theme.pdf", Three));
            for (int i = 0; i < 40; i++) { await Task.Delay(50); phone.Settle(); }
            phone.Picture("viewer-" + theme);
            phone.Tap("Expand sidebar");
            await phone.Done();
            for (int i = 0; i < 10; i++) { await Task.Delay(50); phone.Settle(); }
            phone.Picture("panel-" + theme);
        });

        [Fact]
        public Task SidewaysTheViewerFillsTheWidth() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Sideways.pdf", Three));
            Assert.True(phone.App.Viewer!.Slots.Max(s => s.Width) > 650);
            phone.Picture("viewer-720x360");
            phone.Tap("Expand sidebar");
            await phone.Done();
            phone.Picture("panel-720x360");
        }, 720, 360);

        private static async Task WaitFor(Phone phone, Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++) { await Task.Delay(10); phone.Settle(); }
            Assert.True(condition());
        }
    }
}
