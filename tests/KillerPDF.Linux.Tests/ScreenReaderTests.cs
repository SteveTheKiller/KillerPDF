using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Shell;
using KillerPdf.Engine.Authoring;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using AppWindow = KillerFamily.Compat.Window;

namespace KillerPDF.Linux.Tests
{
    /// <summary>What a screen reader finds in the app. The toolkit hands these elements to the desktop's accessibility bus.</summary>
    public sealed class ScreenReaderTests
    {
        // Orca reads a window line by line from its elements: from each one's name and its place on the screen. The document was one
        // element with no lines in it, so its review of the window found the file's name and none of the words.
        [Fact]
        public void EveryLineOnThePageIsAnElementWithItsWordsAndItsPlace() => Reading("ViewContinuousRadio", (window, viewer, document) =>
        {
            Assert.Equal(["Page 1, line 1", "Page 1, line 2", "Page 1, line 3"], Lines(document).Take(3).Select(line => line.GetName()));
            var shown = Lines(document).Where(line => !line.IsOffscreen()).ToArray();
            Assert.NotEmpty(shown);
            Rect[] places = [.. shown.Select(line => line.GetBoundingRectangle())];
            Assert.All(places, place => Assert.True(place.Width > 20 && place.Height > 5 && new Rect(window.Bounds.Size).Contains(place), $"{place} in {window.Bounds.Size}"));
            Assert.Equal(places.OrderBy(place => place.Top), places);
            // The first line stands 97 points below the top of the page, and 60 points in.
            var page = viewer.VisibleCanvasForPageExt(0)!;
            Point corner = page.TranslatePoint(default, window)!.Value;
            double scale = (page.TranslatePoint(new Point(page.Width, 0), window)!.Value.X - corner.X) / 612;
            Assert.InRange(places[0].Left, corner.X + 58 * scale, corner.X + 64 * scale);
            Assert.InRange(places[0].Bottom, corner.Y + 90 * scale, corner.Y + 110 * scale);
            Assert.All(shown, line => Assert.Same(document, line.GetParent()));   // the toolkit climbs to the window by it, for the place on the screen
        });

        // The arrow keys read by moving the keyboard between two elements of the document's, which have to stay in it.
        [Fact]
        public void TheLinesComeAfterWhatWasThereBefore() => Reading("ViewContinuousRadio", (window, _, document) =>
        {
            var children = document.GetChildren().ToList();
            Assert.Equal(2, children.Count(peer => peer is ControlAutomationPeer { Owner.Focusable: true }));
            Assert.True(children.FindIndex(IsLine) > children.FindLastIndex(peer => peer is ControlAutomationPeer));
        });

        [Theory]
        [InlineData("ViewSingleRadio")]
        [InlineData("ViewContinuousRadio")]
        public void TheLinesFollowThePagesInView(string view) => Reading(view, (window, viewer, document) =>
        {
            var before = Lines(document);
            int told = 0;
            document.ChildrenChanged += (_, _) => told++;
            viewer.NavigateToPageExt(2);
            Wait(1500);
            var after = Lines(document);
            Assert.True(told > 0, "a screen reader is told of the new lines");
            Assert.Contains("Page 3, line 1", after.Where(line => !line.IsOffscreen()).Select(line => line.GetName()));
            Assert.DoesNotContain("Page 1, line 1", after.Select(line => line.GetName()));
            Assert.All(before.Where(line => line.GetName()!.StartsWith("Page 1", StringComparison.Ordinal)), line => Assert.True(line.IsOffscreen()));

            // A line that is still there stays the same element, and one that scrolled off says so.
            told = 0;
            viewer.PreviewScroller.Offset += new Vector(0, 40);
            Wait(800);
            Assert.Equal(0, told);
            Assert.All(after.Zip(Lines(document)), pair => Assert.Same(pair.First, pair.Second));
        });

        // It was named after the window, whose title is KillerPDF whatever is open.
        [Fact]
        public void TheDocumentIsNamedAfterItsFile() => Reading("ViewSingleRadio", (_, _, document) => Assert.Equal("lines.pdf", document.GetName()));

        // The toolkit takes the first text in a button for its name, and in one with a picture and a caption that is the picture, a
        // character of the icon font.
        [Fact]
        public void EveryButtonOfTheMainWindowHasANameInWords() => Reading("ViewSingleRadio", (window, _, _) =>
        {
            var buttons = window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible && button.Bounds.Width > 0
                && button.TemplatedParent is not (Avalonia.Controls.Primitives.ScrollBar or Avalonia.Controls.Primitives.Track)).ToArray();
            Assert.True(buttons.Length > 40, $"{buttons.Length} buttons");
            Assert.All(buttons, button =>
            {
                string name = ControlAutomationPeer.CreatePeerForElement(button).GetName();
                Assert.True(name.Any(char.IsLetterOrDigit) && !name.Any(c => char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.PrivateUse), $"{button.Name}: \"{name}\"");
            });
            var forms = buttons.Single(button => button.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Forms"));
            Assert.Equal("Forms", ControlAutomationPeer.CreatePeerForElement(forms).GetName());
        });

