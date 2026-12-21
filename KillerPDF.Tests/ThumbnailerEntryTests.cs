using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerPDF.Tests;

// 2.0.1: the Linux packages install a thumbnailer entry, which GNOME Files, Nemo, Caja and Thunar read to show a PDF's,
// EPUB's or DjVu book's first page in place of its icon. It runs the thumbnail command, and every package carries it.
public sealed class ThumbnailerEntryTests
{
    private const string Id = "net.killerpdf.KillerPDF";

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "AnnotationCard.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("KillerPDF repo root");
    }

    private static string Entry() =>
        File.ReadAllText(Path.Combine(RepoRoot(), "Linux", "FileManager", Id + ".thumbnailer")).Replace("\r", "");

    [Fact]
    public void TheEntryRunsTheThumbnailCommandAtTheSizeAsked()
    {
        string text = Entry();
        Assert.StartsWith("[Thumbnailer Entry]\n", text);
        Assert.Equal("killerpdf --thumbnail %i %o --size %s", Regex.Match(text, "^Exec=(.*)$", RegexOptions.Multiline).Groups[1].Value);
        Assert.Contains("\nTryExec=killerpdf\n", text);
    }

    [Fact]
    public void TheEntryCoversEveryTypeTheCommandDraws()
    {
        string types = Regex.Match(Entry(), "^MimeType=(.*)$", RegexOptions.Multiline).Groups[1].Value;
        Assert.Equal(["application/epub+zip", "application/pdf", "application/x-pdf", "image/vnd.djvu", "image/vnd.djvu+multipage", "image/x-djvu"],
            types.Split(';', StringSplitOptions.RemoveEmptyEntries).Order().ToArray());
    }

    [Theory]
    [InlineData("Deb")]
    [InlineData("Rpm")]
    public void ThePackageInstallsItWhereTheDesktopLooks(string packer)
    {
        string script = File.ReadAllText(Path.Combine(RepoRoot(), "Linux", packer, "pack.sh"));
        Assert.Contains(packer == "Deb" ? "thumbnailers/$id.thumbnailer" : "/usr/share/thumbnailers/@ID@.thumbnailer", script);
    }

    [Fact]
    public void TheTarballsMenuScriptInstallsAndRemovesIt()
    {
        string script = File.ReadAllText(Path.Combine(RepoRoot(), "Linux", "Tarball", "pack.sh"));
        Assert.Contains("thumbnailers/$id.thumbnailer", script);
        // The folder's own path takes the place of the command a package would install.
        Assert.Contains("/^Exec=killerpdf /", script);
    }
}
