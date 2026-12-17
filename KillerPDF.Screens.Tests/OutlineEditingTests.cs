using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop outline panel's bookmark menu on the phone.</summary>
    public sealed class OutlineEditingTests
    {
        private static byte[] Outlined() => new PdfDocumentBuilder().AddBlankPage().AddBlankPage().AddBlankPage()
            .AddBookmark("Start", 0).AddBookmark("Inside", 1, 1).AddBookmark("End", 2).Build();

        private static async Task Open(Phone phone, byte[] bytes)
        {
            await phone.Open(new Disk("Doc.pdf", bytes, "key-doc").Picked);
            phone.Settle();
        }

        private static IReadOnlyList<PdfBookmarkInfo> Outline(Phone phone) => PdfBookmarkReader.Read(phone.App.Reading!.File.Document);

        [Fact]
        public Task EachBookmarkHasItsMenu() => Phone.Run(async phone =>
        {
            await Open(phone, Outlined());
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            var w = phone.App.Kit.W;
            phone.Tap(w["Rail_Outline"]);
            phone.Settle();
            phone.Picture("outline-edit");
            Assert.NotNull(phone.Find(w["Ctx_BmAdd"]));
            phone.Tap("End");
            phone.Settle();
            // A tap on the row still goes to its page.
            Assert.Equal(2, phone.App.Reading!.Page);
            phone.App.Viewer.ShowPanel(true);
            phone.Settle();
            phone.Tap("Start: " + w["CustomizeToolbar_More"]);
            phone.Settle();
            phone.Picture("outline-menu");
            Assert.True(phone.Shows(w["Ctx_BmMoveDown"]));
            Assert.False(phone.Shows(w["Ctx_BmMoveUp"]));
        });

        [Fact]
        public Task RenameMoveAndDelete() => Phone.Run(async phone =>
        {
            await Open(phone, Outlined());
            var start = Outline(phone)[0];
            await OutlineEditing.Rename(phone.App, start, "Opening");
            Assert.Equal("Opening", Outline(phone)[0].Title);
            await OutlineEditing.Move(phone.App, Outline(phone)[0], 1);
            Assert.Equal(["End", "Opening"], Outline(phone).Select(b => b.Title));
            await OutlineEditing.Apply(phone.App, items => [.. items.Where(b => b.Title != "End")]);
            var left = Assert.Single(Outline(phone));
            Assert.Equal("Inside", Assert.Single(left.Children).Title);
            // Each is one change.
            phone.App.Viewer!.Undo();
            Assert.Equal(2, Outline(phone).Count);
        });

        [Fact]
        public Task AddAndPointAtThePageBeingRead() => Phone.Run(async phone =>
        {
            await Open(phone, Outlined());
            phone.App.Viewer!.GoTo(1);
            phone.Settle();
            await OutlineEditing.Add(phone.App, null, "Added", phone.App.Reading!.Page);
            Assert.Equal(1, Outline(phone).Last().DestinationPageIndex);
            await OutlineEditing.Add(phone.App, Outline(phone)[0], "Under", 0);
            Assert.Equal(["Inside", "Under"], Outline(phone)[0].Children.Select(b => b.Title));
            phone.App.Viewer.GoTo(2);
            phone.Settle();
            await OutlineEditing.Point(phone.App, Outline(phone)[0]);
            Assert.Equal(2, Outline(phone)[0].DestinationPageIndex);
        });

        [Fact]
        public Task AnEmptyOutlineCanBeStarted() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Blank());
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_Outline"]);
            phone.Settle();
            phone.Picture("outline-empty");
            Assert.NotNull(phone.Find(phone.App.Kit.W["Ctx_BmAdd"]));
        });
    }
}
