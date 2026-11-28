using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerPDF.Tests;

// Each dialog has one default (accent) button, the action it exists for, which Enter presses; the rest are the
// secondary style, and Esc backs out.
public sealed class DialogButtonRoleTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // Every crash window button was the accent; only Continue, or Quit on a fatal crash, is the default.
    [Fact]
    public void CrashWindowHasOneDefaultButton()
    {
        string source = Read("App.xaml.cs");
        Match maker = Regex.Match(source, @"MakeCrashButton\(string label[^)]*\)\s*\{.*?\n        \}", RegexOptions.Singleline);
        Assert.True(maker.Success, "MakeCrashButton was not found.");
        Assert.Contains("bool accent = false", maker.Value);
        Assert.DoesNotContain("accent: true", maker.Value);
        Assert.Contains("\"Continue\"), 88, accent: !isFatal)", source);
        Assert.Contains("contBtn.IsDefault = !isFatal;", source);
        Assert.Contains("\"Quit\"), 72, accent: isFatal)", source);
        Assert.Contains("quitBtnCtrl.IsDefault = isFatal;", source);
    }

    // The color picker drew its own OK with a solid accent face; it uses the family buttons now.
    [Fact]
    public void ColorPickerUsesTheFamilyButtons()
    {
        string source = Read("Controls", "ColorPickerDialog.cs");
        Match maker = Regex.Match(source, @"private static Button MakeButton\(string text, bool primary\)\s*\{.*?\n        \}", RegexOptions.Singleline);
        Assert.True(maker.Success, "ColorPickerDialog.MakeButton was not found.");
        Assert.Contains("UiKit.Make(text, primary)", maker.Value);
        Assert.DoesNotContain("SelectionBg", maker.Value);
        Assert.DoesNotContain("MakeBtnTemplate", maker.Value);
    }

    // The unsaved-changes prompt and the other choice prompts ignored Enter and Esc.
    [Fact]
    public void ChoicePromptTakesEnterAndEsc()
    {
        string source = Read("Controls", "KillerDialog.cs");
        Match choices = Regex.Match(source, @"public static int ShowChoices\(.*?return result;", RegexOptions.Singleline);
        Assert.True(choices.Success, "ShowChoices was not found.");
        Assert.Contains("btn.IsDefault = i == accentIndex;", choices.Value);
        Assert.Contains("Key.Escape", choices.Value);
        Assert.Contains("win.Close();", choices.Value);
    }

    // The signature editor was the one Cancel and save pair without Enter and Esc.
    [Fact]
    public void SignatureEditorTakesEnterAndEsc()
    {
        string source = Read("Shell", "SignatureEditor.cs");
        Assert.Contains("cancelBtn.IsCancel = true;", source);
        Assert.Contains("saveBtn.IsDefault = true;", source);
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([RepoRoot, .. parts]));

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "App.xaml.cs")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("KillerPDF's App.xaml.cs was not found.");
    }
}
