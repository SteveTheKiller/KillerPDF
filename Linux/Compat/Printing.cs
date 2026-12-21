// The part of System.Printing the print window uses, answered by CUPS through its own commands: lpstat lists the printers,
// lpoptions says what one can do, and lp takes the job. A system without CUPS simply has no printers.
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Printing;

public enum Duplexing { OneSided, TwoSidedLongEdge, TwoSidedShortEdge, Unknown }
public enum OutputColor { Color, Grayscale, Monochrome, Unknown }
public enum PageOrientation { Portrait, Landscape, ReverseLandscape, Unknown }
public enum EnumeratedPrintQueueTypes { Local, Connections }

/// <summary>A paper tray, by the name the printer gives it.</summary>
public readonly record struct InputBin(string Name)
{
    public static InputBin Unknown => default;
    public override string ToString() => Name ?? "";
}

/// <summary>A paper's name as Windows spells it, or nothing when its size says it all.</summary>
public sealed record PageMediaSizeName(string Name) { public override string ToString() => Name; }

/// <summary>A paper, its size in 1/96 inch, and the name CUPS knows it by.</summary>
public sealed partial record PageMediaSize(string Choice, PageMediaSizeName PageMediaSizeName, double? Width, double? Height)
{
    private static readonly Dictionary<string, (string Name, double Width, double Height)> Inches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Letter"] = ("NorthAmericaLetter", 8.5, 11), ["Legal"] = ("NorthAmericaLegal", 8.5, 14), ["Tabloid"] = ("NorthAmericaTabloid", 11, 17), ["Ledger"] = ("NorthAmericaLedger", 17, 11),
        ["Executive"] = ("NorthAmericaExecutive", 7.25, 10.5), ["Statement"] = ("NorthAmericaStatement", 5.5, 8.5), ["Env10"] = ("NorthAmericaNumber10Envelope", 4.125, 9.5),
        ["EnvMonarch"] = ("NorthAmericaMonarchEnvelope", 3.875, 7.5), ["4x6"] = ("NorthAmerica 4x6", 4, 6), ["5x7"] = ("NorthAmerica 5x7", 5, 7), ["8x10"] = ("NorthAmerica 8x10", 8, 10),
        ["AnsiA"] = ("NorthAmericaLetter", 8.5, 11), ["AnsiB"] = ("NorthAmericaTabloid", 11, 17), ["AnsiC"] = ("NorthAmericaCSheet", 17, 22), ["AnsiD"] = ("NorthAmericaDSheet", 22, 34), ["AnsiE"] = ("NorthAmericaESheet", 34, 44),
        ["ArchA"] = ("NorthAmericaArchitectureASheet", 9, 12), ["ArchB"] = ("NorthAmericaArchitectureBSheet", 12, 18), ["ArchC"] = ("NorthAmericaArchitectureCSheet", 18, 24), ["ArchD"] = ("NorthAmericaArchitectureDSheet", 24, 36), ["ArchE"] = ("NorthAmericaArchitectureESheet", 36, 48),
        ["SuperB"] = ("NorthAmericaSuperB", 13, 19),
    };
    private static readonly Dictionary<string, (string Name, double Width, double Height)> Millimeters = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A0"] = ("ISOA0", 841, 1189), ["A1"] = ("ISOA1", 594, 841), ["A2"] = ("ISOA2", 420, 594), ["A3"] = ("ISOA3", 297, 420), ["A4"] = ("ISOA4", 210, 297), ["A5"] = ("ISOA5", 148, 210), ["A6"] = ("ISOA6", 105, 148),
        ["B4"] = ("JISB4", 257, 364), ["B5"] = ("JISB5", 182, 257), ["B6"] = ("JISB6", 128, 182), ["ISOB4"] = ("ISOB4", 250, 353), ["ISOB5"] = ("ISOB5", 176, 250),
        ["EnvDL"] = ("ISODLEnvelope", 110, 220), ["EnvC5"] = ("ISOC5Envelope", 162, 229), ["EnvC6"] = ("ISOC6Envelope", 114, 162), ["Postcard"] = ("JapanHagakiPostcard", 100, 148),
        ["JISB0"] = ("JISB0", 1030, 1456), ["JISB1"] = ("JISB1", 728, 1030), ["JISB2"] = ("JISB2", 515, 728), ["JISB3"] = ("JISB3", 364, 515), ["JISB4"] = ("JISB4", 257, 364), ["JISB5"] = ("JISB5", 182, 257), ["JISB6"] = ("JISB6", 128, 182),
        ["ISOB0"] = ("ISOB0", 1000, 1414), ["ISOB1"] = ("ISOB1", 707, 1000), ["ISOB2"] = ("ISOB2", 500, 707), ["ISOB3"] = ("ISOB3", 353, 500), ["EnvISOB5"] = ("ISOB5Envelope", 176, 250),
        ["C0"] = ("ISOC0", 917, 1297), ["C1"] = ("ISOC1", 648, 917), ["C2"] = ("ISOC2", 458, 648), ["C3"] = ("ISOC3", 324, 458), ["C4"] = ("ISOC4", 229, 324), ["C5"] = ("ISOC5", 162, 229),
        ["RA0"] = ("ISORA0", 860, 1220), ["RA1"] = ("ISORA1", 610, 860), ["RA2"] = ("ISORA2", 430, 610), ["RA3"] = ("ISORA3", 305, 430), ["RA4"] = ("ISORA4", 215, 305),
        ["SRA0"] = ("ISOSRA0", 900, 1280), ["SRA1"] = ("ISOSRA1", 640, 900), ["SRA2"] = ("ISOSRA2", 450, 640), ["SRA3"] = ("ISOSRA3", 320, 450), ["SRA4"] = ("ISOSRA4", 225, 320),
    };

    /// <summary>The paper a printer's choice stands for, or null when its size cannot be told from its name.</summary>
    internal static PageMediaSize? From(string choice)
    {
        // "A4.Borderless" is A4 with its own name. "3.5x5.Borderless" has a dot of its own, so only the last one counts.
        int dot = choice.LastIndexOf('.');
        string kind = dot > 0 && choice[(dot + 1)..] is { Length: > 0 } last && last.All(char.IsLetter) ? " " + last : "", plain = kind.Length > 0 ? choice[..dot] : choice;
        if (Inches.TryGetValue(plain, out var inches)) return new(choice, new(inches.Name + kind), inches.Width * 96, inches.Height * 96);
        if (Millimeters.TryGetValue(plain, out var metric)) return new(choice, new(metric.Name + kind), metric.Width / 25.4 * 96, metric.Height / 25.4 * 96);
        if (Points().Match(plain) is { Success: true } points) return Sized(points, 96 / 72.0);
        if (Dimensions().Match(plain) is { Success: true } size) return Sized(size, size.Groups[3].Value switch { "mm" => 96 / 25.4, "cm" => 96 / 2.54, _ => 96 });
        return null;

        PageMediaSize? Sized(Match match, double unit)
        {
            double width = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * unit, height = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * unit;
            if (width <= 0 || height <= 0) return null;
            // A size that is a paper we know gets its name: w288h432 is 4x6, and iso_a5_148x210mm is A5. Any other size in
            // inches is called by them.
            string? name = Inches.Values.FirstOrDefault(p => Same(p.Width * 96, width) && Same(p.Height * 96, height)).Name
                ?? Millimeters.Values.FirstOrDefault(p => Same(p.Width / 25.4 * 96, width) && Same(p.Height / 25.4 * 96, height)).Name
                ?? (unit == 96 ? "NorthAmerica " + match.Groups[1].Value + "x" + match.Groups[2].Value : null);
            return new(choice, new(name == null ? kind.Trim() : name + kind), width, height);
        }
    }
    private static bool Same(double a, double b) => Math.Abs(a - b) < 2;   // half a millimeter
    /// <summary>The same sheet under another of the printer's names for it.</summary>
    internal bool Matches(PageMediaSize other) => PageMediaSizeName == other.PageMediaSizeName && Same(Width!.Value, other.Width!.Value) && Same(Height!.Value, other.Height!.Value);
    /// <summary>w288h432, in points.</summary>
    [GeneratedRegex(@"^w(\d{1,6})h(\d{1,6})$")] private static partial Regex Points();
    /// <summary>4x6, 100x150mm, and the standard's own iso_a4_210x297mm.</summary>
    [GeneratedRegex(@"(?:^|_)(\d{1,6}(?:\.\d{1,6})?)x(\d{1,6}(?:\.\d{1,6})?)(mm|cm|in)?$")] private static partial Regex Dimensions();
}

