using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Redact: marks made from found words, a dragged area and whole pages, then everything under them
    /// taken out of the file for good.</summary>
    public sealed class RedactTests
    {
        private static TextBox Box(Phone phone, string name) =>
            phone.App.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == name);

        // The last button with a name: on a dialog, the one on top.
        private static void Press(Phone phone, string name) =>
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == name));

        private static bool Shows(Phone phone, string text) =>
            phone.App.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);

        private static async Task Until(Phone phone, Func<bool> done)
        {
            for (int i = 0; i < 400 && !done(); i++) { await Task.Delay(25); phone.Settle(); }
            Assert.True(done());
        }

        private static string Text(PdfFile file, int page) => new PdfPageContentReader(file.Document).Read(page).Text;

        private static void Redact(Phone phone)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["Lbl_Redact"]);
            phone.Settle();
        }

        // Applied from the Redact screen, past the question that it is for good.
        private static async Task Apply(Phone phone, PdfFile before, string? picture = null)
        {
            var w = phone.App.Kit.W;
            Press(phone, w["Redact_Apply"]);
            await Until(phone, () => phone.App.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == w["Redact_Apply"]) > 1);
            if (picture != null) phone.Picture(picture);
            Press(phone, w["Redact_Apply"]);
            await Until(phone, () => !ReferenceEquals(phone.App.Reading!.File, before));
            await phone.Done();
            phone.Settle();
        }

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", null)]
        [InlineData("Dark", "HeIL")]
        public Task FoundWordsAreMarkedThenTakenOut(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(2), "key-words").Picked);
            var w = phone.App.Kit.W;
            string name = $"{theme}-{language ?? "en"}";
            Redact(phone);
            var redact = Assert.IsType<RedactPage>(phone.App.Front);
            Assert.True(Shows(phone, w["Redact_NoMarks"]));
            phone.Picture($"redact-{name}");
            phone.Tap(w.Short("Redact_Find"));
            phone.Settle();
            var find = Assert.IsType<RedactFindPage>(phone.App.Front);
            Box(phone, w["RedactFind_Query"]).Text = "where the words";
            Press(phone, w["RedactFind_Search"]);
            await find.Searching;
            phone.Settle();
            Assert.True(Shows(phone, w.Of("RedactFind_Results", 6, 2)));
            phone.Picture($"redact-find-{name}");
            Press(phone, w["RedactFind_Mark"]);
            await phone.Done();
            phone.Settle();
            Assert.Same(redact, phone.App.Front);
            await Until(phone, () => Shows(phone, w.Of("Redact_Count", 6, 2)));
            if (language == null && theme == "Dark") phone.Picture("redact-marked");
            var before = phone.App.Reading!.File;
            await Apply(phone, before, language == null && theme == "Dark" ? "redact-ask" : null);
            var file = phone.App.Reading!.File;
            for (int page = 0; page < 2; page++)
            {
                string text = Text(file, page);
                Assert.DoesNotContain("where the words", text);
                Assert.Contains("Plain words fill the rest", text);
            }
            Assert.Empty(Redacting.Marks(file));
            if (language == null && theme == "Dark") phone.Picture("redact-applied");
        }, language: language);

        [Fact]
        public Task AnAreaTakesAnyShapeAndCanBeCleared() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(1), "key-words").Picked);
            var w = phone.App.Kit.W;
            Redact(phone);
            var redact = Assert.IsType<RedactPage>(phone.App.Front);
            phone.Tap(w["Phone_RedactArea"]);
            phone.Settle();
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            var before = place.Part;
            // The corner dragged down and to the left: narrower and taller, which a kept shape would not allow.
            var stage = phone.Bounds(phone.Named(w["Phone_PlaceHint"])!);
            double scale = Math.Min(stage.Width / 612, stage.Height / 792);
            var page = new Rect(stage.Center.X - 306 * scale, stage.Center.Y - 396 * scale, 612 * scale, 792 * scale);
            var corner = new Point(page.X + before.Right * page.Width, page.Y + before.Bottom * page.Height);
            phone.Drag(corner, corner + new Vector(-page.Width * 0.1, page.Height * 0.1));
            Assert.True(place.Part.Width < before.Width && place.Part.Height > before.Height, $"{before} to {place.Part}");
            phone.Picture("redact-area");
            phone.Tap(w["Btn_OK"]);
            await place.Placing;
            await phone.Done();
            phone.Settle();
            Assert.Same(redact, phone.App.Front);
            await Until(phone, () => Shows(phone, w.Of("Redact_Count_One", 1, 1)));
            var mark = Assert.Single(Redacting.Marks(phone.App.Reading!.File));
            var area = Assert.Single(mark.Areas);
            Assert.True(area.Height > 40, $"{area}");
            phone.Tap(w["Redact_Clear"]);
            await redact.Working;
            await Until(phone, () => Shows(phone, w["Redact_NoMarks"]));
            Assert.Empty(Redacting.Marks(phone.App.Reading!.File));
        });

        [Fact]
        public Task AMarkedPageIsEmptiedAndTheOthersStay() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(3), "key-words").Picked);
            var w = phone.App.Kit.W;
            Redact(phone);
            phone.Tap(w["Redact_MarkPages"]);
            phone.Settle();
            Box(phone, w["Redact_MarkPages"]).Text = "2";
            phone.Picture("redact-pages");
            Press(phone, w["Redact_MarkPagesConfirm"]);
            await phone.Done();
            await Until(phone, () => Shows(phone, w.Of("Redact_Count_One", 1, 1)));
            await Apply(phone, phone.App.Reading!.File);
            var file = phone.App.Reading!.File;
            Assert.Equal(3, file.Pages.Count);
            Assert.Contains("Plain words", Text(file, 0));
            Assert.DoesNotContain("words", Text(file, 1));
            Assert.Contains("Plain words", Text(file, 2));
        });

        // Issue 576: the question about turning a page into a picture names what is in the way.
        [Theory]
        [InlineData(null)]
        [InlineData("De")]
        [InlineData("HeIL")]
        public Task TheQuestionNamesWhatIsInTheWay(string? language) => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Drawn.pdf", Fixtures.Drawn(), "key-drawn").Picked);
            var w = phone.App.Kit.W;
            await phone.App.Viewer!.Change(file => Redacting.Mark(file, [(0, new PdfContentBounds(250, 300, 350, 500))]) ?? file.Bytes);
            Redact(phone);
            var before = phone.App.Reading!.File;
            await Until(phone, () => Shows(phone, w.Of("Redact_Count_One", 1, 1)));
            Press(phone, w["Redact_Apply"]);
            await Until(phone, () => phone.App.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == w["Redact_Apply"]) > 1);
            Press(phone, w["Redact_Apply"]);
            await Until(phone, () => Shows(phone, w.Of("Redact_RasterPrompt", "1", w["RasterWhy_Drawing"])));
            phone.Picture("redact-why-" + (language ?? "en"));
            Press(phone, w["Redact_ConvertAll"]);
            await Until(phone, () => !ReferenceEquals(phone.App.Reading!.File, before));
            await phone.Done();
        }, language: language);

        // Which of the words in hidden places are still in a file.
        private static string[] Left(byte[] bytes) =>
            [.. HidingFixture.Words.Where(word => !PdfContentRedaction.FindSurvivingText(bytes, [word]).Succeeded)];

        private static async Task MarkWords(Phone phone, string words)
        {
            var w = phone.App.Kit.W;
            Redact(phone);
            phone.Tap(w.Short("Redact_Find"));
            phone.Settle();
            var find = Assert.IsType<RedactFindPage>(phone.App.Front);
            Box(phone, w["RedactFind_Query"]).Text = words;
            Press(phone, w["RedactFind_Search"]);
            await find.Searching;
            phone.Settle();
            Press(phone, w["RedactFind_Mark"]);
            await phone.Done();
            await Until(phone, () => Shows(phone, w.Of("Redact_Count_One", 1, 1)));
        }

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", "HeIL")]
        public Task WhatIsHiddenGoesTooAndTheOriginalStays(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            byte[] original = HidingFixture.Build();
            Assert.Equal(HidingFixture.Words, Left(original));
            var source = new Disk("Secrets.pdf", original, "key-hiding");
            var copy = phone.Host.SaveTo = new Disk("Secrets_Redacted.pdf", [], "key-copy");
            await phone.Open(source.Picked);
            await MarkWords(phone, "Jordan");
            await Apply(phone, phone.App.Reading!.File);
            var finish = Assert.IsType<RedactFinishPage>(phone.App.Front);
            // What was redacted stands on the page itself, in the singular. Nothing lies over the page or goes away by itself.
            string done = phone.App.Kit.W.Of("Redacted_One", 1, 1);
            if (language == null) Assert.Equal("Redacted areas: 1, on 1 page", done);
            var said = Assert.Single(phone.App.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == done);
            Assert.Contains(finish, said.GetVisualAncestors());
            Assert.False(phone.App.IsTelling);
            phone.Picture($"redact-finish-{theme}");
            Press(phone, phone.App.Kit.W["RedactFinish_Continue"]);
            await finish.Working;
            await phone.Done();
            Assert.Equal("Secrets_Redacted.pdf", phone.Host.Suggested);
            Assert.Empty(Left(copy.Bytes));
            string text = new PdfPageContentReader(PdfDocument.Open(copy.Bytes)).Read(0).Text;
            Assert.DoesNotContain("Jordan", text);
            Assert.Contains("These words stay", text);
            Assert.Equal(original, source.Bytes);
        }, language: language);

        [Fact]
        public Task OnlyWhatIsChosenGoes() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Secrets.pdf", HidingFixture.Build(), "key-hiding").Picked);
            var w = phone.App.Kit.W;
            await MarkWords(phone, "Jordan");
            await Apply(phone, phone.App.Reading!.File);
            var finish = Assert.IsType<RedactFinishPage>(phone.App.Front);
            foreach (string name in new[] { w["RedactFinish_Comments"], w["RedactFinish_Links"], w["RedactFinish_Bookmarks"], w.Of("RedactFinish_SaveCopy", "Secrets_Redacted.pdf") })
            {
                phone.Named(name)!.BringIntoView();
                phone.Settle();
                phone.Tap(name);
            }
            Press(phone, w["RedactFinish_Continue"]);
            await finish.Working;
            await phone.Done();
            Assert.Equal(0, phone.Host.SaveAsks);
            Assert.Equal(["SECRETCOMMENT", "SECRETLINK", "SECRETBOOKMARK"], Left(phone.App.Reading!.File.Bytes));
        });

        [Fact]
        public Task SkippingTheCleanupNamesTheWordsThatAreLeft() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Secrets.pdf", HidingFixture.Build("About Jordan"), "key-hiding").Picked);
            var w = phone.App.Kit.W;
            await MarkWords(phone, "Jordan");
            await Apply(phone, phone.App.Reading!.File);
            Assert.IsType<RedactFinishPage>(phone.App.Front);
            Press(phone, w["Kb_Back"]);
            await Until(phone, () => Shows(phone, w.Of("Redact_TextSurvives", "\u201cJordan\u201d")));
            phone.Picture("redact-left");
        });

        [Fact]
        public Task ALockedFileKeepsItsPassword() => Phone.Run(async phone =>
        {
            phone.Host.Next = new Disk("Locked.pdf", Fixtures.ThreePages(password: Fixtures.Locked), "key-locked").Picked;
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_Open"));
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((TextBox)phone.Named("Password")!).Text = "hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await phone.Done();
            var w = phone.App.Kit.W;
            Assert.True(Marks.CanEdit(phone.App.Reading!.File.Document));
            Assert.Contains("HHHHHHHH", Text(phone.App.Reading.File, 0));
            Redact(phone);
            phone.Tap(w["Redact_MarkPages"]);
            phone.Settle();
            Box(phone, w["Redact_MarkPages"]).Text = "1";
            Press(phone, w["Redact_MarkPagesConfirm"]);
            await phone.Done();
            await Until(phone, () => Shows(phone, w.Of("Redact_Count_One", 1, 1)));
            await Apply(phone, phone.App.Reading!.File);
            phone.Host.SaveTo = new Disk("Locked_Redacted.pdf", [], "key-copy");
            var finish = Assert.IsType<RedactFinishPage>(phone.App.Front);
            Press(phone, w["RedactFinish_Continue"]);
            await finish.Working;
            await phone.Done();
            byte[] bytes = phone.Host.SaveTo.Bytes;
            Assert.True(PdfDocument.Open(bytes).IsEncrypted);
            var opened = PdfFile.Open(bytes, "x", "hunter2");
            Assert.Equal(3, opened.Pages.Count);
            Assert.DoesNotContain("H", Text(opened, 0));
            // The next page is as it was: its blue still fills the middle.
            var next = opened.Render(1, 300, default);
            int at = (next.Height / 2 * next.Width + next.Width / 2) * 4;
            Assert.True(next.Pixels[at] > 150 && next.Pixels[at + 2] < 80, $"{next.Pixels[at]},{next.Pixels[at + 1]},{next.Pixels[at + 2]}");
        });
    }
}
