using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using Buttons = KillerFamily.Compat.MessageBoxButton;
using Result = KillerFamily.Compat.MessageBoxResult;

namespace KillerPDF.Linux.Tests
{
    /// <summary>What Enter answers, and how an upward drop-down joins its box.</summary>
    public sealed class PromptTests
    {
        // Enter is the easy answer, so it never deletes or replaces something that can't be brought back.
        [Theory]
        [InlineData(Buttons.YesNo, null, Result.No)]
        [InlineData(Buttons.OKCancel, null, Result.Cancel)]
        [InlineData(Buttons.YesNo, Result.Yes, Result.Yes)]   // one that Undo brings back
        public void EnterOnAPromptThatDeletes(Buttons buttons, Result? chosen, Result expected) => Run(() =>
        {
            var owner = new KillerFamily.Compat.Window();
            owner.Show();
            int asked = 0;
            var enter = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
            {
                // It fades out after the answer, and one press is enough.
                if (asked > 0 || owner.OwnedWindows.FirstOrDefault(w => w.IsVisible) is not { } question) return;
                asked++;
                question.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            });

            Result answer = KillerDialog.Show(owner, "Delete it?", buttons: buttons, defaultResult: chosen, destructive: true);

            enter.Stop();
            Assert.Equal(1, asked);
            Assert.Equal(expected, answer);
            owner.Close();
        });

        // The list of what a macro or a batch is about to write: Run is one Enter away, unless it replaces files.
        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void EnterOnTheReviewBeforeABatch(bool replaces, bool runs) => Run(() =>
        {
            var owner = new KillerFamily.Compat.Window();
            owner.Show();
            var review = new ImportReviewDialog(owner, "Batch", "one.pdf\n  > two.pdf", null, "Run", replaces);
            var buttons = new List<Button>();
            review.Opened += (_, _) => buttons.AddRange(review.GetVisualDescendants().OfType<Button>());
            var enter = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (timer, _) =>
            {
                ((DispatcherTimer)timer!).Stop();
                buttons.Single(b => b.IsDefault).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            });

            Assert.Equal(runs, review.ShowDialog() == true);

            enter.Stop();
            Assert.Equal(!runs, buttons.Single(b => b.IsDefault).IsCancel);
            owner.Close();
        });

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnOpenListIsSquareWhereItMeetsItsBox(bool up) => Run(() =>
        {
            ThemeManager.Apply(Theme.Dark);
            var box = new ComboBox { Theme = (Avalonia.Styling.ControlTheme)(object)UiKit.DarkComboStyle!, Width = 160, ItemsSource = new[] { "One", "Two", "Three" }, SelectedIndex = 0,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            INameScope? parts = null;   // the list is drawn in a layer of its own, so its parts are found by name
            box.TemplateApplied += (_, e) => parts = e.NameScope;
            KillerFamily.Layout.ComboDrop.SetOpensUp(box, up);
            var window = new KillerFamily.Compat.Window { Width = 400, Height = 500, Content = box };
            window.Show();
            Wait(300);
            box.IsDropDownOpen = true;
            Wait(500);

            var face = (Border)parts!.Find("Bd")!;
            var list = (Border)parts.Find("PopupBd")!;
            using var frame = window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                frame?.Save(Path.Combine(folder, up ? "list-up.png" : "list-down.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            double boxTop =face.PointToScreen(new Point(0, 0)).Y, listTop = list.PointToScreen(new Point(0, 0)).Y;
            Assert.Equal(up, listTop < boxTop);
            Assert.Equal((!up, up), (Rounded(face, top: true), Rounded(face, top: false)));
            Assert.Equal((up, !up), (Rounded(list, top: true), Rounded(list, top: false)));
            // The two share one edge, so no gap shows between them.
            double gap = up ? boxTop - (listTop + list.Bounds.Height) : listTop - (boxTop + face.Bounds.Height);
            Assert.InRange(gap, -1.5, 0.5);
            window.Close();
        });

        private static bool Rounded(Border border, bool top) =>
            (top ? border.CornerRadius.TopLeft : border.CornerRadius.BottomLeft) > 0;
    }
}
