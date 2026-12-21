using System.IO;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>What the GNOME Files scripts start is the AppImage only when this copy runs from one. An AppImage's APPIMAGE and
/// APPDIR pass on to every program it starts, so a variable that came from somewhere else must not become the program a
/// script runs (Linux/Platform/AppPackage.cs, used by Linux/Platform/NautilusScripts.cs).</summary>
[Collection("Environment variables")]
public sealed class LinuxNautilusProgramTests
{
    [Fact]
    public void AnAppImageVariableFromAnotherProgramIsNotTheProgramToStart()
    {
        string image = Path.GetTempFileName();
        string? oldImage = Environment.GetEnvironmentVariable("APPIMAGE"), oldDir = Environment.GetEnvironmentVariable("APPDIR");
        try
        {
            // Inherited from an AppImage that started this process: the file is real, but this copy is not inside its folder.
            Environment.SetEnvironmentVariable("APPIMAGE", image);
            Environment.SetEnvironmentVariable("APPDIR", Path.Combine(Path.GetTempPath(), "some-other-appimage-mount"));
            Assert.NotEqual(image, AppPackage.Program);
            Environment.SetEnvironmentVariable("APPDIR", null);
            Assert.NotEqual(image, AppPackage.Program);
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPIMAGE", oldImage);
            Environment.SetEnvironmentVariable("APPDIR", oldDir);
            File.Delete(image);
        }
    }
}
