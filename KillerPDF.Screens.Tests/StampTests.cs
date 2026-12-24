using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Stamp Pages, Bates numbers and text stamps: each drawn for a look, and where each lands on the page.</summary>
    public sealed class StampTests
    {
        private static TextBox Box(Phone phone, string name) =>
            phone.App.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == name);

        private static void FromTools(Phone phone, string row)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(row);
            phone.Settle();
        }

        // How many pixels in a part of a shown page are not near white, the part in fractions from the top left.
        private static int Inked(PdfFile file, int index, Rect part, Func<byte, byte, byte, bool>? counts = null)
        {
            var page = file.Render(index, 600, default);
            counts ??= (b, g, r) => Math.Min(r, Math.Min(g, b)) < 200;
            int found = 0;
            for (int y = (int)(part.Top * page.Height); y < (int)(part.Bottom * page.Height); y++)
                for (int x = (int)(part.Left * page.Width); x < (int)(part.Right * page.Width); x++)
                {
                    int at = (y * page.Width + x) * 4;
                    if (counts(page.Pixels[at], page.Pixels[at + 1], page.Pixels[at + 2])) found++;
                }
            return found;
        }

        private static bool Shows(Phone phone, string text) =>
            phone.App.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);

        private static void Switch(Phone phone, string name) =>
            phone.Tap(phone.App.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(s => AutomationProperties.GetName(s) == name));

        private static readonly Rect BottomMiddle = new(0.3, 0.9, 0.4, 0.1);
        private static readonly Rect TopStrip = new(0, 0, 1, 0.1);

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", null)]
        [InlineData("Dark", "HeIL")]
        public Task PageNumbersGoAtTheBottomOfEveryPageAsItIsShown(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            // The first page is cut down to part of its sheet and turned on its side.
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Stamp_Suffix"]);
            var stamp = Assert.IsType<StampPage>(phone.App.Front);
            Box(phone, w["Stamp_Format"]).Text = "Page {n} of {N}";
            phone.Settle();
            phone.Picture($"stamp-{theme}-{language ?? "en"}");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Tf_Apply"]));
            await stamp.Stamping;
            await phone.Done();
            phone.Settle();
            if (language == null && theme == "Dark") phone.Picture("stamp-numbered");
            var file = phone.App.Reading!.File;
            for (int index = 0; index < 2; index++)
            {
                Assert.True(Inked(file, index, BottomMiddle) > 30, $"page {index + 1} has no number");
                Assert.Equal(0, Inked(file, index, TopStrip));
            }
            Assert.True(phone.App.Reading.CanUndo);
        }, language: language);

        [Fact]
        public Task AWatermarkGoesAcrossTheMiddle() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Stamp_Suffix"]);
            var stamp = Assert.IsType<StampPage>(phone.App.Front);
            Switch(phone, w["Stamp_SecNumbers"]);
            Switch(phone, w["Stamp_SecWatermark"]);
            phone.Tap(w["Color_Red"]);
            phone.Choose(w.Short("Stamp_Opacity"), "100%");
            phone.Settle();
            phone.Picture("stamp-watermark");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Tf_Apply"]));
            await stamp.Stamping;
            await phone.Done();
            var file = phone.App.Reading!.File;
            static bool Red(byte b, byte g, byte r) => r > 150 && g < 100 && b < 100;
            for (int index = 0; index < 2; index++)
            {
                Assert.True(Inked(file, index, new Rect(0.25, 0.3, 0.5, 0.4), Red) > 50, $"page {index + 1} has no watermark");
                Assert.Equal(0, Inked(file, index, BottomMiddle, Red));
            }
        });

        [Fact]
        public Task BatesNumbersAreWrittenByTheEngine() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(3), "key-words").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Phone_Bates"]);
            var bates = Assert.IsType<BatesPage>(phone.App.Front);
            Box(phone, w["PageLabels_Prefix"]).Text = "ABC";
            Box(phone, w["Stamp_StartAt"]).Text = "41";
            phone.Settle();
            phone.Picture("bates");
            Assert.True(Shows(phone, "ABC000041 ... ABC000043"));
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Tf_Apply"]));
            await bates.Numbering;
            await phone.Done();
            var marks = PdfPageFurnitureReport.Inspect(phone.App.Reading!.File.Document);
            Assert.Equal(["ABC000041", "ABC000042", "ABC000043"], marks.Select(m => m.Text));
            Assert.True(Inked(phone.App.Reading.File, 2, new Rect(0.7, 0.9, 0.3, 0.1)) > 20);
        });

        [Fact]
        public Task BatesLettersPastLatinAreRefused() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(1), "key-words").Picked);
            phone.App.Show(new BatesPage(phone.App));
            phone.Settle();
            var w = phone.App.Kit.W;
            Box(phone, w["PageLabels_Prefix"]).Text = "תיק-";
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Tf_Apply"]));
            phone.Settle();
            Assert.True(Shows(phone, w["Phone_BatesLetters"]));
            Assert.False(phone.App.Reading!.CanUndo);
        });

        [Theory]
        [InlineData(0, null)]
        [InlineData(1, null)]
        [InlineData(0, "HeIL")]
        public Task ATextStampIsMadeKeptAndPlaced(int page, string? language) => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            phone.App.Reading!.Page = page;
            var w = phone.App.Kit.W;
            FromTools(phone, w["TStamp_Section"]);
            phone.Tap(w["TStamp_New"]);
            Box(phone, w["TStamp_Name"]).Text = "Approved";
            Box(phone, w["TStamp_Text"]).Text = "APPROVED {date:yyyy}";
            phone.Settle();
            phone.Picture($"tstamp-editor-{language ?? "en"}");
            phone.Tap(w["Btn_Save"]);
            phone.Settle();
            var list = Assert.IsType<TextStampsPage>(phone.App.Front);
            phone.Picture($"tstamp-list-{language ?? "en"}");
            Assert.Single(new TextStampStore(phone.Host).Read().Templates);
            phone.Tap("Approved");
            phone.Settle();
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            phone.Picture($"tstamp-place-{page}-{language ?? "en"}");
            phone.Tap(w["Btn_OK"]);
            await place.Placing;
            await phone.Done();
            phone.Settle();
            phone.Picture($"tstamp-placed-{page}-{language ?? "en"}");
            var file = phone.App.Reading.File;
            var mark = Assert.Single(Marks.On(file, page));
            Assert.Equal("FreeText", mark.Mark.Subtype);
            Assert.StartsWith("APPROVED 20", mark.Mark.Contents);
            static bool Red(byte b, byte g, byte r) => r > 150 && g < 100 && b < 100;
            var shown = mark.Shown;
            var size = file.Pages[page];
            int red = Inked(file, page, shown, Red);
            Assert.True(red > 50, $"{red} red pixels in {shown} of {size}");
            // The words read across the page as it is shown: wider than they are tall.
            Assert.True(shown.Width * size.Width > shown.Height * size.Height * 2, $"{shown}");
        }, language: language);

        [Fact]
        public Task AClearedAreaLosesItsTextWithNoBoxLeft() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(2), "key-words").Picked);
            var w = phone.App.Kit.W;
            const string line = "Plain words fill the rest of the line here.";
            static int Lines(string text) => text.Split(line).Length - 1;
            var before = phone.App.Reading!.File;
            int[] had = [Lines(new PdfPageContentReader(before.Document).Read(0).Text), Lines(new PdfPageContentReader(before.Document).Read(1).Text)];
            FromTools(phone, w["Stamp_Suffix"]);
            var stamp = Assert.IsType<StampPage>(phone.App.Front);
            Switch(phone, w["Stamp_SecNumbers"]);
            Switch(phone, w["Stamp_SecClear"]);
            phone.Choose(w.Short("Stamp_Position"), w["Pos_TopCenter"]);
            phone.App.GetVisualDescendants().OfType<TextBox>().Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == w["Stamp_Pages"]).Text = "1";
            phone.Settle();
            phone.Picture("stamp-clear");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Tf_Apply"]));
            await stamp.Stamping;
            await phone.Done();
            var file = phone.App.Reading!.File;
            Assert.NotSame(before, file);
            // The top line lost the words in the middle of the page; the rest, and the next page, are as they were.
            Assert.Equal(had[0] - 1, Lines(new PdfPageContentReader(file.Document).Read(0).Text));
            Assert.Equal(had[1], Lines(new PdfPageContentReader(file.Document).Read(1).Text));
            Assert.Equal(0, Inked(file, 0, StampPage.ClearArea(Spot.TopCenter, 0.3, 0.06)));
            Assert.True(Inked(file, 1, StampPage.ClearArea(Spot.TopCenter, 0.3, 0.06)) > 20);
        });

        // A redaction cuts a rule at the mark and clearing can't, so clearing asks. It was planned as a redaction, never
        // asked, and failed.
        [Fact]
        public Task ClearingAnAreaWithARuleInItAsksFirst() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Drawn.pdf", Fixtures.Drawn(), "key-drawn").Picked);
            var w = phone.App.Kit.W;
            var before = phone.App.Reading!.File;
            FromTools(phone, w["Stamp_Suffix"]);
            var stamp = Assert.IsType<StampPage>(phone.App.Front);
            Switch(phone, w["Stamp_SecNumbers"]);
            Switch(phone, w["Stamp_SecClear"]);
            phone.Choose(w.Short("Stamp_Position"), w["Pos_TopCenter"]);
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Tf_Apply"]));
            string question = w.Of("Stamp_ClearRasterPrompt", "1", w["RasterWhy_Drawing"]);
            bool Asked() => phone.App.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == question);
            for (int i = 0; i < 400 && !Asked(); i++) { await Task.Delay(25); phone.Settle(); }
            Assert.True(Asked());
            phone.Picture("stamp-why");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Redact_ConvertAll"]));
            await stamp.Stamping;
            await phone.Done();
            Assert.NotSame(before, phone.App.Reading!.File);
        });

        [Fact]
        public void APageRangeIsReadAsOnWindows()
        {
            Assert.Equal([0, 1, 2, 4], Burning.Range("1-3, 5", 6));
            Assert.Equal([3, 4, 5], Burning.Range("4-2147483647", 6));
            Assert.Equal([0, 1, 2], Burning.Range(" ", 3));
            Assert.Empty(Burning.Range("9", 3));
        }

        [Fact]
        public void ATokenIsReadAsOnWindows()
        {
            var values = new Dictionary<string, string> { ["Who"] = "Reviewer" };
            var now = new DateTime(2026, 12, 5, 9, 30, 0);
            Assert.Equal("Reviewer 2026/12/05 {nope} {Who}", StampTokens.Resolve("{Who} {date:yyyy/MM/dd} {nope} {{Who}}", now, values));
            Assert.Equal("{New} {{Who}}", StampTokens.Rename("{Who} {{Who}}", "Who", "New"));
        }
    }
}
