using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using KillerFamily.Accessibility;
using KillerFamily.Shell;
using KillerFamily.Windowing;
using KillerPDF.Services;
using KillerPDF.Shell;
using Avalonia.VisualTree;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using AppPopup = KillerFamily.Compat.Popup;
using AppWindow = KillerFamily.Compat.Window;

namespace KillerPDF.Linux.Tests
{
    /// <summary>What the Linux app takes from the desktop, and what happens to a window that hides or opens out of reach.</summary>
    public sealed class WindowTests
    {
        // A place on a screen that is gone counts as on the desktop while it lies between the screens that are left: here below
        // the lower right one, in the corner beside the taller left one.
        [Fact]
        public void AMainWindowSavedWhereNoScreenIsNowComesBack() => Run(() =>
        {
            WorkAreaFit.Monitors = _ => [new(new(0, 0, 1000, 1280), new(0, 0, 1000, 1240), 1), new(new(1000, 0, 920, 600), new(1000, 0, 920, 560), 1)];
            var window = Saved(600, 400, 1200, 700);
            Assert.Equal(new PixelPoint(1200, 160), window.Position);
            Assert.Equal(new Size(600, 400), new Size(window.Width, window.Height));
            window.Close();
        });

        /// <summary>A main window that takes this size and place from the settings, once it is on screen and at rest.</summary>
        private static MainWindow Saved(int width, int height, int left, int top)
        {
            foreach (var (name, value) in new[] { ("WindowWidth", width), ("WindowHeight", height), ("WindowLeft", left), ("WindowTop", top) })
                App.SetSetting(name, value.ToString());
            var window = new MainWindow(Array.Empty<string>());
            window.Show();
            Wait(500);
            Rest();
            return window;
        }

        // Closed while it was maximized or minimized, the window kept the size of an earlier close.
        [Theory]
        [InlineData(WindowState.Maximized, false)]
        [InlineData(WindowState.Maximized, true)]
        [InlineData(WindowState.Normal, true)]
        public void AWindowMadeLargerKeepsThatSizeHoweverItCloses(WindowState state, bool minimized) => Run(() =>
        {
            WorkAreaFit.Monitors = _ => [new(new(0, 0, 1920, 1280), new(0, 0, 1920, 1240), 1)];
            var window = Saved(700, 500, 100, 100);
            (window.Width, window.Height) = (1000, 640);
            Wait(100);
            window.WindowState = state;
            Wait(100);
            if (minimized) window.WindowState = WindowState.Minimized;
            Wait(100);
            window.Close();
            Assert.Equal((state.ToString(), "1000", "640"), (App.GetSetting("WindowState"), App.GetSetting("WindowWidth"), App.GetSetting("WindowHeight")));
            App.SetSetting("WindowState", "Normal");
        });

        [Fact]
        public void TheMainWindowOpensWithinTheScreenAndItsTitleBarInReach() => Run(() =>
        {
            var screen = new WorkAreaFit.Monitor(new(0, 0, 1920, 1280), new(0, 0, 1920, 1240), 1);
            WorkAreaFit.Monitors = _ => [screen];
            var window = Saved(6000, 4000, 0, -900);
            var work = window.Screens.Primary!.WorkingArea;
            Assert.True(window.Width <= work.Width && window.Height <= work.Height, $"{window.Width} x {window.Height} on {work}");
            Assert.Equal(new PixelPoint(0, 0), window.Position);
            NamesOf(window);
            window.Close();
        });

        // The words of these tips come from the language file, and a tip has none of them until it is on screen. The names
        // were the shortcuts alone: "(F5)".
        private static void NamesOf(MainWindow window)
        {
            foreach (var (button, words) in new[] { ("ViewContinuousRadio", "Str_View_Continuous"), ("ViewSingleRadio", "Str_View_Single"), ("ViewGridRadio", "Str_View_Grid") })
            {
                var control = window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == button);
                Assert.Equal(Application.Current!.FindResource(words), AutomationProperties.GetName(control));
            }
        }

