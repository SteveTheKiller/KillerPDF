using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using static KillerPDF.Linux.Tests.SaveGuardTests;

namespace KillerPDF.Linux.Tests
{
    /// <summary>A bar over the page says when another program changed the open file. It takes no keys, waits for its
    /// Reload button, and stays away for everything that isn't a new version.</summary>
    public sealed class ChangedNoticeTests
    {
        private static readonly byte[] Theirs = Pdf(6, 612);

        [Fact]
        public void TheBarSaysSoAndReloadShowsTheNewVersion() => With("notice", 612, (window, viewer, path) =>
        {
            window.Drive("page", "2");
            Wait(400);
            var focused = window.FocusManager?.GetFocusedElement();
            File.WriteAllBytes(path, Theirs);

            Assert.True(Shows(viewer));
            Assert.Same(focused, window.FocusManager?.GetFocusedElement());
            Assert.Equal(2, viewer.ReadPageCountExt);
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(Path.Combine(folder, "changed-notice.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

            Press(viewer, "Str_Btn_Reload");
            Wait(1000);
            Assert.Equal((6, 1), (viewer.ReadPageCountExt, viewer.CurrentPageIndex));
            Assert.False(Shows(viewer, 3000));
        });

        [Fact]
        public void WithUnsavedChangesReloadAsksFirst() => With("notice-edited", 612, (window, viewer, path) =>
        {
            window.Drive("rotate", "90");
            Wait(500);
            File.WriteAllBytes(path, Theirs);
            Assert.True(Shows(viewer));
            Assert.Single(Answering(window, () => Press(viewer, "Str_Btn_Reload"), _ => PhysicalKey.Enter));
            Assert.Equal((2, true), (viewer.ReadPageCountExt, viewer.IsDirtyRef));
        });

        [Fact]
        public void OurOwnSaveIsNoChange() => With("notice-save", 612, (window, viewer, path) =>
        {
            window.Drive("rotate", "90");
            Wait(500);
            window.Drive("save", "");
            Assert.False(Shows(viewer, 6000));
        });

        [Fact]
        public void ADateAloneAHalfWrittenFileAndAMissingOneSayNothing() => With("notice-false", 612, (window, viewer, path) =>
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-3));
            Assert.False(Shows(viewer, 5000));
            File.WriteAllBytes(path, Theirs[..(Theirs.Length / 2)]);
            Assert.False(Shows(viewer, 5000));
            File.Delete(path);
            Assert.False(Shows(viewer, 5000));
            File.WriteAllBytes(path, Theirs);
            Assert.True(Shows(viewer));
        });

        [Fact]
        public void ATabInTheBackgroundSaysSoWhenItComesToTheFront() => With("notice-back", 612, (window, viewer, path) =>
        {
            string other = Path.Combine(Folder, "notice-front.pdf");
            File.WriteAllBytes(other, Pdf(1, 612));
            var first = viewer.ActiveSessionExt!;
            viewer.OpenInNewTabExt(other);
            Wait(600);
            File.WriteAllBytes(path, Theirs);
            Assert.False(Shows(viewer, 5000));
            viewer.SwitchToTabExt(first);
            Assert.True(Shows(viewer));
        });

        [Fact]
        public void AClosedBarStaysClosedUntilTheNextVersion() => With("notice-closed", 612, (window, viewer, path) =>
        {
            File.WriteAllBytes(path, Theirs);
            Assert.True(Shows(viewer));
            viewer.DismissChangedNotice();
            Assert.False(Shows(viewer, 5000));
            File.WriteAllBytes(path, Pdf(7, 612));
            Assert.True(Shows(viewer));
        });

        private static bool Shows(PdfViewer viewer, int within = 12000)
        {
            for (int waited = 0; ; waited += 200)
            {
                if (Bar(viewer) != null) return true;
                if (waited >= within) return false;
                Wait(200);
            }
        }

        private static TextBlock? Bar(PdfViewer viewer) => viewer.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t =>
            t.IsEffectivelyVisible && t.Text is { } text && text.StartsWith('"') && text.EndsWith("changed on disk.", StringComparison.Ordinal));

        private static void Press(PdfViewer viewer, string label)
        {
            string text = (string)Avalonia.Application.Current!.FindResource(label)!;
            viewer.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == text)
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
    }
}
