using Avalonia;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The four ways pages are laid out: one under the other, one at a time with a swipe, two side
    /// by side, and a grid that opens a page in the way it was read before.</summary>
    public sealed class ViewModeTests
    {
        private static async Task<DocumentView> Open(Phone phone)
        {
            await phone.Open(new Disk("Views.pdf", Fixtures.Sized(5), "key-views").Picked);
            return phone.App.Viewer!;
        }

        private static async Task Choose(Phone phone, string key)
        {
            phone.Tap(phone.App.Kit.W.Name("TT_ViewMode"));
            phone.Settle();
            phone.Tap(phone.App.Kit.W[key]);
            await phone.Done();
        }

        private static double Top(PageSlot slot, DocumentView view) => slot.TranslatePoint(default, view)!.Value.Y;
        private static double Left(PageSlot slot, DocumentView view) => slot.TranslatePoint(default, view)!.Value.X;

        [Fact]
        public Task SideBySidePutsTwoPagesOnARow() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            await Choose(phone, "View_TwoPageContinuous");
            phone.Picture("view-side-by-side");
            var s = view.Slots;
            Assert.Equal(Top(s[0], view), Top(s[1], view), 1);
            Assert.True(Left(s[1], view) > Left(s[0], view) + s[0].Bounds.Width);
            Assert.True(Top(s[2], view) > Top(s[0], view) + s[0].Bounds.Height);
        });

        [Fact]
        public Task SinglePageShowsOnePageAndASwipeTurnsIt() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            await Choose(phone, "View_Single");
            phone.Picture("view-single");
            Assert.Single(view.Slots, s => s.IsVisible);
            Assert.True(view.Slots[0].IsVisible);
            var page = view.Slots[0];
            phone.Drag(phone.At(page, 0.8, 0.5), phone.At(page, 0.5, 0.5), phone.At(page, 0.2, 0.5));
            await phone.Done();
            Assert.Equal(1, view.Page);
            Assert.True(view.Slots[1].IsVisible);
            Assert.False(view.Slots[0].IsVisible);
            phone.Drag(phone.At(view.Slots[1], 0.2, 0.5), phone.At(view.Slots[1], 0.5, 0.5), phone.At(view.Slots[1], 0.8, 0.5));
            await phone.Done();
            Assert.Equal(0, view.Page);
        });

        [Fact]
        public Task TheGridOpensAPickedPageInTheWayItWasRead() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            await Choose(phone, "View_Single");
            await Choose(phone, "View_Grid");
            phone.Picture("view-grid");
            var s = view.Slots;
            Assert.All(s, slot => Assert.True(slot.IsVisible));
            Assert.Equal(Top(s[0], view), Top(s[2], view), 1);
            Assert.True(Top(s[3], view) > Top(s[0], view));
            phone.TapAt(phone.At(s[4], 0.5, 0.5));
            await phone.Done();
            Assert.Equal(PageView.Single, phone.App.Reading!.View);
            Assert.Equal(4, view.Page);
            Assert.Single(view.Slots, slot => slot.IsVisible);
        });

        [Fact]
        public Task BookLayoutPutsTheCoverAloneAndThePanelFollows() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            await Choose(phone, "View_BookMode");
            phone.Picture("view-book");
            Assert.Equal(PageView.SideBySide, phone.App.Reading!.View);
            var s = view.Slots;
            Assert.True(Top(s[1], view) > Top(s[0], view) + s[0].Bounds.Height);
            Assert.Equal(Top(s[1], view), Top(s[2], view), 1);
            view.ShowPanel(true);
            await phone.Done();
            var t = view.Panel.Thumbs;
            Assert.True(Top(t[1], view) > Top(t[0], view) + t[0].Bounds.Height);
            Assert.Equal(Top(t[1], view), Top(t[2], view), 1);
        });

        [Fact]
        public Task BookLayoutIsBesideThePanelsPagesButton() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            view.ShowPanel(true);
            await phone.Done();
            Assert.False(phone.App.Reading!.Book);
            phone.Tap(phone.App.Kit.W["View_BookMode"]);
            await phone.Done();
            phone.Picture("panel-book");
            Assert.True(phone.App.Reading!.Book);
            var t = view.Panel.Thumbs;
            Assert.True(Top(t[1], view) > Top(t[0], view) + t[0].Bounds.Height);
            Assert.Equal(Top(t[1], view), Top(t[2], view), 1);
            // As on the desktop, it leaves the way the pages are read alone.
            Assert.Equal(PageView.Continuous, phone.App.Reading!.View);
        });

        [Fact]
        public Task ThePanelsPagesGoOneToARow() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            view.ShowPanel(true);
            await phone.Done();
            var two = view.Panel.Thumbs;
            Assert.Equal(Top(two[0], view), Top(two[1], view), 1);
            double small = two[0].Bounds.Width;
            phone.Tap(phone.App.Kit.W["Sidebar_TwoPageThumbnails"]);
            await phone.Done();
            phone.Picture("panel-thumbs-one");
            var one = view.Panel.Thumbs;
            Assert.True(Top(one[1], view) > Top(one[0], view) + one[0].Bounds.Height);
            Assert.True(one[0].Bounds.Width > small);
            Assert.False(phone.App.Reading!.TwoThumbs);
        });

        [Fact]
        public Task EachDocumentOpensTheWayItWasReadAndANewOneTheWayChosenLast() => Phone.Run(async phone =>
        {
            var first = new Disk("First.pdf", Fixtures.Sized(5), "key-first");
            var second = new Disk("Second.pdf", Fixtures.Sized(4), "key-second");
            await phone.Open(first.Picked);
            await Choose(phone, "View_Single");
            // The grid is for finding a page, so the way it was read is what is kept.
            await Choose(phone, "View_Grid");
            await phone.Open(second.Picked);
            Assert.Equal(PageView.Single, phone.App.Reading!.View);
            await Choose(phone, "View_TwoPageContinuous");
            await phone.Open(first.Picked);
            Assert.Equal(PageView.Single, phone.App.Reading!.View);
            await phone.Open(second.Picked);
            Assert.Equal(PageView.SideBySide, phone.App.Reading!.View);
        });

        [Fact]
        public Task MarkingFromTheGridGoesBackToReading() => Phone.Run(async phone =>
        {
            var view = await Open(phone);
            await Choose(phone, "View_Grid");
            phone.Tap(DocumentView.MarkName(phone.App.Kit.W));
            await phone.Done();
            Assert.Equal(PageView.Continuous, phone.App.Reading!.View);
            Assert.NotNull(view.Bar);
        });
    }
}