        [Fact]
        public void ANameFromATipFollowsTheLanguage() => Run(() =>
        {
            var tip = new StackPanel();
            var words = new TextBlock();
            words.Bind(TextBlock.TextProperty, words.GetResourceObservable("TestTip"));
            tip.Children.Add(words);
            tip.Children.Add(new TextBlock { Text = " (F5)" });
            var button = new Button { Content = new Border { Width = 10, Height = 10 } };
            ToolTip.SetTip(button, tip);
            var window = new AppWindow { Width = 200, Height = 100, Content = button };
            window.Resources["TestTip"] = "Continuous";
            window.Show();
            Wait(50);
            Assert.Equal("Continuous", AutomationProperties.GetName(button));
            window.Resources["TestTip"] = "Fortlaufend";
            Wait(50);
            Assert.Equal("Fortlaufend", AutomationProperties.GetName(button));
            ToolTip.SetIsOpen(button, true);   // reading a tip leaves it free to open, with its words
            Wait(50);
            Assert.Equal("Fortlaufend", words.Text);
            Assert.True(words.IsEffectivelyVisible && words.Bounds.Width > 0);
            ToolTip.SetIsOpen(button, false);
            window.Close();
        });

        [Fact]
        public void AWindowThatHidesTakesItsTipAlong() => Run(() =>
        {
            var target = new Border { Width = 200, Height = 100, Background = Avalonia.Media.Brushes.Gray };
            ToolTip.SetTip(target, "A tip");
            ToolTip.SetShowDelay(target, 200);
            var window = new AppWindow { Width = 200, Height = 100, Content = target };
            window.Show();
            Hover(window);
            Wait(500);
            Assert.True(ToolTip.GetIsOpen(target), "a tip opens over a window on screen");
            window.Hide();
            Assert.False(ToolTip.GetIsOpen(target), "hiding the window closes its tip");

            window.Show();
            Wait(400);   // a tip that has just closed lets the next one open without its delay
            Hover(window);
            Wait(50);
            Assert.False(ToolTip.GetIsOpen(target), "the delay is over too early for this check");
            window.Hide();
            Wait(500);
            Assert.False(ToolTip.GetIsOpen(target), "a tip opened over a hidden window");

            window.Show();
            Hover(window);
            Wait(500);
            Assert.True(ToolTip.GetIsOpen(target), "tips are back when the window is");
            window.Close();
        });

        [Fact]
        public void ADropDownLeftOpenWhenItsWindowHidesOpensOnTheNextClick() => Run(() =>
        {
            AppPopup? list = null;
            var box = new ComboBox
            {
                Template = new Avalonia.Controls.Templates.FuncControlTemplate<ComboBox>((_, names) =>
                {
                    list = new() { Name = "PART_Popup", Child = new Border { Width = 50, Height = 50 } };
                    list.Bind(Avalonia.Controls.Primitives.Popup.IsOpenProperty, new Avalonia.Data.Binding("IsDropDownOpen") { RelativeSource = new(Avalonia.Data.RelativeSourceMode.TemplatedParent) });
                    names.Register(list.Name, list);
                    return new Panel { Children = { list } };
                }),
            };
            var window = new AppWindow { Width = 200, Height = 100, Content = box };
            window.Show();
            Wait(50);
            box.IsDropDownOpen = true;
            Wait(50);
            Assert.True(list!.IsOpen);
            window.CloseWhatHangsOnIt();   // what the tray calls before it hides the window
            window.Hide();
            window.Show();
            Wait(50);
            Assert.False(list.IsOpen);
            Assert.False(box.IsDropDownOpen, "the box still thinks its list is open");
            box.IsDropDownOpen = true;
            Wait(50);
            Assert.True(list.IsOpen);
            window.Close();
        });

