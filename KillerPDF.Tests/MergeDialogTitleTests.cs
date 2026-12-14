using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

// #495: Merge files named itself twice, once in the title bar and again over the list, and on Light the title's
// blurred copy sat under dark text at the dark themes' strength and smeared it.
public sealed class MergeDialogTitleTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void LightThemeTitleShadowIsBarelyThere()
    {
        string value = XDocument.Load(Path.Combine(FindRepositoryRoot(), "Themes", "Light.xaml")).Descendants()
            .Single(element => (string?)element.Attribute(Xaml + "Key") == "WordmarkShadowOpacity").Value;
        Assert.True(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture) <= 0.15,
            "Light's WordmarkShadowOpacity is " + value);
    }

    [Fact]
    public void MergeFilesNamesItselfOnlyInTheTitleBar()
    {
        string root = FindRepositoryRoot();
        string dialog = File.ReadAllText(Path.Combine(root, "Controls", "MergeFilesDialog.cs"));
        Assert.Contains("DialogParts.Header(string.Empty,", dialog, StringComparison.Ordinal);
        // An empty title must leave the row without a heading, not an empty label taking its space.
        string parts = File.ReadAllText(Path.Combine(root, "Controls", "DialogParts.cs"));
        int header = parts.IndexOf("internal static DockPanel Header(", StringComparison.Ordinal);
        Assert.True(header >= 0);
        int guard = parts.IndexOf("if (title.Length == 0) return row;", header, StringComparison.Ordinal);
        int label = parts.IndexOf("UiKit.GroupLabel(title)", header, StringComparison.Ordinal);
        Assert.True(guard > header && guard < label);
    }

    // A row made with an empty title has no heading in it, so a dialog that then looks for one cannot open.
    [Fact]
    public void NoDialogLooksForTheHeadingItLeftOut()
    {
        var looking = new List<string>();
        int rows = 0;
        foreach (string file in Directory.GetFiles(Path.Combine(FindRepositoryRoot(), "Controls"), "*.cs"))
        {
            string source = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match row in System.Text.RegularExpressions.Regex.Matches(source,
                @"(\w+) = DialogParts\.Header\((?:""""|string\.Empty),"))
            {
                rows++;
                if (source.Contains(row.Groups[1].Value + ".Children.OfType<TextBlock>().First()", StringComparison.Ordinal))
                    looking.Add(Path.GetFileName(file));
            }
        }
        Assert.True(rows > 0, "No dialog leaves its heading out, so this checks nothing.");
        Assert.Empty(looking);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the KillerPDF repository root.");
    }
}
