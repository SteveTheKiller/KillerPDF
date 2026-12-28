using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>In full screen the line at the top of a document goes up beside the camera, as in KillerNotes,
    /// instead of leaving the status bar's room empty.</summary>
    public sealed class FullScreenTests
    {
        // A Pixel 8a: Android still counts the strip beside the camera as covered while the bars are hidden.
        // Centered on the test phone's 360 wide screen.
        private static readonly Rect Camera = new(159, 0, 42, 46);

        private static Rect Place(Phone phone, Control control) =>
            new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(phone.Window)!.Value);

        [Fact]
        public Task TheDocumentsLineGoesUpBesideTheCamera() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("A rather long document name.pdf", Fixtures.Sized(2), "key-full").Picked);
            (phone.Host.Edges, phone.Host.Hole) = (new Thickness(0, Camera.Bottom, 0, 0), Camera);
            Options.Set("FullScreen", true);
            phone.App.ApplyFullScreen();
            await phone.Done();
            phone.Picture("fullscreen-document");
            Assert.NotNull(phone.App.Hole);
            var view = phone.App.Viewer!;
            var button = Place(phone, phone.Find(phone.App.Kit.W.Name("TT_ExpandSidebar")));
            Assert.True(button.Top < Camera.Bottom, $"the line stays below the camera: {button}");
            var name = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "A rather long document name.pdf");
            Assert.True(name.IsEffectivelyVisible && name.Bounds.Width > 40, $"the name is squeezed out: {name.Bounds}");
            foreach (var text in view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }))
            {
                var place = Place(phone, text);
                if (place.Top < Camera.Bottom) Assert.False(place.Intersects(Camera.Deflate(new Thickness(7, 0))), $"{text.Text} {place}");
            }

            // Off again, the line is back below the status bar.
            Options.Set("FullScreen", false);
            phone.App.ApplyFullScreen();
            await phone.Done();
            Assert.Null(phone.App.Hole);
        });

        // A phone on its side has its camera on the left or on the right, whichever way the text runs.
        [Theory]
        [InlineData("EnUS", 48, 0)]
        [InlineData("EnUS", 0, 48)]
        [InlineData("Ar", 48, 0)]
        [InlineData("Ar", 0, 48)]
        public Task PagesAndCardsStayClearOfACameraAtTheSide(string language, double left, double right) => Phone.Run(async phone =>
        {
            var clear = new Rect(left, 0, 640 - left - right, 360);
            phone.Host.Edges = new Thickness(left, 0, right, 0);
            Options.Set("FullScreen", true);
            await phone.Open(new Disk("Side.pdf", Fixtures.Sized(2), "key-side-" + language + left).Picked);
            phone.App.ApplyFullScreen();
            await phone.Done();
            string wrong = "";
            void Look(string what, Control control)
            {
                if (Place(phone, control) is var place && !clear.Contains(place)) wrong += $"{what} {place}\n";
            }
            phone.Picture($"side-document-{language}-{left}");
            Look("the panel's button", phone.Find(phone.App.Kit.W.Name("TT_ExpandSidebar")));
            var card = Dialogs.Custom(phone.App, "Wide", new Border { Width = 2000, Height = 40 }, width: 2000);
            phone.Settle();
            Look("a card", card.Card);
            phone.App.Back();
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            phone.Picture($"side-page-{language}-{left}");
            Look("the way back", phone.Find(phone.App.Kit.W["Kb_Back"]));
            Assert.True(wrong == "", wrong);
        }, 640, 360, language);

        [Fact]
        public Task TheSidePanelsHeadGoesUpBesideTheCamera() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Panel.pdf", Fixtures.Sized(2), "key-full-panel").Picked);
            (phone.Host.Edges, phone.Host.Hole) = (new Thickness(0, Camera.Bottom, 0, 0), Camera);
            Options.Set("FullScreen", true);
            phone.App.ApplyFullScreen();
            phone.App.Viewer!.ShowPanel(true);
            await phone.Done();
            phone.Picture("fullscreen-panel");
            var k = phone.App.Kit;
            // The wordmark and the panel's own buttons go up into the strip, on either side of the camera.
            var about = Place(phone, phone.Find(k.W.Name("TT_About")));
            Assert.True(about.Top < Camera.Bottom, $"the head stays below the camera: {about}");
            foreach (var name in new[] { k.W.Name("TT_About"), k.W["Sidebar_TwoPageThumbnails"], k.W["View_BookMode"], k.W.Name("TT_CollapseSidebar") })
            {
                var control = phone.Find(name);
                if (!control.IsEffectivelyVisible) continue;
                var place = Place(phone, control);
                Assert.False(place.Intersects(Camera.Deflate(new Thickness(2, 0))), $"{name} is under the camera: {place}");
            }
        });

        // On a Pixel 8a the wordmark stood at the edge over the pages, and moved to the camera in the other modes.
        [Fact]
        public Task TheWordmarkStaysAtTheEdgeInEveryMode() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Modes.pdf", Fixtures.Sized(2), "key-full-modes").Picked);
            var camera = new Rect(218, 0, 50, 54);
            (phone.Host.Edges, phone.Host.Hole) = (new Thickness(0, camera.Bottom, 0, 0), camera);
            Options.Set("FullScreen", true);
            phone.App.ApplyFullScreen();
            phone.App.Viewer!.ShowPanel(true);
            var edges = new List<double>();
            foreach (var mode in Enum.GetValues<PanelMode>())
            {
                phone.App.Viewer.Panel.Choose(mode, slide: false);
                await phone.Done();
                phone.Picture("fullscreen-panel-" + mode);
                var about = Place(phone, phone.Find(phone.App.Kit.W.Name("TT_About")));
                Assert.True(about.Right <= camera.Left, $"{mode}: the wordmark is under the camera: {about}");
                edges.Add(about.Left);
            }
            Assert.All(edges, e => Assert.Equal(edges[0], e, 0.5));
        }, width: 485, height: 1078);
    }
}
