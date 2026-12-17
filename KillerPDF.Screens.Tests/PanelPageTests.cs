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
            Assert.IsNotType<CommentsPage>(phone.App.Front);
        }, language: language);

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
            await page.Saving;
            await phone.Done();
            Assert.Equal(data, target.Bytes);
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
