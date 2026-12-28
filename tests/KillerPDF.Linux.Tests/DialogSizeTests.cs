using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using KillerFamily.Windowing;
using KillerPDF.Controls;
using KillerPdf.Engine.Authoring;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>A dialog is drawn at the app size of the window it opens over, stays on the screen, and keeps every button in reach.</summary>
    public sealed class DialogSizeTests
    {
        private static readonly (string Name, Func<KillerFamily.Compat.Window, KillerFamily.Compat.Window> Open)[] Kinds =
        [
            ("settings", owner => new AppSettingsDialog(owner)),
            ("blank page", owner => new BlankPageDialog(owner, 612, 792)),
            ("reduce size", owner => new ReduceSizeDialog(owner)),
            ("export images", owner => new ExportImagesDialog(owner)),
            ("export document", owner => new ExportDocumentDialog(owner)),
            ("flatten", owner => new FlattenOptionsDialog(owner)),
            ("find to redact", owner => new RedactionFindDialog(owner, () => ([], []))),
            ("guided tasks", owner => new GuidedTasksDialog(owner, "a.pdf", DialogScale.Of(owner), 0, (_, _, _, _) => throw new InvalidOperationException())),
            ("merge", owner => new MergeFilesDialog(owner)),
            ("sign", owner => new SignDocumentDialog(owner, Page())),
        ];

        [Theory]
        [InlineData(1)]
        [InlineData(1.5)]
        [InlineData(2.5)]
        [InlineData(0.7)]
        public void EveryKindOfDialogTakesTheAppSizeAndKeepsItsButtonsOnTheScreen(double size) => Run(() =>
        {
            App.SetSetting(PageWindowSizing.SettingKey("SignPage", "Size"), "");
            var owner = new KillerFamily.Compat.Window { Width = 1200, Height = 800 };
            owner.Show();
            DialogScale.SetAppSize(owner, size);
            // A common screen with a panel along its bottom.
            var room = new PixelRect(0, 0, 1920, 1040);
            var real = WorkAreaFit.Monitors;
            WorkAreaFit.Monitors = _ => [new(new PixelRect(0, 0, 1920, 1080), room, 1)];
            var wrong = new List<string>();
            foreach (var (name, open) in Kinds)
            {
                var dialog = open(owner);
                dialog.Show();
                Wait(500);
                Picture(dialog, $"dialog-{name}-{size * 100:0}");
                double drawn = DialogScale.Drawn(dialog);
                if (size <= 1 ? drawn != size : drawn <= 1 || drawn > size) wrong.Add($"{name} is drawn at {drawn}");
                if (dialog.Bounds.Width > room.Width || dialog.Bounds.Height > room.Height) wrong.Add($"{name} is {dialog.Bounds.Size}, the screen {room.Size}");
                var buttons = dialog.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string).ToList();
                if (buttons.Count == 0) wrong.Add($"{name} shows no button");
                // One in a scroll area is reached by scrolling.
                foreach (var button in buttons.Where(b => !b.GetVisualAncestors().OfType<ScrollViewer>().Any()))
                    if (button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), dialog) is not { } corner
                        || corner.X > dialog.Bounds.Width || corner.Y > dialog.Bounds.Height)
                        wrong.Add($"{name}: {button.Content} is out of reach");
                foreach (var text in dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 } &&t.TextLayout.TextLines.Count > 0))
                    if (text.TextLayout.TextLines[0].TextRuns.FirstOrDefault()?.Properties?.ForegroundBrush is Avalonia.Media.ISolidColorBrush { Color: var ink }
                        && text.Foreground is Avalonia.Media.ISolidColorBrush own && ink != own.Color)
                        wrong.Add($"{name}: \"{text.Text}\" is drawn in {ink}, not {own.Color}");
                dialog.Close();
            }
            WorkAreaFit.Monitors = real;
            owner.Close();
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        });

        // Flatten is too tall for the screen at 250%, so it is drawn smaller once its size is known. It still opens in the middle.
        [Theory]
        [InlineData(1)]
        [InlineData(2.5)]
        public void ADialogOpensInTheMiddleOfTheMainWindow(double size) => Run(() =>
        {
            App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
            var real = WorkAreaFit.Monitors;
            WorkAreaFit.Monitors = _ => [new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1)];
            var main = new Shell.MainWindow(Array.Empty<string>()) { Width = 1700, Height = 1000 };
            main.Show();
            main.Position = new PixelPoint(100, 20);
            main.ApplyAppScale(size);
            Wait(1000);
            var dialog = new FlattenOptionsDialog(main);
            dialog.Show(main);
            Wait(700);
            double middle = main.Position.X + main.Bounds.Width / 2, at = dialog.Position.X + dialog.Bounds.Width / 2;
            string facts = $"dialog at {dialog.Position}, {dialog.Bounds.Size}, drawn {DialogScale.Drawn(dialog)}; main at {main.Position}, {main.Bounds.Size}";
            double bottom = dialog.Position.Y + dialog.Bounds.Height;
            dialog.Close();
            main.ApplyAppScale(1);
            main.Close();
            WorkAreaFit.Monitors = real;
            Assert.True(Math.Abs(middle - at) <= 2, facts);
            Assert.True(bottom <= 1080, facts);
        });

        private static string Page()
        {
            string path = Path.Combine(Folder, "dialog size.pdf");
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).Build());
            return path;
        }

        // A picture of the window, when KP_LINUX_PNG_DIR says where to.
        private static void Picture(Window window, string name)
        {
            using var frame = window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                frame?.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }
}
