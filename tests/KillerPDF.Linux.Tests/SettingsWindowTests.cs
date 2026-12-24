using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using KillerPDF.Services;
using KillerPDF.Shell;
using KillerPdf.Engine.Authoring;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>The name on new comments in App Settings (issue 573).</summary>
    public sealed class SettingsWindowTests
    {
        [Fact]
        public void TheNameRowSavesWhatIsChosenAndNothingWhenItOnlyOpens() => Run(() =>
        {
            var saved = new List<(string, string)>();
            var owner = new KillerFamily.Compat.Window();
            owner.Show();
            var window = new AppSettingsDialog(owner);
            window.CommentNameChanged += (name, value) => saved.Add((name, value));
            window.ShowCommentName(null, "Reviewer 2", "steve");
            window.Show();
            Wait(500);
            Picture(window, "settings");
            Assert.Empty(saved);
            Assert.Equal("steve", window.CommentName.Text);
            Assert.False(window.CommentName.IsEnabled);

            // The name kept from before comes back, and typing saves it as it goes.
            window.CommentMode.SelectedIndex = 1;
            Wait(100);
            Assert.Equal("Reviewer 2", window.CommentName.Text);
            Assert.True(window.CommentName.IsEnabled);
            window.CommentName.Text = "Reviewer 3";
            Wait(100);
            Picture(window, "settings-own");

            window.CommentMode.SelectedIndex = 2;
            Wait(100);
            Assert.Equal("", window.CommentName.Text);
            Assert.False(window.CommentName.IsEnabled);
            Assert.Equal([(CommentName.ModeSetting, "own"), (CommentName.OwnSetting, "Reviewer 3"), (CommentName.ModeSetting, "none")], saved);

            // As after Clear all Data: back to the start, and still nothing saved.
            window.ShowCommentName(null, null, "steve");
            Wait(100);
            Assert.Equal(0, window.CommentMode.SelectedIndex);
            Assert.Equal("steve", window.CommentName.Text);
            Assert.Equal(3, saved.Count);
            window.Close();
            owner.Close();
        });

        [Fact]
        public void TheStartToolRowSavesWhatIsChosenAndNothingWhenItOnlyOpens() => Run(() =>
        {
            var saved = new List<string>();
            var owner = new KillerFamily.Compat.Window();
            owner.Show();
            var window = new AppSettingsDialog(owner);
            window.StartToolChanged += saved.Add;
            window.ShowStartTool(StartTool.Default);
            window.ShowCommentName(null, null, "steve");
            window.Show();
            Wait(500);
            Assert.Empty(saved);
            window.StartTool.SelectedIndex = 1;
            Wait(100);
            Picture(window, "settings-hand");
            window.StartTool.SelectedIndex = 0;
            Wait(100);
            Assert.Equal([StartTool.Hand, StartTool.Select], saved);
            window.Close();
            owner.Close();
        });

        // The side panel named the kind of a comment without an author in the PDF's own word, "Text" or "Highlight".
        [Fact]
        public void TheSidePanelNamesACommentWithoutAnAuthorByWhatItIs() => Run(() =>
        {
            string path = Path.Combine(Folder, "comments.pdf");
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).Build());
            PdfEngineIntegration.ApplyCommentEdits(path, [new CommentAddition(0, "Check the totals", "c1", null, 100, 600)], null);
            PdfEngineIntegration.ApplyCommentEdits(path, [new CommentAddition(0, "Checked", "c2", "c1")], "Reviewer 2");
            // Closing with a tab open would ask about it, and nobody is here to answer.
            App.SetSetting("RememberChoiceLocked", "1");
            var window = new MainWindow([path]);
            window.Show();
            Wait(3000);
            var tab = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SidebarCommentsTab");
            tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(1500);
            Picture(window, "panel");
            string?[] texts = [.. window.GetVisualDescendants().OfType<TreeViewItem>().Where(row => row.IsEffectivelyVisible)
                .SelectMany(row => row.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text).Distinct()];
            Assert.Contains("Check the totals", texts);
            Assert.Contains((string)Application.Current!.FindResource("Str_Comments_Note")!, texts);
            Assert.DoesNotContain("Text", texts);
            window.Close();
        });

        private static void Picture(Window window, string name)
        {
            using var frame = window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                frame?.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }
}
