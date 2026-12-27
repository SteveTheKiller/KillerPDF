using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

public sealed class DocumentTabLayoutTests
{
    [Fact]
    public void VisibleTabsUseTheirOwnLeftAlignedWidth()
    {
        string root = FindRepositoryRoot();
        string source = File.ReadAllText(Path.Combine(root, "Controls", "Viewer", "PdfViewer.TabStrip.cs"));
        var document = XDocument.Load(Path.Combine(root, "Controls", "Viewer", "PdfViewer.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        Assert.Contains("int visibleCount = overflow ? cap : n;", source, StringComparison.Ordinal);
        Assert.Contains("visibleCount * TabCeilingWidth", source, StringComparison.Ordinal);
        Assert.Contains("PaneBorder.BorderThickness = new Thickness(1);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("PaneBorder.BorderThickness = show", source, StringComparison.Ordinal);

        XElement host = document.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == "TabStripHost");
        Assert.Equal("Left", (string?)host.Attribute("HorizontalAlignment"));
        Assert.DoesNotContain(document.Descendants(), element =>
            (string?)element.Attribute(x + "Name") is "TabEdgeLeft" or "TabEdgeRight" or "TabBarRing");
    }

    [Fact]
    public void RetroTabsHaveDistinctFacesAndContinuousPaneJoin()
    {
        string root = FindRepositoryRoot();
        string source = File.ReadAllText(Path.Combine(root, "Controls", "Viewer", "PdfViewer.TabStrip.cs"));
        var document = XDocument.Load(Path.Combine(root, "Controls", "Viewer", "PdfViewer.xaml"));
        // KillerPDF's own 98SE keys (Themes/App) sit beside the kit palette, which owns every key it defines.
        var themes = new[] { Path.Combine(root, "Themes", "App", "98SE.xaml"), Path.Combine(root, "Themes", "98SE.xaml") }
            .Select(XDocument.Load).ToArray();
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        string BrushColor(string key) => (string)themes.Select(theme => theme.Descendants()
            .SingleOrDefault(element => element.Name.LocalName == "SolidColorBrush" &&
                (string?)element.Attribute(x + "Key") == key)).First(element => element != null)!
            .Attribute("Color")!;

        Assert.Equal("#c0c0c0", BrushColor("TabActiveBrush"), ignoreCase: true);
        Assert.Equal("#9f9f9f", BrushColor("TabInactiveBrush"), ignoreCase: true);
        Assert.Equal("#9f9f9f", BrushColor("BgRecentPanel"), ignoreCase: true);
        Assert.Equal("#c0c0c0", BrushColor("FocusedPaneBrush"), ignoreCase: true);
        Assert.Equal("#c0c0c0", BrushColor("BgCanvas"), ignoreCase: true);
        Assert.DoesNotContain("TabBarRing", source, StringComparison.Ordinal);

        XElement join = document.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == "RetroTabJoinLine");
        Assert.Equal("1", (string?)join.Attribute("Height"));
        Assert.Equal("Bottom", (string?)join.Attribute("VerticalAlignment"));
        Assert.Equal("{DynamicResource PaneBorderBrush}", (string?)join.Attribute("Background"));
        Assert.Equal("{DynamicResource RetroTabJoinVisibility}", (string?)join.Attribute("Visibility"));

        XElement innerJoin = document.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == "RetroTabInnerJoin");
        Assert.Equal("1,0,2,-1", (string?)innerJoin.Attribute("Margin"));
        Assert.Equal("{DynamicResource RetroTabJoinVisibility}", (string?)innerJoin.Attribute("Visibility"));
        foreach (string segmentName in new[] { "RetroTabInnerJoinLeft", "RetroTabInnerJoinRight" })
        {
            XElement segment = document.Descendants()
                .Single(element => (string?)element.Attribute(x + "Name") == segmentName);
            Assert.Equal("{DynamicResource BevelLightBrush}", (string?)segment.Attribute("Background"));
        }
        Assert.Contains("UpdateRetroTabInnerJoin", source, StringComparison.Ordinal);
        Assert.Contains("Canvas.SetLeft(RetroTabInnerJoinRight, activeRight)", source, StringComparison.Ordinal);
        Assert.DoesNotContain(document.Descendants(), element =>
            (string?)element.Attribute(x + "Name") == "tabActiveRetroSeamPatch");

        XElement outline = document.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == "tabActiveRetroOuterOutline");
        Assert.Equal("{DynamicResource TabActiveOuterOutlineMargin}", (string?)outline.Attribute("Margin"));
        Assert.Equal("{DynamicResource PaneBorderBrush}", (string?)outline.Attribute("BorderBrush"));
        Assert.Equal("1,1,1,0", (string?)outline.Attribute("BorderThickness"));
        XElement inactiveOutline = document.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == "tabInactiveRetroOuterOutline");
        Assert.Equal("{DynamicResource PaneBorderBrush}", (string?)inactiveOutline.Attribute("BorderBrush"));
        Assert.Equal("1,1,1,0", (string?)inactiveOutline.Attribute("BorderThickness"));

        string ThicknessValue(string key) => themes.Select(theme => theme.Descendants()
            .SingleOrDefault(element => element.Name.LocalName == "Thickness" &&
                (string?)element.Attribute(x + "Key") == key)).First(element => element != null)!.Value;
        // KillerUI e140474: a selected Win98 tab spreads over its neighbors' facing edges.
        Assert.Equal("-8,-4,-6,-4", ThicknessValue("TabActiveOuterOutlineMargin"));
        Assert.Equal("-8,-4,-6,-4", ThicknessValue("TabInactiveOuterOutlineMargin"));
        Assert.Equal("8,4,5,4", ThicknessValue("TabPadding"));
        Assert.Equal("-2,3,-1,0", ThicknessValue("TabActiveMargin"));
        Assert.Equal("0,3,-1,0", ThicknessValue("TabActiveFirstMargin"));
        Assert.Equal("-2,3,-1,0", ThicknessValue("TabActiveLastMargin"));
        Assert.Equal("0,3,-1,0", ThicknessValue("TabActiveOnlyMargin"));
    }

    [Fact]
    public void TabDragCanTearAFreeTabIntoANewWindow()
    {
        string root = FindRepositoryRoot();
        string strip = File.ReadAllText(Path.Combine(root, "Controls", "Viewer", "PdfViewer.TabStrip.cs"));
        string tearOut = File.ReadAllText(Path.Combine(root, "Shell", "TabTearOut.cs"));

        Assert.Contains("Host?.IsOutsideWindow(e) == true", strip, StringComparison.Ordinal);
        Assert.Contains("Host.TearOutTab(this, s)", strip, StringComparison.Ordinal);
        Assert.Contains("MinimumHorizontalDragDistance", strip, StringComparison.Ordinal);
        Assert.Contains("MinimumVerticalDragDistance", strip, StringComparison.Ordinal);
        Assert.Contains("new MainWindow(session)", tearOut, StringComparison.Ordinal);
        Assert.Contains("source.DetachSessionExt(session)", tearOut, StringComparison.Ordinal);
    }

    // BF-A003: a move whose adopt throws puts the tab back where it was, takes it out of the target again,
    // and leaves the source window open, so no document is lost.
    [Fact]
    public void AMoveThatFailsToAdoptPutsTheTabBack()
    {
        string tearOut = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Shell", "TabTearOut.cs"));
        int start = tearOut.IndexOf("internal void MoveTabToWindow(", StringComparison.Ordinal);
        string move = tearOut[start..tearOut.IndexOf("private void AdoptMovedTab(", start, StringComparison.Ordinal)];

        int snapshot = move.IndexOf("var sourceSessions = source.SessionsRef.ToList();", StringComparison.Ordinal);
        int detach = move.IndexOf("source.DetachSessionExt(session);", StringComparison.Ordinal);
        int adopt = move.IndexOf("try { target.AdoptMovedTab(session); }", StringComparison.Ordinal);
        int restore = move.IndexOf("RestoreFailedMove(source, sourceSessions, sourceActive, session, target);", StringComparison.Ordinal);
        int close = move.IndexOf("Close();", StringComparison.Ordinal);
        Assert.True(snapshot >= 0 && snapshot < detach && detach < adopt && adopt < restore && restore < close, move);
        // The failure path returns before the empty-window close.
        Assert.Contains("return;", move[restore..close], StringComparison.Ordinal);

        string rollback = tearOut[tearOut.IndexOf("private static void RestoreFailedMove(", StringComparison.Ordinal)..];
        Assert.Contains("viewer.DetachSessionExt(session)", rollback, StringComparison.Ordinal);
        Assert.Contains("source.SetSessionsExt(sourceSessions, sourceActive)", rollback, StringComparison.Ordinal);
    }

    // A tear-out whose new window fails to show takes the tab back and closes the half-made window.
    [Fact]
    public void ATearOutThatFailsToShowPutsTheTabBack()
    {
        string tearOut = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Shell", "TabTearOut.cs"));
        int start = tearOut.IndexOf("internal void TearOutTab(", StringComparison.Ordinal);
        string body = tearOut[start..tearOut.IndexOf("internal IReadOnlyList<(string Name, Window Window)> OtherDocumentWindows()", start, StringComparison.Ordinal)];

        int snapshot = body.IndexOf("var sourceSessions = source.SessionsRef.ToList();", StringComparison.Ordinal);
        int detach = body.IndexOf("source.DetachSessionExt(session);", StringComparison.Ordinal);
        int show = body.IndexOf("detachedWindow.Show();", StringComparison.Ordinal);
        int restore = body.IndexOf("RestoreFailedMove(source, sourceSessions, sourceActive, session, detachedWindow);", StringComparison.Ordinal);
        int close = body.IndexOf("detachedWindow.Close();", StringComparison.Ordinal);
        Assert.True(snapshot >= 0 && snapshot < detach && detach < show && show < restore && restore < close, body);
        Assert.Contains("catch (Exception error) when (error is not OutOfMemoryException)", body[show..restore], StringComparison.Ordinal);
    }

    // A tab moved out leaves the source showing its next tab. A restored tab that was never clicked has
    // no document yet, so the source must load it, not render an empty pane over a full tab strip.
    [Fact]
    public void TheSourceLoadsADeferredNextTabAfterAMove()
    {
        string tearOut = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Shell", "TabTearOut.cs"));
        Assert.DoesNotContain("source.RenderActiveSessionExt()", tearOut, StringComparison.Ordinal);
        Assert.True(System.Text.RegularExpressions.Regex.Matches(tearOut, @"source\.ShowActiveSessionExt\(\)").Count >= 3, tearOut);
        string api = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Controls", "Viewer", "PdfViewer.TabsApi.cs"));
        int show = api.IndexOf("internal void ShowActiveSessionExt()", StringComparison.Ordinal);
        Assert.True(show >= 0, "ShowActiveSessionExt is missing");
        Assert.Contains("MaterializeDeferred(", api[show..(show + 400)], StringComparison.Ordinal);
    }

    // A window with nothing open keeps its sidebar shut, so one that takes a tab opens it again for the document.
    [Fact]
    public void AWindowThatTakesATabOpensItsSidebar()
    {
        string tearOut = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Shell", "TabTearOut.cs"));
        string adopt = tearOut[tearOut.IndexOf("private void AdoptMovedTab(", StringComparison.Ordinal)..];
        int render = adopt.IndexOf("viewer.RenderActiveSessionExt();", StringComparison.Ordinal);
        int sidebar = adopt.IndexOf("SyncSidebarToDocState(hasDoc: true, startup: false);", StringComparison.Ordinal);
        Assert.True(render >= 0 && sidebar > render, adopt);
    }

    // A language picked in one window is for the whole app, so every other window renews its built text too,
    // and a closed window stops listening.
    [Fact]
    public void ALanguagePickedInOneWindowReachesTheOthers()
    {
        string root = FindRepositoryRoot();
        Assert.Contains("FollowLanguageOfOtherWindows();",
            File.ReadAllText(Path.Combine(root, "Shell", "MainWindow.xaml.cs")), StringComparison.Ordinal);
        string language = File.ReadAllText(Path.Combine(root, "Shell", "Language.Extras.cs"));
        Assert.Contains("LocaleManager.LocaleChanged += ", language, StringComparison.Ordinal);
        Assert.Contains("LocaleManager.LocaleChanged -= ", language, StringComparison.Ordinal);
        Assert.Contains("RelocalizeDynamicUi();", language, StringComparison.Ordinal);
    }

    [Fact]
    public void DragGhostUsesTheLiveTabPreview()
    {
        string root = FindRepositoryRoot();
        var window = XDocument.Load(Path.Combine(root, "Shell", "MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement ghost = window.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == "TabDragGhost");
        Assert.Equal("TabDragPreview", ghost.Name.LocalName);
        Assert.Empty(ghost.Elements());
        Assert.Equal("0.82", (string?)ghost.Attribute("Opacity"));
    }

    [Fact]
    public void OrdinaryTabsMatchKillerShellsTabGeometry()
    {
        string root = FindRepositoryRoot();
        string theme = File.ReadAllText(Path.Combine(root, "Services", "AppTheme.cs"));
        var document = XDocument.Load(Path.Combine(root, "Controls", "Viewer", "PdfViewer.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => document.Descendants()
            .Single(element => (string?)element.Attribute(x + "Name") == name);

        // The tab paddings, margins and active ring are the kit's: KillerPDF no longer states them.
        foreach (string kitKey in new[] { "TabPadding", "TabActivePadding", "TabFocusPadding", "TabFocusFirstPadding",
            "TabFocusLastPadding", "TabFocusOnlyPadding", "TabActiveRingFadeBrush", "TabActiveRingBrush" })
            Assert.DoesNotContain($"\"{kitKey}\"", theme, StringComparison.Ordinal);
        // 98SE keeps its classic corner, title and close x.
        Assert.Contains("Default(\"TabActiveCornerRadius\", compactDialogCaption ? new CornerRadius(2, 2, 0, 0) : new CornerRadius(8, 8, 0, 0));",
            theme, StringComparison.Ordinal);
        Assert.Contains("Default(\"TabTitleFontSize\", compactDialogCaption ? 11.0 : 12.0);", theme, StringComparison.Ordinal);
        Assert.Contains("Default(\"TabCloseFontSize\", compactDialogCaption ? 14.0 : 17.0);", theme, StringComparison.Ordinal);

        XElement tab = Named("tabBd");
        Assert.Equal("{DynamicResource PaneBorderBrush}", (string?)tab.Attribute("DividerBrush"));
        Assert.Equal("Center", (string?)Named("tabContents").Attribute("VerticalAlignment"));
        Assert.Equal("{DynamicResource TabTitleFontSize}", (string?)Named("tabLbl").Attribute("FontSize"));
        Assert.Equal("{DynamicResource TabCloseFontSize}", (string?)Named("tabClose").Attribute("FontSize"));
        Assert.Contains(document.Descendants(), element => element.Name.LocalName == "Setter"
            && (string?)element.Attribute("TargetName") == "tabBd"
            && (string?)element.Attribute("Property") == "CornerRadius"
            && (string?)element.Attribute("Value") == "{DynamicResource TabActiveCornerRadius}");

        // One pane open: the active tab wears the pane's own border, with no accent on its outline (#528).
        XElement lone = document.Descendants().Single(element => element.Name.LocalName == "MultiDataTrigger"
            && element.Descendants().Any(condition => condition.Name.LocalName == "Condition"
                && (string?)condition.Attribute("Binding") == "{Binding PaneDimmed}" && (string?)condition.Attribute("Value") == "False")
            && element.Descendants().Any(condition => condition.Name.LocalName == "Condition"
                && (string?)condition.Attribute("Binding") == "{Binding PaneFocused}"));
        string[] conditions = lone.Descendants().Where(element => element.Name.LocalName == "Condition")
            .Select(condition => $"{(string?)condition.Attribute("Binding")}={(string?)condition.Attribute("Value")}").ToArray();
        Assert.Equal(new[] { "{Binding IsActive}=True", "{Binding PaneFocused}=False", "{Binding PaneDimmed}=False" }, conditions);
        string[] setters = lone.Descendants().Where(element => element.Name.LocalName == "Setter")
            .Select(setter => $"{(string?)setter.Attribute("Property")}={(string?)setter.Attribute("Value")}").ToArray();
        Assert.Equal(new[]
        {
            "BorderThickness={DynamicResource TabFocusThickness}",
            "Padding={DynamicResource TabFocusPadding}",
            "BorderBrush={DynamicResource PaneBorderBrush}",
        }, setters);

        // Split view: the other pane's active tab keeps its accent line, desaturated.
        XElement dimmed = document.Descendants().Single(element => element.Name.LocalName == "DataTrigger"
            && (string?)element.Attribute("Binding") == "{Binding PaneDimmed}" && (string?)element.Attribute("Value") == "True");
        Assert.Contains(dimmed.Elements(), setter => (string?)setter.Attribute("TargetName") == "tabAccentLine"
            && (string?)setter.Attribute("Property") == "Background"
            && (string?)setter.Attribute("Value") == "{DynamicResource TabAccentDimBrush}");

        // The card's corners at the band and the content clip under them follow the tab.
        string strip = File.ReadAllText(Path.Combine(root, "Controls", "Viewer", "PdfViewer.TabStrip.cs"));
        Assert.Contains("CardCorners.AtTabBand(r, tabRadius, firstActive, lastActive, TabsAtBottom)", strip, StringComparison.Ordinal);
        Assert.Contains("ClipToCard(DocPaneContent);", strip, StringComparison.Ordinal);
    }

    [Fact]
    public void ATabThatIsNotOpenShowsTheKitHoverLineInTheAccentLinesPlace()
    {
        string root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "Controls", "Viewer", "PdfViewer.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => document.Descendants().Single(element => (string?)element.Attribute(x + "Name") == name);

        XElement accent = Named("tabAccentLine"), hover = Named("tabHoverLine");
        Assert.Equal("{DynamicResource TabHoverLineBrush}", (string?)hover.Attribute("Background"));
        Assert.Equal("Collapsed", (string?)hover.Attribute("Visibility"));
        foreach (string attribute in new[] { "Height", "VerticalAlignment", "Margin" })
            Assert.Equal((string?)accent.Attribute(attribute), (string?)hover.Attribute(attribute));

        // Shown only while the pointer is on a tab that isn't the open one.
        XElement trigger = document.Descendants().Single(element => element.Name.LocalName == "MultiDataTrigger"
            && element.Descendants().Any(setter => (string?)setter.Attribute("TargetName") == "tabHoverLine"));
        var conditions = trigger.Descendants().Where(element => element.Name.LocalName == "Condition")
            .Select(condition => $"{(string?)condition.Attribute("Binding")}={(string?)condition.Attribute("Value")}").ToArray();
        Assert.Equal(new[] { "{Binding IsMouseOver, ElementName=tabBd}=True", "{Binding IsActive}=False" }, conditions);

        string theme = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
        Assert.Contains("combined[\"TabHoverLineBrush\"] = hover;", theme, StringComparison.Ordinal);
    }

    [Fact]
    public void InactiveTabCloseDoesNotSwitchTheActiveDocument()
    {
        string source = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Controls", "Viewer", "PdfViewer.Tabs.cs"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = source.IndexOf("private void RemoveClosedTab(DocumentSession s)", StringComparison.Ordinal);   // from here to where the open tab's own path begins
        int focus = source.IndexOf("Host?.FocusViewer(this);", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && focus > start);
        string inactiveClose = source[start..focus];

        Assert.Contains("if (!ReferenceEquals(s, _active))", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("if (!ReferenceEquals(s, _active) && s.AsksBeforeClosing)", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("if (res == MessageBoxResult.Cancel) return;", inactiveClose, StringComparison.Ordinal);
        // Save is the one answer that brings the tab forward, because a save works on the live
        // document; Don't Save closes it in the background like a clean tab.
        int save = inactiveClose.IndexOf("if (res == MessageBoxResult.Yes)", StringComparison.Ordinal);
        int switchTab = inactiveClose.IndexOf("SwitchToTab(s);", StringComparison.Ordinal);
        Assert.True(save >= 0 && switchTab > save);
        Assert.Contains("|| !_sessions.Contains(s) || ReferenceEquals(s, _active)) return;", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("if (_sessions.Contains(s)) LetGo(s, fade);\n                return;", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("CancelAndRelease(s.ThumbCts);", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("s.ThumbCts = null;", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("Services.TabRelease.Release(s.Doc, s.Protection);", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("_sessions.Remove(s);", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("_renderLru.Remove(s);", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("s.RenderCache.Clear();", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("s.RenderCacheSize.Clear();", inactiveClose, StringComparison.Ordinal);
        Assert.Contains("ReleaseClosedTab(s);\n            RebuildTabStrip();", inactiveClose, StringComparison.Ordinal);
        foreach (string activeMutation in new[] { "CommitActiveTextBox(", "CancelTransientForSwitch(",
            "CaptureSessionState(", "SetActiveSession(", "ApplySessionState(", "RenderActiveSession(",
            "ShowEmptyState(", "CancelRenderWork(" })
            Assert.DoesNotContain(activeMutation, inactiveClose, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the KillerPDF repository root.");
    }
}
