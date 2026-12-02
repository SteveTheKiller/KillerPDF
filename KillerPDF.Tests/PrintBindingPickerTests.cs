using System.IO;
using Xunit;

namespace KillerPDF.Tests;

// The print window is not linked into this project, so these pin its setup order. The dialog
// itself is exercised by native acceptance on a UI VM.
public sealed class PrintBindingPickerTests
{
    private static string Preview()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj")))
            directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, "Controls", "PrintPreviewWindow.cs"));
    }

    [Fact]
    public void PrintDialogStartsWithSystemDefaultPrinterAndDuplexWhenAvailable()
    {
        string source = Preview();
        Assert.Contains("LocalPrintServer.GetDefaultPrintQueue()", source, StringComparison.Ordinal);
        Assert.DoesNotContain("App.GetSetting(\"PrintPrinter\")", source, StringComparison.Ordinal);
        Assert.Contains("if (_duplexCheck.IsEnabled) _duplexCheck.IsChecked = true;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("App.GetSetting(\"PrintDuplex\")", source, StringComparison.Ordinal);
    }

    [Fact]
    public void PrintChoicesAreRestoredFromProcessSessionWhenDialogReopens()
    {
        string source = Preview();
        Assert.Contains("private static SessionPrintSettings? _sessionPrintSettings;", source, StringComparison.Ordinal);
        Assert.Contains("RestoreSessionPrintSettings();", source, StringComparison.Ordinal);
        Assert.Contains("Closed += (_, _) => SaveSessionPrintSettings();", source, StringComparison.Ordinal);
        Assert.Contains("_driverTicket = saved.DriverTicket?.Clone();", source, StringComparison.Ordinal);
    }

    [Fact]
    public void SavedBindingLoadsIntoTheTicketValueBeforeThePickerShowsIt()
    {
        string source = Preview();
        int restored = source.IndexOf("_duplexShort = App.GetSetting(\"PrintDuplexBinding\") == \"1\";", StringComparison.Ordinal);
        int shown = source.IndexOf("_flipCombo.SelectedIndex = _duplexShort ? 1 : 0;", StringComparison.Ordinal);

        Assert.True(restored >= 0 && shown > restored);
    }

    // UI2-006: the all, odd or even picker had the range box's name, so a screen reader said Pages twice.
    [Fact]
    public void TheOddEvenPickerHasItsOwnAccessibleName()
    {
        string source = Preview();
        Assert.Contains("SetName(_subsetCombo, S(\"Str_Print_OddEvenPages\"))", source, StringComparison.Ordinal);
        Assert.DoesNotContain("SetName(_subsetCombo, S(\"Str_Print_Pages\"))", source, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadedPagesAreMatchedAgainstTheSheetActuallyShown()
    {
        Assert.Contains("bool onCurrentSheet = _shownPages.Contains(index);",
            Preview(), StringComparison.Ordinal);
    }

    [Fact]
    public void ScaleChoicesAreRememberedAndShrinkIsOffered()
    {
        string source = Preview();
        Assert.Contains("S(\"Str_Print_Shrink\")", source, StringComparison.Ordinal);
        Assert.Contains("PrintJobTicket.ShrinkOversized(", source, StringComparison.Ordinal);
        Assert.Contains("App.SetSetting(\"PrintScaleMode\"", source, StringComparison.Ordinal);
        Assert.Contains("App.SetSetting(\"PrintCustomPct\"", source, StringComparison.Ordinal);
        Assert.Contains("App.GetSetting(\"PrintScaleMode\")", source, StringComparison.Ordinal);
    }

    [Fact]
    public void BindingPickerHasTheVisibleLabelAsItsAccessibleName()
    {
        Assert.Contains("System.Windows.Automation.AutomationProperties.SetName(_flipCombo, S(\"Str_Print_FlipOn\"));",
            Preview(), StringComparison.Ordinal);
    }
}
