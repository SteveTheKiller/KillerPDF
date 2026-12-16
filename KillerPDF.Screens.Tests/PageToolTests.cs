using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Arranging pages on their own screen: choosing them, turning, moving, copying, taking out and
    /// adding, and writing some or all of them to other PDFs.</summary>
    public sealed class PageToolTests
    {
        private static async Task<Disk> Open(Phone phone, int pages = 4)
        {
            var disk = new Disk("Pages.pdf", Fixtures.Sized(pages), "key-pages");
            await phone.Open(disk.Picked);
            return disk;
        }

        // The tools in the panel, then the row that opens the screen.
        private static PagesPage Arrange(Phone phone)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["Phone_ArrangePages"]);
            return Assert.IsType<PagesPage>(phone.App.Front);
        }

        private static void Choose(Phone phone, params int[] pages)
        {
            int count = phone.App.Reading!.File.Pages.Count;
            foreach (int page in pages) phone.Tap(phone.App.Kit.W.Of("PageOf", page, count));
        }

        private static async Task Do(Phone phone, PagesPage screen, string key)
        {
            phone.Tap(phone.App.Kit.W[key]);
            await screen.Working;
            await phone.Done();
        }

        // The pages' widths in order, which say which page is where.
        private static int[] Widths(byte[] bytes) =>
            [.. PdfPageInformation.Read(PdfDocument.Open(bytes)).Select(p => (int)Math.Round(p.Width))];

        // Saves, and reads the order of the pages back from the file that was written.
        private static async Task Saved(Phone phone, Disk disk, params int[] widths)
        {
            await phone.App.Save();
            Assert.Equal(widths, Widths(disk.Bytes));
        }

        [Fact]
        public Task TheToolsOpenTheScreenForPages() => Phone.Run(async phone =>
        {
            await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 2);
            phone.Picture("pages-chosen");
            Assert.Equal([1], screen.Chosen);
        });

        [Fact]
        public Task TurningTurnsOnlyTheChosenPages() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 2);
            await Do(phone, screen, "Ctx_RotateCWShort");
            await phone.App.Save();
            Assert.Equal([0, 90, 0, 0], PdfPageInformation.Read(PdfDocument.Open(disk.Bytes)).Select(p => p.Rotation));
            Assert.Equal([1], screen.Chosen);
        });

        [Fact]
        public Task DeletingTakesTheChosenPagesOut() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 2, 3);
            await Do(phone, screen, "Ctx_BmDelete");
            await Saved(phone, disk, 300, 450);
            Assert.Empty(screen.Chosen);
        });

        [Fact]
        public Task EveryPageCannotBeDeleted() => Phone.Run(async phone =>
        {
            await Open(phone, pages: 2);
            Arrange(phone);
            phone.Tap(phone.App.Kit.W["Ctx_SelectAll"]);
            Assert.False(phone.Find(phone.App.Kit.W["Ctx_BmDelete"]).IsEnabled);
        });

        [Fact]
        public Task MovingUpAndDownKeepsThePageChosen() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 3);
            await Do(phone, screen, "Ctx_BmMoveUp");
            Assert.Equal([1], screen.Chosen);
            await Do(phone, screen, "Ctx_BmMoveUp");
            await Saved(phone, disk, 400, 300, 350, 450);
            await Do(phone, screen, "Ctx_BmMoveDown");
            await Saved(phone, disk, 300, 400, 350, 450);
            // The first page cannot go further up.
            await Do(phone, screen, "Ctx_BmMoveUp");
            await Do(phone, screen, "Ctx_BmMoveUp");
            Assert.Equal([0], screen.Chosen);
            Assert.False(phone.Find(phone.App.Kit.W["Ctx_BmMoveUp"]).IsEnabled);
        });

        [Fact]
        public Task DuplicatingPutsACopyAfterEachChosenPage() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 1, 3);
            await Do(phone, screen, "Ctx_Duplicate");
            await Saved(phone, disk, 300, 300, 350, 400, 400, 450);
        });

        [Fact]
        public Task ABlankPageGoesAfterTheChosenOneAtItsSize() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 2);
            await Do(phone, screen, "Ctx_AddBlankPage");
            await Saved(phone, disk, 300, 350, 350, 400, 450);
        });

        [Fact]
        public Task ABlankPageGoesAtTheEndWhenNothingIsChosen() => Phone.Run(async phone =>
        {
            var disk = await Open(phone, pages: 2);
            var screen = Arrange(phone);
            await Do(phone, screen, "Ctx_AddBlankPage");
            await Saved(phone, disk, 300, 350, 350);
        });

        [Fact]
        public Task PagesFromAnotherFileGoInAfterTheChosenPage() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 1);
            phone.Host.Next = Fixtures.Hand("Three.pdf", Fixtures.ThreePages());
            await Do(phone, screen, "Ctx_InsertPages");
            // The third page of the other file is turned, so it is as wide as it is tall.
            await Saved(phone, disk, 300, 612, 595, 612, 350, 400, 450);
        });

        [Fact]
        public Task UndoAndRedoWorkOnPages() => Phone.Run(async phone =>
        {
            await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 4);
            await Do(phone, screen, "Ctx_BmDelete");
            Assert.Equal(3, phone.App.Reading!.File.Pages.Count);
            await Do(phone, screen, "Lbl_Undo");
            Assert.Equal(4, phone.App.Reading!.File.Pages.Count);
            Assert.False(phone.App.Reading.Changed);
            await Do(phone, screen, "Ctx_Redo");
            Assert.Equal(3, phone.App.Reading!.File.Pages.Count);
        });

        [Fact]
        public Task BackShowsTheDocumentWithItsNewPages() => Phone.Run(async phone =>
        {
            await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 1);
            await Do(phone, screen, "Ctx_BmDelete");
            phone.Tap(phone.App.Kit.W["Kb_Back"]);
            await phone.Done();
            Assert.Null(phone.App.Front);
            Assert.Equal(3, phone.App.Viewer!.Slots.Count);
        });

        [Fact]
        public Task AFileLockedAgainstArrangingHasNoScreenForIt() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Locked.pdf", Fixtures.File("restricted-noedit.pdf")));
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            Assert.Null(phone.Named(phone.App.Kit.W["Phone_ArrangePages"]));
        });

        // ---- Extract ----

        private static ExtractPage Extract(Phone phone, PagesPage screen)
        {
            phone.Tap(phone.App.Kit.W["Lbl_Extract"]);
            return Assert.IsType<ExtractPage>(phone.App.Front);
        }

        private static async Task Write(Phone phone, ExtractPage extract)
        {
            phone.Tap(phone.App.Kit.W["Lbl_Extract"]);
            await extract.Writing;
            await phone.Done();
        }

        [Fact]
        public Task TheChosenPagesGoToOneNewPdf() => Phone.Run(async phone =>
        {
            await Open(phone);
            var screen = Arrange(phone);
            Choose(phone, 2, 4);
            var extract = Extract(phone, screen);
            phone.Picture("pages-extract");
            var copy = new Disk("Copy.pdf", [], "key-copy");
            phone.Host.SaveTo = copy;
            await Write(phone, extract);
            Assert.Equal("Pages (2, 4).pdf", phone.Host.Suggested);
            Assert.Equal([350, 450], Widths(copy.Bytes));
            Assert.False(phone.App.Reading!.Changed);
            Assert.Equal("Pages.pdf", phone.App.Reading.File.Name);
        });

        [Fact]
        public Task EveryPageGoesToItsOwnPdfInAFolder() => Phone.Run(async phone =>
        {
            await Open(phone, pages: 3);
            var screen = Arrange(phone);
            var extract = Extract(phone, screen);
            phone.Tap(phone.App.Kit.W["Split_EveryPage"]);
            await Write(phone, extract);
            Assert.Equal(["Pages-page-001.pdf", "Pages-page-002.pdf", "Pages-page-003.pdf"], phone.Host.InFolder.Keys.Order());
            Assert.Equal([350], Widths(phone.Host.InFolder["Pages-page-002.pdf"].Bytes));
            Assert.IsType<PagesPage>(phone.App.Front);
        });

        [Fact]
        public Task AFewPagesAtATimeEachMakeAPdf() => Phone.Run(async phone =>
        {
            await Open(phone, pages: 4);
            var screen = Arrange(phone);
            var extract = Extract(phone, screen);
            var w = phone.App.Kit.W;
            phone.Tap(w.Of("Split_EveryN", 2));
            ((Avalonia.Controls.TextBox)phone.Find(w["InsertPages_Pages"])).Text = "3";
            ((Avalonia.Controls.TextBox)phone.Find(w["Split_BaseName"])).Text = "Part";
            phone.Picture("pages-extract-every");
            await Write(phone, extract);
            Assert.Equal(["Part-1.pdf", "Part-2.pdf"], phone.Host.InFolder.Keys.Order());
            Assert.Equal([300, 350, 400], Widths(phone.Host.InFolder["Part-1.pdf"].Bytes));
            Assert.Equal([450], Widths(phone.Host.InFolder["Part-2.pdf"].Bytes));
        });

        [Fact]
        public Task ANameThatCannotBeAFileIsRefused() => Phone.Run(async phone =>
        {
            await Open(phone);
            var screen = Arrange(phone);
            var extract = Extract(phone, screen);
            var w = phone.App.Kit.W;
            phone.Tap(w["Split_EveryPage"]);
            ((Avalonia.Controls.TextBox)phone.Find(w["Split_BaseName"])).Text = "a/b";
            await Write(phone, extract);
            Assert.True(phone.Shows(w["Split_BadName"]));
            Assert.Empty(phone.Host.InFolder);
        });

        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task ThePagesScreenFitsEverywhere(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await Open(phone, pages: 6);
            var screen = Arrange(phone);
            Choose(phone, 2);
            await screen.Drawn;
            phone.Settle();
            var bar = screen.Actions;
            Assert.True(phone.Bounds(bar).Right <= width + 0.5 && phone.Bounds(bar).Left >= -0.5);
            Assert.True(phone.Bounds(bar).Bottom <= height + 0.5);
            phone.Picture($"pages-{theme}-{language ?? "en"}-{width}x{height}");
        }, width, height, language);
    }
}
