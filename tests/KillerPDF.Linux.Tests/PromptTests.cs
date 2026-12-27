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

        // A click on the window behind a dialog leaves the keyboard with the dialog's text box, and Escape closes it.
        [Fact]
        public void ADialogsTextBoxKeepsTheKeyboardAfterAClickOnTheWindowBehindIt() => Run(() =>
        {
            var owner = new KillerFamily.Compat.Window { Width = 500, Height = 400 };
            owner.Show();
            string? typed = null;
            var type = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (timer, _) =>
            {
                if (owner.OwnedWindows.FirstOrDefault(w => w.IsVisible) is not { } dialog) return;
                ((DispatcherTimer)timer!).Stop();
                var box = dialog.GetVisualDescendants().OfType<Avalonia.Controls.TextBox>().Single();
                box.Text = "";
                dialog.KeyTextInput("first ");
                owner.MouseDown(new(5, 5), Avalonia.Input.MouseButton.Left);
                owner.MouseUp(new(5, 5), Avalonia.Input.MouseButton.Left);
                dialog.KeyTextInput("second");
                typed = box.Text;
                if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                    dialog.CaptureRenderedFrame()!.Save(Path.Combine(folder, "text-dialog.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            });

            string? answer = KillerDialog.PromptText(owner, "Rename", "The new name:", "old", "OK");

            type.Stop();
            Assert.Equal("first second", typed);
            Assert.Null(answer);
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

        // Cancel beside a red Delete stays gray when Enter presses it, and gets a frame: the keyboard's, or the black one of a
        // Windows 98 default button.
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.TrashPolka)]
        [InlineData(Theme.SE98)]
        public void AGrayButtonThatEnterPressesHasAFrame(Theme theme) => Run(() =>
        {
            ThemeManager.Apply(theme);
            Button App(bool enter) { var b = UiKit.Make("Cancel", accent: false); b.IsDefault = enter; return b; }
            Button Kit(bool enter)
            {
                var b = new Button { Content = "Cancel", Width = 80, Height = 26, IsDefault = enter };
                b.Theme = (Avalonia.Styling.ControlTheme)Application.Current!.FindResource("SurfaceButton")!;
                return b;
            }
            Button[] buttons = [App(false), App(true), Kit(false), Kit(true)];
            var row = UiKit.ButtonRow(buttons);
            row.Margin = new Thickness(20);
            row.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var window = new KillerFamily.Compat.Window { Width = 460, Height = 90, Content = row };
            window.Background = Application.Current!.FindResource("BackgroundBrush") as IBrush;
            window.Show();
            Wait(500);
            string name = $"default-{theme}";
            for (int i = 0; i < 4; i += 2)
            {
                Assert.Equal(Face(window, buttons[i], name), Face(window, buttons[i + 1], name));
                Color plain = Face(window, buttons[i], name, 0.5), framed = Face(window, buttons[i + 1], name, 0.5);
                Assert.NotEqual(plain, framed);
                if (theme == Theme.SE98) Assert.Equal(Colors.Black, framed);
            }
            window.Close();
            ThemeManager.Apply(Theme.Dark);
        });

        // Delete is filled with red, darker under the pointer. 98SE keeps its gray button.
        [Theory]
        [InlineData(Theme.Dark, true, true)]
        [InlineData(Theme.Light, true, true)]
        [InlineData(Theme.Decay, true, true)]
        [InlineData(Theme.TrashPolka, true, true)]
        [InlineData(Theme.SE98, false, false)]
        public void TheDeleteButtonIsFilledWithRed(Theme theme, bool rest, bool hover) => Run(() =>
        {
            ThemeManager.Apply(theme);
            var delete = UiKit.Danger(UiKit.Make("Delete", accent: false));
            var kit = new Button { Content = "Delete", Width = 80, Height = 26 };
            var row = UiKit.ButtonRow(UiKit.Make("Cancel", accent: false), delete, kit, UiKit.Make("OK", accent: true));
            row.Margin = new Thickness(20);
            row.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var window = new KillerFamily.Compat.Window { Width = 420, Height = 90, Content = row };
            window.Background = Application.Current!.FindResource("BackgroundBrush") as IBrush;
            window.Show();
            KillerFamily.Theming.DangerButton.Paint(kit);
            Wait(300);
            foreach (var button in new Button[] { delete, kit })
            {
                window.MouseMove(new Point(2, 2));
                Wait(200);
                Color before = Face(window, button, $"red-{theme}-{(button == kit ? "kit" : "app")}");
                window.MouseMove(button.TranslatePoint(new Point(8, 8), window)!.Value);
                Wait(200);
                Color after = Face(window, button, $"red-{theme}-{(button == kit ? "kit" : "app")}-over");
                Assert.Equal((rest, hover), (Red(before), Red(after)));
                if (rest) Assert.True(after.R < before.R - 15, $"{before} to {after}");
                // It is red out to its first row, with no line around it.
                if (rest) Assert.True(Red(Face(window, button, $"red-{theme}-edge", 0.5)), "a line runs along the top");
            }
            window.Close();
            ThemeManager.Apply(Theme.Dark);
        });

        private static bool Red(Color c) => c.R > 90 && c.R > 2 * c.G && c.R > 2 * c.B;

        // The button's fill beside its words, from a picture of the window.
        private static Color Face(Window window, Button button, string name, double? down = null)
        {
            using var frame = window.CaptureRenderedFrame()!;
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                frame.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            var at = button.TranslatePoint(new Point(8, down ?? button.Bounds.Height / 2), window)!.Value * window.RenderScaling;
            using var pixels = frame.Lock();
            int argb = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, (int)at.Y * pixels.RowBytes + (int)at.X * 4);
            var c = Color.FromUInt32((uint)argb);
            return pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(c.B, c.G, c.R) : c;
        }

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
