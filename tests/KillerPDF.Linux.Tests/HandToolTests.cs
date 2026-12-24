using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPDF.Shell;
using KillerPdf.Engine.Authoring;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>In the Hand tool a click does what a click does in the Select tool, and a drag moves the page (issue 574).</summary>
    public sealed class HandToolTests
    {
        private static readonly Point Words = new(80, 700), Link = new(150, 600), Field = new(150, 500), Button = new(150, 460), Mark = new(400, 600), Empty = new(450, 480);

        [Theory]
        [InlineData("ViewContinuousRadio")]
        [InlineData("ViewSingleRadio")]
        public void AClickReachesWhatIsOnThePageAndADragMovesIt(string view) => Run(() =>
        {
            var (window, viewer) = Open("hand", view);
            var scroller = viewer.PreviewScroller;
            var mark = new HighlightAnnotation { PageIndex = 0, Bounds = OnCanvas(viewer, 360, 620, 80, 40) };
            viewer.AddAnnotationExt(mark);
            viewer.RenderAllAnnotations(0);
            Wait(100);

            // A drag that starts on the link moves the page and follows nothing.
            double before = scroller.Offset.Y;
            Drag(window, viewer, Link, new(0, -60));
            Assert.Equal(before + 60, scroller.Offset.Y, 1);
            Assert.Equal(0, Page(viewer));
            Drag(window, viewer, Link, new(0, 60));
            Assert.Equal(before, scroller.Offset.Y, 1);

            // A mark is picked by a click, and a click beside it lets it go.
            Click(window, viewer, Mark);
            Assert.Same(mark, viewer.SelectedAnnotationRef);
            Assert.Equal(EditTool.Pan, viewer.CurrentToolRef);
            // Picked, it is held by the pointer: a drag on it moves it and leaves the page alone.
            Rect at = mark.Bounds;
            Drag(window, viewer, Mark, new(40, 0));
            Assert.True(mark.Bounds.X > at.X + 20, $"{at} stayed at {mark.Bounds}");
            Assert.Equal(before, scroller.Offset.Y, 1);
            Click(window, viewer, Empty);
            Assert.Null(viewer.SelectedAnnotationRef);

            // The field takes the click and the keys. Its place stays where it is.
            var box = viewer.CanvasForPageExt(0).GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible);
            Click(window, viewer, Field);
            Assert.True(box.IsFocused, "the field did not take the click");
            window.KeyTextInput("Reviewer");
            Wait(100);
            Assert.Equal("Reviewer", box.Text);
            Click(window, viewer, Empty);
            Assert.False(box.IsFocused, "a click beside the field leaves it");

            // A double-click picks the word and copies it.
            Click(window, viewer, Words, times: 2);
            Assert.Equal("Quarterly", viewer.SelectedTextRef);
            Assert.Equal(EditTool.Pan, viewer.CurrentToolRef);

            Click(window, viewer, Link);
            Assert.Equal(1, Page(viewer));
            Leave(window, viewer);
        });

        [Fact]
        public void AFormButtonIsPressed() => Run(() =>
        {
            var (window, viewer) = Open("button", "ViewSingleRadio");
            Click(window, viewer, Button);
            Assert.Equal(1, Page(viewer));
            Leave(window, viewer);
        });

        // Space and the middle button move the page as before, whatever is under them.
        [Fact]
        public void TheMiddleButtonFollowsNoLink() => Run(() =>
        {
            var (window, viewer) = Open("middle", "ViewSingleRadio");
            Click(window, viewer, Link, button: MouseButton.Middle);
            Assert.Equal(0, Page(viewer));
            Leave(window, viewer);
        });

        [Theory]
        [InlineData("hand", EditTool.Pan)]
        [InlineData("select", EditTool.Select)]
        [InlineData(null, StartTool.Default)]
        public void APdfOpensWithTheChosenToolAndKeepsItsOwn(string? setting, EditTool expected) => Run(() =>
        {
            var (window, viewer) = Open("start", null, setting);
            Assert.Equal(expected, viewer.CurrentToolRef);

            // The next one starts with it too, whatever the first is using, and going back finds that again.
            window.Drive("tool", "Highlight");
            viewer.OpenInNewTabExt(Sample("second"));
            Wait(1500);
            Assert.Equal(expected, viewer.CurrentToolRef);
            viewer.SwitchToTabExt(viewer.SessionsRef[0]);
            Wait(500);
            Assert.Equal(EditTool.Highlight, viewer.CurrentToolRef);

            // Escape goes back to the tool PDFs open with, and an edit that reloads the page keeps the one in use.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Wait(100);
            Assert.Equal(expected, viewer.CurrentToolRef);
            window.Drive("tool", "Highlight");
            window.Drive("rotate", "90");
            Wait(1000);
            Assert.Equal(EditTool.Highlight, viewer.CurrentToolRef);

            // A tab kept from the last session reads its file when it is first shown, and starts like one opened now.
            var kept = PdfViewer.MakeDeferredSession(Sample("kept"));
            viewer.SessionsRef.Add(kept);
            viewer.SwitchToTabExt(kept);
            Wait(1500);
            Assert.Equal(expected, viewer.CurrentToolRef);

            // There is nothing to read on a new blank page yet.
            window.Drive("new", "");
            Wait(1000);
            Assert.Equal(EditTool.Select, viewer.CurrentToolRef);
            Leave(window, viewer);
        });

        private static (MainWindow, PdfViewer) Open(string name, string? view, string? tool = "hand")
        {
            // Closing with a tab open would ask about it, and nobody is here to answer.
            App.SetSetting("RememberChoiceLocked", "1");
            if (tool is null) App.RemoveSetting(StartTool.Setting);
            else App.SetSetting(StartTool.Setting, tool);
            foreach (var (setting, value) in new[] { ("WindowWidth", 1000), ("WindowHeight", 700), ("WindowLeft", 0), ("WindowTop", 0) })
                App.SetSetting(setting, value.ToString());
            var window = new MainWindow([Sample(name)]);
            window.Show();
            Wait(3000);
            if (view is not null)
            {
                window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == view).IsChecked = true;
                window.Drive("zoom", "1");
                window.Drive("tool", "Pan");
                Wait(1000);
            }
            return (window, window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer"));
        }

        // Closing a changed document would ask whether to save it.
        private static void Leave(MainWindow window, PdfViewer viewer)
        {
            viewer.IsDirtyRef = false;
            foreach (var session in viewer.SessionsRef) session.IsDirty = false;
            window.Close();
        }

        private static string Sample(string name)
        {
            string path = Path.Combine(Folder, name + ".pdf");
            var words = new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica, 18).MoveText(60, 695).ShowLatin1Text("Quarterly report").EndText();
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(612, 792, words).AddBlankPage(612, 792)
                .AddPageLink(0, 100, 590, 100, 20, 1)
                .AddTextField(0, "name", 100, 490, 200, 20)
                .AddPagePushButton(0, "next", 100, 450, 100, 20, "Next", 1).Build());
            return path;
        }

        private static int Page(PdfViewer viewer) => viewer.CurrentPageIndex;

        // A place on the first page, in points from its lower left corner, in the window.
        private static Point At(MainWindow window, PdfViewer viewer, Point onPage)
        {
            var canvas = viewer.CanvasForPageExt(0);
            return canvas.TranslatePoint(OnCanvas(viewer, onPage.X, onPage.Y, 0, 0).Position, window)!.Value;
        }

        private static Rect OnCanvas(PdfViewer viewer, double x, double top, double width, double height)
        {
            var canvas = viewer.CanvasForPageExt(0);
            double unit = canvas.Width / 612;
            return new Rect(x * unit, (792 - top) * unit, width * unit, height * unit);
        }

        private static void Click(MainWindow window, PdfViewer viewer, Point onPage, int times = 1, MouseButton button = MouseButton.Left)
        {
            Wait(600);   // longer than a double-click, so two clicks stay two
            Point at = At(window, viewer, onPage);
            window.MouseMove(at);
            for (int i = 0; i < times; i++)
            {
                window.MouseDown(at, button);
                window.MouseUp(at, button);
            }
            Wait(300);
        }

        private static void Drag(MainWindow window, PdfViewer viewer, Point onPage, Vector by)
        {
            Wait(600);
            Point at = At(window, viewer, onPage);
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(at + by / 2, RawInputModifiers.LeftMouseButton);
            window.MouseMove(at + by, RawInputModifiers.LeftMouseButton);
            window.MouseUp(at + by, MouseButton.Left);
            Wait(300);
        }
    }
}
