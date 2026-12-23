using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Comments, Attachments, Layers and Settings, opened from the side panel's rail as on Windows: each
    /// drawn for a look, and what each one does.</summary>
    public sealed class PanelPageTests
    {
        private static async Task Open(Phone phone, string name, byte[] bytes)
        {
            await phone.Open(new Disk(name, bytes, "key-" + name).Picked);
            phone.Settle();
        }

        private static void FromRail(Phone phone, string name)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(name);
            phone.Settle();
        }

        private static byte[] WithComments()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddBlankPage().AddBlankPage();
            builder.AddTextNote(0, 72, 700, "Check the totals on this page before it goes out.", annotationMetadata: new PdfAnnotationMetadata { Author = "Reviewer" });
            builder.AddTextNote(1, 72, 700, "Signature line is missing.", annotationMetadata: new PdfAnnotationMetadata { Author = "Editor" });
            return builder.Build();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("HeIL")]
        public Task CommentsAreListedByPageAndATapGoesThere(string? language) => Phone.Run(async phone =>
        {
            await Open(phone, "Comments.pdf", WithComments());
            var w = phone.App.Kit.W;
            FromRail(phone, w["Rail_Comments"]);
            var page = Assert.IsType<CommentsPage>(phone.App.Front);
            Assert.Equal(2, page.Rows);
            phone.Picture($"comments-{language ?? "en"}");
            page.Show(CommentsPage.Showing.Measurements);
            phone.Settle();
            Assert.Equal(0, page.Rows);
            page.Show(CommentsPage.Showing.Comments);
            phone.Settle();
            phone.Tap("Signature line is missing.");
            phone.Settle();
            phone.Tap(w["Comments_GoTo"]);
            phone.Settle();
            Assert.IsNotType<CommentsPage>(phone.App.Front);
        }, language: language);

        [Fact]
        public Task ACommentIsEditedRepliedToAndDeleted() => Phone.Run(async phone =>
        {
            await Open(phone, "Comments.pdf", WithComments());
            FromRail(phone, phone.App.Kit.W["Rail_Comments"]);
            var page = Assert.IsType<CommentsPage>(phone.App.Front);
            PdfCommentInfo First() => page.Threads.Single(t => t.Comment.PageIndex == 0).Comment;
            await page.Change(f => Marks.Comment(f, First(), "Totals checked."));
            await phone.Done();
            Assert.Equal("Totals checked.", First().Contents);
            // The old words are gone from the file, not only hidden behind a newer revision.
            Assert.DoesNotContain("Check the totals", System.Text.Encoding.Latin1.GetString(phone.App.Reading!.File.Bytes));
            await page.Change(f => Marks.Reply(f, First(), "Thanks."));
            await phone.Done();
            var thread = page.Threads.Single(t => t.Comment.PageIndex == 0);
            Assert.Equal("Thanks.", Assert.Single(thread.Replies).Comment.Contents);
            await page.Change(f => Marks.Remove(f, [page.Threads.Single(t => t.Comment.PageIndex == 1).Comment]));
            await phone.Done();
            Assert.DoesNotContain(page.Threads, t => t.Comment.PageIndex == 1);
        });

        // Issue 573: no name until one is set, then the one that is set, and an old comment keeps what it had.
        [Theory]
        [InlineData(null)]
        [InlineData("HeIL")]
        public Task TheNameOnNewCommentsIsTheOneInSettingsOrNone(string? language) => Phone.Run(async phone =>
        {
            await Open(phone, "Comments.pdf", Fixtures.ThreePages());
            var w = phone.App.Kit.W;
            Assert.Null(Marks.NameOnComments);
            await phone.App.Viewer!.Change(f => Marks.Note(f, 0, new Avalonia.Point(0.5, 0.5), "First", Avalonia.Media.Colors.Red, Marks.NameOnComments));
            await phone.Done();
            FromRail(phone, w["Settings_Title"]);
            var settings = Assert.IsType<SettingsPage>(phone.App.Front);
            phone.Picture($"settings-noname-{language ?? "en"}");
            async Task Type(string name)
            {
                phone.Tap(w["Settings_CommentName"]);
                phone.Settle();
                Assert.Single(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(phone.App.Front!).OfType<Avalonia.Controls.TextBox>()).Text = name;
                phone.Settle();
                phone.Tap(w["Btn_Save"]);
                await settings.Naming;
                phone.Settle();
            }
            await Type("  Reviewer 2 ");
            Assert.Equal("Reviewer 2", Marks.NameOnComments);
            phone.Picture($"settings-name-{language ?? "en"}");
            phone.App.Close(settings);
            phone.Settle();

            await phone.App.Viewer!.Change(f => Marks.Note(f, 1, new Avalonia.Point(0.5, 0.5), "Second", Avalonia.Media.Colors.Red, Marks.NameOnComments));
            await phone.Done();
            Assert.Equal([null, "Reviewer 2"], PdfCommentReader.Read(phone.App.Reading!.File.Document).OrderBy(c => c.PageIndex).Select(c => c.Author));

            // A comment without an author says what it is in the person's language, not in the PDF's own words.
            FromRail(phone, w["Rail_Comments"]);
            phone.Picture($"comments-noname-{language ?? "en"}");
            Assert.DoesNotContain("Text", phone.Texts());
            Assert.Contains(MarkCards.Called(w, "Text"), phone.Texts());

            Settings.Set(Services.CommentName.OwnSetting, "");
            Assert.Null(Marks.NameOnComments);
        }, language: language);

        // Text added to a highlight or a drawing is new, so it gets the name. Text that was there keeps what it had.
        [Fact]
        public Task TextAddedToAMarkGetsTheNameThatIsSet() => Phone.Run(async phone =>
        {
            var metadata = new PdfAnnotationMetadata { CreationDate = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), Flags = PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked };
            byte[] bytes = new PdfIncrementalAnnotationEditor(PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build()))
                .AddHighlight(0, 72, 700, 100, 14, annotationMetadata: metadata)
                .AddHighlight(0, 72, 650, 100, 14)
                .AddHighlight(0, 72, 600, 100, 14, "Old words")
                .AddHighlight(0, 72, 550, 100, 14, annotationMetadata: new PdfAnnotationMetadata { Author = "Somebody" }).Build();
            await Open(phone, "Marks.pdf", bytes);
            async Task Say(int index)
            {
                var mark = PdfCommentReader.Read(phone.App.Reading!.File.Document, includeMarkupWithoutText: true)[index];
                await phone.App.Viewer!.Change(f => Marks.Comment(f, mark, "Words", Marks.NameOnComments));
                await phone.Done();
            }
            await Say(1);   // no name set yet
            Settings.Set(Services.CommentName.OwnSetting, "Reviewer 2");
            foreach (int index in new[] { 0, 2, 3 }) await Say(index);

            var marks = PdfCommentReader.Read(phone.App.Reading!.File.Document);
            Assert.All(marks, mark => Assert.Equal("Words", mark.Contents));
            Assert.Equal(["Reviewer 2", null, null, "Somebody"], marks.Select(mark => mark.Author));
            // Only the name is added: when the mark was made and what may be done to it stay.
            string file = System.Text.Encoding.Latin1.GetString(phone.App.Reading!.File.Bytes);
            Assert.Contains("D:20260102030405", file);
            Assert.Matches(@"/F\s+132\b", file);
        });

        // A comment made on Windows or Linux on text that runs over a page break is a highlight on each page.
        [Fact]
        public Task ACommentOverAPageBreakIsOneComment() => Phone.Run(async phone =>
        {
            string name = "killerpdf-" + Guid.NewGuid().ToString("N");
            static PdfTextQuad Line(double bottom) => new(new(72, bottom + 14), new(200, bottom + 14), new(72, bottom), new(200, bottom));
            byte[] bytes = new PdfIncrementalAnnotationEditor(PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().AddBlankPage().Build()))
                .AddHighlight(0, [Line(60)], "Is this right?", name: name)
                .AddHighlight(1, [Line(700)], "Is this right?", name: name + "-2").Build();
            await Open(phone, "Break.pdf", bytes);
            FromRail(phone, phone.App.Kit.W["Rail_Comments"]);
            var page = Assert.IsType<CommentsPage>(phone.App.Front);
            Assert.Equal(1, page.Rows);

            IReadOnlyList<PdfCommentInfo> All() => PdfCommentReader.Read(phone.App.Reading!.File.Document, includeMarkupWithoutText: true);
            // From the second page, as a tap on its highlight does.
            await page.Change(f => Marks.Comment(f, All().Single(c => c.PageIndex == 1), "Checked."));
            await phone.Done();
            Assert.Equal(["Checked.", "Checked."], All().Select(c => c.Contents));
            Assert.Equal(1, page.Rows);
            await page.Change(f => Marks.RemoveComment(f, All().Single(c => c.PageIndex == 1)));
            await phone.Done();
            Assert.Empty(All());
        });

        [Fact]
        public Task NoCommentsSaysSo() => Phone.Run(async phone =>
        {
            await Open(phone, "Plain.pdf", Fixtures.ThreePages());
            FromRail(phone, phone.App.Kit.W["Rail_Comments"]);
            var page = Assert.IsType<CommentsPage>(phone.App.Front);
            Assert.Equal(0, page.Rows);
        });

        [Fact]
        public Task AnAttachmentIsSavedWhereThePersonPicks() => Phone.Run(async phone =>
        {
            byte[] data = "name,total\nA,12\n"u8.ToArray();
            var builder = new PdfDocumentBuilder();
            builder.AddBlankPage();
            builder.AddAttachment("totals.csv", data, "text/csv", "The figures behind page 1");
            await Open(phone, "Attached.pdf", builder.Build());
            var target = new Disk("totals.csv", [], "key-totals");
            phone.Host.SaveTo = target;
            var w = phone.App.Kit.W;
            FromRail(phone, w["Rail_Attachments"]);
            var page = Assert.IsType<AttachmentsPage>(phone.App.Front);
            Assert.Single(page.Files);
            phone.Picture("attachments");
            phone.Tap("totals.csv");
            phone.Settle();
            phone.Tap(w.Name("TT_SaveAs"));
            phone.Settle();
            await page.Saving;
            await phone.Done();
            Assert.Equal(data, target.Bytes);
        });

        [Fact]
        public Task AttachmentsAreAddedRenamedAndRemoved() => Phone.Run(async phone =>
        {
            await Open(phone, "Plain.pdf", Fixtures.ThreePages());
            FromRail(phone, phone.App.Kit.W["Rail_Attachments"]);
            var page = Assert.IsType<AttachmentsPage>(phone.App.Front);
            Assert.Empty(page.Files);
            await page.Attach("notes.txt", "hello"u8.ToArray());
            await phone.Done();
            var added = Assert.Single(page.Files);
            Assert.Equal("notes.txt", added.FileName);
            await page.Change(f => new PdfIncrementalPageEditor(f.Document).RenameAttachmentByKey(added.AttachmentKey!, "readme.txt").Build());
            await phone.Done();
            Assert.Equal("readme.txt", Assert.Single(page.Files).FileName);
            await page.Change(f => new PdfIncrementalPageEditor(f.Document).RemoveAttachmentByKey(page.Files[0].AttachmentKey!).Build());
            await phone.Done();
            Assert.Empty(page.Files);
        });

        [Fact]
        public Task ALayerSwitchHidesItInTheFileAndUndoBringsItBack() => Phone.Run(async phone =>
        {
            var plain = PdfDocument.Open(Fixtures.ThreePages());
            var layered = PdfOptionalContentEditor.AddGroup(PdfDocument.Open(PdfOptionalContentEditor.AddGroup(plain, "Dimensions")), "Notes", locked: true);
            await Open(phone, "Layers.pdf", layered);
            FromRail(phone, phone.App.Kit.W["Rail_Layers"]);
            var page = Assert.IsType<LayersPage>(phone.App.Front);
            Assert.Equal(2, page.Layers!.Groups.Count);
            phone.Picture("layers");
            var dimensions = page.Layers.Groups.Single(g => g.Name == "Dimensions");
            await page.Set(dimensions, false);
            await phone.Done();
            var read = PdfOptionalContentReader.Read(phone.App.Reading!.File.Document);
            Assert.DoesNotContain(dimensions.ObjectNumber, read.ViewVisibleGroupObjectNumbers);
            Assert.True(phone.App.Reading.Changed);
            await page.Rename(page.Layers!.Groups.Single(g => g.Name == "Dimensions"), "Sizes");
            await page.Lock(page.Layers!.Groups.Single(g => g.Name == "Sizes"), true);
            await phone.Done();
            var sizes = PdfOptionalContentReader.Read(phone.App.Reading.File.Document).Groups.Single(g => g.Name == "Sizes");
            Assert.True(sizes.IsLocked);
        });

        [Fact]
        public Task SettingsSwitchesAreKept() => Phone.Run(async phone =>
        {
            await Open(phone, "Plain.pdf", Fixtures.ThreePages());
            var w = phone.App.Kit.W;
            FromRail(phone, w["Settings_Title"]);
            Assert.IsType<SettingsPage>(phone.App.Front);
            phone.Picture("settings");
            Recents.Add("Kept.pdf", "key-kept");
            phone.Tap(w["NoRecentSetting"]);
            phone.Settle();
            Assert.True(Options.Is(SettingsPage.NoRecent));
            Assert.Empty(Recents.All);
            Recents.Add("Forgotten.pdf", "key-forgotten");
            Assert.Empty(Recents.All);
            phone.Tap(w["Settings_RasterWarn"]);
            phone.Settle();
            Assert.True(Options.Is(SettingsPage.RasterWarnOff));
        });
    }
}
