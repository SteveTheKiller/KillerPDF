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
            Proofing.Use(host);
            Kit = MakeKit();
            _root.Children.AddRange([_document, _front]);
            Content = new Panel { Children = { _grain, _root } };
            Browse = address => TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri("https://" + address));
            Visit = link => TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(link) ?? Task.FromResult(false);
            PickDocument = PickWithSystem;
            PickDocuments = DocumentsWithSystem;
            PickSaveTarget = SaveWithSystem;
            PickFolder = FolderWithSystem;
            PickCertificate = CertificateWithSystem;
            PickPicture = PictureWithSystem;
            PickPictures = PicturesWithSystem;
            PickAnyFile = AnyWithSystem;
            OpenBookmark = OpenWithSystem;
            Build();
        }

        internal Host Host { get; }
        internal Kit Kit { get; private set; }

        /// <summary>Off in tests, which look at the app between two frames.</summary>
        internal static bool Moves = true;

        /// <summary>Opens a web address in the phone's browser.</summary>
        internal Action<string> Browse { get; set; }

        /// <summary>Hands a link of a document to the system. False when no app there opens it.</summary>
        internal Func<Uri, Task<bool>> Visit { get; set; }

        /// <summary>Asks the system for a PDF. Null when the person called it off.</summary>
        internal Func<Task<Picked?>> PickDocument { get; set; }

        /// <summary>Asks the system where to save a copy, suggesting this name. Null when it was called off.</summary>
        internal Func<string, Task<Picked?>> PickSaveTarget { get; set; }

        /// <summary>Asks the system for a folder to write files into. Null when it was called off.</summary>
        internal Func<Task<Folder?>> PickFolder { get; set; }

        /// <summary>Asks the system for a certificate file to sign with. Null when it was called off.</summary>
        internal Func<Task<Picked?>> PickCertificate { get; set; }

        /// <summary>Asks the system for a document opened before, by the key it gave then. Null when it is gone.</summary>
        internal Func<string, Task<Picked?>> OpenBookmark { get; set; }

        /// <summary>Asks the system for a picture to put on a page.</summary>
        internal Func<Task<Picked?>> PickPicture { get; set; }
        internal Func<Task<IReadOnlyList<Picked>>> PickPictures { get; set; }
        internal Func<Task<IReadOnlyList<Picked>>> PickDocuments { get; set; }

        /// <summary>Asks the system for any file at all, such as one to attach to the PDF.</summary>
        internal Func<Task<Picked?>> PickAnyFile { get; set; }

        /// <summary>Downloads a web address into a file: what was asked for, such as a language for reading pages.
        /// Progress gets what came and what is to come.</summary>
        internal Func<string, string, Action<long, long?>, CancellationToken, Task> Download { get; set; } = OcrLanguages.Download;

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
            Grain.IsOn = Options.Is(Grain.Setting, true);
            return new Kit(palette, new Words(Settings.Get("Locale") ?? Words.For(Host.Region)), _ink) { Failed = Failed, Told = Toast };
        }

        private void Failed(Exception problem)
        {
            Host.Log(problem);
            Toast(problem.Message);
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
            // Everything is made in the old theme and language, so it is made again.
            CloseAll();
            ShowReading();
            ApplyFullScreen();
        }

        // The document if one is open, and otherwise the opening screen. A change to the pages themselves
        // makes the document's view again too.
        internal void ShowReading()
        {
            Viewer?.Stop();
            _document.Children.Clear();
            Viewer = null;
            foreach (var opening in _layers.Where(l => l.View is OpeningPage).ToList()) Close(opening.View);
            if (Reading is { } reading)
            {
                Viewer = new DocumentView(this, reading);
                _document.Children.Add(Viewer);
            }
            else Show(new OpeningPage(this), canBack: false);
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

        /// <summary>The parts of the screen that the system draws over: the status bar and the navigation bar. Left is where the text
        /// begins, which is the right side of the phone in a language that runs from right to left.</summary>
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
            // Android means the left of the phone. Here left is where the text begins.
            if (FlowDirection == FlowDirection.RightToLeft) Safe = new(Safe.Right, Safe.Top, Safe.Left, Safe.Bottom);
            Hole = FindHole(top);
            if (IsKeyboardOpen) Safe = new(Safe.Left, Safe.Top, Safe.Right, 0);
            _root.Margin = new(0, 0, 0, _keyboard);
            foreach (var layer in _layers) if (layer.View is Page page) page.Place();
            Viewer?.Place();
        }

        /// <summary>The camera that the line at the top goes around in full screen, measured from where the
        /// text begins. Null where that line stays below whatever is at the top.</summary>
        internal Rect? Hole { get; private set; }

        /// <summary>Where the line at the top begins.</summary>
        internal double HeadTop => Hole == null ? Safe.Top : 0;

        // Android counts the whole strip beside a camera as covered, as high as the status bar, also while
        // that is hidden. A small camera near the middle leaves room for buttons and a title on both sides.
        private Rect? FindHole(TopLevel? top)
        {
            if (!Options.Is("FullScreen") || Safe.Top <= 0 || Safe.Left + Safe.Right > 0) return null;
            if (Host.CanHideNavigation && top?.InsetsManager?.IsSystemBarVisible == true) return null;
            if (Host.CameraHole(top?.RenderScaling ?? 1) is not { } hole || hole.Bottom > 58 || hole.Width > 70) return null;
            if (hole.Left < 140 || Bounds.Width - hole.Right < 140) return null;
            return FlowDirection == FlowDirection.RightToLeft ? new(Bounds.Width - hole.Right, hole.Y, hole.Width, hole.Height) : hole;
        }

        internal void ApplyFullScreen()
        {
            bool full = Options.Is("FullScreen");
            if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets) insets.IsSystemBarVisible = !(full && Host.CanHideNavigation);
            Host.FullScreenSet(full);   // after Avalonia, which has its own idea of what a swipe does then
            PlaceSafely();
        }

        // ---- Documents ----

        /// <summary>The open document, or null.</summary>
        internal Reading? Reading { get; private set; }

        internal DocumentView? Viewer { get; private set; }

        /// <summary>Done when the document asked for last is open, or turned out not to open.</summary>
        internal Task Opening { get; private set; } = Task.CompletedTask;

        /// <summary>Asks the system for a PDF to open.</summary>
        internal void Open() => Opening = Opened(PickDocument);

        /// <summary>Opens a document from the recent ones. One that is gone leaves the list.</summary>
        internal void Reopen(string name, string bookmark) => Opening = Opened(async () =>
        {
            var picked = await OpenBookmark(bookmark);
            if (picked == null)
            {
                Recents.Remove(bookmark);
                Toast(Kit.W.Of("Phone_OpenFailed", name));
            }
            return picked;
        });

        /// <summary>Scans pages with the camera, into a new PDF or the open one.</summary>
        internal void Scan()
        {
            if (Host.Camera is { } camera) Show(new ScanPage(this, camera));
        }

        /// <summary>Opens a PDF that was made in the app and is in no file yet, such as a scan. It counts as
        /// changed, so it is not lost unasked, and saving it asks where it goes.</summary>
        internal Task Made(string name, byte[] bytes) => Opening = Opened(() => Task.FromResult<Picked?>(
            new Picked(name, () => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)), Bookmark: null)), changed: true);

        /// <summary>Opens what the system handed over, from another app or the picker.</summary>
        internal Task Load(Picked picked) => Opening = Opened(() => Task.FromResult<Picked?>(picked));

        // Counts the documents asked for, so one that arrives late does not replace one asked for after it.
        private int _opens;

        // An open that was called off before any document was picked asked for nothing, so one still on its
        // way stays the newest.
        private void CalledOff(int open)
        {
            if (open == _opens) _opens--;
        }

        private async Task Opened(Func<Task<Picked?>> pick, bool changed = false)
        {
            int open = ++_opens;
            Picked? picked = null;
            try
            {
                // Only one document is open, so a new one takes the place of the one with changes.
                if (!await Leave() || open != _opens)
                {
                    CalledOff(open);
                    return;
                }
                picked = await pick();
                if (picked == null)
                {
                    CalledOff(open);
                    return;
                }
                byte[] bytes = await ReadAll(picked);
                if (open != _opens) return;
                string? password = null;
                while (true)
                {
                    try
                    {
                        var file = await Task.Run(() => PdfFile.Open(bytes, picked.Name, password));
                        if (open != _opens) return;
                        Show(new Reading(file, picked) { Unsaved = changed });
                        return;
                    }
                    catch (PasswordNeeded needed)
                    {
                        password = await Dialogs.Password(this, picked.Name, needed.Wrong);
                        if (password == null) return;
                    }
                }
            }
            // A file that is not a PDF, or a broken one, is what the person picked and no fault of the app.
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Toast(Kit.W.Of("Phone_OpenFailed", picked?.Name ?? ""));
            }
            // A file too big for the phone's memory fails at the copy, before anything else is held, so the
            // app can say so and go on.
            catch (OutOfMemoryException ex)
            {
                Host.Log(ex);
                Toast(Kit.W.Of("Phone_OpenFailed", picked?.Name ?? ""));
            }
        }

        // One copy of the file. Its length is known when it can be measured, so it is not copied twice.
        private static async Task<byte[]> ReadAll(Picked picked)
        {
            await using var from = await picked.Read();
            if (from.CanSeek && from.Length - from.Position is var left && left >= 0 && left <= Array.MaxLength)
            {
                var bytes = new byte[left];
                await from.ReadExactlyAsync(bytes);
                return bytes;
            }
            using var copy = new MemoryStream();
            await from.CopyToAsync(copy);
            return copy.ToArray();
        }

        private void Show(Reading reading)
        {
            CloseAll();
            Reading = reading;
            Views.Apply(reading);
            if (reading.Source.Bookmark is { } bookmark) Recents.Add(reading.File.Name, bookmark);
            ShowReading();
        }

        /// <summary>Closes the document, after asking about changes that were not saved.</summary>
        internal void CloseDocument() => _ = Closed();

        private async Task Closed()
        {
            if (Reading == null || !await Leave()) return;
            CloseAll();
            Reading = null;
            ShowReading();
        }

        // ---- Saving ----

        /// <summary>Done when the save asked for last is written, or turned out not to be.</summary>
        internal Task<bool> Saving { get; private set; } = Task.FromResult(true);

        /// <summary>Writes over the file it came from. Where that cannot be written, asks where to put a copy.</summary>
        internal Task<bool> Save() => Saving = Stored(copy: false);

        /// <summary>Done when the print asked for last was handed to the system, or turned out not to be.</summary>
        internal Task Printing { get; private set; } = Task.CompletedTask;

        /// <summary>Hands the document, as it is now, to the system's printing. A file whose author forbade
        /// printing goes only with the owner's password, as on Windows.</summary>
        internal void Print() => Printing = Printed();

        private async Task Printed()
        {
            if (Reading is not { } reading || Host.Print is not { } print) return;
            var file = reading.File;
            bool wrong = false;
            while (!file.CanPrint)
            {
                if (await Dialogs.Password(this, file.Name, wrong, Kit.W.Of("Print_Restricted_Prompt", file.Name)) is not { } password) return;
                try { file = reading.File.Unlocked(password); }
                catch (PasswordNeeded) { wrong = true; }
            }
            try
            {
                var printing = file;
                print(Path.GetFileNameWithoutExtension(file.Name), await Task.Run(printing.ForPrinting));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Host.Log(ex);
                Toast(Kit.W["Err_PrintFailed"] + " " + ex.Message);
            }
        }

        /// <summary>Asks where to put a copy, which is then the file that is open.</summary>
        internal Task<bool> SaveAs(string? name = null) => Saving = Stored(copy: true, name);

        // True when the document may go: it had no changes, they were saved, or the person let them go.
        private async Task<bool> Leave()
        {
            if (Reading is not { Changed: true } reading) return true;
            switch (await Dialogs.Unsaved(this, reading.File.Name))
            {
                case null: return false;
                case false: return true;
                default: return await (Saving = Stored(copy: false));
            }
        }

        private async Task<bool> Stored(bool copy, string? name = null)
        {
            if (Reading is not { } reading) return false;
            // Every change is in the file already.
            byte[] bytes = reading.File.Bytes;
            // A file handed over by another app is often only to be read. That is no failure: it goes where
            // the person says instead.
            if (!copy && reading.Source.Write is { } write)
            {
                switch (await MayReplace(reading, reading.Source))
                {
                    case null: return false;
                    case false: return await Stored(copy: true, name);
                }
                try
                {
                    await WriteTo(write, bytes);
                    Kept(reading, bytes, null);
                    return true;
                }
                // The other app may have cut the file short before it failed, so the person hears about it
                // before choosing where the copy goes.
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Host.Log(ex);
                    Toast(Kit.W["Err_SaveFailed"] + " " + ex.Message);
                }
            }
            if (await PickSaveTarget(name ?? reading.File.Name) is not { Write: { } into } target) return false;
            // The copy can be put where the document came from, which may be newer by now.
            if (target.Bookmark != null && target.Bookmark == reading.Source.Bookmark)
                switch (await MayReplace(reading, target))
                {
                    case null: return false;
                    case false: return await Stored(copy: true, name);
                }
            try { await WriteTo(into, bytes); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Toast(Kit.W["Err_SaveFailed"] + " " + ex.Message);
                return false;
            }
            Kept(reading, bytes, target);
            return true;
        }

        // Another app may have written the file since it was read here. True when it may be replaced, false for a copy
        // elsewhere, null to leave everything as it is. A file that can't be read again can't be compared, and is
        // written as asked.
        private async Task<bool?> MayReplace(Reading reading, Picked file)
        {
            byte[] now;
            try
            {
                await using var from = await file.Read();
                now = await System.Security.Cryptography.SHA256.HashDataAsync(from);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Host.Log(ex);
                return true;
            }
            return reading.OnDisk is { } seen && seen.AsSpan().SequenceEqual(now) ? true : await Dialogs.Changed(this, reading.File.Name);
        }

        // Android can hand over a file opened at its old length, so what is past the new end is cut off.
        internal static async Task WriteTo(Func<Task<Stream>> open, byte[] bytes)
        {
            await using var stream = await open();
            if (stream.CanSeek) stream.Position = 0;
            await stream.WriteAsync(bytes);
            if (stream.CanSeek) stream.SetLength(bytes.Length);
            await stream.FlushAsync();
        }

        private void Kept(Reading reading, byte[] bytes, Picked? copy)
        {
            reading.Kept(bytes);
            if (copy != null)
            {
                reading.Source = copy;
                reading.File.Name = copy.Name;
                if (copy.Bookmark is { } bookmark) Recents.Add(copy.Name, bookmark);
                if (ReferenceEquals(reading, Reading)) ShowReading();
            }
            Toast(Kit.W.Of("St_Saved", reading.File.Name));
        }

        private async Task<Picked?> PickWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return null;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
            });
            return picked.Count == 0 ? null : await Handed(picked[0]);
        }

        // Several PDFs at once, for a macro's batch run.
        private async Task<IReadOnlyList<Picked>> DocumentsWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return [];
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = true,
                FileTypeFilter = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
            });
            var handed = new List<Picked>();
            foreach (var one in picked)
                if (await Handed(one) is { } file) handed.Add(file);
            return handed;
        }

        private async Task<Picked?> OpenWithSystem(string bookmark) =>
            TopLevel.GetTopLevel(this)?.StorageProvider is { } files && await files.OpenFileBookmarkAsync(bookmark) is { } file ? await Handed(file) : null;

        private async Task<Picked?> SaveWithSystem(string name)
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } files) return null;
            // A copy of an attachment keeps its own kind; everything else is a PDF.
            string kind = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
            bool pdf = kind is "" or "pdf";
            var file = await files.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = name,
                DefaultExtension = pdf ? "pdf" : kind,
                ShowOverwritePrompt = true,
                FileTypeChoices = pdf
                    ? [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }]
                    : [new FilePickerFileType(kind.ToUpperInvariant()) { Patterns = ["*." + kind], MimeTypes = ["*/*"] }],
            });
            return file == null ? null : await Handed(file);
        }

        private async Task<Picked?> CertificateWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return null;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(Kit.W["Filter_Cert"]) { Patterns = ["*.pfx", "*.p12"], MimeTypes = ["application/x-pkcs12"] }],
            });
            return picked.Count == 0 ? null : await Handed(picked[0]);
        }

        private async Task<Picked?> AnyWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return null;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false });
            return picked.Count == 0 ? null : await Handed(picked[0]);
        }

        private async Task<Picked?> PictureWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return null;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(Kit.W["Filter_Images"]) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"], MimeTypes = ["image/*"] }],
            });
            return picked.Count == 0 ? null : await Handed(picked[0]);
        }

        // Several pictures at once, for Import.
        private async Task<IReadOnlyList<Picked>> PicturesWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } files) return [];
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = true,
                FileTypeFilter = [new FilePickerFileType(Kit.W["Filter_Images"]) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"], MimeTypes = ["image/*"] }],
            });
            var handed = new List<Picked>();
            foreach (var one in picked)
                if (await Handed(one) is { } file) handed.Add(file);
            return handed;
        }

        private async Task<Folder?> FolderWithSystem()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } files) return null;
            var picked = await files.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
            if (picked.Count == 0) return null;
            var folder = picked[0];
            return new Folder(folder.Name, async name =>
                await folder.CreateFileAsync(name) is { } file ? await file.OpenWriteAsync() : throw new IOException(name));
        }

        // On Android the key keeps the right to read the file after the app is closed. Whether it may be
        // written is found out by writing it.
        private static async Task<Picked> Handed(IStorageFile file) =>
            new(file.Name, file.OpenReadAsync, file.CanBookmark ? await file.SaveBookmarkAsync() : null, file.OpenWriteAsync);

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
            if (_layers.Count > 0 && _layers[^1].CanBack)
            {
                if (_layers[^1].View is Page page) page.Leave(); else Close(_layers[^1].View);
                return true;
            }
            if (Viewer?.Back() == true) return true;
            if (Reading == null) return false;
            CloseDocument();
            return true;
        }

        /// <summary>A line that says what happened and goes away by itself.</summary>
        internal void Toast(string text)
        {
            EndToast();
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
            // The page counter has the same spot under an open document, so a message goes above it.
            if (Viewer?.CounterPill is { IsEffectivelyVisible: true } pill && pill.TranslatePoint(default, _root) is { } top)
                toast.Margin = new(24, 0, 24, Math.Max(toast.Margin.Bottom, _root.Bounds.Height - top.Y + 8));
            _toast = toast;
            AutomationProperties.SetLiveSetting(_toast, AutomationLiveSetting.Polite);
            AutomationProperties.SetName(_toast, text);
            _root.Children.Add(_toast);
            _toastEnds = new DispatcherTimer(TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0, 3, 9)), DispatcherPriority.Background, (_, _) => EndToast());
            _toastEnds.Start();
        }

        internal bool IsTelling => _toast != null;
        internal Control? ToastShown => _toast;

        /// <summary>Takes a message away before its time, for a page that it would cover.</summary>
        internal void EndToast()
        {
            _toastEnds?.Stop();
            if (_toast != null) _root.Children.Remove(_toast);
            _toast = null;
        }

        // ---- Keys of a real keyboard ----

        // From the window, because nothing in the app may have the focus.
        private void KeyPressed(object? sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            if (e.Key == Key.Escape) { e.Handled = Back(); return; }
            if (e.Key == Key.O && e.KeyModifiers == KeyModifiers.Control) { Open(); e.Handled = true; return; }
            if (_layers.Count == 0 && Viewer?.Key(e) == true) e.Handled = true;
        }
    }
}
