// Scan to PDF is Shell/ScanToPdf.cs and Controls/ScanDialog.cs. Scanners here answer to SANE, through its own scanimage command. It has
// no settings window, so the dialog offers what the scanner says it can do.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using KillerPDF.Services;
using NTwain;
using NTwain.Data;

namespace NTwain
{
    /// <summary>A scanner SANE lists, under the name the shared code knows one by.</summary>
    internal sealed record DataSource(string Name, string Device, bool SheetFed)
    {
        private Task<ScanOptions>? _options;
        /// <summary>What it can be set to. Asked for once, as a scanner on the network takes a while to say.</summary>
        internal Task<ScanOptions> Options() => _options ??= TwainScan.ReadOptions(Device);
    }
}

namespace NTwain.Data
{
    internal sealed record ScanOption(IReadOnlyList<string> Choices, string Current);
    internal sealed record ScanOptions(ScanOption? Source, ScanOption? Mode, ScanOption? Resolution)
    {
        /// <summary>All scanimage -A said, which ScanChoices reads page size, brightness and contrast from.</summary>
        internal string Said { get; init; } = "";
    }
}

namespace KillerPDF.Services
{
    internal sealed partial class TwainScan
    {
        private const string Program = "scanimage";
        internal static bool ManagerInstalled => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':')
            .Any(folder => folder.Length > 0 && File.Exists(Path.Combine(folder, Program)));
        internal static string Missing => LinuxText.NeedsPackage("SANE (scanimage)", "sane-utils", "sane-backends", "sane");
        /// <summary>One scan at a time: its list of scanners can take seconds, with the window still answering.</summary>
        internal static bool Busy { get; private set; }
        /// <summary>A page came in, and how many there are now. Called from the program's own thread.</summary>
        internal Action<int>? PageScanned { get; set; }

        internal static TwainScan Open(IntPtr _) { Busy = true; return new(); }
        public void Dispose() => Busy = false;

        internal IReadOnlyList<DataSource> Sources => Task.Run(FindAsync).GetAwaiter().GetResult();
        internal async Task<IReadOnlyList<DataSource>> FindAsync()
        {
            string said = (await Ask("-f", "%d\t%v\t%m\t%t%n")).Said;
            var found = said.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t')).Where(part => part.Length == 4)
                .Select(part => (Name: $"{part[1]} {part[2]}".Replace('_', ' ').Trim(), Device: part[0], SheetFed: part[3].Contains("sheetfed", StringComparison.OrdinalIgnoreCase))).ToList();
            // Two of one model are told apart by where they are plugged in.
            return [.. found.Select(one => new DataSource(found.Count(other => other.Name == one.Name) > 1 ? $"{one.Name} ({one.Device})" : one.Name, one.Device, one.SheetFed))];
        }

