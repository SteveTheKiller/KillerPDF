using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using Xunit;

// The settings are one set per process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace KillerPDF.Screens.Tests
{
    public sealed class TestApp : Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    internal sealed class TestHost : Host
    {
        private static readonly string Root = Path.Combine(Path.GetTempPath(), "killerpdf-screens-tests", Environment.ProcessId + "-" + Guid.NewGuid().ToString("N"));

        internal override string DataFolder { get; } = Directory.CreateDirectory(Path.Combine(Root, Guid.NewGuid().ToString("N"))).FullName;
        internal override string CacheFolder { get; } = Directory.CreateDirectory(Path.Combine(Root, "cache")).FullName;
        internal override string Version => "2.0.0";
        internal override CultureInfo Region => CultureInfo.GetCultureInfo("en-US");

        /// <summary>The installed app's file, and who signed it. Null is an app without either.</summary>
        internal string? Installed { get; set; }
        internal override string? AppFile => Installed;
        internal override (string Publisher, string Thumbprint)? Signature => SignedBy;
        internal (string Publisher, string Thumbprint)? SignedBy { get; set; }

        internal int Picks { get; private set; }
        internal List<string> Browsed { get; } = [];

        /// <summary>The links of a document that went to the system, and whether it has an app for them.</summary>
        internal List<string> Visited { get; } = [];
        internal bool CanVisit { get; set; } = true;
        internal Task<bool> Visit(Uri link) { Visited.Add(link.AbsoluteUri); return Task.FromResult(CanVisit); }

        internal List<Exception> Problems { get; } = [];
        internal override void Log(Exception problem) => Problems.Add(problem);

        /// <summary>What the system still counts as covered in full screen, and the camera in the top edge.</summary>
        internal Avalonia.Thickness? Edges { get; set; }
        internal Avalonia.Rect? Hole { get; set; }
        internal override Avalonia.Thickness? FullScreenEdges(double scale) => Edges;
        internal override Avalonia.Rect? CameraHole(double scale) => Hole;

        // Arial has Hebrew. Whatever Windows has, as Android lists its own.
        internal override IReadOnlyList<string> FontFiles { get; } =
            [.. new[] { "arial.ttf", "segoeui.ttf" }.Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), f)).Where(File.Exists)];

        /// <summary>What the next pick hands over. Null is a pick that was called off.</summary>
        internal Picked? Next { get; set; }

        /// <summary>The documents the system can open again, by their keys.</summary>
        internal Dictionary<string, byte[]> Kept { get; } = [];

        internal Task<Picked?> Pick() { Picks++; return Task.FromResult(Next); }

        /// <summary>Where the next Save As puts the copy. Null is one that was called off.</summary>
        internal Disk? SaveTo { get; set; }
        internal int SaveAsks { get; private set; }
        internal string? Suggested { get; private set; }

        internal Task<Picked?> PickSave(string name)
        {
            SaveAsks++;
            Suggested = name;
            if (SaveTo is { } disk) Kept[disk.Picked.Bookmark!] = disk.Bytes;
            return Task.FromResult(SaveTo?.Picked);
        }

        /// <summary>The folder the next folder pick hands over, by its name. Null is one that was called off.</summary>
        internal string? FolderName { get; set; } = "Downloads";

        /// <summary>The files written into folders, by name.</summary>
        internal Dictionary<string, Disk> InFolder { get; } = [];

        internal Task<Folder?> PickFolder() => Task.FromResult<Folder?>(FolderName is { } folder
            ? new Folder(folder, name =>
            {
                var disk = new Disk(name, [], name);
                InFolder[name] = disk;
                return disk.Picked.Write!();
            })
            : null);

        /// <summary>The system's printing, and what was handed to it.</summary>
        internal bool CanPrint { get; set; } = true;
        internal List<(string Name, byte[] Bytes)> Printed { get; } = [];
        internal override Action<string, byte[]>? Print => CanPrint ? (name, bytes) => Printed.Add((name, bytes)) : null;

        /// <summary>What the next certificate pick hands over.</summary>
        internal Picked? NextCertificate { get; set; }
        internal Task<Picked?> PickCertificate() => Task.FromResult(NextCertificate);

        /// <summary>The phone's own certificate store, and what it hands over when asked.</summary>
        internal bool HasKeyChain { get; set; } = true;
        internal SigningKey? Keyed { get; set; }
        internal override Func<Task<SigningKey?>>? KeyChain => HasKeyChain ? () => Task.FromResult(Keyed) : null;

        internal Task<Picked?> Bookmark(string key) =>
            Task.FromResult(Kept.TryGetValue(key, out var bytes) ? Fixtures.Hand(key, bytes, key) : null);

        /// <summary>Tesseract, which finds "Hello" near the top left of every page.</summary>
        internal bool CanRead { get; set; } = true;
        internal List<string> ReadIn { get; } = [];
        internal int PagesRead;
        internal int ReadersLeft;
        /// <summary>While set, reading waits for it, or for being called off.</summary>
        internal TaskCompletionSource? Hold { get; set; }
        internal override Func<string, string, IPageReader>? Reader => CanRead ? (folder, languages) =>
        {
            ReadIn.Add(languages);
            Interlocked.Increment(ref ReadersLeft);
            return new FakeReader(this);
        } : null;

        private sealed class FakeReader(TestHost host) : IPageReader
        {
            public PdfOcrResult Read(byte[] bgra, int width, int height, CancellationToken cancel)
            {
                host.Hold?.Task.Wait(cancel);
                cancel.ThrowIfCancellationRequested();
                Interlocked.Increment(ref host.PagesRead);
                return new PdfOcrResult("Hello", 0.9f, [new PdfOcrPixelWord("Hello", 0.9f, width / 10, height / 10, width * 4 / 10, height * 16 / 100)]);
            }

            public void Dispose() => Interlocked.Decrement(ref host.ReadersLeft);
        }

        /// <summary>A camera looking down at a sheet of paper, turned a little, on a dark table.</summary>
        internal ICamera? Lens { get; set; } = new FakeCamera();
        internal override ICamera? Camera => Lens;

        internal sealed class FakeCamera : ICamera
        {
            internal int Taken;
            public Task<bool> Allowed() => Task.FromResult(true);

            public Task Start(Action<Picture> seen)
            {
                seen(Paper(480, 640));
                return Task.CompletedTask;
            }

            public Task<Picture> Take()
            {
                Taken++;
                return Task.FromResult(Paper(900, 1200));
            }

            public void Stop() { }

            internal static Picture Paper(int width, int height)
            {
                Avalonia.Point[] sheet = [new(0.18 * width, 0.14 * height), new(0.84 * width, 0.19 * height), new(0.80 * width, 0.88 * height), new(0.12 * width, 0.82 * height)];
                var pixels = new byte[width * height * 4];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        bool paper = Inside(sheet, x, y);
                        // Lines of "text" across the paper.
                        bool ink = paper && y % (height / 24) < height / 96 && x % (width / 6) > width / 40;
                        byte b = ink ? (byte)40 : paper ? (byte)228 : (byte)52, g = ink ? (byte)40 : paper ? (byte)232 : (byte)44, r = ink ? (byte)40 : paper ? (byte)236 : (byte)38;
                        int at = (y * width + x) * 4;
                        (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (b, g, r, 255);
                    }
                return new(pixels, width, height);
            }

            private static bool Inside(Avalonia.Point[] q, double x, double y)
            {
                for (int i = 0; i < 4; i++)
                {
                    var a = q[i];
                    var b = q[(i + 1) % 4];
                    if ((b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X) < 0) return false;
                }
                return true;
            }
        }

        /// <summary>The web: what was downloaded, and how the next download goes.</summary>
        internal List<string> Downloaded { get; } = [];
        internal Exception? DownloadFails { get; set; }
        internal Task Download(string address, string into, Action<long, long?> progress, CancellationToken cancel)
        {
            Downloaded.Add(address);
            if (DownloadFails is { } problem) throw problem;
            progress(2_000_000, 4_000_000);
            File.WriteAllText(into, "model");
            return Task.CompletedTask;
        }
    }

    /// <summary>The whole app in a window that exists only in memory, the size of a phone, and a finger.</summary>
    internal sealed class Phone
    {
        private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

        internal TestHost Host { get; }
        internal AppView App { get; }
        internal Window Window { get; }

        private Phone(double width, double height, string? language)
        {
            Host = new TestHost();
            Settings.Use(Host.DataFolder);
            if (language != null) Settings.Set("Locale", language);
            AppView.Moves = false;
            App = new AppView(Host) { PickDocument = Host.Pick, PickSaveTarget = Host.PickSave, PickFolder = Host.PickFolder, PickCertificate = Host.PickCertificate, OpenBookmark = Host.Bookmark, Browse = Host.Browsed.Add, Visit = Host.Visit, Download = Host.Download };
            Window = new Window { Width = width, Height = height, Content = App };
            Window.Show();
            Settle();
        }

        internal static Task Run(Func<Phone, Task> test, double width = 360, double height = 720, string? language = null) =>
            Session.Dispatch(async () =>
            {
                var phone = new Phone(width, height, language);
                try
                {
                    await test(phone);
                    Assert.Empty(phone.App.Kit.W.Missing);
                    Assert.Empty(phone.Host.Problems);
                }
                finally { phone.Window.Close(); }
                return true;
            }, CancellationToken.None);

        internal static Task Run(Action<Phone> test, double width = 360, double height = 720, string? language = null) =>
            Run(phone => { test(phone); return Task.CompletedTask; }, width, height, language);

        internal void Settle()
        {
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        }

        /// <summary>Opens a document the way the Open button does, and waits until its pages in sight are drawn.</summary>
        internal async Task Open(Picked? picked)
        {
            Host.Next = picked;
            Settle();
            if (App.Viewer == null) Tap(App.Kit.W.Name("TT_Open")); else App.Open();
            await Done();
        }

        /// <summary>Waits until whatever was asked for is open and drawn.</summary>
        internal async Task Done()
        {
            // A card nobody answers would wait for ever.
            await App.Opening.WaitAsync(TimeSpan.FromSeconds(30));
            for (int round = 0; round < 6; round++)
            {
                Settle();
                if (App.Viewer is { } viewer) await viewer.Drawn;
                Settle();
            }
        }

        internal void Key(Avalonia.Input.Key key, Avalonia.Input.RawInputModifiers modifiers = Avalonia.Input.RawInputModifiers.None)
        {
            Window.KeyPress(key, modifiers, Avalonia.Input.PhysicalKey.None, null);
            Window.KeyRelease(key, modifiers, Avalonia.Input.PhysicalKey.None, null);
            Settle();
        }

        /// <summary>A picture of the screen, when KP_SCREENS_PNG_DIR says where to.</summary>
        internal void Picture(string name)
        {
            Settle();
            using var frame = Window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KP_SCREENS_PNG_DIR") is not { Length: > 0 } folder || frame == null) return;
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        internal IEnumerable<string> Texts() => App.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(t => t.Text!);
        internal bool Shows(string text) => Texts().Any(t => t.Contains(text, StringComparison.Ordinal));

        /// <summary>What a screen reader would find under this name, in front of everything else.</summary>
        internal Control? Named(string name) => App.GetVisualDescendants().OfType<Control>()
            .LastOrDefault(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);

        internal Control Find(string name) => Named(name) is Button or TextBox ? Named(name)!
            : throw new InvalidOperationException($"No button \"{name}\". On the screen: " + string.Join(" | ", Texts()));

        // The whole box through the transform, which right to left turns around.
        internal Rect Bounds(Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(Window)!.Value);

        internal void Tap(string name) => Tap(Find(name));

        /// <summary>Picks from a setting row: the row by its title, which a screen reader hears with its value, and
        /// then the choice in the list it opens, whose name also says when it is the one already chosen.</summary>
        internal void Choose(string title, string choice)
        {
            var row = App.GetVisualDescendants().OfType<Button>().LastOrDefault(b => b.IsEffectivelyVisible
                && AutomationProperties.GetName(b) is { } name && name.StartsWith(title + ", ", StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"No setting \"{title}\". On the screen: " + string.Join(" | ", Texts()));
            Tap(row);
            string chosen = choice + ", " + App.Kit.W["Phone_Chosen"];
            Tap(Named(chosen) is Button ? chosen : choice);
        }

        internal void Tap(Control target)
        {
            target.BringIntoView();
            Settle();
            var at = Bounds(target).Center;
            Window.TouchEnd(Window.TouchBegin(at), at);
            Settle();
        }

        /// <summary>A place on a page, as parts of its width and height from its top left corner.</summary>
        internal Point At(Control page, double x, double y)
        {
            var box = Bounds(page);
            return new(box.X + x * box.Width, box.Y + y * box.Height);
        }

        internal void TapAt(Point at)
        {
            Window.TouchEnd(Window.TouchBegin(at), at);
            Settle();
        }

        /// <summary>One finger down at the first place, along the others in small steps, and up at the last.</summary>
        internal void Drag(params Point[] path)
        {
            var finger = Window.TouchBegin(path[0]);
            Dispatcher.UIThread.RunJobs();
            for (int i = 1; i < path.Length; i++)
                for (int step = 1; step <= 8; step++)
                {
                    Window.TouchMove(finger, path[i - 1] + (path[i] - path[i - 1]) * (step / 8.0));
                    Dispatcher.UIThread.RunJobs();
                }
            Window.TouchEnd(finger, path[^1]);
            Settle();
        }
    }
}
