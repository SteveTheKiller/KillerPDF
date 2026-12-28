using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

// A build warning is corrected in the code, never hidden, so no project and no source file that goes into a build may switch
// one off. Which files go into one is read from the projects themselves. Code from other projects in third_party keeps its
// own settings.
public sealed partial class HiddenWarningsTests
{
    private static readonly string[] Skipped =
        ["bin", "obj", "gen", "third_party", "TestResults", "test-results", "node_modules", ".git", ".vs"];

    [Fact]
    public void NoSourceFileOrProjectHidesAWarning()
    {
        var hidden = Hidden(Root());
        Assert.True(hidden.Count == 0, string.Join(Environment.NewLine, hidden));
    }

    // One of each way a file gets into a build: by default, by name and by wildcard in a project, and through a targets file.
    [Theory]
    [InlineData("Controls/UiKit.cs")]
    [InlineData("KillerPDF.Tests/HiddenWarningsTests.cs")]
    [InlineData("Linux/App.cs")]
    [InlineData("Linux/Compat/Shell.cs")]
    [InlineData("Linux/Kit/Compat/Attached.cs")]
    [InlineData("Screens/Kit/Kit.cs")]
    [InlineData("engine/KillerPdf.Engine/BoundedXml.cs")]
    public void AFileThatIsBuiltIsLookedAt(string file) => Assert.Contains(file, Built(Root()));

    [Fact]
    public void AKitFileCountsOnceAProjectBuildsIt()
    {
        var folder = Directory.CreateTempSubdirectory("killerpdf-warnings-");
        try
        {
            void Write(string name, string text)
            {
                string path = Path.Combine(folder.FullName, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }
            foreach (string name in new[] { "Main.cs", "Old/Gone.cs", "Kit/Built.cs", "Kit/OnlyACopy.cs", "Kit/More/Wild.cs", "Kit/More/Left.cs" })
                Write(name, "#pragma warning disable CA2255");
            Write("App.csproj", "<Project><ItemGroup><Compile Remove=\"Old\\**;Kit\\**\" /></ItemGroup></Project>");
            Write("Shared.targets", "<Project><ItemGroup><Own Include=\"$(MSBuildThisFileDirectory)Kit\\Built.cs;$(KpRoot)Kit\\More\\*.cs\" />"
                + "<Own Remove=\"$(KpRoot)Kit\\More\\Left.cs\" /></ItemGroup><Target Name=\"T\"><ItemGroup><Compile Include=\"@(Own)\" /></ItemGroup></Target></Project>");

            Assert.Equal(["Kit/Built.cs", "Kit/More/Wild.cs", "Main.cs"], Hidden(folder.FullName).Select(line => line.Split(':')[0]).Order(StringComparer.Ordinal));
        }
        finally { folder.Delete(recursive: true); }
    }

    private static List<string> Hidden(string root) =>
        [.. Files(new DirectoryInfo(root)).Where(file => !IsCode(file)).Select(file => Relative(root, file)).Concat(Built(root))
            .SelectMany(file => File.ReadLines(Path.Combine(root, file))
                .Select((line, index) => (Line: line, Number: index + 1))
                .Where(entry => (IsCode(file) ? InCode() : InProject()).IsMatch(entry.Line))
                .Select(entry => file + ":" + entry.Number + " " + entry.Line.Trim()))];

    /// <summary>The source files that any project here builds. Conditions count in favor of a file, so none is missed.</summary>
    private static HashSet<string> Built(string root)
    {
        var files = Files(new DirectoryInfo(root)).ToList();
        var code = files.Where(IsCode).Select(file => Relative(root, file)).ToList();
        var built = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string project in files.Where(file => !IsCode(file)))
        {
            string folder = Path.GetDirectoryName(project)!;
            XElement content = XDocument.Load(project).Root!;
            bool all = project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                && !content.Descendants().Any(e => e.Name.LocalName is "EnableDefaultItems" or "EnableDefaultCompileItems" && e.Value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase));
            // The items of each kind by themselves: what is taken out of one kind can still come in as another.
            var items = new Dictionary<string, HashSet<string>> { ["Compile"] = [.. all ? code.Where(Pattern(root, folder, "**")) : []] };
            foreach (XElement item in content.Descendants().Where(e => e.Parent!.Name.LocalName == "ItemGroup"))
            {
                if (!items.TryGetValue(item.Name.LocalName, out var kind)) items[item.Name.LocalName] = kind = [];
                foreach (string path in Paths(item, "Include").Where(IsCode)) kind.UnionWith(code.Where(Pattern(root, folder, path)));
                if (item.AncestorsAndSelf().All(e => e.Attribute("Condition") is null))
                    foreach (string path in Paths(item, "Remove")) kind.RemoveWhere(new Predicate<string>(Pattern(root, folder, path)));
            }
            built.UnionWith(items.Values.SelectMany(kind => kind));
        }
        return built;

        // Another kind's items are counted there, and what a build makes for itself comes from files that are.
        static IEnumerable<string> Paths(XElement item, string attribute) =>
            (item.Attribute(attribute)?.Value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(path => !path.StartsWith("@(", StringComparison.Ordinal) && !path.StartsWith("$(IntermediateOutputPath)", StringComparison.Ordinal));
    }

    /// <summary>Whether a source file is one that a path in a project means.</summary>
    private static Func<string, bool> Pattern(string root, string folder, string path)
    {
        path = path.Replace("$(MSBuildThisFileDirectory)", folder + "/", StringComparison.Ordinal).Replace("$(KpRoot)", root + "/", StringComparison.Ordinal);
        if (path.Contains("$(", StringComparison.Ordinal))
            return IsCode(path) ? throw new InvalidDataException("This test doesn't know where the project means: " + path) : _ => false;
        string whole = Relative(root, Path.GetFullPath(Path.Combine(folder, path.Replace('\\', '/').Replace("**", "\u0001", StringComparison.Ordinal).Replace("*", "\u0002", StringComparison.Ordinal))));
        string pattern = "^" + Regex.Escape(whole).Replace("\u0001/", "(.*/)?", StringComparison.Ordinal).Replace("\u0001", ".*", StringComparison.Ordinal).Replace("\u0002", "[^/]*", StringComparison.Ordinal) + "$";
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).IsMatch;
    }

    private static bool IsCode(string file) => file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    private static string Relative(string root, string file) => Path.GetRelativePath(root, file).Replace('\\', '/');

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