        internal static async Task<ScanOptions> ReadOptions(string device)
        {
            string said = (await Ask("-d", device, "-A")).Said;
            ScanOption? Read(string name)
            {
                // "    --source Flatbed|ADF [Flatbed]", "    --resolution 75..1200dpi (in steps of 1) [75]", and [inactive] for one it has no use for.
                var line = Regex.Match(said, $@"^\s+--{name} (.+?)(?: \(in steps of [^)]*\))? \[(.*)\]\s*$", RegexOptions.Multiline);
                if (!line.Success || line.Groups[2].Value == "inactive") return null;
                string[] choices = [.. line.Groups[1].Value.Split('|').Where(one => one != "auto")];
                return choices.Length == 0 ? null : new(choices, line.Groups[2].Value);
            }
            ScanOption? resolution = Read("resolution");
            if (resolution is not null)
            {
                static double? Number(string text) => Regex.Match(text, @"^[\d.]+") is { Success: true } digits
                    && double.TryParse(digits.Value.TrimEnd('.'), System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : null;
                string[] ends = resolution.Choices[0].Split("..");
                int[] sizes = ends.Length == 2 && Number(ends[0]) is double least && Number(ends[1]) is double most
                    ? [.. new[] { 75, 100, 150, 200, 300, 400, 600, 1200 }.Where(size => size >= least && size <= most)]
                    : [.. resolution.Choices.Select(Number).Where(size => size >= 1).Select(size => (int)size!.Value).Distinct().Order()];
                // What a scanner starts at is often a 75 dpi preview, and 300 is what a document is scanned at.
                resolution = sizes.Length == 0 ? null : new([.. sizes.Select(size => size.ToString())], sizes.MinBy(size => Math.Abs(size - 300)).ToString());
            }
            return new(Read("source"), Read("mode"), resolution) { Said = said };
        }

        /// <summary>The page size, brightness and contrast last chosen for a scanner, where it still takes them.</summary>
        internal static (string? Size, int? Brightness, int? Contrast) Adjusted(DataSource scanner, ScanOptions options) =>
            ScanChoices.Restore(App.GetSetting("ScanAdjust:" + scanner.Name), options.Said);

        internal static void Adjust(DataSource scanner, string? size, int? brightness, int? contrast) =>
            App.SetSetting("ScanAdjust:" + scanner.Name, $"{size}\n{brightness}\n{contrast}");

        /// <summary>What was last chosen for a scanner, or what it starts at when that is not something it offers.</summary>
        internal static (string? Source, string? Mode, string? Resolution) Chosen(DataSource scanner, ScanOptions options)
        {
            string[] saved = (App.GetSetting("ScanOptions:" + scanner.Name) ?? "\n\n").Split('\n');
            string? Pick(ScanOption? option, int at) => option is null ? null : at < saved.Length && option.Choices.Contains(saved[at]) ? saved[at]
                : option.Choices.Contains(option.Current) ? option.Current : option.Choices[0];
            return (Pick(options.Source, 0), Pick(options.Mode, 1), Pick(options.Resolution, 2));
        }
        /// <summary>What the scan command was told to use, in place of the choices the window keeps. Not saved.</summary>
        internal static (string? Source, string? Mode, string? Resolution)? ForThisScan { get; set; }

        internal static void Choose(DataSource scanner, string? source, string? mode, string? resolution) =>
            App.SetSetting("ScanOptions:" + scanner.Name, $"{source}\n{mode}\n{resolution}");

        /// <summary>The command's scan. It waits for the result on its one thread, so the scan may not need that thread back.</summary>
        internal Task<TwainScanResult> ScanAsync(DataSource scanner, bool showSettings, string folder) => Task.Run(() => ScanAsync(scanner, folder, CancellationToken.None));

        /// <summary>Scans until a feeder is empty, or the one page on the glass. The pages that came in are kept whatever happens after them.</summary>
        internal async Task<TwainScanResult> ScanAsync(DataSource scanner, string folder, CancellationToken stop)
        {
            const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(folder); else Directory.CreateDirectory(folder, Mine);
            ScanOptions options = await scanner.Options();
            var (source, mode, resolution) = ForThisScan ?? Chosen(scanner, options);
            bool feeder = source is null ? scanner.SheetFed : Regex.IsMatch(source, "adf|feeder|duplex", RegexOptions.IgnoreCase);
            List<string> job = ["-d", scanner.Device];
            if (source is not null) job.Add("--source=" + source);
            if (mode is not null) job.Add("--mode=" + mode);
            if (resolution is not null) job.Add("--resolution=" + resolution);
            // The command line's scan leaves the area and levels to the scanner; the window's uses what was chosen there.
            if (ForThisScan is null) { var (size, brightness, contrast) = Adjusted(scanner, options); job.AddRange(ScanChoices.Arguments(size, brightness, contrast)); }
            // A page gets its name once it is whole, so one that was cut short is never picked up.
            job.AddRange(["--format=png", "--batch=" + Path.Combine(folder, "page%05d.png")]);
            if (!feeder) job.Add("--batch-count=1");

            var errors = new List<Exception>();
            int count = 0;
            string? other = null;
            void Hear(string line)
            {
                if (Regex.IsMatch(line, @"^Scanned page \d+\. \(scanner status = 5\)")) { count++; PageScanned?.Invoke(count); return; }
                if (!line.StartsWith(Program + ": ", StringComparison.Ordinal)) return;
                var said = Regex.Match(line, @"^scanimage: (sane_\w+|open of device .*? failed|setting of option .*? failed): (.+)$");
                if (!said.Success) { other = line[(Program.Length + 2)..]; return; }
                bool starting = count == 0 && said.Groups[1].Value != "sane_read";
                if (count > 0 && said.Groups[2].Value.Contains("out of documents", StringComparison.OrdinalIgnoreCase)) return;   // the feeder is empty, as it should be
                errors.Add(new ScannerStatusException(starting ? ScannerStatus.NotStarted : ScannerStatus.Reported, said.Groups[2].Value.Trim()));
            }
            int exit = 0;
            try { exit = (await Run(job, Hear, stop)).Exit; }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException) { errors.Add(error); }
            if (stop.IsCancellationRequested) errors.Clear();   // what it says about being stopped
            else if (exit != 0 && errors.Count == 0) errors.Add(new ScannerStatusException(ScannerStatus.NotStarted, other ?? exit.ToString()));

            var pages = new List<string>();
            foreach (string page in Directory.GetFiles(folder, "page*.png").Order(StringComparer.Ordinal))
            {
                try { pages.Add(await Task.Run(() => Keep(page, folder, pages.Count + 1), CancellationToken.None)); }
                catch (Exception error) when (error is IOException or NotSupportedException or InvalidOperationException or ArgumentException or UnauthorizedAccessException) { errors.Add(error); }
            }
            return new(pages, errors, stop.IsCancellationRequested);
        }

