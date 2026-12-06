using System.IO;
using Xunit;

namespace KillerPDF.Tests;

// The dialog is not linked into this project, so this pins its wiring to the tested base.
public sealed class ExportImagesScaleTests
{
    private static string Read(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj")))
            directory = directory.Parent;
        return File.ReadAllText(Path.Combine([directory!.FullName, .. parts]));
    }

    [Fact]
    public void TheRestrictionNoticeIsAnnouncedToScreenReaders()
    {
        string notice = Read("Controls", "Viewer", "PdfViewer.Restriction.cs");
        Assert.Contains("AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Assertive)", notice, StringComparison.Ordinal);
        Assert.Contains("AutomationEvents.LiveRegionChanged", notice, StringComparison.Ordinal);
    }

    [Fact]
    public void AScreenReaderStartsOnTheReadableDocument()
    {
        string api = Read("Controls", "Viewer", "PdfViewer.Api.cs");
        Assert.Contains("AutomationEvents.AutomationFocusChanged", api, StringComparison.Ordinal);
        Assert.Contains("DocSurfacePad.Focus()", api, StringComparison.Ordinal);
        Assert.Contains("FocusDocumentView();", Read("Controls", "Viewer", "PdfViewer.Viewport.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void BothContextMenusOfferTheOwnerPassword()
    {
        string menu = Read("Shell", "ContextMenu.cs");
        // The page menu offers it first: right after the menu is cleared and given its plain or card style.
        int clear = menu.IndexOf("_ctxMenu.Items.Clear();", StringComparison.Ordinal);
        int owner = menu.IndexOf("AddOwnerPasswordItem(_ctxMenu);", StringComparison.Ordinal);
        int firstAdd = menu.IndexOf("_ctxMenu.Items.Add(", clear, StringComparison.Ordinal);
        Assert.True(clear >= 0 && owner > clear && (firstAdd < 0 || owner < firstAdd));
        Assert.Contains("AddOwnerPasswordItem(menu);", menu, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRestrictionNoticeCanBeDismissedAndTheTitleStaysReadOnly()
    {
        string notice = Read("Controls", "Viewer", "PdfViewer.Restriction.cs");
        Assert.Contains("\"OverlayCloseButton\"", notice, StringComparison.Ordinal);
        Assert.Contains("_restrictionDismissed.TryGetValue(_doc", notice, StringComparison.Ordinal);
        Assert.Contains("\"Str_Restricted_TitleSuffix\"", notice, StringComparison.Ordinal);
        Assert.Contains("Str_Restricted_TitleSuffix", Read("Strings", "en-US.xaml"), StringComparison.Ordinal);
    }

    [Fact]
    public void TabCloseIsOnlyRedOnHover()
    {
        string viewer = Read("Controls", "Viewer", "PdfViewer.xaml");
        int tag = viewer.IndexOf("x:Name=\"tabClose\"", StringComparison.Ordinal);
        Assert.Contains("Style=\"{DynamicResource TabCloseButton}\"",
            viewer[tag..viewer.IndexOf("/>", tag, StringComparison.Ordinal)], StringComparison.Ordinal);
        string window = Read("Shell", "MainWindow.xaml");
        int style = window.IndexOf("x:Key=\"TabCloseButton\"", StringComparison.Ordinal);
        string body = window[style..window.IndexOf("</Style>", style, StringComparison.Ordinal)];
        // Hover only turns the X red. The one fill is the press, which every button shares.
        int hover = body.IndexOf("Property=\"IsMouseOver\"", StringComparison.Ordinal);
        string hoverTrigger = body[hover..body.IndexOf("</Trigger>", hover, StringComparison.Ordinal)];
        Assert.DoesNotContain("TargetName=\"Bd\" Property=\"Background\"", hoverTrigger, StringComparison.Ordinal);
        int pressed = body.IndexOf("Property=\"IsPressed\"", StringComparison.Ordinal);
        string pressedTrigger = body[pressed..body.IndexOf("</Trigger>", pressed, StringComparison.Ordinal)];
        Assert.Contains("TargetName=\"Bd\" Property=\"Background\" Value=\"{DynamicResource SelectionBg}\"", pressedTrigger, StringComparison.Ordinal);
        Assert.Equal(2, body.Split("TargetName=\"Bd\" Property=\"Background\"").Length);
        Assert.Contains("<Setter Property=\"Foreground\" Value=\"{DynamicResource DangerRed}\"/>", body, StringComparison.Ordinal);
    }

    [Fact]
    public void OneTimesIsTheRealImageSizeWhenThePageIsOneImage()
    {
        Assert.Contains("OutputPixelDimensions.ScaleBase(", Read("Controls", "ExportImagesDialog.cs"), StringComparison.Ordinal);
        Assert.Contains("engineSession.PageImagePixels(previewPage, _pageRotations)",
            Read("Shell", "FileOperations.cs"), StringComparison.Ordinal);
    }
}
