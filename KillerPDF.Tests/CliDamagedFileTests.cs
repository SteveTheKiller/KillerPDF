using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// Every command against a PDF with every kind of object damaged. The strict open reads little beyond the trailer, so
/// a command that works on a healthy file can still stop halfway through one the viewer shows without complaint. Each
/// command must do for the damaged file what it does for the healthy one, and keep all of its text.
/// </summary>
public sealed class CliDamagedFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("killerpdf-cli-damaged-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    // A new command goes here, or in Exempt with the reason it cannot be run this way.
    // {in} is the file under test and {other} a healthy one. "plain:" uses a file with no form, tags, layer or attachment.
    private static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
    {
        ["merge"] = "out.pdf {in} {other}",
        ["extract-pages"] = "{in} 1 out.pdf",
        ["split"] = "{in} out",
        ["optimize"] = "{in} out.pdf",
        ["booklet"] = "{in} out.pdf",
        ["nup"] = "{in} out.pdf --grid 2x1",
        ["auto-bookmarks"] = "{in} out.pdf",
        ["accessibility"] = "{in}",
        ["pdfua"] = "{in}",
        ["number-pages"] = "{in} out.pdf",
        ["bates"] = "out {in}",
        ["attachments"] = "{in}",
        ["decrypt"] = "{in} out.pdf",
        ["to-image"] = "{in} out --dpi 40",
        ["thumbnail"] = "{in} out.png --size 32",
        ["flatten"] = "{in} out.pdf --dpi 40",
        ["rotate-pages"] = "{in} 1 90 out.pdf",
        ["delete-pages"] = "{in} 2 out.pdf",
        ["move-pages"] = "{in} 2 1 out.pdf",
        ["insert-blank"] = "{in} 1 out.pdf",
        ["duplicate-page"] = "{in} 1 out.pdf",
        ["document-info"] = "{in}",
        ["search-text"] = "{in} Kept",
        ["reverse-pages"] = "{in} out.pdf",
        ["fix-orientation"] = "{in} out.pdf",
        ["straighten"] = "{in} out.pdf",
        ["divide-spreads"] = "{in} out.pdf",
        ["rasterize-region"] = "{in} 1 10,10,60,60 out.pdf",
        ["print-production"] = "{in}",
        ["signatures"] = "{in}",
        ["layers"] = "{in}",
        ["portfolio"] = "{in}",
        ["comments"] = "{in}",
        ["navigation-audit"] = "{in}",
        ["compare-structure"] = "{in} {other}",
        ["measurements"] = "{in}",
        ["separations"] = "{in}",
        ["repair-links"] = "{in} out.pdf",
        ["toc"] = "plain:{in} out.pdf",
        ["page-labels"] = "{in} out.pdf 1:decimal",
        ["initial-view"] = "{in} out.pdf --zoom fit-page",
        ["set-layer"] = "{in} out.pdf Notes --visible off",
        ["add-attachment"] = "{in} out.pdf note.txt",
        ["edit-attachment"] = "{in} out.pdf a.txt --description changed",
        ["portfolio-view"] = "{in} out.pdf --view tile",
        ["redact"] = "plain:{in} out.pdf --text body",
        ["protect"] = "{in} out.pdf --owner-password test",
        ["export"] = "{in} out.txt",
        ["data-merge"] = "{in} data.csv out",
        ["replace-text"] = "{in} out.pdf alpha gamma",
        ["export-form-data"] = "{in} out.xfdf",
        ["import-form-data"] = "{in} data.xfdf out.pdf",
        ["recognize-fields"] = "{in} out.pdf",
        ["flatten-forms"] = "{in} out.pdf",
        ["macro"] = "{in} starter:sharing out.pdf",
        ["sign"] = "plain:{in} out.pdf --pfx key.pfx",
        ["set-metadata"] = "{in} out.pdf --title Changed",
        ["set-bookmarks"] = "{in} out.pdf bookmarks.json --replace",
        ["add-comment"] = "plain:{in} out.pdf --page 1 --text Hello",
        ["delete-comments"] = "plain:{in} out.pdf",
        ["crop"] = "{in} out.pdf --box 10,10,500,700"
    };

    private static readonly Dictionary<string, string> Exempt = new(StringComparer.Ordinal)
    {
        ["help"] = "reads no PDF",
        ["version"] = "reads no PDF",
        ["verify"] = "reads no PDF",
        ["scan"] = "needs a scanner",
        ["print"] = "would print on this computer",
        ["ocr"] = "needs a downloaded language model",
        ["scan-to-text"] = "needs a downloaded language model",
        ["convert-office"] = "reads no PDF",
        ["convert-book"] = "reads no PDF",
        ["xfa-to-acroform"] = "needs an XFA form; it opens its input the way flatten-forms does",
        ["preflight"] = "reports damage as a finding, which is its job"
    };

    public static TheoryData<string> CommandNames() => [.. Commands.Keys];

    [Fact]
    public void EveryCommandIsRunOnADamagedFileOrSaysWhyNot()
    {
        string source = File.ReadAllText(Path.Combine(RepositoryRoot(), "Features", "Cli", "CliRunner.cs"));
        string[] dispatched = [.. Regex.Matches(source, "case \"--([a-z-]+)\":").Select(match => match.Groups[1].Value)
            .Distinct().Order(StringComparer.Ordinal)];

        Assert.Equal(dispatched, Commands.Keys.Concat(Exempt.Keys).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CommandNames))]
    public void ACommandDoesForADamagedFileWhatItDoesForAHealthyOne(string command)
    {
        string template = Commands[command];
        bool plain = template.StartsWith("plain:", StringComparison.Ordinal);
        if (plain) template = template["plain:".Length..];

        Damage[] kinds = Enum.GetValues<Damage>();
        var runs = new (int Exit, int Kept, string Output)[kinds.Length];
        Parallel.For(0, kinds.Length, index => runs[index] = Run(command, template, plain, kinds[index]));

        (int exit, int kept, string output) = runs[(int)Damage.None];
        Assert.True(exit is 0 or 3, $"{command} fails on the healthy file with exit {exit}: {output}");
        var failures = new List<string>();
        foreach (Damage kind in kinds.Skip(1))
        {
            var run = runs[(int)kind];
            // A report may have more to say about a damaged file, which is exit 3.
            if (run.Exit is not (0 or 3)) failures.Add($"{kind}: exit {run.Exit}: {run.Output}");
            else if (run.Kept != kept) failures.Add($"{kind}: {run.Kept} pieces of text, and the healthy file gives {kept}");
        }
        Assert.True(failures.Count == 0, command + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void ADamagedSignedFileIsRefusedInsteadOfLosingItsSignature()
    {
        string input = Path.Combine(_folder, "signed.pdf"), output = Path.Combine(_folder, "turned.pdf");
        byte[] damaged = Pdf(true, Damage.RepeatedKey, signed: true);
        File.WriteAllBytes(input, damaged);

        (int exit, _) = Start(_folder, "--rotate-pages", input, "1", "90", output);

        Assert.Equal(1, exit);
        Assert.False(File.Exists(output));
        Assert.Equal(damaged, File.ReadAllBytes(input));
    }

    // A null value means the key is not there, so these are the plain file. The first is legal PDF. In the second the
    // annotation array holds a number no reader takes, which recovery reads as null.
    [Theory]
    [MemberData(nameof(CommandNames))]
    public void ACommandTakesAnEntrySetToNullAsAnEntryThatIsNotThere(string command)
    {
        string template = Commands[command];
        if (template.StartsWith("plain:", StringComparison.Ordinal)) template = template["plain:".Length..];
        byte[] without = Nulls("", "", "[]");
        (string Name, byte[] Source)[] files =
        [
            ("without", without),
            ("direct", Nulls(" /StructTreeRoot null /Names null /AcroForm null /OCProperties null"
                + " /Dests null /MarkInfo null /Metadata null /OpenAction null /PageLabels null /ViewerPreferences null", " /Annots null", "[]")),
            ("unreadable", Nulls("", " /Annots 11 0 R", "[<< /Type /Annot /Subtype /Text /Rect [1 0.00-88031497 9 9] >>]"))
        ];
        var runs = new (int Exit, int Kept, string Output)[files.Length];
        Parallel.For(0, files.Length, index => runs[index] = Run(command, template, files[index].Name, files[index].Source, without));

        bool refuses = ReadsAnnotations.Contains(command);
        if (refuses)
        {
            Assert.NotEqual(0, runs[2].Exit);
            Assert.Contains("could not be read|is not an array".Split('|'), runs[2].Output.Contains);
            Assert.False(File.Exists(Path.Combine(_folder, "unreadable", "out.pdf")));
        }
        string[] failures = [.. Enumerable.Range(1, refuses ? 1 : 2)
            .Where(index => Passes(runs[index].Exit) != Passes(runs[0].Exit) || runs[index].Kept != runs[0].Kept)
            .Select(index => $"{files[index].Name}: exit {runs[index].Exit}, {runs[index].Kept} pieces of text, {runs[index].Output}")];
        Assert.True(failures.Length == 0, $"{command}: exit {runs[0].Exit}, {runs[0].Kept} pieces of text without the entries"
            + Environment.NewLine + string.Join(Environment.NewLine, failures));

        static bool Passes(int exit) => exit is 0 or 3;
    }

    // These report or edit what is in a page's annotations. When the whole list cannot be read they say so and write
    // nothing, because an answer of "no comments", or a redaction that missed one, would be wrong.
    private static readonly HashSet<string> ReadsAnnotations = new(StringComparer.Ordinal)
    {
        "accessibility", "attachments", "comments", "delete-comments", "export", "export-form-data", "navigation-audit",
        "recognize-fields", "redact", "repair-links"
    };

    private static byte[] Nulls(string catalog, string page, string annotations)
    {
        string plain = Encoding.Latin1.GetString(Pdf(false, Damage.None));
        string[] objects = [.. Regex.Matches(plain, @"\d+ 0 obj\n(.*?)\nendobj\n", RegexOptions.Singleline).Select(match => match.Groups[1].Value)];
        objects[0] = objects[0][..^3] + catalog + " >>";
        objects[2] = objects[2].Replace(" /Annots [11 0 R]", page);
        objects[10] = annotations;
        // A header written on three lines, as the file this came from has, is one recovery does not search for.
        return Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Assemble(objects)).Replace("\n11 0 obj\n", "\n11\n0\nobj\n"));
    }

    private (int Exit, int Kept, string Output) Run(string command, string template, bool plain, Damage damage) =>
        Run(command, template, damage.ToString(), Pdf(!plain, damage), Pdf(!plain, Damage.None));

    private (int Exit, int Kept, string Output) Run(string command, string template, string name, byte[] source, byte[] other)
    {
        string folder = Path.Combine(_folder, name);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "in.pdf"), source);
        File.WriteAllBytes(Path.Combine(folder, "other.pdf"), other);
        File.WriteAllText(Path.Combine(folder, "note.txt"), "note");
        File.WriteAllText(Path.Combine(folder, "data.csv"), "name\nBob\n");
        File.WriteAllText(Path.Combine(folder, "data.xfdf"),
            "<?xml version=\"1.0\"?><xfdf xmlns=\"http://ns.adobe.com/xfdf/\"><fields><field name=\"name\"><value>Bob</value></field></fields></xfdf>");
        File.WriteAllText(Path.Combine(folder, "bookmarks.json"),
            "{\"schemaVersion\":1,\"bookmarks\":[{\"title\":\"One\",\"pageIndex\":0,\"children\":[]}]}");
        if (command == "sign") File.WriteAllBytes(Path.Combine(folder, "key.pfx"), Key());

        string[] arguments = [.. template.Split(' ')
            .Select(part => part.Replace("{in}", "in.pdf").Replace("{other}", "other.pdf"))];
        (int exit, string output) = Start(folder, ["--" + command, .. arguments]);

        int kept = 0;
        IEnumerable<string> written = Directory.Exists(Path.Combine(folder, "out"))
            ? Directory.EnumerateFiles(Path.Combine(folder, "out"), "*.pdf") : [];
        foreach (string path in written.Append(Path.Combine(folder, "out.pdf")).Where(File.Exists))
        {
            PdfDocument document = PdfDocument.OpenWithCompatibilityRecovery(File.ReadAllBytes(path), string.Empty);
            var pages = new PdfPageContentReader(document);
            for (int page = 0; page < pages.PageCount; page++)
                kept += Regex.Count(pages.Read(page).Text, "Kept");
        }
        string text = Path.Combine(folder, "out.txt");
        if (File.Exists(text)) kept += Regex.Count(File.ReadAllText(text), "Kept");
        return (exit, kept, output);
    }

    private static (int Exit, string Output) Start(string folder, params string[] arguments)
    {
        string exe = Environment.GetEnvironmentVariable("KILLERPDF_CLI_TEST_EXE")
            ?? Path.Combine(RepositoryRoot(), "bin", "Release", "net10.0-windows", "KillerPDF.exe");
        Assert.True(File.Exists(exe), "Build KillerPDF.csproj in Release first: " + exe);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The command did not finish.");
        }
        return (process.ExitCode, (output.Result + error.Result).Trim());
    }

    private static byte[] Key()
    {
        using RSA rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Damaged file test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return certificate.Export(X509ContentType.Pfx);
    }

    public enum Damage { None, RepeatedKey, KeyWithNoValue, StrayNumberAndWrongLength }

    // Two pages of text under a catalog, page tree, font, outline, /Info and comment, and with rich set a form field,
    // tags, an attachment and a layer. Damage goes into every one of those objects.
    internal static byte[] Pdf(bool rich, Damage damage, bool signed = false)
    {
        string Broken(string value = "1") => damage switch
        {
            Damage.RepeatedKey => $" /ZZ {value} /ZZ {value}",
            Damage.KeyWithNoValue => " /ZZ",
            Damage.StrayNumberAndWrongLength => $" 7 /ZZ {value}",
            _ => string.Empty
        };
        string d = Broken();
        const string Content = "BT /F1 24 Tf 72 700 Td (Kept heading alpha) Tj ET BT /F1 12 Tf 72 600 Td (Kept body text) Tj ET";
        int length = damage == Damage.StrayNumberAndWrongLength ? 90_000 : Content.Length;
        const string Resources = "/MediaBox [0 0 612 792] /Resources << /Font << /F1 7 0 R >> >>";
        string field = signed
            ? "<< /Type /Annot /Subtype /Widget /FT /Sig /T (sig) /F 4 /P 3 0 R /Rect [0 0 0 0] /V << /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 10] /Contents <00> >>"
            : "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /V (val) /F 4 /P 3 0 R /Rect [100 100 300 120] /DA (/F1 12 Tf 0 g)";
        List<string> objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /Outlines 8 0 R" + (rich
                ? " /AcroForm << /Fields [12 0 R] /DA (/F1 12 Tf 0 g) /DR << /Font << /F1 7 0 R >> >> >> /StructTreeRoot 13 0 R"
                    + " /Names << /EmbeddedFiles << /Names [(a.txt) 15 0 R] >> >>"
                    + " /OCProperties << /OCGs [17 0 R] /D << /Order [17 0 R] >> >>"
                : string.Empty) + d + " >>",
            $"<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2{d} >>",
            $"<< /Type /Page /Parent 2 0 R {Resources} /Contents 5 0 R /Annots [11 0 R{(rich ? " 12 0 R" : string.Empty)}]{d} >>",
            $"<< /Type /Page /Parent 2 0 R {Resources} /Contents 6 0 R{d} >>",
            $"<< /Length {length}{d} >>\nstream\n{Content}\nendstream",
            $"<< /Length {Content.Length}{d} >>\nstream\n{Content}\nendstream",
            $"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding{d} >>",
            $"<< /Type /Outlines /First 9 0 R /Last 9 0 R /Count 1{d} >>",
            $"<< /Title (Chapter) /Parent 8 0 R /Dest [3 0 R /Fit]{d} >>",
            $"<< /Title (Doc){d} >>",
            $"<< /Type /Annot /Subtype /Text /Rect [20 20 40 40] /Contents (note){d} >>"
        ];
        if (rich)
            objects.AddRange(
            [
                $"{field}{d} >>",
                $"<< /Type /StructTreeRoot /RoleMap 14 0 R{d} >>",
                $"<< /body /Sect{Broken("/P")} >>",
                $"<< /Type /Filespec /F (a.txt) /UF (a.txt) /EF << /F 16 0 R >>{d} >>",
                $"<< /Type /EmbeddedFile /Length 4{d} >>\nstream\nnote\nendstream",
                $"<< /Type /OCG /Name (Notes){d} >>"
            ]);
        return Assemble(objects);
    }

    private static byte[] Assemble(IReadOnlyList<string> objects)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Count; index++)
        {
            offsets.Add(file.Length);
            file.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }
        int table = file.Length;
        file.Append("xref\n0 ").Append(objects.Count + 1).Append("\n0000000000 65535 f \n");
        foreach (int offset in offsets) file.Append(offset.ToString("D10")).Append(" 00000 n \n");
        file.Append("trailer\n<< /Size ").Append(objects.Count + 1).Append(" /Root 1 0 R /Info 10 0 R >>\nstartxref\n")
            .Append(table).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());
    }

    internal static string RepositoryRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerPDF.csproj")))
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("KillerPDF.csproj");
        return root;
    }
}
