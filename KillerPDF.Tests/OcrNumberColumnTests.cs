using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// Issue #543: a scanned code sheet lays narrow number columns beside their descriptions. Tesseract's automatic page
/// layout threw some of those columns away, so Make Searchable and the ocr verb left the codes unsearchable. This runs
/// the fresh app the way a user does: a scanned picture becomes a PDF, ocr makes it searchable, and export reads back
/// the text layer. No window opens; the page picture is drawn off screen.
/// </summary>
public sealed class OcrNumberColumnTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "killerpdf-ocr-columns-" + Guid.NewGuid().ToString("N"));

    public OcrNumberColumnTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static readonly string[][] LeftRows =
    [
        ["HA: 21110", "Workshop in Progress"], ["21110", "Workshop in Progress"], ["HA: 21400", "Tools and Benches"],
        ["21410", "Hand Tools and Fittings (Major)"], ["21420", "Bench Grinders -- Shop Floor"], ["21430", "Spare Parts -- Shop Floor"], [],
        ["HA: 31100", "Crew Hours"], ["HA: 32100", "Crew Allowances"], ["HA: 32200", "Pension Fund Share"], [],
        ["HA: 32900", "Other Crew Costs"], ["32940", "Skills Upkeep - Night Classes"], [],
        ["HA: 38000", "Road Trips"], ["38010", "Road Trips - Motels"], ["38020", "Road Trips - Ferries"],
        ["38030", "Road Trips - Fuel and Tolls"], ["38035", "Road Trips - Van Hire"], ["38060", "Road Meals"],
    ];

    private static readonly string[][] RightRows =
    [
        ["HA: 45100", "Shop Consumables"], ["45110", "Paper and Ink"], ["45140", "Lesson Handouts"], ["45150", "Manuals and Journals"], [],
        ["HA: 45200", "Posters and Flyers"], ["45210", "Poster Runs"], [], [],
        ["HA: 46910", "Outside Advice Fees and Costs"], ["46310", "Repair Shop Advice Fees"], ["46910", "Advice - Miscellaneous"], [],
        ["HA: 48100", "Sundry Costs"], ["48120", "Counter Charges"], ["48500", "Permits and Dues (not radio)"],
        ["48510", "Trade"], ["48520", "Guild Dues"], ["48600", "Hired Help"], ["48640", "Venue Hosting and Rigging (PA/Light)"],
    ];

    [Fact]
    public void MakeSearchableKeepsEveryCodeInANarrowNumberColumn()
    {
        string picture = Path.Combine(folder, "sheet.png");
        DrawCodeSheet(picture);
        string scanned = Path.Combine(folder, "sheet.pdf");
        string searchable = Path.Combine(folder, "sheet-searchable.pdf");
        string text = Path.Combine(folder, "sheet.txt");
        Assert.Equal(0, Run("merge", scanned, picture));
        Assert.Equal(0, Run("ocr", scanned, searchable));
        Assert.Equal(0, Run("export", searchable, text));

        string found = File.ReadAllText(text);
        string[] missing = LeftRows.Concat(RightRows).Where(r => r.Length == 2)
            .Select(r => r[0].Replace("HA: ", "", StringComparison.Ordinal)).Distinct()
            .Where(code => !found.Contains(code, StringComparison.Ordinal)).ToArray();
        Assert.True(missing.Length == 0, "OCR lost these codes: " + string.Join(", ", missing));
    }

    // A 1250 x 1620 page, the size a letter scan reaches at about 150 dpi, with two side-by-side code tables in a box.
    private static void DrawCodeSheet(string path)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                const int width = 1250, height = 1620;
                var regular = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var bold = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                var visual = new DrawingVisual();
                using (DrawingContext dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                    void Text(string s, double x, double y, bool heavy) => dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, heavy ? bold : regular, 17, Brushes.Black, 1.0), new Point(x, y));
                    var pen = new Pen(Brushes.Black, 1.5);
                    dc.DrawRectangle(null, pen, new Rect(100, 190, 1070, 1000));
                    dc.DrawLine(pen, new Point(100, 310), new Point(1170, 310));
                    Text("Ledger Structure: <Code> - <TEAM> - <POOL> - <GROUP> - <TASK> - <PHASE>", 105, 200, true);
                    Text("Example: <Code Varies> - 210 - 300 - 00000 - <TASK from List> - 0000000", 105, 240, false);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(217, 217, 217)), null, new Rect(102, 360, 496, 130));
                    void Column(string[][] rows, double x)
                    {
                        Text("Code", x, 340, true);
                        Text("Description", x + 104, 340, true);
                        double y = 361;
                        foreach (string[] row in rows)
                        {
                            if (row.Length == 2)
                            {
                                bool head = row[0].StartsWith("HA:", StringComparison.Ordinal);
                                Text(row[0], head ? x : x + 35, y, head);
                                Text(row[1], x + 104, y, head);
                            }
                            y += 21.3;
                        }
                    }
                    Column(LeftRows, 105);
                    Column(RightRows, 615);
                }
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using FileStream file = File.Create(path);
                encoder.Save(file);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw failure;
    }

    private int Run(params string[] arguments)
    {
        string exe = Environment.GetEnvironmentVariable("KILLERPDF_CLI_TEST_EXE")
            ?? Path.Combine(RepositoryRoot(), "bin", "Release", "net10.0-windows", "KillerPDF.exe");
        Assert.True(File.Exists(exe), "Build KillerPDF.csproj in Release first: " + exe);
        string expectedVersion = System.Xml.Linq.XDocument.Load(Path.Combine(RepositoryRoot(), "KillerPDF.csproj"))
            .Descendants("FileVersion").Single().Value;
        string? actualVersion = FileVersionInfo.GetVersionInfo(exe).FileVersion;
        Assert.True(actualVersion == expectedVersion,
            $"CLI tests need version {expectedVersion}, but {exe} is {actualVersion}. Build the current app or set KILLERPDF_CLI_TEST_EXE to its fresh payload EXE.");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        if (!process.WaitForExit(180_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The command did not finish.");
        }
        return process.ExitCode;
    }

    private static string RepositoryRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerPDF.csproj")))
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("KillerPDF.csproj");
        return root;
    }
}
