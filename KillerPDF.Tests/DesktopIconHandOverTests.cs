using System;
using System.IO;
using System.Runtime.CompilerServices;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>When KillerPDF removes one of two installed copies, the desktop icon goes over to the copy that stays. Both desktops
/// here are folders of the test's own.</summary>
public sealed class DesktopIconHandOverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kp-desktop-" + Guid.NewGuid().ToString("N"));
    private readonly string _own, _everyone, _ownProgram, _everyonesProgram;

    public DesktopIconHandOverTests()
    {
        _own = Path.Combine(_root, "own desktop", "KillerPDF.lnk");
        _everyone = Path.Combine(_root, "public desktop", "KillerPDF.lnk");
        _ownProgram = Program("own");
        _everyonesProgram = Program("everyone");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void TheAccountsIconGoesOverToTheCopyForEveryone()
    {
        InstalledShortcuts.Create(_own, _ownProgram);

        InstalledShortcuts.HandOver(_own, _own, _everyone, _everyonesProgram, () => File.Delete(_own));

        Assert.True(File.Exists(_own), "The icon is gone.");
        Assert.Equal(_everyonesProgram, InstalledShortcuts.Read(_own).Target, ignoreCase: true);
    }

    [Fact]
    public void ASecondIconDoesntComeUpBesideTheOneForEveryone()
    {
        InstalledShortcuts.Create(_own, _ownProgram);
        InstalledShortcuts.Create(_everyone, _everyonesProgram);

        InstalledShortcuts.HandOver(_own, _own, _everyone, _everyonesProgram, () => File.Delete(_own));

        Assert.False(File.Exists(_own), "There are two icons.");
        Assert.True(File.Exists(_everyone));
    }

    [Fact]
    public void TheIconForEveryoneGoesOverToTheAccountsCopy()
    {
        InstalledShortcuts.Create(_everyone, _everyonesProgram);

        InstalledShortcuts.HandOver(_everyone, _own, _everyone, _ownProgram, () => File.Delete(_everyone));

        Assert.True(File.Exists(_own), "The icon is gone.");
        Assert.Equal(_ownProgram, InstalledShortcuts.Read(_own).Target, ignoreCase: true);
    }

    [Fact]
    public void NoIconComesUpWhereThereWasNone()
    {
        InstalledShortcuts.HandOver(_own, _own, _everyone, _everyonesProgram, () => { });

        Assert.False(File.Exists(_own));
        Assert.False(File.Exists(_everyone));
    }

    // Declining Windows' question leaves both copies and their icons.
    [Fact]
    public void ARemovalThatDidntHappenChangesNoIcon()
    {
        InstalledShortcuts.Create(_everyone, _everyonesProgram);
        byte[] before = File.ReadAllBytes(_everyone);

        InstalledShortcuts.HandOver(_everyone, _own, _everyone, _ownProgram, () => { });

        Assert.Equal(before, File.ReadAllBytes(_everyone));
        Assert.False(File.Exists(_own));
    }

    [Fact]
    public void BothRemovalsInTheAppHandTheIconOver()
    {
        string app = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(SourcePath()))!, "App.xaml.cs"));

        Assert.Contains("InstalledShortcuts.HandOver(DesktopLnk, DesktopLnk, InstalledShortcuts.DesktopPath(machine: true), stays,", app);
        Assert.Contains("InstalledShortcuts.HandOver(everyone, DesktopLnk, everyone, current,", app);
        Assert.DoesNotContain("RemovePerUserInstall();", app);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;

    private string Program(string folder)
    {
        string exe = Path.Combine(_root, folder, "KillerPDF.App.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe, "");
        return exe;
    }
}
