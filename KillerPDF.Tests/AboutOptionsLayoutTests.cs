using System.IO;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

// The About card shows what the app is. Every app-wide setting it used to carry lives in App Settings, the window
// behind the rail gear and Ctrl+, (Steve 2026-11-27).
public sealed class AboutOptionsLayoutTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument Window()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        return XDocument.Load(Path.Combine(dir!.FullName, "Shell", "MainWindow.xaml"));
    }

    private static XElement Named(XDocument xaml, string name) =>
        xaml.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

    // The SHA line sets the card width and the tagline wraps to it, so it must be monospace: a proportional
    // font made every build's hash a different width and the tagline rows shifted with it (Steve 2026-11-23).
    [Fact]
    public void ShaLineIsMonospaceSoTheCardWidthNeverShifts()
    {
        Assert.Equal("Consolas", (string?)Named(Window(), "AboutSha256Block").Attribute("FontFamily"));
    }

    [Theory]
    [InlineData("AboutStartupUpdateCheck")]
    [InlineData("AboutWhatsNewCheck")]
    [InlineData("AboutCloseToTray")]
    [InlineData("LinkConfirmCheck")]
    [InlineData("NoRecentCheck")]
    [InlineData("RestoreSessionCombo")]
    public void TheAboutCardCarriesNoSettings(string name)
    {
        Assert.DoesNotContain(Window().Descendants(), e => (string?)e.Attribute(X + "Name") == name);
    }

    // The footer version opens About on a click and on Enter or Space. The kit's VersionClick is a mouse event, so
    // binding it in XAML to the RoutedEventArgs handler made MainWindow fail to load at startup. The kit link's Click
    // covers the mouse and the keys.
    [Fact]
    public void TheFooterVersionOpensAboutThroughTheLinkClick()
    {
        Assert.Null(Named(Window(), "FooterVersionCell").Attribute("VersionClick"));
        Assert.Contains("FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);",
            ShellSource.Read("Shell", "MainWindow.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("private void VersionLabel_Click(object sender, RoutedEventArgs e)",
            ShellSource.Read("Shell", "About.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ClearAllDataLeftTheAboutCard()
    {
        Assert.DoesNotContain(Window().Descendants(), e => (string?)e.Attribute("Click") == "AboutClearData_Click");
    }

    // The gear sits at the very bottom of the rail, below Theme, with Theme's look.
    [Fact]
    public void TheGearIsTheBottomRailButton()
    {
        XDocument xaml = Window();
        XElement gear = Named(xaml, "SettingsButton");
        Assert.Equal("SettingsButton_Click", (string?)gear.Attribute("Click"));
        XElement theme = Named(xaml, "ThemeButton");
        Assert.Same(theme.Parent, gear.Parent);
        Assert.Same(theme, gear.ElementsBeforeSelf().Last());
        Assert.Equal((string?)theme.Attribute("Width"), (string?)gear.Attribute("Width"));
        Assert.Equal((string?)theme.Attribute("Height"), (string?)gear.Attribute("Height"));
        string layout = ShellSource.Read("Shell", "SidebarLayout.cs");
        Assert.Contains("{ SettingsButton, ThemeButton,", layout, StringComparison.Ordinal);
    }

    [Fact]
    public void CtrlCommaOpensAppSettings()
    {
        string keys = ShellSource.Read("Shell", "KeyboardShortcuts.cs");
        string branch = ShellSource.Between(keys, "else if (key == Key.OemComma && mods == ModifierKeys.Control)", "else if");
        Assert.Contains("ShowAppSettings();", branch, StringComparison.Ordinal);
        Assert.Matches("B\\(\"%ctrl%\\+,\",\\s*\"Str_Settings_Title\"", ShellSource.Read("Services", "ShortcutTable.cs"));
    }

    // Every box the dialog shows is bound to the value the About card used to hold, and its click goes to the same
    // handler, so moving the rows changed nothing about what a setting does.
    [Theory]
    [InlineData("StartupUpdateCheck", "AboutStartupUpdateCheck_Click")]
    [InlineData("WhatsNew", "AboutWhatsNewCheck_Click")]
    [InlineData("CloseToTray", "AboutCloseToTray_Click")]
    [InlineData("ClearData", "AboutClearData_Click")]
    public void EachSettingKeepsItsHandler(string control, string handler)
    {
        string wiring = ShellSource.Read("Shell", "AppSettings.cs");
        Assert.Contains($"dlg.{control}.Click += {handler};", wiring, StringComparison.Ordinal);
    }

    // App Settings opens before the About card ever has (a cold Ctrl+,), from another window, or right after Clear
    // all Data. Every value it binds must be read from the settings each time it opens, not left at a new() box's
    // unchecked default.
    [Fact]
    public void EveryBoundValueIsReadFreshWhenTheWindowOpens()
    {
        string wiring = ShellSource.Read("Shell", "AppSettings.cs");
        string sync = ShellSource.Between(wiring, "private void SyncAppSettingsValues()", "private void SettingsButton_Click");
        string show = ShellSource.Between(wiring, "internal void ShowAppSettings()", "private static void Bind(");
        var bound = System.Text.RegularExpressions.Regex.Matches(show, @"Bind\(dlg\.\w+, (\w+)\);");
        Assert.NotEmpty(bound);
        foreach (System.Text.RegularExpressions.Match m in bound)
        {
            string value = m.Groups[1].Value;
            bool read = sync.Contains(value + ".IsChecked = ", StringComparison.Ordinal)
                || (value == "AboutWhatsNewCheck" && sync.Contains("SyncWhatsNewChecks();", StringComparison.Ordinal));
            Assert.True(read, $"SyncAppSettingsValues never reads {value}");
        }
        Assert.Contains("SyncRestoreSessionChoice();", sync, StringComparison.Ordinal);
        string beforeShow = show[..show.IndexOf("dlg.ShowDialog();", StringComparison.Ordinal)];
        Assert.Contains("SyncAppSettingsValues();", beforeShow, StringComparison.Ordinal);
    }

    // A "don't ask again" box turned the quit prompt's tab question and the rasterize warning off with no way back
    // but Clear all Data (Steve 2026-11-28). App Settings shows both as Behavior rows, ticked while the prompt shows,
    // reads them from the same settings the prompts check, and writes only on a click.
    [Fact]
    public void TurnedOffPromptsCanBeTurnedBackOn()
    {
        string wiring = ShellSource.Read("Shell", "AppSettings.cs");
        Assert.Contains("AskOpenTabsOffSetting = \"RememberChoiceLocked\"", wiring, StringComparison.Ordinal);
        Assert.Contains("RasterWarnOffSetting = \"RotateWarnAck\"", wiring, StringComparison.Ordinal);
        Assert.Contains("App.GetSetting(\"RememberChoiceLocked\") != \"1\"", ShellSource.Read("Shell", "WindowChrome.cs"), StringComparison.Ordinal);
        Assert.Contains("App.GetSetting(\"RotateWarnAck\") != \"1\"", ShellSource.Read("Shell", "Rotate.cs"), StringComparison.Ordinal);
        string sync = ShellSource.Between(wiring, "private void SyncAppSettingsValues()", "private void SettingsButton_Click");
        Assert.Contains("AskOpenTabsCheck.IsChecked = App.GetSetting(AskOpenTabsOffSetting) != \"1\";", sync, StringComparison.Ordinal);
        Assert.Contains("RasterWarnCheck.IsChecked = App.GetSetting(RasterWarnOffSetting) != \"1\";", sync, StringComparison.Ordinal);
        Assert.Contains("dlg.AskOpenTabs.Click += (_, _) => App.SetSetting(AskOpenTabsOffSetting, dlg.AskOpenTabs.IsChecked == true ? \"0\" : \"1\");", wiring, StringComparison.Ordinal);
        Assert.Contains("dlg.RasterWarn.Click += (_, _) => App.SetSetting(RasterWarnOffSetting, dlg.RasterWarn.IsChecked == true ? \"0\" : \"1\");", wiring, StringComparison.Ordinal);

        string dialog = ShellSource.Read("Controls", "AppSettingsDialog.cs");
        Assert.Contains("Rows(CloseToTray, ShowShortcuts, LinkConfirm, AskOpenTabs, RasterWarn, Animations, startToolRow)", dialog, StringComparison.Ordinal);
    }

    // Two columns: seven Behavior rows on the left, Startup's three rows and Privacy's
    // one on the right, and one button row under both, the data buttons at the left and Close at the right.
    [Fact]
    public void TheColumnsBalance()
    {
        string dialog = ShellSource.Read("Controls", "AppSettingsDialog.cs");
        Assert.Contains("Column(Heading(\"Str_Settings_Behavior\"), Rows(CloseToTray, ShowShortcuts, LinkConfirm, AskOpenTabs, RasterWarn, Animations, startToolRow))", dialog, StringComparison.Ordinal);
        Assert.Contains("Column(Heading(\"Str_Settings_Startup\"), Rows(StartupUpdateCheck, WhatsNew, restoreRow), privacy, Rows(NoRecent))", dialog, StringComparison.Ordinal);
        Assert.Contains("Heading(\"Str_Settings_Privacy\")", dialog, StringComparison.Ordinal);
        Assert.Contains("footer.Children.Add(ForgetSites);", dialog, StringComparison.Ordinal);
    }

    // The sync sets the link box from the settings; that must not write the value straight back, or Clear all Data
    // leaves a ConfirmLinks entry in the store it just emptied.
    [Fact]
    public void SyncingTheLinkBoxWritesNothing()
    {
        string panel = ShellSource.Read("Shell", "SettingsPanel.cs");
        string handler = ShellSource.Between(panel, "private void LinkConfirmCheck_Toggled(", "private void NoRecentCheck_Toggled(");
        Assert.Contains("App.GetSetting(ConfirmLinksSetting) == \"1\"", handler, StringComparison.Ordinal);
        Assert.Contains("return;", handler, StringComparison.Ordinal);
    }

    // A plain window spaced like Insert Pages and Macros (Steve 2026-11-28): 8 px from the window sides and bottom,
    // 6 px under the title, the two columns 4 px apart, headings 5 px above their rows, no boxes.
    [Fact]
    public void TheDialogIsAPlainWindow()
    {
        string dialog = ShellSource.Read("Controls", "AppSettingsDialog.cs");
        Assert.Contains("new StackPanel { Margin = new Thickness(8, 6, 8, 8) }", dialog, StringComparison.Ordinal);
        Assert.Contains("new DockPanel { Margin = new Thickness(8, 6, 8, 8) }", ShellSource.Read("Controls", "MacroDialog.cs"), StringComparison.Ordinal);
        Assert.Contains("new StackPanel { Margin = new Thickness(8, 6, 8, 8) }", ShellSource.Read("Controls", "InsertPagesDialog.cs"), StringComparison.Ordinal);
        Assert.Contains("new ColumnDefinition { Width = new GridLength(4) }", dialog, StringComparison.Ordinal);
        Assert.Contains("heading.Margin = new Thickness(0, 0, 0, 5);", dialog, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogParts.Well(", dialog, StringComparison.Ordinal);
        Assert.Contains("Title = \"KillerPDF - \" + L(\"Str_Settings_Title\")", dialog, StringComparison.Ordinal);
    }

    // Every dialog sits 8 px from the window's sides and bottom (Steve 2026-11-28): the old 20 px sides and the
    // 16 px chin under the buttons are gone from every dialog body.
    [Fact]
    public void NoDialogKeepsTheOldWideMargins()
    {
        string[] old = ["Thickness(20, 6, 20,", "Thickness(12, 0, 20,", "Thickness(8, 6, 8, 16)"];
        foreach (string file in Directory.GetFiles(Path.Combine(ShellSource.Root(), "Controls"), "*Dialog.cs"))
        {
            string source = File.ReadAllText(file);
            foreach (string margin in old)
                Assert.False(source.Contains(margin, StringComparison.Ordinal), Path.GetFileName(file) + " still has " + margin);
        }
    }

    [Fact]
    public void EveryLanguageNamesTheWindowAndItsGroups()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        foreach (string file in Directory.GetFiles(Path.Combine(dir!.FullName, "Strings"), "*.xaml"))
        {
            string text = File.ReadAllText(file);
            foreach (string key in new[] { "Str_Settings_Title", "Str_Settings_Startup", "Str_Settings_Behavior",
                "Str_Settings_AskOpenTabs", "Str_Settings_RasterWarn", "Str_Settings_Animations", "Str_Settings_Privacy", "Str_Settings_StartTool" })
                Assert.True(text.Contains($"x:Key=\"{key}\"", StringComparison.Ordinal), $"{Path.GetFileName(file)} lacks {key}");
        }
    }
}
