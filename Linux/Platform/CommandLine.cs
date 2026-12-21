// The command line is Features/Cli. Here are the parts that differ on Linux: the commands that are not in yet, and the pages a
// print command sends, which become a PDF for CUPS.
using System.Printing;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Features
{
    internal static partial class CliRunner
    {
        private const string NoDefaultPrinter = "No default printer is set. Name one with --printer.";

        /// <summary>Why a command cannot run here, or null when it can.</summary>
        private static string? NotHereYet(string command) => command.TrimStart('-', '/').ToLowerInvariant() switch
        {
            _ => null,
        };

        /// <summary>A scanner's line in scan --list, with the choices --source, --mode and --resolution take for it, which a
        /// TWAIN scanner's own settings window gives on Windows.</summary>
        private static void ListScanner(NTwain.DataSource scanner, TextWriter con)
        {
            con.WriteLine("  " + scanner.Name);
            var can = Options(scanner);
            foreach (var (name, option) in new[] { ("source", can.Source), ("mode", can.Mode), ("resolution", can.Resolution) })
                if (option is not null) con.WriteLine($"    --{name} {string.Join('|', option.Choices)}");
        }

        /// <summary>What the scanner can be set to. Its reading continues on this thread, so it runs on the pool's.</summary>
        private static NTwain.Data.ScanOptions Options(NTwain.DataSource scanner) => Task.Run(scanner.Options).GetAwaiter().GetResult();

        /// <summary>Takes --source, --mode and --resolution for this scan, each one the scanner offers, and the window's last
        /// choices for the rest. Null when the scan can go ahead, else the exit code.</summary>
        private static int? ScanChoices(NTwain.DataSource scanner, Dictionary<string, string> options, TextWriter con)
        {
            TwainScan.ForThisScan = null;
            if (!options.ContainsKey("--source") && !options.ContainsKey("--mode") && !options.ContainsKey("--resolution")) return null;
            var can = Options(scanner);
            var (source, mode, resolution) = TwainScan.Chosen(scanner, can);
            string? Take(string name, NTwain.Data.ScanOption? option, string? current, out bool refused)
            {
                refused = false;
                if (!options.TryGetValue("--" + name, out string? wanted)) return current;
                string? match = option?.Choices.FirstOrDefault(choice => string.Equals(choice, wanted.Trim(), StringComparison.OrdinalIgnoreCase));
                if (match is not null) return match;
                con.WriteLine(option is null ? $"{scanner.Name} has no --{name} setting."
                    : $"--{name} must be one of: {string.Join(", ", option.Choices)}.");
                refused = true;
                return null;
            }
            source = Take("source", can.Source, source, out bool badSource);
            mode = Take("mode", can.Mode, mode, out bool badMode);
            resolution = Take("resolution", can.Resolution, resolution, out bool badResolution);
            if (badSource || badMode || badResolution) return 2;
            TwainScan.ForThisScan = (source, mode, resolution);
            return null;
        }

        /// <summary>The help without the commands that cannot run here. A command's lines run up to the next command's.</summary>
        private static string HelpHere(string help)
        {
            const string Start = "  killerpdf ";
            var kept = new List<string>();
            bool skipping = false;
            foreach (string line in help.Split(Environment.NewLine))
            {
                if (line.StartsWith(Start, StringComparison.Ordinal)) skipping = NotHereYet(line[Start.Length..].Split(' ')[0]) is not null;
                else if (!line.StartsWith("     ", StringComparison.Ordinal)) skipping = false;
                if (!skipping) kept.Add(line);
            }
            return string.Join(Environment.NewLine, kept);
        }
    }
}

namespace KillerPDF.Services
{
    internal static class FolderFiles
    {
        /// <summary>Every file under a folder whose name matches in any case, by name, as Windows gives them.</summary>
        internal static string[] All(string folder, string pattern)
        {
            string[] files = Directory.GetFiles(folder, pattern, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = 0, MatchCasing = MatchCasing.CaseInsensitive });
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            return files;
        }
    }

    internal static partial class ShellPrintFailure
    {
        /// <summary>The file manager's Print entry asks for this (--shell): it has no terminal, so the reason is a notification too.</summary>
        internal static void Show(string? path, string reason) => DesktopNotice.Fail(reason.Trim());
    }

    /// <summary>The pages of a print command. Each is packed as it is added, so only one page's pixels are in memory at a time.</summary>
    internal sealed class PrintRasterDocument(int copies) : IDisposable
    {
        private readonly List<(PdfImage Picture, int Width, int Height)> _pages = [];
        internal void Add(BitmapSource page)
        {
            int width = page.PixelWidth, height = page.PixelHeight;
            _pages.Add((PrintPreviewWindow.Encode(page, gray: false), width, height));
        }
        internal bool Landscape => _pages.Count(page => page.Width > page.Height) * 2 > _pages.Count;
        internal Size PageSize { get; set; }
        internal bool TwoSided { get; set; }
        public void Dispose() => _pages.Clear();

        private byte[] Build()
        {
            const double PointsPerDip = 72.0 / 96;
            double sheetWidth = PageSize.Width * PointsPerDip, sheetHeight = PageSize.Height * PointsPerDip;
            var sheets = _pages.ConvertAll(page =>
            {
                // Every page fits its sheet, turning when its orientation differs from the sheet's.
                var place = PrintPagePlacement.Place(page.Width, page.Height, sheetWidth, sheetHeight, PrintPagePlacement.FitToPage, 100, autoRotate: true);
                double left = (sheetWidth - place.Width) / 2, bottom = (sheetHeight - place.Height) / 2;
                var content = new PdfContentStreamBuilder();
                if (!place.Rotated) return content.DrawImage(page.Picture, left, bottom, place.Width, place.Height);
                // A quarter turn counterclockwise, as PrintPagePlacement.Turn gives a picture.
                return content.SaveState().Transform(0, 1, -1, 0, left + place.Width, bottom).DrawImage(page.Picture, 0, 0, place.Height, place.Width).RestoreState();
            });
            var job = new PdfDocumentBuilder();
            for (int copy = 0; copy < copies; copy++)
            {
                foreach (var sheet in sheets) job.AddPage(sheetWidth, sheetHeight, sheet);
                // A two-sided copy that ends on a front gets a blank back, so the next one starts on a fresh sheet.
                if (TwoSided && sheets.Count % 2 == 1 && copy < copies - 1) job.AddBlankPage(sheetWidth, sheetHeight);
            }
            return job.Build();
        }

        /// <summary>Sends the pages to a printer. It returns once CUPS has its own copy.</summary>
        internal sealed class Writer(PrintQueue queue)
        {
            internal void Write(PrintRasterDocument document, PrintTicket ticket)
            {
                string file = App.MakeTempFile("printjob");
                try
                {
                    File.WriteAllBytes(file, document.Build());
                    Task.Run(() => Cups.Print(queue.FullName, ticket, file, CancellationToken.None)).GetAwaiter().GetResult();
                }
                finally { try { File.Delete(file); } catch (IOException) { } }
            }
        }
    }
}
