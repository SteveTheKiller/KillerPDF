using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace KillerPDF.Screens
{
    /// <summary>
    /// The whole app: the document over all of the screen, and whatever page or question is in front of it.
    /// Without a document the opening screen is in front.
    /// </summary>
    internal sealed class AppView : UserControl
    {
        private readonly Grid _root = new();
        private readonly Panel _grain = new(), _document = new(), _front = new();
        private readonly List<Layer> _layers = [];
        private Border? _toast;
        private DispatcherTimer? _toastEnds;
        private Ink? _ink;

        private sealed record Layer(Control View, Action? Closed, bool CanBack);

        internal AppView(Host host)
        {
            Host = host;
            Kit = MakeKit();
            _root.Children.AddRange([_document, _front]);
            Content = new Panel { Children = { _grain, _root } };
            Browse = address => TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri("https://" + address));
            PickDocument = PickWithSystem;
            Build();
        }

        internal Host Host { get; }
        internal Kit Kit { get; private set; }

        /// <summary>Off in tests, which look at the app between two frames.</summary>
        internal static bool Moves = true;

        /// <summary>Opens a web address in the phone's browser.</summary>
        internal Action<string> Browse { get; set; }

        /// <summary>Asks the system for a PDF. Null when the person called it off.</summary>
        internal Func<Task<Stream?>> PickDocument { get; set; }

        // ---- Theme and language ----

        private Kit MakeKit()
        {
            string theme = Settings.Get("Theme") ?? "Dark";
            var palette = new Palette(theme, Settings.Get(Palette.AccentSetting(theme)) ?? Palette.FirstAccent(theme));
            if (_ink?.IsFor(palette) != true)
            {
                _ink?.Stop();
                _ink = Ink.Has(palette) ? new Ink(palette, Host.Log) : null;
                DrawInk();
            }
            return new Kit(palette, new Words(Settings.Get("Locale") ?? Words.For(Host.Region)), _ink);
        }

        private void DrawInk()
        {
            if (TopLevel.GetTopLevel(this) is { } top) _ink?.Draw(Bounds.Size, top.RenderScaling);
        }

        /// <summary>Draws everything again after a change of theme, accent or language.</summary>
        internal void Restyle()
        {
            Kit = MakeKit();
            Build();
        }

        private void Build()
        {
            FontFamily = Kit.Sans;
            Foreground = Kit.P.Flat("TextBrush");
            Background = Kit.HasInk ? Kit.Ground("PaneBrush") : Kit.P.Flat("PaneBrush");
            _grain.Children.Clear();
            _grain.Children.Add(new Grain(Kit.P));
            FlowDirection = Kit.W.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (Application.Current is { } app) app.RequestedThemeVariant = Kit.P.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
            // The pages in front are made in the old theme and language, so they are made again.
            var opening = _layers.Any(l => l.View is OpeningPage) || _layers.Count == 0;
            CloseAll();
            if (opening) Show(new OpeningPage(this), canBack: false);
            ApplyFullScreen();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (TopLevel.GetTopLevel(this) is not { } top) return;
            top.ScalingChanged += (_, _) => DrawInk();
            TopLevel.SetAutoSafeAreaPadding(this, false);
            if (top.InsetsManager is { } insets)
            {
                insets.DisplayEdgeToEdgePreference = true;
                insets.SafeAreaChanged += (_, _) => PlaceAgain();
                // Android tells how high its bars are before the window knows its scale, and not again after.
                top.ScalingChanged += (_, _) => PlaceAgain();
            }
            void PlaceAgain() => PlaceKeyboard(top.InputPane?.State == InputPaneState.Open, top.InputPane?.OccludedRect ?? default);
            if (top.InputPane is { } keyboard) keyboard.StateChanged += (_, change) => PlaceKeyboard(change.NewState == InputPaneState.Open, change.EndRect);
            top.KeyDown += KeyPressed;
            top.BackRequested += (_, back) => back.Handled = Back();
            PlaceSafely();
            ApplyFullScreen();
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != BoundsProperty || _front == null) return;
            PlaceSafely();
            DrawInk();
        }

        // ---- What the system draws over ----

        private double _keyboard;

        /// <summary>The parts of the screen that the system draws over: the status bar and the navigation bar.</summary>
        internal Thickness Safe { get; private set; }

        internal bool IsKeyboardOpen => _keyboard > 0;

        internal void PlaceKeyboard(bool open, Rect keyboard)
        {
            _keyboard = open && keyboard.Height > 0 && TopLevel.GetTopLevel(this) is { } top ? Math.Max(0, top.ClientSize.Height - keyboard.Top) : 0;
            PlaceSafely();
        }

        private void PlaceSafely()
        {
            var top = TopLevel.GetTopLevel(this);
            Safe = (Options.Is("FullScreen") ? Host.FullScreenEdges(top?.RenderScaling ?? 1) : null) ?? top?.InsetsManager?.SafeAreaPadding ?? default;
            if (IsKeyboardOpen) Safe = new(Safe.Left, Safe.Top, Safe.Right, 0);
            _root.Margin = new(0, 0, 0, _keyboard);
            foreach (var layer in _layers) if (layer.View is Page page) page.Place();
        }

        /// <summary>The camera that the line at the top goes around in full screen. The opening screen has no
        /// line at the top, so there is none yet.</summary>
        internal Rect? Hole => null;

        /// <summary>Where the line at the top begins.</summary>
        internal double HeadTop => Safe.Top;

        internal void ApplyFullScreen()
        {
            bool full = Options.Is("FullScreen");
            if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets) insets.IsSystemBarVisible = !(full && Host.CanHideNavigation);
            Host.FullScreenSet(full);   // after Avalonia, which has its own idea of what a swipe does then
            PlaceSafely();
        }

        // ---- Documents ----

        /// <summary>Asks the system for a PDF to open.</summary>
        internal async void Open()
        {
            try
            {
                await using var picked = await PickDocument();
                // Showing the document comes with the viewer.
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Host.Log(ex);
                Toast(ex.Message);
            }
        }

        private async Task<Stream?> PickWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return null;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
            });
            return picked.Count == 0 ? null : await picked[0].OpenReadAsync();
        }

        // ---- Pages and questions in front ----

        internal void Show(Control view, Action? closed = null, bool canBack = true)
        {
            if (view is Page page) page.Place();
            _layers.Add(new(view, closed, canBack));
            _front.Children.Add(view);
        }

        internal void Close(Control view)
        {
            int at = _layers.FindIndex(l => ReferenceEquals(l.View, view));
            if (at < 0) return;
            var layer = _layers[at];
            _layers.RemoveAt(at);
            _front.Children.Remove(view);
            layer.Closed?.Invoke();
        }

        internal void CloseAll()
        {
            while (_layers.Count > 0) Close(_layers[^1].View);
        }

        internal Control? Front => _layers.Count > 0 ? _layers[^1].View : null;

        /// <summary>Back, from the button or the gesture. False leaves it to the system, which leaves the app.</summary>
        internal bool Back()
        {
            if (_layers.Count == 0 || !_layers[^1].CanBack) return false;
            if (_layers[^1].View is Page page) page.Leave(); else Close(_layers[^1].View);
            return true;
        }

        /// <summary>A line that says what happened and goes away by itself.</summary>
        internal void Toast(string text)
        {
            if (_toast != null) _root.Children.Remove(_toast);
            _toastEnds?.Stop();
            var toast = new Surface
            {
                Child = Kit.Text(text, 14.5, "MenuTextBrush"),
                Background = Kit.Ground("MenuBackgroundBrush"),
                BorderBrush = Kit.P["MenuBorderBrush"],
                BorderThickness = new(1),
                CornerRadius = new(8),
                Padding = new(16, 10),
                Margin = new(24, 0, 24, 24 + Safe.Bottom),
                MaxWidth = 480,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
            };
            toast.Cover(Kit.P);
            _toast = toast;
            AutomationProperties.SetLiveSetting(_toast, AutomationLiveSetting.Polite);
            AutomationProperties.SetName(_toast, text);
            _root.Children.Add(_toast);
            _toastEnds = new DispatcherTimer(TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0, 3, 9)), DispatcherPriority.Background, (timer, _) =>
            {
                ((DispatcherTimer)timer!).Stop();
                if (_toast != null) _root.Children.Remove(_toast);
                _toast = null;
            });
            _toastEnds.Start();
        }

        // ---- Keys of a real keyboard ----

        // From the window, because nothing in the app may have the focus.
        private void KeyPressed(object? sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            if (e.Key == Key.Escape) { e.Handled = Back(); return; }
            if (e.Key == Key.O && e.KeyModifiers == KeyModifiers.Control) { Open(); e.Handled = true; }
        }
    }
}