        // The click that picks closes the list itself, and the box went on thinking it was open, so the next click did nothing.
        [Theory]
        [InlineData("DarkComboBox")]
        [InlineData("FooterZoomCombo")]
        public void ADropDownOpensOnTheFirstClickAfterAPick(string look) => Run(() =>
        {
            var box = new ComboBox { Theme = (Avalonia.Styling.ControlTheme)Application.Current!.FindResource(look)!, Width = 100, Height = 24, SelectedIndex = 0 };
            foreach (string item in new[] { "One", "Two" }) box.Items.Add(new ComboBoxItem { Content = item });
            var window = new AppWindow { Width = 300, Height = 300, Content = box };
            window.Show();
            Wait(50);
            foreach (int pick in new[] { 1, 1, 0 })
            {
                Click(window, box);
                Assert.True(box.GetVisualDescendants().OfType<AppPopup>().Single().IsOpen);
                Click(window, (ComboBoxItem)box.Items[pick]!);
                Assert.False(box.GetVisualDescendants().OfType<AppPopup>().Single().IsOpen);
                Assert.Equal(pick, box.SelectedIndex);
            }
            window.Close();
        });

        private static void Click(AppWindow window, Control target)
        {
            Point at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Wait(100);
        }

        [Fact]
        public void TheWheelAndDragsFollowTheDesktop() => Run(() =>
        {
            Assert.Equal(5, System.Windows.SystemParameters.WheelScrollLines);
            Assert.Equal(9, System.Windows.SystemParameters.MinimumHorizontalDragDistance);
            Assert.Equal(9, System.Windows.SystemParameters.MinimumVerticalDragDistance);
        });

        // Find fades out as it closes. Asked for again in that moment, it stays, instead of going when the old fade ends.
        [Fact]
        public void FindOpenedAgainWhileItFadesStays() => Run(() =>
        {
            string pdf = Path.Combine(Folder, "find-again.pdf");
            File.WriteAllBytes(pdf, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
            App.SetSetting("RememberChoiceLocked", "1");
            var window = new Shell.MainWindow(new[] { pdf }) { Width = 1100, Height = 700 };
            try
            {
                window.Show();
                Wait(2500);
                void Find() => window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, "f");
                var host = (Features.IViewerHost)window;
                Find();
                Wait(400);
                Assert.True(host.SearchBar is { IsVisible: true, Opacity: 1 }, $"{host.SearchBar?.IsVisible}, {host.SearchBar?.Opacity}");
                Find();
                Find();
                Wait(600);
                Assert.True(host.SearchBar is { IsVisible: true, Opacity: 1 }, $"{host.SearchBar?.IsVisible}, {host.SearchBar?.Opacity}");
                Find();
                Wait(600);
                Assert.False(host.SearchBar!.IsVisible);
            }
            finally { window.Close(); }
        });

