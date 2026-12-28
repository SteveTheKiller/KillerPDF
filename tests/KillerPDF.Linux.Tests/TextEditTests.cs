using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPDF.Shell;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>What an edit of the page's own text may not do: carry words out from under a redaction mark, or lose
    /// what was typed.</summary>
    public sealed class TextEditTests
    {
        // The word SECRET77 at the end of the first line, in points.
        private static readonly RedactionMark Mark = new(0, 200, 694, 300, 716);

        [Fact]
        public void ALineUnderARedactionMarkIsNotEdited() => Run(() =>
        {
            var (window, viewer) = Open("marked-line");
            viewer.RestoreRedactionMarksExt(new RedactionMarkSnapshot([Mark]));

            viewer.BeginTextEditAtPosition(OnCanvas(viewer, 80, 704), 0);
            Wait(300);
            Assert.Null(viewer.ActiveTextBoxRef);

            // The line below it has no mark and opens.
            viewer.BeginTextEditAtPosition(OnCanvas(viewer, 80, 604), 0);
            Wait(300);
            Assert.NotNull(viewer.ActiveTextBoxRef);
            Leave(window, viewer);
        });

        // The theme's letters for selected words are near white in the dark themes, on the page's own white.
        [Fact]
        public void SelectedWordsOnThePageKeepItsInk() => Run(() =>
        {
            var (window, viewer) = Open("selected-words");
            viewer.BeginTextEditAtPosition(OnCanvas(viewer, 80, 604), 0);
            Wait(300);
            var box = viewer.ActiveTextBoxRef!;
            box.SelectAll();
            Wait(200);
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)!.Save(Path.Combine(folder, "selected-words.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            var letters = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(box.SelectionForegroundBrush);
            Assert.Equal(((Avalonia.Media.ISolidColorBrush)box.Foreground!).Color, letters.Color);
            Assert.InRange(KillerFamily.Compat.Wpf.GetSelectionOpacity(box), 0.2, 0.5);
            Leave(window, viewer);
        });

        [Fact]
        public void ReplaceAllLeavesALineUnderARedactionMarkAlone() => Run(() =>
        {
            var (window, viewer) = Open("marked-replace");
            viewer.RestoreRedactionMarksExt(new RedactionMarkSnapshot([Mark]));

            var result = viewer.ReplaceTextExt("Name", "A much longer name", matchCase: true, wholeWord: false);
            Wait(500);

            Assert.Equal(1, result.Occurrences);
            string text = Text(viewer);
            Assert.Contains("Name Smith SECRET77", text);
            Assert.Contains("A much longer name below", text);
            Leave(window, viewer);
        });

        [Fact]
        public void EditParagraphRefusesAMarkedParagraphAndSaysWhy() => Run(() =>
        {
            var (window, viewer) = Open("marked-paragraph");
            viewer.RestoreRedactionMarksExt(new RedactionMarkSnapshot([Mark]));
            var document = PdfDocument.Open(File.ReadAllBytes(viewer.CurrentFileRef!));
            var paragraphs = PdfParagraphEditor.InspectCandidates(document, 0);
            int marked = paragraphs.Candidates.ToList().FindIndex(p => p.Text.Contains("SECRET77"));
            int free = paragraphs.Candidates.ToList().FindIndex(p => p.Text.Contains("below"));
            var dialog = new ParagraphEditDialog(window, document, 0, 1, null, paragraphs, null, viewer.IsUnderRedactionMark);
            dialog.Show();
            Wait(500);
            T Part<T>(string id) where T : Control => dialog.GetVisualDescendants().OfType<T>()
                .Single(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == id);
            var list = Part<ComboBox>("ParagraphCandidates");

            list.SelectedIndex = marked;
            Wait(200);
            Assert.False(Part<Button>("ParagraphPreview").IsEnabled);
            Assert.False(Part<TextBox>("ParagraphText").IsEnabled);
            Assert.Contains("redaction mark", Part<TextBlock>("ParagraphStatus").Text);

            list.SelectedIndex = free;
            Wait(200);
            Assert.True(Part<Button>("ParagraphPreview").IsEnabled);
            Assert.True(Part<TextBox>("ParagraphText").IsEnabled);
            dialog.Close();
            Leave(window, viewer);
        });

        // No font has this character, so the page can't take the line.
        [Fact]
        public void TextThePageRefusesStaysOnTheLineAsACover() => Run(() =>
        {
            var (window, viewer) = Open("refused");
            viewer.BeginTextEditAtPosition(OnCanvas(viewer, 80, 604), 0);
            Wait(300);
            string typed = viewer.ActiveTextBoxRef!.Text + " and an hour of typing " + char.ConvertFromUtf32(0xE0123);
            viewer.ActiveTextBoxRef.Text = typed;
            // The app says which character no font has, and somebody has to close that message.
            var close = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(200), Avalonia.Threading.DispatcherPriority.Background,
                (_, _) => { foreach (var dialog in window.OwnedWindows.ToList()) dialog.Close(); });

            viewer.CommitActiveTextBoxExt();
            Wait(500);
            close.Stop();

            var marks = viewer.AnnotationsRef[0];
            var kept = Assert.Single(marks.OfType<TextAnnotation>());
            Assert.Equal(typed, kept.Content);
            Assert.Equal(kept.PairId, Assert.Single(marks.OfType<CoverAnnotation>()).PairId);
            Assert.Contains("Name below", Text(viewer));

            // One undo takes the whole edit back.
            window.Drive("undo", "");
            Wait(300);
            Assert.True(!viewer.AnnotationsRef.TryGetValue(0, out var left) || left.Count == 0);
            Leave(window, viewer);
        });

        private static string Text(PdfViewer viewer) =>
            new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(viewer.CurrentFileRef!))).Read(0).Text;

        private static (MainWindow, PdfViewer) Open(string name)
        {
            App.SetSetting("RememberChoiceLocked", "1");
            string path = Path.Combine(Folder, name + ".pdf");
            var words = new PdfContentStreamBuilder()
                .BeginText().SetFont(PdfStandardFont.Helvetica, 14).MoveText(72, 700).ShowLatin1Text("Name Smith SECRET77").EndText()
                .BeginText().SetFont(PdfStandardFont.Helvetica, 14).MoveText(72, 600).ShowLatin1Text("Name below").EndText();
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(612, 792, words).Build());
            var window = new MainWindow([path]);
            window.Show();
            Wait(3000);
            return (window, window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer"));
        }

        private static void Leave(MainWindow window, PdfViewer viewer)
        {
            viewer.IsDirtyRef = false;
            foreach (var session in viewer.SessionsRef) session.IsDirty = false;
            window.Close();
        }

        private static Point OnCanvas(PdfViewer viewer, double x, double y)
        {
            double unit = viewer.CanvasForPageExt(0).Width / 612;
            return new Point(x * unit, (792 - y) * unit);
        }
    }
}
