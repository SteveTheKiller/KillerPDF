using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Controls;
using KillerPDF.Shell;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>A file another program changed since it was opened is never replaced without a question, whenever it
    /// changed, and Enter on that question leaves it alone.</summary>
    public sealed class SaveGuardTests
    {
        [Theory]
        [InlineData(PhysicalKey.Escape)]
        [InlineData(PhysicalKey.Enter)]
        public void AFileThatChangedSinceItWasOpenedStaysUnlessTheAnswerIsReplace(PhysicalKey answer) => With("before", 612, (window, viewer, path) =>
        {
            window.Drive("rotate", "90");
            Wait(500);
            byte[] theirs = Pdf(4, 612);
            File.WriteAllBytes(path, theirs);

            var asked = Answering(window, () => window.Drive("save", ""), _ => answer);

            Assert.Contains(Path.GetFileName(path), Assert.Single(asked));
            Assert.Equal(theirs, File.ReadAllBytes(path));
        });

        // The save asks about a page that is too narrow, and the file changes while that question is open.
        [Fact]
        public void AFileThatChangesDuringTheSaveIsNotReplacedEither() => With("during", 2, (window, viewer, path) =>
        {
            byte[] theirs = Pdf(4, 612);
            var asked = Answering(window, () => window.Drive("save", ""), number =>
            {
                if (number == 0) File.WriteAllBytes(path, theirs);
                return PhysicalKey.Escape;
            });

            Assert.Equal(2, asked.Count);
            Assert.Contains(Path.GetFileName(path), asked[1]);
            Assert.Equal(theirs, File.ReadAllBytes(path));
        });

        [Fact]
        public void ReplaceWritesThisDocumentAndTheNextSaveAsksNothing() => With("replace", 612, (window, viewer, path) =>
        {
            window.Drive("rotate", "90");
            Wait(500);
            File.WriteAllBytes(path, Pdf(4, 612));

            Assert.Single(Answering(window, () => window.Drive("save", ""), _ => null));
            Assert.Equal(2, PdfPageInformation.Read(PdfDocument.Open(File.ReadAllBytes(path))).Count);

            window.Drive("rotate", "90");
            Wait(500);
            Assert.Empty(Answering(window, () => window.Drive("save", ""), _ => PhysicalKey.Escape));
        });

        // A backup or a virus scanner can give a file a new date and nothing else.
        [Fact]
        public void ANewDateOnTheSameFileIsNoChange() => With("date", 612, (window, viewer, path) =>
        {
            window.Drive("rotate", "90");
            Wait(500);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(3));
            Assert.Empty(Answering(window, () => window.Drive("save", ""), _ => PhysicalKey.Escape));
        });

        /// <summary>Runs something and answers every question it asks, by a key or, for null, by its button named
        /// <paramref name="button"/>. Returns what the questions said.</summary>
        internal static List<string> Answering(MainWindow window, Action run, Func<int, PhysicalKey?> answer, string button = "Str_Btn_Replace")
        {
            List<string> asked = [];
            var seen = new Dictionary<Window, int>();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) =>
            {
                if (window.OwnedWindows.LastOrDefault(w => w.IsVisible) is not { } question) return;
                if (seen.TryGetValue(question, out int times))
                {
                    // It fades out after its answer. One that is still there after that took no key as an answer.
                    seen[question] = times + 1;
                    if (times == 8) question.Close();
                    return;
                }
                seen[question] = 0;
                asked.Add(string.Join(" ", question.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)));
                if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                    question.CaptureRenderedFrame()?.Save(Path.Combine(folder, "asked-" + button + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                var key = answer(asked.Count - 1);
                if (key is { } pressed) question.KeyPressQwerty(pressed, RawInputModifiers.None);
                else
                {
                    string label = (string)Avalonia.Application.Current!.FindResource(button)!;
                    question.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == label)
                        .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                }
            });
            run();
            Wait(600);
            timer.Stop();
            return asked;
        }

        internal static byte[] Pdf(int pages, double width)
        {
            var builder = new PdfDocumentBuilder();
            for (int i = 0; i < pages; i++) builder.AddBlankPage(width, 792);
            return builder.Build();
        }

        internal static void With(string name, double width, Action<MainWindow, PdfViewer, string> check, int pages = 2, byte[]? source = null) => Run(() =>
        {
            // Closing with a tab open would ask about it, and nobody is here to answer.
            App.SetSetting("RememberChoiceLocked", "1");
            string path = Path.Combine(Folder, "guard-" + name + ".pdf");
            File.WriteAllBytes(path, source ?? Pdf(pages, width));
            var window = new MainWindow([path]);
            window.Show();
            Wait(2000);
            var viewer = window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer");
            try { check(window, viewer, path); }
            finally
            {
                viewer.IsDirtyRef = false;
                foreach (var session in viewer.SessionsRef) session.IsDirty = false;
                window.Close();
            }
        });
    }
}
