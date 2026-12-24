using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerPDF.Tests;

// A build warning is corrected in the code, never hidden, so no project or source file may switch one off.
// Code from other projects in third_party keeps its own settings.
public sealed partial class HiddenWarningsTests
{
    private static readonly string[] Skipped =
        ["bin", "obj", "gen", "third_party", "TestResults", "test-results", "node_modules", ".git", ".vs"];

    [Fact]
    public void NoSourceFileOrProjectHidesAWarning()
    {
        string root = Root();
        var hidden = Files(new DirectoryInfo(root))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (Line: line, Number: index + 1))
                .Where(entry => (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? InCode() : InProject()).IsMatch(entry.Line))
                .Select(entry => Path.GetRelativePath(root, file) + ":" + entry.Number + " " + entry.Line.Trim()))
            .ToList();

        Assert.True(hidden.Count == 0, string.Join(Environment.NewLine, hidden));
    }

    [Theory]
    [InlineData("#pragma warning disable CA1422 // why")]
    [InlineData("  # pragma  warning  disable")]
    [InlineData("#nullable disable")]
    [InlineData("#nullable disable warnings")]
    [InlineData("[SuppressMessage(\"Usage\", \"CA1801\")]")]
    [InlineData("[assembly: UnconditionalSuppressMessage(\"Trimming\", \"IL2026\")]")]
    public void EveryWayToHideOneInCodeIsFound(string line) => Assert.Matches(InCode(), line);

    [Theory]
    [InlineData("<NoWarn>$(NoWarn);CS0649</NoWarn>")]
    [InlineData("<PackageReference Include=\"A\" NoWarn=\"NU1701\" />")]
    [InlineData("<WarningLevel>0</WarningLevel>")]
    [InlineData("<RunAnalyzers>false</RunAnalyzers>")]
    [InlineData("<Nullable>disable</Nullable>")]
    public void EveryWayToHideOneInAProjectIsFound(string line) => Assert.Matches(InProject(), line);

    private static IEnumerable<string> Files(DirectoryInfo folder) =>
        folder.EnumerateFiles()
            .Where(file => file.Extension is ".cs" or ".csproj" or ".props" or ".targets")
            .Select(file => file.FullName)
            .Concat(folder.EnumerateDirectories()
                .Where(child => !Skipped.Contains(child.Name, StringComparer.OrdinalIgnoreCase))
                .SelectMany(Files));

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj")))
            directory = directory.Parent;
        return directory!.FullName;
    }

    [GeneratedRegex(@"^\s*#\s*(pragma\s+warning|nullable)\s+disable|^\s*\[[^(""]*\b(Unconditional)?SuppressMessage(Attribute)?\s*\(")]
    private static partial Regex InCode();

    [GeneratedRegex(@"\bNoWarn\b|<WarningLevel>|<RunAnalyzers\w*>\s*false|<DisabledWarnings>|<TreatWarningsAsErrors>\s*false|<Nullable>\s*(disable|annotations)")]
    private static partial Regex InProject();
}
