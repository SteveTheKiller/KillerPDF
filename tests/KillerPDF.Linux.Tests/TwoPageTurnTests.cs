using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Shell;
using KillerPdf.Engine.Authoring;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>In Two Page view every way to turn a page turns both, whatever tool was used on the page before (issue 582).</summary>
    public sealed class TwoPageTurnTests
    {
        private static readonly string[] Ways = ["right", "page down", "down", "wheel", "button"];

        [Theory]
        [InlineData("Select")]
        [InlineData("Pan")]
        [InlineData("Shape")]
        [InlineData("Measure")]
        [InlineData("Highlight")]
        [InlineData("Draw")]
        public void AToolUsedOnThePageLeavesTheTurnsAlone(string tool) => Run(() =>
        {
            foreach (bool book in new[] { false, true })
            {
                var (window, viewer) = Open(book);
                foreach (int side in new[] { 0, 1 })
                    foreach (string way in Ways)
                    {
                        viewer.NavigateToPageExt(3);
                        window.Drive("tool", tool);
                        Wait(200);
                        int start = book ? 3 : 2;   // 0 | 1 2 | 3 4 as a book, and 0 1 | 2 3 | 4 5 without
                        Use(window, viewer, start + side);
                        // A new mark stays selected, and then the arrows move it. A click beside it lets it go.
                        window.Drive("tool", tool);
                        viewer.ClearSelection();
                        Turn(window, viewer, way, 1);
                        Assert.Equal((tool, book, side, way, start + 2), (tool, book, side, way, viewer.CurrentPageIndex));
                        Turn(window, viewer, way, -1);
                        Assert.Equal((tool, book, side, way, start), (tool, book, side, way, viewer.CurrentPageIndex));
                    }
                Leave(window, viewer);
            }
        });

        // A screen reader needs the keyboard on the page's text, and other programs that listen in look the same to the app.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ThePageKeysTurnBothPagesWhileThePagesTextHasTheKeyboard(bool book) => Run(() =>
        {
            var (window, viewer) = Open(book);
            var surface = window.GetVisualDescendants().OfType<DocumentSurface>().First(s => s.IsEffectivelyVisible);
            viewer.NavigateToPageExt(book ? 1 : 0);
            Wait(500);
            surface.Focus(NavigationMethod.Tab);
            var seen = new List<int>();
            foreach (int by in new[] { 1, 1, -1, -1 })
            {
                Turn(window, viewer, "page down", by);
                seen.Add(viewer.CurrentPageIndex);
            }
            Assert.Equal(book ? [3, 5, 3, 1] : [2, 4, 2, 0], seen);
            Leave(window, viewer);
        });

        // Picking a zoom level in the footer takes the keyboard off the page, the level that was already on too. The next
        // click or wheel turn over the page brings it back, and from then on the page keys turned one page.
        [Theory]
        [InlineData("nothing")]
        [InlineData("a click")]
        [InlineData("the wheel")]
        public void ThePageKeysTurnBothPagesAfterAPickInTheZoomMenu(string between) => Run(() =>
        {
            var (window, viewer) = Open(book: false);
            var zoom = window.GetVisualDescendants().OfType<ComboBox>().Single(box => box.Name == "ZoomBox");
            foreach (bool sameLevel in new[] { true, false })
            {
                viewer.NavigateToPageExt(2);
                Wait(300);
                Click(window, zoom);
                Assert.True(zoom.IsDropDownOpen);
                object level = sameLevel ? zoom.SelectedItem! : zoom.Items.OfType<ComboBoxItem>().First(item => item != zoom.SelectedItem);
                Click(window, (ComboBoxItem)level);
                Assert.False(zoom.IsDropDownOpen);
                Assert.Same(level, zoom.SelectedItem);

                if (between == "a click") Use(window, viewer, 2);
                if (between == "the wheel")
                {
                    Turn(window, viewer, "wheel", 1);
                    viewer.NavigateToPageExt(2);
                    Wait(300);
                }
                foreach ((int by, int page) in new[] { (1, 4), (1, 6), (-1, 4) })
                {
                    Turn(window, viewer, "page down", by);
                    Assert.Equal((sameLevel, page), (sameLevel, viewer.CurrentPageIndex));
                }
            }
            Leave(window, viewer);
        });

        private static void Click(MainWindow window, Control target)
        {
            Point at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Wait(400);
        }

        private static void Turn(MainWindow window, PdfViewer viewer, string way, int by)
        {
            PhysicalKey key = way switch
            {
                "right" => by > 0 ? PhysicalKey.ArrowRight : PhysicalKey.ArrowLeft,
                "down" => by > 0 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowUp,
                _ => by > 0 ? PhysicalKey.PageDown : PhysicalKey.PageUp
            };
            if (way == "wheel")
            {
                Point at = viewer.PreviewScroller.TranslatePoint(new Point(200, 200), window)!.Value;
                for (int i = 0; i < 6; i++)
                {
                    int before = viewer.CurrentPageIndex;
                    window.MouseWheel(at, new Vector(0, -by));
                    Wait(60);
                    if (viewer.CurrentPageIndex != before) break;
                }
            }
            else if (way == "button")
            {
                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == (by > 0 ? "NextPageBtn" : "PreviousPageBtn"));
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            }
            else window.KeyPressQwerty(key, RawInputModifiers.None);
            Wait(400);
            if (way is not ("wheel" or "button")) window.KeyReleaseQwerty(key, RawInputModifiers.None);
        }

        private static void Use(MainWindow window, PdfViewer viewer, int page)
        {
            var canvas = viewer.CanvasForPageExt(page);
            Point at = canvas.TranslatePoint(new Point(canvas.Width * 0.4, canvas.Height * 0.4), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(at + new Vector(20, 20), RawInputModifiers.LeftMouseButton);
            window.MouseMove(at + new Vector(40, 40), RawInputModifiers.LeftMouseButton);
            window.MouseUp(at + new Vector(40, 40), MouseButton.Left);
            Wait(300);
        }

        private static (MainWindow, PdfViewer) Open(bool book)
        {
            App.SetSetting("RememberChoiceLocked", "1");
            App.SetSetting("TwoPageBook", book ? "1" : "0");
            foreach (var (setting, value) in new[] { ("WindowWidth", 1200), ("WindowHeight", 800), ("WindowLeft", 0), ("WindowTop", 0) })
                App.SetSetting(setting, value.ToString());
            string path = Path.Combine(Folder, "spreads.pdf");
            var document = new PdfDocumentBuilder();
            for (int i = 0; i < 9; i++)
                document.AddPage(612, 792, new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica, 18)
                    .MoveText(60, 695).ShowLatin1Text($"Page {i + 1} of the report").EndText());
            File.WriteAllBytes(path, document.Build());
            var window = new MainWindow([path]);
            window.Show();
            Wait(2500);
            window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "ViewTwoPageRadio").IsChecked = true;
            Wait(800);
            var viewer = window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer");
            viewer.FitToPage();
            Wait(300);
            return (window, viewer);
        }

        // Closing a changed document would ask whether to save it.
        private static void Leave(MainWindow window, PdfViewer viewer)
        {
            viewer.IsDirtyRef = false;
            foreach (var session in viewer.SessionsRef) session.IsDirty = false;
            window.Close();
            App.SetSetting("TwoPageBook", "0");
        }
    }
}
