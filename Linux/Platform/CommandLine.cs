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
        private static string NoOcr => TesseractOcrFallback.NotPorted().Message;

        /// <summary>Why a command cannot run here, or null when it can.</summary>
        private static string? NotHereYet(string command) => command.TrimStart('-', '/').ToLowerInvariant() switch
        {
            "ocr" or "scan-to-text" => NoOcr,
            "scan" => "Scanning is not in the Linux version yet.",
            "verify" => "The Linux version has no installed payload to verify.",
            _ => null,
        };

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
                if (!skipping) kept.Add(line.Replace("ocr, scan-to-text, ", "").Replace(" (OCR reads scans)", ""));
            }
            return string.Join(Environment.NewLine, kept);
        }

        private static int CliOcr(List<string> pos, Dictionary<string, string> options, TextWriter con) { con.WriteLine(NoOcr); return 1; }
        private static int CliScanToText(List<string> pos, Dictionary<string, string> options, TextWriter con) => CliOcr(pos, options, con);
        private static int CliScan(List<string> pos, Dictionary<string, string> options, TextWriter con) { con.WriteLine(NotHereYet("scan")); return 1; }
        /// <summary>A macro's OCR step and a scanned page's orientation ask for this first.</summary>
        private static bool CliEnsureOcrLanguage(string lang, TextWriter con) { con.WriteLine(NoOcr); return false; }
        private static PdfMacroOperationResult CliMacroOcr(ReadOnlyMemory<byte> data, string language, TextWriter con, CancellationToken cancel) => throw TesseractOcrFallback.NotPorted();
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
        /// <summary>Only Explorer's print verb asks for a message window.</summary>
        internal static void Show(string? path, string reason) => Console.Error.WriteLine(reason.Trim());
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
        public void Dispose() => _pages.Clear();

        private byte[] Build(bool twoSided)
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
                if (twoSided && sheets.Count % 2 == 1 && copy < copies - 1) job.AddBlankPage(sheetWidth, sheetHeight);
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
                    File.WriteAllBytes(file, document.Build(ticket.Duplexing is Duplexing.TwoSidedLongEdge or Duplexing.TwoSidedShortEdge));
                    Task.Run(() => Cups.Print(queue.FullName, ticket, file, CancellationToken.None)).GetAwaiter().GetResult();
                }
                finally { try { File.Delete(file); } catch (IOException) { } }
            }
        }
    }
}
