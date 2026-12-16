using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Marks made with a finger: they go into the file at once, land where the finger was, come off
    /// again with Undo, and are in the file that is saved.</summary>
    public sealed class MarkTests
    {
        private static IReadOnlyList<PdfCommentInfo> MarksIn(byte[] bytes, string? password = null) =>
            PdfCommentReader.Read(PdfFile.Open(bytes, "check", password).Document, includeMarkupWithoutText: true);

        private static async Task<Disk> Open(Phone phone, byte[]? bytes = null)
        {
            var disk = new Disk("Marks.pdf", bytes ?? Fixtures.Blank(), "key-marks");
            await phone.Open(disk.Picked);
            return disk;
        }

        private static void Choose(Phone phone, Tool tool)
        {
            if (phone.App.Viewer!.Bar == null) phone.Tap(DocumentView.MarkName(phone.App.Kit.W));
            phone.Tap(MarkBar.Called(phone.App.Kit.W, tool));
        }

        // Until the page is drawn again with the mark in it.
        private static async Task Marked(Phone phone)
        {
            await phone.App.Viewer!.Marking;
            await phone.Done();
        }

        private static PageSlot Page(Phone phone, int index = 0) => phone.App.Viewer!.Slots[index];

        private static bool IsWhite(Avalonia.Media.Color? c) => c is { R: > 245, G: > 245, B: > 245 };

        [Fact]
        public Task AFingerDrawsWhereItWasAndSaveKeepsTheDrawing() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            Choose(phone, Tool.Draw);
            var page = Page(phone);
            phone.Drag(phone.At(page, 0.2, 0.5), phone.At(page, 0.5, 0.5), phone.At(page, 0.8, 0.5));
            await Marked(phone);
            phone.Picture("marks-drawn");
            Assert.True(phone.App.Reading!.Changed);
            Assert.False(IsWhite(page.PixelAt(0.5, 0.5)));
            Assert.True(IsWhite(page.PixelAt(0.5, 0.2)));
            Assert.True(IsWhite(page.PixelAt(0.1, 0.5)));
            await phone.App.Save();
            var marks = MarksIn(disk.Bytes);
            Assert.Equal("Ink", Assert.Single(marks).Subtype);
            Assert.Equal(0, marks[0].PageIndex);
        });

        // The page is cut down away from the corner of its sheet and turned on its side. The highlight has
        // to cover the place the finger went over and nothing beside it.
        [Fact]
        public Task AHighlightCoversWhereTheFingerWentOnATurnedPage() => Phone.Run(async phone =>
        {
            await Open(phone);
            Choose(phone, Tool.Highlight);
            var page = Page(phone);
            phone.Drag(phone.At(page, 0.3, 0.3), phone.At(page, 0.6, 0.7));
            await Marked(phone);
            var inside = page.PixelAt(0.45, 0.5);
            Assert.True(inside is { R: > 200, G: > 200, B: < 200 }, $"inside is {inside}");
            foreach (var (x, y) in new[] { (0.2, 0.5), (0.7, 0.5), (0.45, 0.2), (0.45, 0.8) })
                Assert.True(IsWhite(page.PixelAt(x, y)), $"{x},{y} is {page.PixelAt(x, y)}");
        });

        [Fact]
        public Task UndoTakesTheMarkOffAndRedoPutsItBack() => Phone.Run(async phone =>
        {
            await Open(phone);
            Choose(phone, Tool.Draw);
            var page = Page(phone);
            phone.Drag(phone.At(page, 0.2, 0.5), phone.At(page, 0.8, 0.5));
            await Marked(phone);
            phone.Tap(phone.App.Kit.W["Lbl_Undo"]);
            await Marked(phone);
            Assert.True(IsWhite(Page(phone).PixelAt(0.5, 0.5)));
            Assert.False(phone.App.Reading!.Changed);
            phone.Tap(phone.App.Kit.W["Ctx_Redo"]);
            await Marked(phone);
            Assert.False(IsWhite(Page(phone).PixelAt(0.5, 0.5)));
            Assert.True(phone.App.Reading!.Changed);
        });

        [Theory]
        [InlineData(Tool.Box, "Square")]
        [InlineData(Tool.Ellipse, "Circle")]
        [InlineData(Tool.Line, "Line")]
        [InlineData(Tool.Underline, "Underline")]
        [InlineData(Tool.Strike, "StrikeOut")]
        public Task EachShapeIsItsOwnKindOfMark(Tool tool, string subtype) => Phone.Run(async phone =>
        {
            var disk = await Open(phone, Fixtures.Blank());
            Choose(phone, tool);
            var page = Page(phone);
            phone.Drag(phone.At(page, 0.25, 0.3), phone.At(page, 0.75, 0.6));
            await Marked(phone);
            await phone.App.Save();
            Assert.Equal(subtype, Assert.Single(MarksIn(disk.Bytes)).Subtype);
        });

        [Fact]
        public Task ACommentAsksForItsText() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            Choose(phone, Tool.Note);
            phone.TapAt(phone.At(Page(phone), 0.4, 0.4));
            phone.Picture("marks-note-card");
            ((TextBox)phone.Find(phone.App.Kit.W["Comments_Text"])).Text = "Call them back";
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await Marked(phone);
            await phone.App.Save();
            var mark = Assert.Single(MarksIn(disk.Bytes));
            Assert.Equal("Text", mark.Subtype);
            Assert.Equal("Call them back", mark.Contents);
        });

        [Fact]
        public Task ATextBoxIsWrittenOnThePageInHebrewToo() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            Choose(phone, Tool.TextBox);
            phone.TapAt(phone.At(Page(phone, 1), 0.2, 0.2));
            ((TextBox)phone.Find(phone.App.Kit.W["Annot_TextBox"])).Text = "שלום עולם";
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await Marked(phone);
            phone.Picture("marks-textbox-hebrew");
            await phone.App.Save();
            var mark = Assert.Single(MarksIn(disk.Bytes));
            Assert.Equal(("FreeText", "שלום עולם", 1), (mark.Subtype, mark.Contents, mark.PageIndex));
        }, language: "HeIL");

        [Fact]
        public Task TheEraserTakesAMarkAway() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            Choose(phone, Tool.Box);
            var page = Page(phone);
            phone.Drag(phone.At(page, 0.3, 0.3), phone.At(page, 0.7, 0.7));
            await Marked(phone);
            Choose(phone, Tool.Eraser);
            phone.TapAt(phone.At(Page(phone), 0.5, 0.5));
            await Marked(phone);
            await phone.App.Save();
            Assert.Empty(MarksIn(disk.Bytes));
        });

        // With no tool, a mark that is touched opens its card, which can delete it.
        [Fact]
        public Task TouchingAMarkOpensItsCard() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            Choose(phone, Tool.Box);
            phone.Drag(phone.At(Page(phone), 0.3, 0.3), phone.At(Page(phone), 0.7, 0.7));
            await Marked(phone);
            phone.Tap(phone.App.Kit.W["Card_EditDone"]);
            Assert.Null(phone.App.Viewer!.Bar);
            phone.TapAt(phone.At(Page(phone), 0.5, 0.5));
            phone.Picture("marks-card");
            Assert.True(phone.Shows(MarkBar.Called(phone.App.Kit.W, Tool.Box)));
            phone.Tap(phone.App.Kit.W["Ctx_BmDelete"]);
            await Marked(phone);
            await phone.App.Save();
            Assert.Empty(MarksIn(disk.Bytes));
        });

        [Fact]
        public Task AFileLockedAgainstChangesHasNoMarkTools() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Locked.pdf", Fixtures.File("restricted-noedit.pdf")));
            Assert.NotNull(phone.App.Viewer);
            Assert.Null(phone.Named(DocumentView.MarkName(phone.App.Kit.W)));
        });

        [Fact]
        public Task ALockedFileKeepsItsLockWithItsMarks() => Phone.Run(async phone =>
        {
            var disk = new Disk("Locked.pdf", Fixtures.Blank(Fixtures.Locked), "key-locked");
            phone.Host.Next = disk.Picked;
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_Open"));
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((TextBox)phone.Named("Password")!).Text = "hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await phone.Done();
            Choose(phone, Tool.Draw);
            phone.Drag(phone.At(Page(phone), 0.2, 0.5), phone.At(Page(phone), 0.8, 0.5));
            await Marked(phone);
            await phone.App.Save();
            Assert.Throws<PasswordNeeded>(() => PdfFile.Open(disk.Bytes, "check"));
            Assert.Single(MarksIn(disk.Bytes, "hunter2"));
        });

        // With a tool on, one finger draws, so the pages move with two.
        [Fact]
        public Task TwoFingersScrollWhileAToolIsOn() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Many(6));
            Choose(phone, Tool.Draw);
            var viewer = phone.App.Viewer!;
            double before = viewer.Offset;
            var (a, b) = (new Point(120, 500), new Point(240, 520));
            var one = phone.Window.TouchBegin(a);
            var two = phone.Window.TouchBegin(b);
            for (int step = 1; step <= 10; step++)
            {
                phone.Window.TouchMove(one, a - new Point(0, step * 30));
                phone.Window.TouchMove(two, b - new Point(0, step * 30));
            }
            phone.Window.TouchEnd(one, a - new Point(0, 300));
            phone.Window.TouchEnd(two, b - new Point(0, 300));
            phone.Settle();
            await viewer.Marking;
            Assert.InRange(viewer.Offset - before, 250, 350);
            Assert.False(phone.App.Reading!.Changed);
        });

        [Theory]
        [InlineData(PointerType.Pen, false, 1, Touches.Act.Draw)]
        [InlineData(PointerType.Pen, true, 2, Touches.Act.Draw)]
        [InlineData(PointerType.Touch, false, 1, Touches.Act.Leave)]
        [InlineData(PointerType.Touch, true, 1, Touches.Act.Draw)]
        [InlineData(PointerType.Touch, true, 2, Touches.Act.Move)]
        [InlineData(PointerType.Mouse, true, 1, Touches.Act.Draw)]
        [InlineData(PointerType.Mouse, false, 1, Touches.Act.Leave)]
        public void WhatAPointerDoes(PointerType type, bool toolOn, int down, Touches.Act act) =>
            Assert.Equal(act, Touches.Decide(type, toolOn, down));

        [Fact]
        public Task MoreColorsPicksAnyColorForTheNextMark() => Phone.Run(async phone =>
        {
            await Open(phone);
            Choose(phone, Tool.Draw);
            var w = phone.App.Kit.W;
            phone.Tap(w.Short("Bar_MoreColors"));
            ((TextBox)phone.Find(w["Color_Hex"])).Text = "#2266CC";
            phone.Picture("marks-color-picker");
            phone.Tap(w["Btn_OK"]);
            await phone.Done();
            Assert.Equal(Avalonia.Media.Color.Parse("#2266CC"), phone.App.Reading!.Ink);
        });

        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task TheBarFitsEverywhere(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await Open(phone);
            Choose(phone, Tool.Draw);
            var bar = phone.App.Viewer!.Bar!;
            Assert.True(phone.Bounds(bar).Right <= width + 0.5 && phone.Bounds(bar).Left >= -0.5);
            Assert.True(phone.Bounds(bar).Bottom <= height + 0.5);
            phone.Picture($"marks-bar-{theme}-{language ?? "en"}-{width}x{height}");
        }, width, height, language);
    }
}