/// <summary>What one job asks of the printer.</summary>
public sealed class PrintTicket
{
    public PageMediaSize? PageMediaSize { get; set; }
    public InputBin? InputBin { get; set; }
    public Duplexing? Duplexing { get; set; }
    public OutputColor? OutputColor { get; set; }
    /// <summary>The sheets are in the printer's own colors already.</summary>
    internal bool PrinterColors { get; set; }
    /// <summary>The sheets carry their own copies and orientation, so a command's ticket only holds these.</summary>
    public int? CopyCount { get; set; }
    public PageOrientation? PageOrientation { get; set; }
    /// <summary>The printer's own options chosen in its properties, such as stapling or quality, by the names CUPS knows them by.</summary>
    internal Dictionary<string, string> PrinterOptions { get; private set; } = [];
    public PrintTicket Clone()
    {
        var copy = (PrintTicket)MemberwiseClone();
        copy.PrinterOptions = new(PrinterOptions);
        return copy;
    }
}

/// <summary>One of the printer's own options, its choices, and the one it uses when a job names none.</summary>
internal sealed record PrinterOption(string Key, string Label, string[] Choices, string Default)
{
    /// <summary>What the driver calls each choice ("300 DPI" for 300dpi). A choice without one shows its keyword.</summary>
    internal IReadOnlyDictionary<string, string> ChoiceLabels { get; init; } = new Dictionary<string, string>();
    internal string Show(string choice) => ChoiceLabels.TryGetValue(choice, out var label) && label.Length > 0 ? label : choice;
}

