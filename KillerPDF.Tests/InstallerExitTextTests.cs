using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using KillerFamily.Deployment;
using KillerLauncher;
using Xunit;

namespace KillerPDF.Tests;

// Setup for everyone runs a second, elevated setup that can only answer with its exit code. The wizard showed that number
// alone ("Setup returned 1618.") when KillerPDF was still running.
public sealed class InstallerExitTextTests
{
    private static readonly string Folder = Path.Combine(Root(), "Packaging", "KillerLauncher");

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static string Text(string language, string key) =>
        XDocument.Load(Path.Combine(Folder, $"Strings.{language}.xml")).Root!.Elements("string")
            .Single(entry => entry.Attribute("key")!.Value == key).Value;

    /// <summary>What the wizard shows on a computer in <paramref name="language"/>.</summary>
    private static string Message(int code, string language = "en-US")
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        try { return InstallerExitText.For(code); }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Fact]
    public void ARunningCopyIsNamedInsteadOfItsNumber()
    {
        string message = Message(InstallerExitCodes.Busy);
        Assert.StartsWith("KillerPDF is still running.", message);
        // A copy that failed while starting has no window to close.
        Assert.Contains("restart your PC", message);
    }

    [Theory]
    [InlineData(InstallerExitCodes.MissingRuntime, "InstallRuntime")]
    [InlineData(InstallerExitCodes.SecurityRejected, "SignatureInvalid")]
    [InlineData(InstallerExitCodes.Failure, "CannotContinue")]
    public void CodesSetupHasWordsForUseThem(int code, string key) => Assert.Equal(Text("de-DE", key), Message(code, "de-DE"));

    [Theory]
    [InlineData(InstallerExitCodes.AccessDenied)]
    [InlineData(InstallerExitCodes.DiskFull)]
    [InlineData(InstallerExitCodes.Cancelled)]
    public void WindowsSaysTheRestInTheUsersLanguage(int code) => Assert.Equal(new Win32Exception(code).Message, Message(code));

    [Fact]
    public void OnlyAnUnknownCodeShowsItsNumber() => Assert.Equal("Setup returned 4242.", Message(4242));

    [Fact]
    public void TheWizardAsksForTheWords()
    {
        string wizard = File.ReadAllText(Path.Combine(Folder, "InstallerWizard.xaml.cs"));
        Assert.Contains("InstallerExitText.For(result)", wizard);
        Assert.DoesNotContain("SetupReturned", wizard);
    }

    [Fact]
    public void EveryLanguageSaysWhatToDoWithoutAWindow()
    {
        string[] files = Directory.GetFiles(Folder, "Strings.*.xml");
        Assert.Equal(28, files.Length);
        foreach (string file in files)
        {
            // Two sentences say it runs and to close it; the third is for a copy with no window.
            string text = Text(Path.GetFileNameWithoutExtension(file)["Strings.".Length..], "StillRunning").Replace(".NET", "");
            Assert.True(text.Count(c => c is '.' or '。' or '।' or '۔') >= 3, $"{Path.GetFileName(file)}: {text}");
        }
    }
}
