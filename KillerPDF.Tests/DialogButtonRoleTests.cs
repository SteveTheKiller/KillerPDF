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
        Assert.Contains("btn.IsDefault = i == (enterIndex ?? accentIndex);", choices.Value);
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

    // Where Enter answers Cancel, Cancel stays gray and its style marks it, and the destructive answer takes the danger red.
    [Fact]
    public void ReplacePromptKeepsCancelGray()
    {
        string source = Read("Controls", "ConfirmDialog.xaml.cs");
        Match method = Regex.Match(source, @"public void DefaultToCancel\(\)\s*\{.*?\n        \}", RegexOptions.Singleline);
        Assert.True(method.Success, "DefaultToCancel was not found.");
        Assert.Contains("CancelButton.IsDefault = true;", method.Value);
        Assert.DoesNotContain("CancelButton.Style", method.Value);
        Assert.Contains("DangerButton.Paint(OkButton);", method.Value);
        // KillerPDF's own prompts do the same.
        Assert.Contains("UiKit.Make(label, accent && !danger)", Read("Controls", "KillerDialog.cs"));
        Assert.Contains("var cancel = UiKit.Make(L(\"Str_Btn_Cancel\"), accent: false);", Read("Controls", "ImportReviewDialog.cs"));
    }

    // The red button is filled, as the accent one is, from the kit's keys, and it follows the pointer and the theme by itself.
    [Fact]
    public void TheRedButtonIsFilledFromTheKitsKeys()
    {
        string kit = Read("Controls", "UiKit.cs");
        foreach (string key in new[] { "DangerFillFaceBrush", "DangerFillTextBrush" })
        {
            Assert.Contains($"\"{key}\"", kit);
            Assert.Contains($"theme[\"{key}\"]", Read("Controls", "MarkerStroke.cs"));
        }
        Assert.Contains("Red ? \"Danger\"", kit);
        foreach (string state in new[] { "DangerHoverTintBrush", "DangerPressTintBrush" })
            Assert.Contains($"theme[\"{state}\"]", Read("Controls", "MarkerStroke.cs"));
    }

    // Checkbox and radio wells are a dark see-through fill on every ordinary theme, and the rows carry no grain.
    [Fact]
    public void CheckAndRadioWellsAreDarkWithoutGrain()
    {
        string theme = Read("Services", "ThemeManager.cs");
        Assert.DoesNotContain("SetIfAbsent(\"RadioWellBrush\", Transparent);", theme);
        Assert.Contains("combined[\"RadioWellBrush\"] = well;", theme);
        Assert.Contains("SetIfAbsent(\"CheckBoxBackgroundBrush\", combined[\"RadioWellBrush\"]);", theme);
        foreach (string file in new[] { Read("Controls", "Controls.xaml"), Read("Shell", "MainWindow.xaml") })
        {
            Assert.DoesNotContain("CheckGrain", file);
            Assert.DoesNotContain("RadioGrain", file);
        }
    }

    // Deleting something is never the inviting accent button.
    [Theory]
    [InlineData("Controls", "ImageAssetPickerDialog.cs", "Str_ImageAsset_DeleteConfirm")]
    [InlineData("Controls", "MacroDialog.cs", "Str_Macro_DeleteConfirm")]
    [InlineData("Shell", "SidebarOutline.cs", "Str_Bm_DeleteAllConfirm")]
    [InlineData("Shell", "SidebarOutline.cs", "Str_Bm_DeleteMulti")]
    [InlineData("Shell", "About.Extras.cs", "Str_ClearDataConfirm")]
    [InlineData("Shell", "DocumentTools.cs", "Str_DataMerge_Overwrite")]
    [InlineData("Shell", "GuidedTasks.cs", "Str_Guided_Replace")]
    [InlineData("Shell", "PageOperations.cs", "Str_Split_ReplaceExisting")]
    [InlineData("Controls", "CertificateCatalogDialog.cs", "Str_CertCatalog_RemovePrompt")]
    [InlineData("Controls", "TextFieldPresetsDialog.cs", "Str_FieldPreset_Replace")]
    [InlineData("Shell", "DataExchange.cs", "Str_Dlg_OverwriteMsg")]
    [InlineData("Shell", "FileOperations.cs", "Str_ExportImg_Suffix")]
    public void DeletePromptsPaintTheActionRed(string folder, string file, string question)
    {
        string source = Read(folder, file);
        int asked = source.IndexOf($"\"{question}\"", StringComparison.Ordinal);
        Assert.True(asked > 0, $"{question} was not found.");
        string prompt = source[asked..source.IndexOf("!= MessageBoxResult.Yes", asked, StringComparison.Ordinal)];
        Assert.Contains("destructive: true)", prompt);
        // Enter answers No, except where Undo brings the thing back.
        Assert.Equal(question.StartsWith("Str_Bm_", StringComparison.Ordinal), prompt.Contains("defaultResult: MessageBoxResult.Yes", StringComparison.Ordinal));
    }

    // The dialogs' main button is filled with the accent, as the kit's PrimaryButton, and Delete Pages' is red.
    [Fact]
    public void TheMainButtonIsFilledWithTheAccent()
    {
        string kit = Read("Controls", "UiKit.cs");
        foreach (string key in new[] { "\"PrimaryButtonFaceBrush\"", "\"PrimaryButtonTextBrush\"", "_accent ? \"PrimaryButton\"", "tints + \"HoverTintBrush\"", "tints + \"PressTintBrush\"" })
            Assert.Contains(key, kit);
        Assert.Contains("UiKit.Danger(UiKit.Make(L(\"Str_Lbl_Delete\"), accent: false))", Read("Controls", "DeletePagesDialog.cs"));
    }

    // A message box whose Enter is moved onto the safe answer paints the action it was moved off in the danger red.
    [Fact]
    public void SafeDefaultPromptPaintsTheActionRed()
    {
        string source = Read("Controls", "KillerDialog.cs");
        Match maker = Regex.Match(source, @"Button MakeBtn\(string label, MessageBoxResult res, bool accent = false\)\s*\{.*?\n            \}", RegexOptions.Singleline);
        Assert.True(maker.Success, "KillerDialog.Show's MakeBtn was not found.");
        Assert.Contains("bool danger = accent && (destructive || !isDefault);", maker.Value);
        Assert.Contains("if (danger) UiKit.Danger(btn);", maker.Value);
    }

    // The danger style lives in the kit, and App Settings uses it instead of a private copy.
    [Fact]
    public void ClearAllDataUsesTheSharedDangerStyle()
    {
        Assert.Contains("public static Button Danger(Button button)", Read("Controls", "UiKit.cs"));
        string settings = Read("Controls", "AppSettingsDialog.cs");
        Assert.Contains("UiKit.Danger(ClearData);", settings);
        Assert.DoesNotContain("private static void Danger(", settings);
    }

    // Guided tasks gave its first button a margin of its own, and the buttons beside it stretched to match.
    [Fact]
    public void ButtonsInARowAreTheSameHeight()
    {
        Match row = Regex.Match(Read("Controls", "UiKit.cs"), @"public static StackPanel ButtonRow\(.*?\n        \}", RegexOptions.Singleline);
        Assert.True(row.Success, "UiKit.ButtonRow was not found.");
        Assert.Matches(@"\n\s*buttons\[i\]\.Margin = new Thickness\(i > 0 \? 8 : 0, 0, 0, 0\);", row.Value);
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