        // A dialog fades in and is solid in the end. With the Animations box off it's solid from its first moment.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADialogFadesInOnlyWithAnimationsOn(bool on) => Run(() =>
        {
            Controls.Anim.Enabled = on;
            var owner = new AppWindow { Width = 600, Height = 500 };
            var dialog = new AppWindow { Width = 200, Height = 100, Content = new TextBlock { Text = "words" } };
            try
            {
                owner.Show();
                DialogFrame.Configure(dialog, owner);
                var seen = new List<double>();
                dialog.PropertyChanged += (_, e) => { if (e.Property == Visual.OpacityProperty) seen.Add(dialog.Opacity); };
                dialog.Show();
                Wait(600);
                Assert.Equal(1, dialog.Opacity);
                Assert.True(seen.Any(o => o < 0.9) == on, string.Join(" ", seen));
            }
            finally
            {
                Controls.Anim.Enabled = true;
                dialog.Close();
                Wait(400);
                owner.Close();
            }
        });

        // With the Animations box off the sidebar is at its end at once, and with it on it moves, whatever the desktop's own
        // animation setting says.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheAnimationsBoxDecidesWhatMoves(bool on) => Run(() =>
        {
            string pdf = Path.Combine(Folder, $"animations-{on}.pdf");
            File.WriteAllBytes(pdf, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
            App.SetSetting("RememberChoiceLocked", "1");
            var window = new Shell.MainWindow(new[] { pdf }) { Width = 1100, Height = 700 };
            try
            {
                window.Show();
                Wait(2500);
                DesktopMotion.Heard("org.gnome.desktop.interface", "enable-animations", !on);
                Controls.AnimationSwitch.On = on;
                var sidebar = window.GetVisualDescendants().OfType<Avalonia.Controls.Control>().First(c => c.Name == "SidebarOuterGrid");
                double start = sidebar.Bounds.Width;   // open or shut, as the last window left it
                var widths = new List<double>();
                sidebar.LayoutUpdated += (_, _) => widths.Add(sidebar.Bounds.Width);
                window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SidebarToggleBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Wait(900);
                double end = sidebar.Bounds.Width;
                Assert.True(Math.Abs(end - start) > 50, $"{start} to {end}");
                bool moved = widths.Any(w => Math.Abs(w - start) > 5 && Math.Abs(w - end) > 5);
                Assert.True(moved == on, $"{start} to {end} by {string.Join(" ", widths)}");
            }
            finally
            {
                Controls.AnimationSwitch.On = true;
                DesktopMotion.Heard("org.gnome.desktop.interface", "enable-animations", true);
                window.Close();
            }
        });

        // A window in which nothing was ever focused took the focus from the whole app as it closed.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AWindowThatClosesLeavesTheKeyboardWithTheOther(bool focused) => Run(() =>
        {
            var words = new TextBox { Text = "some words" };
            var window = new AppWindow { Width = 200, Height = 100, Content = words };
            window.Show();
            Wait(50);
            var button = new Button { Content = "A button" };
            var other = new AppWindow { Width = 200, Height = 100, Content = button };
            other.Show();
            Wait(50);
            if (focused) button.Focus();
            window.Activate();
            Wait(50);
            words.Focus();
            words.SelectAll();
            Assert.Equal((true, "some words"), (words.IsFocused, words.SelectedText));
            other.Close();
            Wait(50);
            Assert.Equal((true, "some words"), (words.IsFocused, words.SelectedText));
            window.Close();
        });

        // The tray, the dock's list and a second launch all bring the window back this way. A maximized one came back small.
        [Theory]
        [InlineData(WindowState.Maximized, false)]
        [InlineData(WindowState.Maximized, true)]
        [InlineData(WindowState.Normal, false)]
        public void AMinimizedWindowComesBackAsItWas(WindowState before, bool inTray) => Run(() =>
        {
            var window = new AppWindow { Width = 200, Height = 100 };
            var tray = CloseToTray.Attach(window, "KillerPDF", key => key, () => false);
            window.Show();
            window.WindowState = before;
            Wait(50);
            window.WindowState = WindowState.Minimized;
            if (inTray) window.Hide();
            tray.ShowWindow();
            Wait(900);   // the app steps in when the desktop hasn't after half a second
            Assert.Equal((true, before), (window.IsVisible, window.WindowState));
            window.Close();
        });

        /// <summary>Does what an X11 desktop does with the window: it fills the screen and puts the window back where it was, and it
        /// forgets the window's state and its normal place as it hides. A window in a test has no desktop and keeps them.</summary>
        private static void ActAsDesktop(Window window)
        {
            PixelPoint normal = window.Position;
            window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty && !window.IsVisible && window.WindowState != WindowState.Normal)
                {
                    window.Position = new PixelPoint(0, 0);
                    window.WindowState = WindowState.Normal;
                }
                if (e.Property != Window.WindowStateProperty) return;
                if (window.WindowState == WindowState.Normal)
                {
                    if (window.IsVisible) window.Position = normal;
                }
                else if (e.OldValue is WindowState.Normal)
                {
                    normal = window.Position;
                    (window.Position, window.Width, window.Height) = (new PixelPoint(0, 0), 1600, 900);
                }
            };
        }

        [Theory]
        [InlineData(WindowState.Maximized, false)]
        [InlineData(WindowState.Maximized, true)]
        [InlineData(WindowState.FullScreen, false)]
        [InlineData(WindowState.FullScreen, true)]
        [InlineData(WindowState.Normal, false)]
        public void AWindowComesBackFromTheTrayAsItWas(WindowState before, bool minimized) => Run(() =>
        {
            var window = new AppWindow { Width = 200, Height = 100, Position = new PixelPoint(10, 20) };
            var tray = CloseToTray.Attach(window, "KillerPDF", key => key, () => false);
            window.Show();
            Wait(50);
            ActAsDesktop(window);
            window.WindowState = before;
            Wait(50);
            foreach (string time in new[] { "first", "second" })
            {
                if (minimized) window.WindowState = WindowState.Minimized;
                tray.Hide();
                Wait(50);
                Assert.Equal((time, false, before), (time, window.IsVisible, tray.State));   // what logging out now saves
                tray.ShowWindow();
                Wait(50);
                Assert.Equal((time, true, before), (time, window.IsVisible, window.WindowState));
                // One that asks for its normal size just then is drawn smaller than the desktop makes it.
                if (before != WindowState.Normal) Assert.Equal(1600, window.Width);
            }
            window.WindowState = WindowState.Normal;
            Wait(50);
            Assert.Equal((10, 20, 200, 100), (window.Left, window.Top, window.Width, window.Height));
            window.Close();
        });

        /// <summary>After Size and Move in the window menu the arrow keys do it, as on Windows. Enter keeps it, and Esc puts the window back.</summary>
        [Fact]
        public void TheArrowKeysSizeAndMoveTheWindow() => Run(() =>
        {
            var window = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 900, Position = new PixelPoint(100, 120) };
            void Press(PhysicalKey key, RawInputModifiers held = RawInputModifiers.None) { window.KeyPressQwerty(key, held); Wait(30); }
            void Choose(string tile)
            {
                Press(PhysicalKey.Space, RawInputModifiers.Alt);
                Wait(400);
                var card = Assert.Single(KillerFamily.Compat.ContextMenu.OpenNow);
                card.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
                    .Single(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith(tile) == true)
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                Wait(400);
                Assert.Empty(KillerFamily.Compat.ContextMenu.OpenNow);
            }
            try
            {
                window.Show();
                Wait(1500);
                Choose("Size");
                Press(PhysicalKey.ArrowRight);
                Press(PhysicalKey.ArrowDown);
                Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
                Assert.Equal((1210, 911), (window.Width, window.Height));
                Press(PhysicalKey.Escape);
                Assert.Equal((1200, 900), (window.Width, window.Height));

                Choose("Move");
                Press(PhysicalKey.ArrowLeft);
                Press(PhysicalKey.Enter);
                Press(PhysicalKey.ArrowLeft);   // the pages have the keys again
                Assert.Equal(new PixelPoint(90, 120), window.Position);
            }
            finally { window.Close(); }
        });

        // F11, then the close button with the tray option on. It came back as a normal window as big as the screen.
        [Theory]
        [InlineData(WindowState.Normal)]
        [InlineData(WindowState.Maximized)]
        public void AFullScreenWindowComesBackFromTheTrayInFullScreen(WindowState before) => InFullScreen(before, window =>
        {
            foreach (string time in new[] { "first", "second" })
            {
                ToTheTrayAndBack(window);
                Assert.Equal((time, true, WindowState.FullScreen, false),
                    (time, window.IsVisible, window.WindowState, window.TitleBarBorder.IsVisible));
            }
            window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
            Wait(1000);
            Assert.Equal((before, true), (window.WindowState, window.TitleBarBorder.IsVisible));
            window.WindowState = WindowState.Normal;
            Wait(50);
            Assert.Equal((10, 20, 1200, 900), (window.Left, window.Top, window.Width, window.Height));
        });

        // The app looks half a second later whether the desktop meant it, and by then the window can be in the tray.
        [Fact]
        public void AFullScreenTheDesktopEndedJustBeforeTheTrayStaysEnded() => InFullScreen(WindowState.Normal, window =>
        {
            window.WindowState = WindowState.Normal;
            ToTheTrayAndBack(window);
            Assert.Equal((true, WindowState.Normal, true), (window.IsVisible, window.WindowState, window.TitleBarBorder.IsVisible));
        });

        private static void ToTheTrayAndBack(MainWindow window)
        {
            window.Close();
            Wait(900);   // longer than the app takes to follow a desktop that ends full screen
            Assert.False(window.IsVisible);
            window.RestoreAndActivate();
            Wait(900);
        }

        private static void InFullScreen(WindowState before, Action<MainWindow> check) => Run(() =>
        {
            App.SetSetting(CloseToTray.SettingName, "1");
            CloseToTray.Changed(true);   // a test has no desktop to say that it shows icons
            var window = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 900, Position = new PixelPoint(10, 20) };
            try
            {
                window.Show();
                Wait(1500);
                ActAsDesktop(window);
                window.WindowState = before;
                Wait(50);
                window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
                Wait(1000);
                Assert.Equal((WindowState.FullScreen, false), (window.WindowState, window.TitleBarBorder.IsVisible));
                check(window);
            }
            finally
            {
                App.SetSetting(CloseToTray.SettingName, "0");
                CloseToTray.Changed(false);
                window.Close();
            }
        });

        // In a right-to-left language the theme menu opened off the screen, and the language menu lost half its names.
        [Theory]
        [InlineData("EnUS")]
        [InlineData("FaIR")]
        public void TheThemeMenuOpensBesideItsButtonInBothReadingDirections(string language) => Run(() =>
        {
            var window = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 900 };
            window.Show();
            try
            {
                LocaleManager.Apply(Enum.Parse<Locale>(language));
                Wait(1000);
                window.ThemeButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Wait(500);
                Rect menu = OnScreen(window.ThemeMenu), button = OnScreen(window.ThemeButton);
                Assert.True(menu.Left >= 0 && menu.Right <= window.Width, $"{menu} in a window {window.Width} wide");
                const double halo = 17;   // the menu's shadow, which may lie over the button
                Assert.True(language == "FaIR" ? menu.Right <= button.Left + halo : menu.Left >= button.Right - halo, $"{menu} beside {button}");
                window.ThemeMenu.IsOpen = false;
            }
            finally
            {
                LocaleManager.Apply(Locale.EnUS);
                Wait(200);
                window.Close();
            }
        });

        // A frame the app draws itself took the mouse beyond its edges, so a button beside it couldn't be pressed.
        [Fact]
        public void AButtonBesideADrawnFrameTakesTheClick() => Run(() =>
        {
            int presses = 0;
            var button = new Button { Width = 60, Height = 30, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            button.Click += (_, _) => presses++;
            var frame = new KillerFamily.Compat.DrawnBorder { Background = Avalonia.Media.Brushes.Gray, Margin = new Thickness(100, 0, 0, 0) };
            var window = new AppWindow { Width = 400, Height = 300, Content = new Panel { Children = { button, frame } } };
            window.Show();
            Wait(100);
            foreach (var at in new[] { new Point(30, 15), new Point(200, 150) })
            {
                window.MouseMove(at);
                window.MouseDown(at, MouseButton.Left);
                window.MouseUp(at, MouseButton.Left);
            }
            object? inside = window.InputHitTest(new Point(200, 150));
            window.Close();
            Assert.Equal(1, presses);
            Assert.Same(frame, inside);
        });

        // The press closed the open menu and the same press then clicked the button, which opened it again.
        [Theory]
        [InlineData("theme", MouseButton.Left)]
        [InlineData("theme", MouseButton.Right)]
        [InlineData("language", MouseButton.Left)]
        [InlineData("language", MouseButton.Right)]
        public void ASecondClickOnTheIconClosesItsMenu(string icon, MouseButton click) => Run(() =>
        {
            var window = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 900 };
            window.Show();
            try
            {
                Wait(1000);
                Control button = icon == "theme" ? window.ThemeButton : window.LangButton;
                KillerFamily.Compat.ContextMenu menu = icon == "theme" ? window.ThemeMenu : window.LangMenu;
                Point at = button.TranslatePoint(button.Bounds.WithX(0).WithY(0).Center, window)!.Value;
                var seen = new List<bool>();
                for (int i = 0; i < 4; i++)
                {
                    window.MouseMove(at);
                    window.MouseDown(at, click);
                    window.MouseUp(at, click);
                    Wait(400);
                    seen.Add(menu.IsOpen);
                }
                Assert.Equal([true, false, true, false], seen);
            }
            finally { window.Close(); }
        });

        // A control's own left side is its right one on screen when it reads right to left.
        private static Rect OnScreen(Control shown) =>
            new Rect(shown.PointToScreen(default).ToPoint(1), shown.PointToScreen(new Point(shown.Bounds.Width, shown.Bounds.Height)).ToPoint(1)).Normalize();

        // A place with an offset is the same place seen in a mirror when the window reads right to left. Only the corner changed
        // sides, so a menu was twice its offset away from the pointer. The same menus stay when somebody picks another language.
        [Fact]
        public void AMenuWithAnOffsetOpensAsCloseInBothReadingDirections() => Run(() =>
        {
            var button = new Border { Width = 100, Height = 40, Background = Avalonia.Media.Brushes.Gray, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            Avalonia.Controls.Templates.FuncControlTemplate<KillerFamily.Compat.ContextMenu> card = new((_, _) => new Border { Width = 120, Height = 60 });
            var asked = new KillerFamily.Compat.ContextMenu { Template = card };
            var flyout = new KillerFamily.Compat.ContextMenu { Template = card, PlacementTarget = button, Placement = PlacementMode.RightEdgeAlignedTop };
            var under = new Border { Width = 90, Height = 60 };
            var popup = new AppPopup { PlacementTarget = button, Placement = PlacementMode.BottomEdgeAlignedLeft, HorizontalOffset = -14, Child = under };
            foreach (var menu in new[] { asked, flyout }) menu.Items.Add("A row");
            button.ContextMenu = asked;
            var window = new AppWindow { Width = 800, Height = 300, Content = button };
            window.Show();
            var places = new List<(double, double, double)>();
            foreach (var direction in new[] { Avalonia.Media.FlowDirection.LeftToRight, Avalonia.Media.FlowDirection.RightToLeft, Avalonia.Media.FlowDirection.LeftToRight })
            {
                window.FlowDirection = direction;
                Wait(50);
                var pointer = new Point(400, 150);
                window.MouseMove(pointer);
                window.MouseDown(pointer, MouseButton.Right);
                window.MouseUp(pointer, MouseButton.Right);
                Wait(100);
                double first = OnScreen(asked).Left;
                asked.IsOpen = false;
                flyout.IsOpen = true;
                Wait(100);
                double second = OnScreen(flyout).Left;
                flyout.IsOpen = false;
                popup.IsOpen = true;
                Wait(100);
                places.Add((first, second, OnScreen(under).Left));
                popup.IsOpen = false;
                Wait(50);
            }
            window.Close();
            // The button is 350 to 450, a menu's shadow is 17 wide, and the pointer is one pixel.
            (double, double, double) usual = (400 - 17, 450 - 17, 350 - 14), mirrored = (401 + 17 - 120, 350 + 17 - 120, 450 + 14 - 90);
            Assert.Equal([usual, mirrored, usual], places);
        });

        [Theory]
        [InlineData("EnUS")]
        [InlineData("FaIR")]
        public void TheTitleBarsMenuOpensAtThePointerInBothReadingDirections(string language) => Run(() =>
        {
            var window = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 900 };
            window.Show();
            try
            {
                LocaleManager.Apply(Enum.Parse<Locale>(language));
                Wait(1000);
                var pointer = new Point(600, 14);
                window.MouseMove(pointer);
                window.MouseDown(pointer, MouseButton.Right);
                window.MouseUp(pointer, MouseButton.Right);
                Wait(500);
                var menu = Assert.Single(KillerFamily.Compat.ContextMenu.OpenNow);
                Rect at = OnScreen(menu);
                // The card's edge is at the pointer, so its shadow reaches a little past it.
                double clicked = window.PointToScreen(pointer).X, past = language == "FaIR" ? at.Right - clicked : clicked - at.Left;
                Assert.True(past is >= 10 and <= 24, $"{past} past the pointer at {clicked}: menu {at}, window at {window.Position}");
                menu.IsOpen = false;
            }
            finally
            {
                LocaleManager.Apply(Locale.EnUS);
                Wait(200);
                window.Close();
            }
        });

        // Exit asks about unsaved work, and a question over a minimized window is one nobody sees.
        [Fact]
        public void ExitBringsAMinimizedWindowBackBeforeItCloses() => Run(() =>
        {
            var window = new AppWindow { Width = 200, Height = 100 };
            var tray = CloseToTray.Attach(window, "KillerPDF", key => key, () => false);
            window.Show();
            window.WindowState = WindowState.Maximized;
            Wait(50);
            window.WindowState = WindowState.Minimized;
            WindowState? closing = null;
            window.Closing += (_, _) => closing = window.WindowState;
            tray.Exit();
            Assert.Equal(WindowState.Maximized, closing);
        });

        // The pictures are those of the Windows tray card's Open and Exit tiles.
        [Fact]
        public void EveryRowOfTheTrayMenuHasItsPicture() => Run(() =>
        {
            var window = new AppWindow { Width = 200, Height = 100 };
            var tray = CloseToTray.Attach(window, "KillerPDF", key => key, () => true);
            window.Show();
            CloseToTray.Changed(true);   // a test has no desktop to say that it shows icons
            try
            {
                Assert.True(tray.HideToTray(new()));
                var rows = TrayIcon.GetIcons(Application.Current!)![0].Menu!.Items.OfType<NativeMenuItem>().ToArray();
                Assert.Equal(["Str_Tray_Open", "Str_Tray_Exit"], rows.Select(row => row.Header));
                Assert.All(rows, row => Assert.NotNull(row.Icon));
                Assert.Equal([TrayPictures.Get("\uE8A7", true), TrayPictures.Get("\uE7E8", true)], rows.Select(row => row.Icon));
            }
            finally
            {
                CloseToTray.Changed(false);
                tray.Exit();
            }
        });

        // The document jumped along with every row the box touched, where Windows waits for the button to come up.
        [Fact]
        public void TheDocumentStaysPutWhilePagesAreSelectedWithABox() => Run(() =>
        {
            string path = Path.Combine(Folder, "pages.pdf");
            var document = new KillerPdf.Engine.Authoring.PdfDocumentBuilder();
            for (int i = 0; i < 4; i++) document.AddBlankPage(612, 300);
            File.WriteAllBytes(path, document.Build());
            // Closing with a tab open would ask about it, and nobody is here to answer.
            App.SetSetting("RememberChoiceLocked", "1");
            var window = new MainWindow([path]) { Width = 1200, Height = 900 };
            window.Show();
            Wait(3000);
            var rows = window.GetVisualDescendants().OfType<ListBoxItem>().Where(row => row.DataContext is PageThumbnailVm).ToArray();
            Assert.Equal(4, rows.Length);
            // Beside the picture, where a press starts a box and not a drag of the page.
            Point Beside(int row) => Assert.IsType<Point>(rows[row].TranslatePoint(new Point(3, rows[row].Bounds.Height / 2), window));
            window.MouseDown(Beside(1), Avalonia.Input.MouseButton.Left);
            window.MouseMove(Beside(2), RawInputModifiers.LeftMouseButton);
            window.MouseMove(Beside(3), RawInputModifiers.LeftMouseButton);
            Assert.Equal([false, true, true, true], rows.Select(row => row.IsSelected));
            Assert.Equal(0, window.ActiveViewer.CurrentPageIndex);
            window.MouseUp(Beside(3), Avalonia.Input.MouseButton.Left);
            Assert.Equal([false, true, true, true], rows.Select(row => row.IsSelected));
            Assert.Equal(1, window.ActiveViewer.CurrentPageIndex);
            window.Close();
        });

        // Setup and the registry belong to Windows. The shared list took these in with the rest of Services.
        [Theory]
        [InlineData("FileAssociationRegistry")]
        [InlineData("InstalledShortcuts")]
        [InlineData("InstallPayloadOwnership")]
        [InlineData("PreviewHandlerRegistration")]
        [InlineData("ProtectedScriptFolder")]
        [InlineData("InstallerExitCodes")]
        [InlineData("OneDriveFolders")]
        [InlineData("ImageLaunchCollector")]
        [InlineData("ExplorerOpenServer")]
        public void WindowsSetupIsNotInTheLinuxApp(string type) =>
            Assert.DoesNotContain(typeof(App).Assembly.GetTypes(), t => t.Name == type);

        /// <summary>The pointer leaves whatever it was over and comes back, as a hand does.</summary>
        private static void Hover(Window window)
        {
            Wait(20);
            window.MouseMove(new Point(-5, -5));
            window.MouseMove(new Point(100, 50));
        }
    }
}
