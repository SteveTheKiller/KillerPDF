using System.IO;
using KillerPDF.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>KillerPDF can be installed for one account and for everyone at once, and both copies use the account's settings.
/// Uninstalling one leaves the other as it was. The keys here are made up for the test and deleted after it.</summary>
public sealed class OtherCopyTests : IDisposable
{
    private const string Account = @"C:\Users\Example\AppData\Local\Programs\KillerPDF\KillerPDF.exe";
    private const string Everyone = @"C:\Program Files\KillerPDF\KillerPDF.exe";

    private readonly string _path = @"Software\KillerPDFTests\" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _key;

    public OtherCopyTests()
    {
        _key = Registry.CurrentUser.CreateSubKey(_path);
        _key.SetValue("Theme", "Light");
        _key.SetValue("Installed", 1);
        _key.SetValue("InstallPath", Account);
        _key.SetValue("Version", "2.0.2");
        using RegistryKey recent = _key.CreateSubKey("Recent");
        recent.SetValue("0", "a.pdf");
    }

    public void Dispose()
    {
        _key.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
    }

    [Fact]
    public void TheSettingsStayForTheOtherCopy()
    {
        OtherCopy.RemoveSettings(Registry.CurrentUser, _path, stays: true);

        Assert.Equal("Light", _key.GetValue("Theme"));
        using RegistryKey? recent = _key.OpenSubKey("Recent");
        Assert.Equal("a.pdf", recent?.GetValue("0"));
        foreach (string marker in new[] { "Installed", "InstallPath", "Version" }) Assert.Null(_key.GetValue(marker));
    }

    [Fact]
    public void TheLastCopyTakesTheSettingsWithIt()
    {
        OtherCopy.RemoveSettings(Registry.CurrentUser, _path, stays: false);

        using RegistryKey? left = Registry.CurrentUser.OpenSubKey(_path);
        Assert.Null(left);
    }

    [Theory]
    // It started the copy that goes: the one that stays takes over, with the same arguments.
    [InlineData("\"" + Account + "\" --minimized", Account, Everyone, "\"" + Everyone + "\" --minimized")]
    [InlineData("\"" + Everyone + "\" --minimized", Everyone, Account, "\"" + Account + "\" --minimized")]
    // It started the one that stays, or a portable copy on a share.
    [InlineData("\"" + Everyone + "\" --minimized", Account, Everyone, "\"" + Everyone + "\" --minimized")]
    [InlineData("\"\\\\server\\tools\\KillerPDF.exe\" --minimized", Account, null, "\"\\\\server\\tools\\KillerPDF.exe\" --minimized")]
    // No other copy stays, and it started the one that goes.
    [InlineData("\"" + Account + "\" --minimized", Account, null, null)]
    public void StartingWithWindowsFollowsTheCopyThatStays(string entry, string removed, string? stays, string? expected)
    {
        _key.SetValue("KillerPDF", entry);

        OtherCopy.LeaveStartup(_key, "KillerPDF", removed, stays);

        Assert.Equal(expected, _key.GetValue("KillerPDF"));
    }

    [Fact]
    public void WithoutAStartupEntryNoneIsMade()
    {
        OtherCopy.LeaveStartup(_key, "KillerPDF", Account, Everyone);
        OtherCopy.LeaveStartup(null, "KillerPDF", Account, Everyone);

        Assert.Null(_key.GetValue("KillerPDF"));
    }

    // Uninstall itself changes the real registry, so what it does for each kind of copy is read from its source.
    [Fact]
    public void RemovingTheCopyForEveryoneLeavesTheAccountsOwnCopyInstalled()
    {
        string source = ShellSource.Read("App.xaml.cs");
        int start = source.IndexOf("private static int Uninstall(bool silent)", StringComparison.Ordinal);
        string uninstall = source[start..];
        int guard = uninstall.IndexOf("if (!machine || stays is null)", StringComparison.Ordinal);
        int shared = uninstall.IndexOf("OtherCopy.LeaveStartup(", StringComparison.Ordinal);
        Assert.True(guard > 0 && shared > guard, "The account's half is not guarded.");
        string account = uninstall[guard..shared];
        foreach (string step in new[] { "File.Delete(StartMenuLnk)", "File.Delete(DesktopLnk)", "UnregisterFileHandler(Registry.CurrentUser)",
                     "ProtocolRegistrar.Unregister();", "PreviewHandlerRegistration.Unregister(Registry.CurrentUser)", "\"UpdateStage\"",
                     @"CurrentVersion\Uninstall\KillerPDF", "OtherCopy.RemoveSettings(Registry.CurrentUser" })
        {
            Assert.Contains(step, account);
            Assert.DoesNotContain(step, uninstall[..guard]);
        }
    }
}
