using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// The Compare PDFs list of open documents fills its icon column: each document row carries the icon of its file and
/// Choose another PDF carries a glyph, where both used to leave the column empty.
/// </summary>
public sealed class CompareMenuIconTests
{
    [Fact]
    public void EveryCompareChoiceHasAnIcon()
    {
        string source = ShellSource.Read("Shell", "PdfComparison.cs");
        Assert.Contains("item.Icon = Services.DocumentIcons.MenuIcon(Services.DocumentIcons.DocumentIcon(tab.OriginalPath), this);", source);
        Assert.Contains("MakeMenuItem(Loc(\"Str_Compare_Browse\"), (_, _) => BrowseForComparison(source), glyph: GlyphText(0xE8E5))", source);
    }

    [Fact]
    public void DocumentsHaveTheSameIconEverywhere()
    {
        // The file picker's: the Killer icon, or the system's while those are off. PixelImage shows 98SE's without scaling them.
        Assert.Contains("ShellIcons.Large(string.IsNullOrEmpty(path) ? \"document.pdf\" : path, isFolder: false) ?? KillerPdfDocument();", ShellSource.Read("Services", "DocumentIcons.cs"));
        Assert.Contains("DocumentIcons.DocumentIcon(null) is { } icon", ShellSource.Read("Controls", "InsertPagesDialog.cs"));
        string recent = ShellSource.Read("Shell", "FileOperations.cs");
        Assert.Contains("var fileIcon = new Controls.PixelImage", recent);
        Assert.Contains("var icon = new Controls.PixelImage", recent);
        // A picture that isn't in the app would show as the system's icon, without an error.
        Assert.Contains("<Resource Include=\"Resources\\icons\\**\\*.png\" />", ShellSource.Read("KillerPDF.csproj"));
        Assert.Contains("Resources\\icons\\**\\*.png\" Link=\"Resources\\icons\\%(RecursiveDir)%(Filename)%(Extension)\" />", ShellSource.Read("Linux", "KillerPDF.Avalonia.targets"));
    }

    [Fact]
    public void TheIconInReserveComesFromTheEmbeddedFileIcon()
    {
        // The icon is the one the installer registers, embedded in the app, not the default PDF app's.
        Assert.Contains("<EmbeddedResource Include=\"Resources\\pdf-file.ico\" />", ShellSource.Read("KillerPDF.csproj"));
        string icons = ShellSource.Read("Services", "DocumentIcons.cs");
        Assert.Contains("n => n.Contains(\"pdf-file\", StringComparison.OrdinalIgnoreCase)", icons);
        Assert.Contains("new IconBitmapDecoder(stream", icons);
    }
}