        // Gray and black-and-white pages compress best and stay exact as PNG; color pages are JPEG.
        private static string Keep(string page, string folder, int number)
        {
            string name = Path.Combine(folder, $"scan-{number:000}");
            byte[] head = new byte[26];
            using (var file = File.OpenRead(page)) file.ReadExactly(head);
            if ((head[25] & 2) == 0) { File.Move(page, name + ".png"); return name + ".png"; }   // the picture's kind, in a PNG's first block
            var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
            using (var file = File.OpenRead(page)) encoder.Frames.Add(BitmapFrame.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad));
            AtomicFileOutput.Write(name + ".jpg", encoder.Save);
            File.Delete(page);
            return name + ".jpg";
        }

        private static async Task<(string Said, int Exit)> Ask(params string[] arguments)
        {
            // A scanner that is switched off while it is being asked must not hold the window's list forever.
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { return await Run(arguments, _ => { }, patience.Token); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException) { return ("", -1); }
        }

        private static async Task<(string Said, int Exit)> Run(IReadOnlyList<string> arguments, Action<string> hear, CancellationToken stop)
        {
            var start = new ProcessStartInfo(Program) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            start.Environment["LC_ALL"] = "C.UTF-8";   // its words are read here
            start.Environment.Remove("LANGUAGE");
            using var running = Process.Start(start)!;
            running.StandardInput.Close();   // a scanner that wants a password is refused, not waited on
            var said = running.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var heard = Task.Run(async () => { while (await running.StandardError.ReadLineAsync(CancellationToken.None) is { } line) hear(line); }, CancellationToken.None);
            try { await running.WaitForExitAsync(stop); }
            catch (OperationCanceledException)
            {
                // Asked to stop, it returns the scanner's light to the start. Killed, it leaves the scanner waiting.
                const int Interrupt = 2;
                _ = kill(running.Id, Interrupt);
                using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try { await running.WaitForExitAsync(patience.Token); }
                catch (OperationCanceledException) { running.Kill(); await running.WaitForExitAsync(CancellationToken.None); }
            }
            await heard;
            return (await said, running.ExitCode);
        }

        [DllImport("libc", SetLastError = true)]
        private static extern int kill(int process, int signal);
    }
}

namespace KillerPDF
{
    /// <summary>What the chosen scanner can be set to, in place of the Windows driver's own window.</summary>
    internal sealed class ScanSettings : StackPanel
    {
        private readonly IReadOnlyList<DataSource> _scanners;
        private readonly Func<int> _picked;
        private readonly Action<Control> _dress;
        private ComboBox? _source, _mode, _resolution, _size;
        private Slider? _brightness, _contrast;
        private DataSource? _shown;

        internal ScanSettings(IReadOnlyList<DataSource> scanners, ComboBox list, Action<Control> dress)
        {
            (_scanners, _picked, _dress) = (scanners, () => list.SelectedIndex, dress);
            list.SelectionChanged += (_, _) => Fill();
            Fill();
        }

        private async void Fill()
        {
            Children.Clear(); (_source, _mode, _resolution, _size, _brightness, _contrast, _shown) = (null, null, null, null, null, null, null);
            if (_picked() < 0) return;
            DataSource scanner = _scanners[_picked()];
            ScanOptions options = await scanner.Options();
            if (_picked() < 0 || _scanners[_picked()] != scanner || _shown == scanner) return;   // another one was picked meanwhile
            _shown = scanner;
            var chosen = TwainScan.Chosen(scanner, options);
            _source = Row("Str_CertCatalog_Source", options.Source, chosen.Source, name => name);   // in the scanner's own words
            _mode = Row("Str_Tf_ColorMode", options.Mode, chosen.Mode, ModeName);
            _resolution = Row("Str_ExportImg_Dpi", options.Resolution, chosen.Resolution, name => name);

            // In place of the driver window's area, brightness and contrast, which Windows shows.
            var adjusted = TwainScan.Adjusted(scanner, options);
            if (ScanChoices.Range(options.Said, "-x") is { } wide && ScanChoices.Range(options.Said, "-y") is { } tall
                && ScanChoices.PageSizes(wide.Most, tall.Most) is { Count: > 0 } sizes)
                _size = Row("Str_Print_Paper", new ScanOption(["", .. sizes], ""), adjusted.Size ?? "", SizeName);
            _brightness = Level("Str_Scan_Brightness", ScanChoices.Range(options.Said, "--brightness"), adjusted.Brightness);
            _contrast = Level("Str_Scan_Contrast", ScanChoices.Range(options.Said, "--contrast"), adjusted.Contrast);
        }

