using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux the font index also scans every folder fontconfig knows, a custom one added in fonts.conf included
/// (Linux/Platform/FontFolders.cs reads fc-list's file list).</summary>
public sealed class LinuxFontFoldersTests
{
    [Fact]
    public void EachFolderOfAListedFontIsScannedOnce()
    {
        string listed = "/home/a/myfonts/One.ttf\n/home/a/myfonts/sub/Two.otf\n/usr/share/fonts/x/Three.ttf\n/home/a/myfonts/Four.ttc\n\n";

        Assert.Equal(["/home/a/myfonts", "/home/a/myfonts/sub", "/usr/share/fonts/x"], FontFolders.FromFcList(listed));
    }

    [Fact]
    public void ALineThatIsNotAnAbsolutePathIsIgnored()
    {
        Assert.Equal(["/opt/f"], FontFolders.FromFcList("Fontconfig warning: odd\n/opt/f/A.ttf\nrelative/B.ttf\n"));
    }
}
