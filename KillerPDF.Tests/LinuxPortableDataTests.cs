using System.Collections.Generic;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux a KillerPDF-Data folder beside the AppImage, or beside the KillerPDF file of an unpacked copy, keeps every
/// setting there, as KillerPDF-Data beside KillerPDF-Portable.exe does on Windows (Linux/Platform/PortableData.cs).</summary>
public sealed class LinuxPortableDataTests
{
    [Fact]
    public void TheFolderBesideTheAppImageMakesItPortable()
    {
        var folders = new HashSet<string> { "/media/stick/KillerPDF-Data" };
        Assert.Equal("/media/stick/KillerPDF-x86_64.AppImage",
            PortableData.Launcher("/media/stick/KillerPDF-x86_64.AppImage", "/tmp/.mount_Kil/usr/lib/killerpdf/KillerPDF", folders.Contains));
    }

    [Fact]
    public void TheFolderBesideAnUnpackedCopyMakesItPortable()
    {
        var folders = new HashSet<string> { "/media/stick/KillerPDF/KillerPDF-Data" };
        Assert.Equal("/media/stick/KillerPDF/KillerPDF", PortableData.Launcher(null, "/media/stick/KillerPDF/KillerPDF", folders.Contains));
    }

    [Fact]
    public void WithoutTheFolderTheSettingsStayInTheAccount() =>
        Assert.Null(PortableData.Launcher("/media/stick/KillerPDF-x86_64.AppImage", "/tmp/.mount_Kil/usr/lib/killerpdf/KillerPDF", _ => false));

    [Fact]
    public void AnAppImageLooksOnlyBesideItselfNotInsideItsMount()
    {
        var folders = new HashSet<string> { "/tmp/.mount_Kil/usr/lib/killerpdf/KillerPDF-Data" };
        Assert.Null(PortableData.Launcher("/media/stick/KillerPDF-x86_64.AppImage", "/tmp/.mount_Kil/usr/lib/killerpdf/KillerPDF", folders.Contains));
    }
}
