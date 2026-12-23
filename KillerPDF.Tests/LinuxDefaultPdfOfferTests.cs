using System.IO;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux the app offers once, on its first start, to become the default PDF app, as the Windows installer
/// does (Linux/Platform/DefaultPdfOffer.cs).</summary>
public sealed class LinuxDefaultPdfOfferTests
{
    private const string Entry = "net.killerpdf.KillerPDF.desktop";

    [Fact]
    public void ItOffersWhenAnotherAppOpensPdfs() =>
        Assert.True(DefaultPdfOffer.ShouldOffer("org.gnome.Evince.desktop", alreadyAsked: false, entryInstalled: true));

    [Fact]
    public void ItOffersWhenNoAppOpensPdfs() =>
        Assert.True(DefaultPdfOffer.ShouldOffer("", alreadyAsked: false, entryInstalled: true));

    [Fact]
    public void ItStaysQuietWhenItIsTheDefaultAlready() =>
        Assert.False(DefaultPdfOffer.ShouldOffer(Entry + "\n", alreadyAsked: false, entryInstalled: true));

    [Fact]
    public void ItAsksOnlyOnce() =>
        Assert.False(DefaultPdfOffer.ShouldOffer("org.gnome.Evince.desktop", alreadyAsked: true, entryInstalled: true));

    [Fact]
    public void ItStaysQuietWithoutAMenuEntryToPointAt() =>
        Assert.False(DefaultPdfOffer.ShouldOffer("org.gnome.Evince.desktop", alreadyAsked: false, entryInstalled: false));

    [Fact]
    public void ItStaysQuietWhenTheDesktopCannotSayOrSetTheDefault() =>
        Assert.False(DefaultPdfOffer.ShouldOffer(null, alreadyAsked: false, entryInstalled: true));

    // A Yes sets the default right away, and no settings window opens. The Windows text says that one does.
    [Fact]
    public void ItAsksTheQuestionAloneInEveryLanguage()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var asked = Directory.GetFiles(Path.Combine(RepoRoot(), "Strings"), "*.xaml").ToDictionary(
            file => Path.GetFileNameWithoutExtension(file),
            file => DefaultPdfOffer.Question(XDocument.Load(file).Root!.Elements().Single(e => (string?)e.Attribute(xaml + "Key") == "Str_Dlg_SetDefaultPdfMsg").Value));
        Assert.Equal(28, asked.Count);
        Assert.Equal("Would you like to set KillerPDF as your default PDF viewer?", asked["en-US"]);
        Assert.Equal("Želite nastaviti KillerPDF kot privzeti pregledovalnik PDF?", asked["sl-SI"]);
        Assert.Equal("هل تريد تعيين KillerPDF كعارض PDF الافتراضي؟", asked["ar"]);
        Assert.Equal("KillerPDF を既定の PDF ビューアーに設定しますか？", asked["ja-JP"]);
        Assert.All(asked, text =>
        {
            Assert.DoesNotContain("Windows", text.Value);
            Assert.Contains("KillerPDF", text.Value);
            Assert.Contains(text.Value[^1], "?؟？");
        });
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("KillerPDF.csproj");
    }
}