        [Fact]
        public void ACaptionBesideAPictureIsTheNameAndFollowsItsWords() => Run(() =>
        {
            var caption = new TextBlock { Text = "Undo" };
            var button = new Button { Content = new StackPanel { Children = { new TextBlock { Text = "\uE7A7" }, caption } } };
            ToolTip.SetTip(button, "Takes the last change back");
            var window = new AppWindow { Width = 200, Height = 100, Content = button };
            window.Show();
            Wait(50);
            var peer = ControlAutomationPeer.CreatePeerForElement(button);
            Assert.Equal("Undo", peer.GetName());
            caption.Text = "Rückgängig";
            Wait(50);
            Assert.Equal("Rückgängig", peer.GetName());
            button.Content = new Border { Width = 10, Height = 10 };   // a picture alone reads as its tip
            Wait(50);
            Assert.Equal("Takes the last change back", peer.GetName());
            window.Close();
        });

        // A caption that was taken out of the button went on naming it as soon as its words changed, with the language for example.
        [Fact]
        public void ACaptionThatIsGoneNoLongerNamesTheButton() => Run(() =>
        {
            static StackPanel Captioned(TextBlock caption) => new() { Children = { new TextBlock { Text = "\uE7A7" }, caption } };
            TextBlock first = new() { Text = "Undo" }, second = new() { Text = "Redo" };
            var button = new Button { Content = Captioned(first) };
            ToolTip.SetTip(button, "Takes the last change back");
            var window = new AppWindow { Width = 200, Height = 100, Content = button };
            window.Show();
            Wait(50);
            var peer = ControlAutomationPeer.CreatePeerForElement(button);
            Assert.Equal("Undo", peer.GetName());
            button.Content = Captioned(second);
            first.Text = "Annuler";
            Wait(50);
            Assert.Equal("Redo", peer.GetName());
            second.Text = "Rétablir";
            Wait(50);
            Assert.Equal("Rétablir", peer.GetName());
            button.Content = new Border { Width = 10, Height = 10 };
            second.Text = "Redo";
            Wait(50);
            Assert.Equal("Takes the last change back", peer.GetName());
            window.Close();
        });

        // The tip can be there before the caption, and then the button kept the tip's words.
        [Fact]
        public void AButtonThatGetsACaptionReadsAsItsCaption() => Run(() =>
        {
            var button = new Button { Content = new Border { Width = 10, Height = 10 } };
            ToolTip.SetTip(button, "Save the document");
            var window = new AppWindow { Width = 200, Height = 100, Content = button };
            window.Show();
            Wait(50);
            Assert.Equal("Save the document", ControlAutomationPeer.CreatePeerForElement(button).GetName());
            button.Content = "Save";
            Wait(50);
            Assert.Equal("Save", ControlAutomationPeer.CreatePeerForElement(button).GetName());
            window.Close();
        });

        private static bool IsLine(AutomationPeer peer) => peer.GetClassName() == "PdfLine";
        private static AutomationPeer[] Lines(AutomationPeer document) => [.. document.GetChildren().Where(IsLine)];

        /// <summary>A document of five pages with 30 lines each, open in this view, and its element.</summary>
        private static void Reading(string view, Action<MainWindow, PdfViewer, AutomationPeer> check) => Run(() =>
        {
            App.SetSetting("RememberChoiceLocked", "1");
            foreach (var (setting, value) in new[] { ("WindowWidth", 1200), ("WindowHeight", 800), ("WindowLeft", 0), ("WindowTop", 0) })
                App.SetSetting(setting, value.ToString());
            string path = Path.Combine(Folder, "lines.pdf");
            var file = new PdfDocumentBuilder();
            for (int page = 1; page <= 5; page++)
            {
                var words = new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica, 14).MoveText(60, 695);
                for (int line = 1; line <= 30; line++) words = words.ShowLatin1Text($"Page {page}, line {line}").MoveText(0, -20);
                file.AddPage(612, 792, words.EndText());
            }
            File.WriteAllBytes(path, file.Build());
            var window = new MainWindow([path]);
            window.Show();
            Wait(2500);
            window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == view).IsChecked = true;
            Wait(800);
            var viewer = window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer");
            var surface = window.GetVisualDescendants().OfType<DocumentSurface>().First(s => s.IsEffectivelyVisible);
            check(window, viewer, ControlAutomationPeer.CreatePeerForElement(surface));
            window.Close();
        });
    }
}
