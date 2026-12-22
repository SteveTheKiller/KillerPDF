using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// The Protect Document dialog. Its choice radios use the flyouts' ThemeRadio, whose row reaches 8 px
/// left of the control to meet the flyout's edge. The dialog's columns sit in a ScrollViewer, which
/// clips at its own edge, so a radio placed flush left lost the left side of its ring.
/// </summary>
public sealed class ProtectDocumentDialogLayoutTests
{
    [Fact]
    public void TheChoiceRadiosRingsStartInsideTheDialogsClip()
    {
        string root = RepositoryRoot();
        var xaml = XDocument.Load(Path.Combine(root, "Controls", "Controls.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement style = xaml.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute(x + "Key") == "ThemeRadio");
        double bleed = style.Descendants()
            .Where(e => e.Name.LocalName == "Border" && e.Attribute("Padding") is not null)
            .Select(e => Left((string)e.Attribute("Margin")!))
            .Single();

        Match padding = Regex.Match(File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs")),
            @"SetIfAbsent\(""ThemeRadioPadding"", new Thickness\((\d+),");
        Assert.True(padding.Success);

        string dialog = File.ReadAllText(Path.Combine(root, "Controls", "ProtectDocumentDialog.cs"));
        Match radio = Regex.Match(dialog,
            @"private RadioButton Radio\([\s\S]*?Margin = new Thickness\((\d+),");
        Assert.True(radio.Success);

        double ringLeft = double.Parse(radio.Groups[1].Value, CultureInfo.InvariantCulture) + bleed
            + double.Parse(padding.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(ringLeft >= 0, $"The radio ring starts {ringLeft} px left of the column, where the ScrollViewer clips it.");
    }

    // Steve: the two ways to protect sit side by side, with what the copy allows and where it goes below.
    [Fact]
    public void PasswordsAndCertificateRecipientsSitSideBySide()
    {
        string dialog = File.ReadAllText(Path.Combine(RepositoryRoot(), "Controls", "ProtectDocumentDialog.cs"));
        Assert.Contains("SignDialogLayout.Columns(passwords, recipients)", dialog);
        Assert.Contains("SaveRow(allow, output)", dialog);
    }

    // Steve: "save protected can be wider than that. the width doesn't need to be dictated by the top row".
    // Allow keeps its own width; the save path starts one column gap after it and runs to the content edge.
    [Fact]
    public void TheSavePathTakesTheWidthAllowLeaves()
    {
        string dialog = File.ReadAllText(Path.Combine(RepositoryRoot(), "Controls", "ProtectDocumentDialog.cs"));
        Match row = Regex.Match(dialog, @"private static Grid SaveRow\([\s\S]*?\n        }");
        Assert.True(row.Success, "SaveRow is missing.");
        var columns = Regex.Matches(row.Value, @"new ColumnDefinition \{ Width = ([^}]+?) \}").Select(m => m.Groups[1].Value.Trim()).ToList();
        Assert.Equal(["GridLength.Auto", "new GridLength(KillerPDF.Controls.SignDialogLayout.ColumnGap)", "new GridLength(1, GridUnitType.Star)"], columns);
        Assert.Contains("Grid.SetColumn(output, 2)", row.Value);
        Assert.DoesNotContain("SignDialogLayout.Columns(allow, output)", dialog);
    }

    private static double Left(string thickness) =>
        double.Parse(thickness.Split(',')[0], CultureInfo.InvariantCulture);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj"))) return directory.FullName;
            directory = directory.Parent;
        }
        throw new InvalidOperationException("KillerPDF.csproj was not found above the test output.");
    }
}