public sealed class PrintCapabilities
{
    public List<PageMediaSize> PageMediaSizeCapability { get; } = [];
    public List<InputBin> InputBinCapability { get; } = [];
    public List<Duplexing> DuplexingCapability { get; } = [Duplexing.OneSided];
    /// <summary>The paper the printer uses when a job names none.</summary>
    internal PageMediaSize? Paper { get; private set; }
    /// <summary>The sides the printer uses when a job names none.</summary>
    internal Duplexing? Sides { get; private set; }
    /// <summary>What the printer offers beyond what the print window has controls for: its properties.</summary>
    internal List<PrinterOption> Options { get; } = [];
    /// <summary>The options the window sets itself: paper, tray, sides and color.</summary>
    private static readonly HashSet<string> WindowsOwn = new(StringComparer.Ordinal) { "PageSize", "PageRegion", "InputSlot", "Duplex", "ColorModel" };

    /// <summary>Reads the lines of lpoptions -l: "PageSize/Media Size: Letter *A4 Legal", the star on the one in use.</summary>
    internal static PrintCapabilities Read(string text, string? ppd = null)
    {
        var made = new PrintCapabilities();
        var labels = ChoiceLabels(ppd);
        foreach (string line in text.Split('\n'))
        {
            int slash = line.IndexOf('/'), colon = line.IndexOf(": ", StringComparison.Ordinal);
            if (slash <= 0 || colon < slash) continue;
            string[] choices = line[(colon + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string key = line[..slash].Trim();
            if (!WindowsOwn.Contains(key) && !KillerPDF.PrinterSides.IsSides(key) && choices.Length > 1 && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
                made.Options.Add(new(key, line[(slash + 1)..colon].Trim(), [.. choices.Select(c => c.TrimStart('*'))],
                    choices.FirstOrDefault(c => c[0] == '*')?.TrimStart('*') ?? choices[0]) { ChoiceLabels = labels.GetValueOrDefault(key) ?? new() });
            switch (key)
            {
                case "PageSize":
                    // A plain paper comes before its borderless twin, so a document of that size gets the plain one.
                    foreach (string choice in choices.OrderBy(c => c.Contains('.')))
                    {
                        if (PageMediaSize.From(choice.TrimStart('*')) is not { } paper) continue;
                        if (made.PageMediaSizeCapability.Find(paper.Matches) is { } listed) paper = listed;
                        else made.PageMediaSizeCapability.Add(paper);
                        if (choice[0] == '*') made.Paper = paper;
                    }
                    break;
                case "InputSlot":
                    made.InputBinCapability.AddRange(choices.Select(c => new InputBin(c.TrimStart('*'))));
                    break;
            }
            // Two-sided under any name CUPS maps a job's sides to; lp's -o sides=... reaches the printer through it.
            if (KillerPDF.PrinterSides.Read(key, choices) is { TwoSided: true } sides && made.DuplexingCapability.Count == 1)
            {
                made.DuplexingCapability.AddRange([Duplexing.TwoSidedLongEdge, Duplexing.TwoSidedShortEdge]);
                made.Sides = sides.InUse switch { KillerPDF.PrinterSide.Long => Duplexing.TwoSidedLongEdge, KillerPDF.PrinterSide.Short => Duplexing.TwoSidedShortEdge, _ => null };
            }
        }
        return made;
    }

    /// <summary>Reads a PPD's choice lines, "*Resolution 300dpi/300 DPI: ...", into option, then choice, then its label.
    /// Translated lines ("*de.Resolution ...") and the option's own heading ("*OpenUI") are not choices.</summary>
    internal static Dictionary<string, Dictionary<string, string>> ChoiceLabels(string? ppd)
    {
        var made = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (string raw in (ppd ?? "").Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            int space = line.IndexOf(' '), slash = line.IndexOf('/'), colon = line.IndexOf(':');
            if (line.Length < 2 || line[0] != '*' || line[1] is '%' or '?' || space < 2 || slash < space || colon < slash) continue;
            string key = line[1..space];
            if (key.Contains('.') || key is "OpenUI" or "CloseUI" or "OrderDependency" or "UIConstraints" or "NonUIConstraints") continue;
            string choice = line[(space + 1)..slash].Trim(), label = line[(slash + 1)..colon].Trim();
            if (choice.Length == 0 || label.Length == 0) continue;
            if (!made.TryGetValue(key, out var choices)) made[key] = choices = new(StringComparer.Ordinal);
            choices.TryAdd(choice, label);
        }
        return made;
    }
}

public sealed class PrintQueue(string name)
{
    private readonly Lazy<PrintCapabilities> _capabilities = new(() => PrintCapabilities.Read(Cups.Ask("lpoptions", ["-p", name, "-l"]) ?? "", Cups.Ppd(name)));
    public string FullName => name;
    /// <summary>Asked once and kept. A network printer can take a moment to answer.</summary>
    public PrintCapabilities GetPrintCapabilities() => _capabilities.Value;
    internal static KillerPDF.Services.PrintRasterDocument.Writer CreateXpsDocumentWriter(PrintQueue queue) => new(queue);
}

public sealed class LocalPrintServer : IDisposable
{
    private static Task<(List<PrintQueue> All, PrintQueue? Default)>? _known;

    /// <summary>Starts asking for the printers, so the answer is there by the time the window needs it.</summary>
    internal static void Warm() => _known = Task.Run(() =>
    {
        // Every printer, the ones found on the network too. An older lpstat has no -e and names each one at the start of a line.
        string? names = Cups.Ask("lpstat", ["-e"]);
        if (string.IsNullOrWhiteSpace(names)) names = Cups.Ask("lpstat", ["-a"]);
        List<PrintQueue> all = [.. (names ?? "").Split('\n').Select(line => line.Split(' ', 2)[0].Trim()).Where(n => n.Length > 0).Distinct().Select(n => new PrintQueue(n))];
        string said = all.Count == 0 ? "" : Cups.Ask("lpstat", ["-d"]) ?? "";
        int colon = said.IndexOf(':');
        string chosen = colon < 0 ? "" : said[(colon + 1)..].Trim();
        var first = all.FirstOrDefault(q => q.FullName == chosen);
        // The one the window opens on is asked about here as well.
        string? kept = KillerPDF.App.GetSetting("PrintPrinter");
        (all.FirstOrDefault(q => q.FullName == kept) ?? first ?? all.FirstOrDefault())?.GetPrintCapabilities();
        return (all, first);
    });
    /// <summary>Waits for the first answer with the app still running. CUPS can take several seconds for a printer that is off.</summary>
    internal static async Task Ready()
    {
        if (_known == null) Warm();
        if (_last == null) await Task.WhenAny(_known!);
    }
    private static (List<PrintQueue> All, PrintQueue? Default)? _last;
    // Only the first print of a run waits for CUPS. After that the window opens on the last answer while a fresh one is asked for.
    private static (List<PrintQueue> All, PrintQueue? Default) Known
    {
        get
        {
            if (_known == null) Warm();
            if (_known!.IsCompleted || _last == null) _last = _known.GetAwaiter().GetResult();
            return _last.Value;
        }
    }
    public IEnumerable<PrintQueue> GetPrintQueues(EnumeratedPrintQueueTypes[] _) => Known.All;
    public static PrintQueue? GetDefaultPrintQueue() => Known.Default;
    public void Dispose() => Warm();   // asked again in the background, ready for the next time
}

/// <summary>The sheet a printer puts out: the paper a job asks for, or the one the printer has in.</summary>
public sealed class PrintDialog
{
    public PrintQueue? PrintQueue { get; set; }
    public PrintTicket PrintTicket { get => field ??= new() { PageMediaSize = PrintQueue?.GetPrintCapabilities().Paper, Duplexing = PrintQueue?.GetPrintCapabilities().Sides }; set; }
    public double PrintableAreaWidth => PrintTicket.PageMediaSize?.Width ?? 0;
    public double PrintableAreaHeight => PrintTicket.PageMediaSize?.Height ?? 0;
}

/// <summary>Runs the CUPS commands. Each argument goes over as it is, with no shell in between.</summary>
internal static class Cups
{
    /// <summary>The print window's "no printer" message, or what to install when the CUPS commands themselves are missing.</summary>
    internal static string NoPrinter(string none) =>
        new[] { "lp", "lpstat" }.All(program => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(folder => folder.Length > 0 && File.Exists(Path.Combine(folder, program))))
            ? none : KillerPDF.LinuxText.NeedsPackage("CUPS (lp, lpstat)", "cups-client", "cups-client", "cups");

    private static ProcessStartInfo Command(string program, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }

    /// <summary>What a command prints, or null when it is not there, fails, or takes longer than five seconds.</summary>
    internal static string? Ask(string program, string[] arguments)
    {
        var start = Command(program, arguments);
        start.Environment["LC_ALL"] = "C.UTF-8";   // its words are read here
        start.Environment.Remove("LANGUAGE");
        try
        {
            using var running = Process.Start(start)!;
            var said = running.StandardOutput.ReadToEndAsync();
            _ = running.StandardError.ReadToEndAsync();
            if (!running.WaitForExit(5000)) { running.Kill(); return null; }
            return running.ExitCode == 0 ? said.GetAwaiter().GetResult() : null;
        }
        catch (Win32Exception) { return null; }
    }

    /// <summary>The printer's PPD, which names each choice for people. CUPS serves it to anyone who may print, while the file under
    /// /etc/cups is root's. Null when there is none (a driverless printer) or the server does not answer in two seconds.</summary>
    internal static string? Ppd(string printer)
    {
        string server = Environment.GetEnvironmentVariable("CUPS_SERVER") is { Length: > 0 } named && named[0] != '/' ? named : "localhost:631";
        if (!server.Contains(':')) server += ":631";
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            byte[] bytes = http.GetByteArrayAsync($"http://{server}/printers/{Uri.EscapeDataString(printer)}.ppd").GetAwaiter().GetResult();
            // Most PPDs are Latin-1 (their *LanguageEncoding); a newer one may be UTF-8.
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
        }
        // A CUPS_SERVER that makes no address (UriFormatException) is no server either.
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException) { return null; }
    }

    /// <summary>The job as lp takes it. The sheets are already the size of the paper, so nothing may scale them.</summary>
    internal static List<string> Job(string printer, PrintTicket ticket, string file)
    {
        List<string> job = ["-d", printer, "-t", "KillerPDF"];
        void Option(string name, string value) => job.AddRange(["-o", name + "=" + value]);
        if (ticket.PageMediaSize is { } paper) Option("media", paper.Choice);
        if (ticket.InputBin is { } tray) Option("InputSlot", tray.Name);
        // What the job does not say is left to the printer's own settings.
        if (ticket.Duplexing is { } sides) Option("sides", sides switch { Duplexing.TwoSidedLongEdge => "two-sided-long-edge", Duplexing.TwoSidedShortEdge => "two-sided-short-edge", _ => "one-sided" });
        if (ticket.OutputColor is { } color) Option("print-color-mode", color == OutputColor.Grayscale ? "monochrome" : "color");
        // Made for printing calibration charts: CUPS leaves its own color correction off. A printer may still do one, which the window says.
        if (ticket.PrinterColors) Option("cm-calibration", "true");
        foreach (var (name, value) in ticket.PrinterOptions) Option(name, value);
        Option("print-scaling", "none");
        job.AddRange(["--", file]);
        return job;
    }

    /// <summary>Hands a PDF to the printer. It returns once CUPS has its own copy.</summary>
    internal static async Task Print(string printer, PrintTicket ticket, string file, CancellationToken cancel)
    {
        using var running = Process.Start(Command("lp", Job(printer, ticket, file)))!;
        var said = running.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var wrong = running.StandardError.ReadToEndAsync(CancellationToken.None);
        try { await running.WaitForExitAsync(cancel); }
        catch (OperationCanceledException) { running.Kill(); throw; }
        await said;
        if (running.ExitCode != 0) throw new IOException((await wrong).Trim() is { Length: > 0 } reason ? reason : "lp " + running.ExitCode);
    }
}