        private static string SizeName(string size) => size switch
        {
            "" => Loc("Str_Scan_FullArea"),
            "Letter" => Loc("Str_Paper_Letter"),
            "Legal" => Loc("Str_Paper_Legal"),
            _ => size,
        };

        private Slider? Level(string label, (double Least, double Most, double Current)? range, int? chosen)
        {
            if (range is not { } span || span.Most - span.Least < 1) return null;
            var value = new TextBlock { FontFamily = UiKit.MonoFont, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right };
            var row = new DockPanel();
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(UiKit.GroupLabel(Loc(label)));
            Children.Add(row);
            var slider = new Slider { Minimum = Math.Ceiling(span.Least), Maximum = Math.Floor(span.Most), SmallChange = 1, LargeChange = 10,
                IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 3, 0, 10) };
            slider.Value = chosen ?? Math.Round(Math.Clamp(span.Current, slider.Minimum, slider.Maximum));
            _dress(slider);
            value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            slider.ValueChanged += (_, _) => value.Text = $"{slider.Value:0}";
            value.Text = $"{slider.Value:0}";
            System.Windows.Automation.AutomationProperties.SetName(slider, Loc(label));
            Children.Add(slider);
            return slider;
        }

        private static string ModeName(string mode) => mode.ToLowerInvariant() switch
        {
            "color" or "24bit color" or "24 bit color" => Loc("Str_Print_Color"),
            "gray" or "grayscale" or "true gray" => Loc("Str_Tf_Grayscale"),
            "lineart" or "black & white" or "binary" => Loc("Str_Tf_BlackWhite"),
            _ => mode,
        };

        private ComboBox? Row(string label, ScanOption? option, string? chosen, Func<string, string> shown)
        {
            if (option is null) return null;
            Children.Add(UiKit.GroupLabel(Loc(label)));
            var box = new ComboBox { Margin = new Thickness(0, 3, 0, 10) };
            _dress(box);
            foreach (string choice in option.Choices) box.Items.Add(new ComboBoxItem { Content = shown(choice), Tag = choice });
            box.SelectedIndex = option.Choices.ToList().IndexOf(chosen!);
            System.Windows.Automation.AutomationProperties.SetName(box, Loc(label));
            Children.Add(box);
            return box;
        }

        /// <summary>Keeps the choices for this scanner, which the scan then reads.</summary>
        internal void Save()
        {
            static string? Of(ComboBox? box) => (box?.SelectedItem as ComboBoxItem)?.Tag as string;
            if (_shown is null) return;
            TwainScan.Choose(_shown, Of(_source), Of(_mode), Of(_resolution));
            static int? Set(Slider? slider) => slider is null ? null : (int)Math.Round(slider.Value);
            TwainScan.Adjust(_shown, Of(_size) is { Length: > 0 } size ? size : null, Set(_brightness), Set(_contrast));
        }

        private static string Loc(string key) => LocaleManager.Loc(key);
    }
}

namespace KillerPDF.Shell
{
    public sealed partial class MainWindow
    {
        /// <summary>The scanners there are, with the window still answering while SANE looks for them.</summary>
        private async Task<IReadOnlyList<DataSource>> FindScanners(TwainScan scan)
        {
            string before = StatusText.Text ?? "";
            Cursor = Cursors.AppStarting;
            try { return await scan.FindAsync(); }
            finally { Cursor = null; SetStatus(before); }
        }

        /// <summary>One scan, with its page count over the window. Escape stops it and keeps the pages that came in.</summary>
        private async Task<TwainScanResult> ScanPages(TwainScan scan, DataSource scanner, string folder)
        {
            var busy = ShowBusyOverlay(Loc("Str_Scan_Scanning"));
            var stop = BeginCancellableOp(Loc("Str_Scan_Title"));
            var cancel = UiKit.Make(Loc("Str_Btn_Cancel"), accent: false);
            (cancel.HorizontalAlignment, cancel.Margin) = (HorizontalAlignment.Center, new Thickness(0, 14, 0, 0));
            cancel.Click += (_, _) => { cancel.IsEnabled = false; _busyCts?.Cancel(); };
            ((Panel)busy.Child!).Children.Add(cancel);
            scan.PageScanned = count => Dispatcher.BeginInvoke(() =>
            {
                if (busy.Child is Panel panel && panel.Children.OfType<TextBlock>().FirstOrDefault() is { } text) text.Text = string.Format(Loc("Str_Scan_Done"), count);
            });
            try { return await scan.ScanAsync(scanner, folder, stop); }
            finally { HideBusyOverlay(busy); EndCancellableOp(stop); }
        }
    }
}
