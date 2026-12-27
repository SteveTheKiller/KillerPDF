using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Shell;

public partial class MainWindow
{
    private bool _comparisonActive;
    private bool _comparisonSyncing;
    private string? _comparisonLeftPath;
    private string? _comparisonRightPath;
    // Each side is read under the protection of the pane that shows it, so a file read where it lies
    // under its tab's key compares too.
    private OpenedProtection? _comparisonLeftProtection;
    private OpenedProtection? _comparisonRightProtection;
    private string _comparisonLeftTitle = string.Empty;
    private string _comparisonRightTitle = string.Empty;
    private CancellationTokenSource? _comparisonCts;
    private CancellationTokenSource? _comparisonReportCts;
    private string? _comparisonReport;
    private IReadOnlyList<DifferenceRegion> _comparisonRegions = [];
    private int _comparisonRegionIndex = -1;
    private int _comparisonRegionPage = -1;
    private int _comparisonRegionWidth;
    private int _comparisonRegionHeight;
    private bool _comparisonWasSplit;
    private PdfViewer? _comparisonPreviousFocusedViewer;
    private PdfViewer.DocumentSession? _comparisonPreviousLeftSession;
    private PdfViewer.DocumentSession? _comparisonPreviousRightSession;
    private ComparisonViewState _comparisonPreviousLeftView;
    private ComparisonViewState _comparisonPreviousRightView;

    private void ComparePdf_Click(object? sender, RoutedEventArgs e)
    {
        if (_comparisonActive)
        {
            EndComparison(closeSplit: true);
            return;
        }

        PdfViewer.ComparisonDocument? source = ActiveViewer.ActiveComparisonDocumentExt();
        if (source is null)
        {
            SetStatus(Loc("Str_Compare_OpenOriginal"));
            return;
        }

        // Keep the overflow entry visible while its comparison choices are open.
        // Otherwise the parent click handler closes the anchor and dismisses both menus.
        if (ReferenceEquals(sender, MiCompare)) e.Handled = true;
        ShowComparisonMenu(sender is MenuItem or System.Windows.Controls.Primitives.ButtonBase ? (FrameworkElement)sender : ComparePdfBtn, source.Value);
    }

    private void ShowComparisonMenu(FrameworkElement anchor, PdfViewer.ComparisonDocument source)
    {
        var menu = MakeThemedMenu();
        menu.PlacementTarget = anchor;
        menu.Placement = PlacementMode.Bottom;
        // The shortcut anchors to the toolbar button; when it is in the More menu, the menu opens on the page instead
        // of hanging off the window's bottom edge, which is off screen when maximized.
        if (!anchor.IsVisible)
        {
            menu.PlacementTarget = ActiveViewer;
            menu.Placement = PlacementMode.Center;
        }
        if (ReferenceEquals(anchor, MiCompare))
            menu.Closed += (_, _) => OverflowChevron.IsChecked = false;
        PopulateComparisonChoices(menu.Items, source);
        menu.IsOpen = true;
    }

    private MenuItem BuildComparisonContextItem()
    {
        var root = new MenuItem
        {
            Header = Loc("Str_TT_ComparePDFs"),
            InputGestureText = GestureFor("AltShift:V"),
            Icon = BuildComparisonMenuIcon()
        };
        PdfViewer.ComparisonDocument? source = ActiveViewer.ActiveComparisonDocumentExt();
        if (source is null)
            root.IsEnabled = false;
        else
            PopulateComparisonChoices(root.Items, source.Value);
        return root;
    }

    private static Grid BuildComparisonMenuIcon()
    {
        var icon = new Grid { Width = 14, Height = 13 };
        static Border MakeDocument(HorizontalAlignment alignment)
        {
            var line = new System.Windows.Shapes.Rectangle
            {
                Height = 1, Margin = new Thickness(1), VerticalAlignment = VerticalAlignment.Center
            };
            line.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(
                    System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(MenuItem), 1)
            });
            var document = new Border
            {
                Width = 6, Height = 11, HorizontalAlignment = alignment,
                VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(1), Child = line
            };
            document.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(
                    System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(MenuItem), 1)
            });
            return document;
        }
        icon.Children.Add(MakeDocument(HorizontalAlignment.Left));
        icon.Children.Add(MakeDocument(HorizontalAlignment.Right));
        return icon;
    }

    private void PopulateComparisonChoices(ItemCollection items, PdfViewer.ComparisonDocument source)
    {
        var openTabs = Viewer.OpenPdfTabsExt()
            .Concat(ViewerB.OpenPdfTabsExt())
            .Where(item => !string.Equals(Path.GetFullPath(item.OriginalPath), Path.GetFullPath(source.OriginalPath),
                StringComparison.OrdinalIgnoreCase))
            .DistinctBy(item => item.OriginalPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        items.Add(new MenuItem { Header = Loc("Str_Compare_OpenTabs"), IsEnabled = false });
        if (openTabs.Count == 0)
            items.Add(new MenuItem { Header = Loc("Str_Compare_NoOpenTabs"), IsEnabled = false });
        else
            foreach (var tab in openTabs)
            {
                // Doubled for the same reason as the tab overflow menu: a lone underscore
                // in a string MenuItem header is an access-key marker (PdfViewer.TabStrip.cs).
                var item = new MenuItem { Header = tab.Title.Replace("_", "__") };
                item.Click += (_, _) => BeginComparison(source, tab);
                // Each open document shows KillerPDF's document icon in the icon column, which was left empty.
                item.Icon = Services.DocumentIcons.MenuIcon(Services.DocumentIcons.DocumentIcon(tab.OriginalPath), this);
                items.Add(item);
            }

        items.Add(new Separator());
        var browse = MakeMenuItem(Loc("Str_Compare_Browse"), (_, _) => BrowseForComparison(source), glyph: GlyphText(0xE8E5));
        items.Add(browse);
    }

    private void BrowseForComparison(PdfViewer.ComparisonDocument source)
    {

        var dialog = new Controls.FileDialog(Controls.FileDialogMode.Open)
        {
            Filter = Loc("Str_Filter_Pdf") + "|*.pdf",
            Title = Loc("Str_Compare_SelectTitle")
        };
        if (dialog.ShowDialog(this) != true) return;
        if (string.Equals(Path.GetFullPath(source.OriginalPath), Path.GetFullPath(dialog.FileName),
            StringComparison.OrdinalIgnoreCase))
        {
            SetStatus(Loc("Str_Compare_ChooseDifferent"));
            return;
        }

        string path = dialog.FileName;
        BeginComparison(source, new PdfViewer.ComparisonDocument(path, path, Path.GetFileName(path)));
    }

    private void BeginComparison(PdfViewer.ComparisonDocument source,
        PdfViewer.ComparisonDocument comparison)
    {
        _comparisonWasSplit = _isSplit;
        _comparisonPreviousFocusedViewer = ActiveViewer;
        FocusPane(Viewer);
        _comparisonPreviousLeftSession = Viewer.ActiveSessionExt;
        _comparisonPreviousLeftView = Viewer.CaptureComparisonViewStateExt();
        if (_comparisonWasSplit)
        {
            FocusPane(ViewerB);
            _comparisonPreviousRightSession = ViewerB.ActiveSessionExt;
            _comparisonPreviousRightView = ViewerB.CaptureComparisonViewStateExt();
        }
        _comparisonActive = false;
        _comparisonLeftPath = source.WorkingPath;
        // Pane B opens the other document from its saved file, so the diff reads that file too; the
        // tab's working copy may carry unsaved page edits that the right pane would not show.
        _comparisonRightPath = comparison.OriginalPath;
        _comparisonLeftTitle = source.Title;
        _comparisonRightTitle = comparison.Title;

        if (!_isSplit) OpenSplit();
        FocusPane(Viewer);
        if (!string.Equals(Viewer.CurrentFilePathExt, source.WorkingPath, StringComparison.OrdinalIgnoreCase))
            Viewer.OpenInNewTabExt(source.OriginalPath);
        FocusPane(ViewerB);
        ViewerB.OpenInNewTabExt(comparison.OriginalPath);
        if (ViewerB.PageCountExt == 0)
        {
            FocusPane(Viewer);
            EndComparison(closeSplit: false);
            return;
        }
        FocusPane(Viewer);
        _comparisonLeftProtection = Viewer.ProtectionRef;
        _comparisonRightProtection = ViewerB.ProtectionRef;

        _comparisonActive = true;
        _comparisonReport = null;
        ComparePdfBtn.Tag = "on";
        ComparePdfBtn.ToolTip = Loc("Str_TT_ExitComparison");
        ComparisonFilesText.Text = $"{source.Title}  ↔  {comparison.Title}";
        ComparisonResultText.Text = Loc("Str_Compare_Comparing");
        WireComparisonBarDock();
        ComparisonBar.Visibility = Visibility.Visible;
        // A fade and no slide: both documents are being laid out below it, and a slide would lay them out again at every step.
        Anim.FadeIn(ComparisonBar);
        BalanceComparisonPanes();
        int page = Math.Max(0, Viewer.CurrentPageIndex);
        Viewer.EnterComparisonViewExt(page);
        ViewerB.EnterComparisonViewExt(Math.Min(page, Math.Max(0, ViewerB.PageCountExt - 1)));
        // Opening the right document queued its continuous setup on the page it opened at, which
        // runs after the jump above. Jump the right pane again once that open work has run.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            () => AlignComparisonPanes(page));
        _ = RefreshComparisonAsync(page);
    }

    private void AlignComparisonPanes(int page)
    {
        if (!_comparisonActive || ViewerB.PageCountExt == 0) return;
        _comparisonSyncing = true;
        try { ViewerB.NavigateToPageExt(Math.Min(page, ViewerB.PageCountExt - 1)); }
        finally { _comparisonSyncing = false; }
        // The first pass drew the right pane's difference marks before that page was laid out.
        _ = RefreshComparisonAsync(page);
    }

    private void BalanceComparisonPanes()
    {
        if (!_comparisonActive || !_isSplit || _splitAnimating) return;
        ContentPane.UpdateLayout();
        _paneAWidth = (ContentPane.ActualWidth - SplitGutter) / 2;
        ApplyPaneWidths();
        ContentPane.UpdateLayout();
    }

    private void ComparisonClose_Click(object? sender, RoutedEventArgs e)
        => EndComparison(closeSplit: true);

    private void ComparisonPreviousDifference_Click(object? sender, RoutedEventArgs e)
        => CycleComparisonRegion(-1);

    private void ComparisonNextDifference_Click(object? sender, RoutedEventArgs e)
        => CycleComparisonRegion(1);

    private void CycleComparisonRegion(int direction)
    {
        if (!_comparisonActive || _comparisonRegions.Count == 0) return;
        _comparisonRegionIndex = _comparisonRegionIndex < 0
            ? (direction > 0 ? 0 : _comparisonRegions.Count - 1)
            : (_comparisonRegionIndex + direction + _comparisonRegions.Count) % _comparisonRegions.Count;
        ShowSelectedComparisonRegion();
    }

    private void ShowSelectedComparisonRegion()
    {
        Viewer.ShowDifferenceRegionsExt(_comparisonRegionPage, _comparisonRegionWidth,
            _comparisonRegionHeight, _comparisonRegions, _comparisonRegionIndex);
        ViewerB.ShowDifferenceRegionsExt(_comparisonRegionPage, _comparisonRegionWidth,
            _comparisonRegionHeight, _comparisonRegions, _comparisonRegionIndex);
        ComparisonRegionText.Text = $"{_comparisonRegionIndex + 1}/{_comparisonRegions.Count}";
        // The other pane follows this one.
        ActiveViewer.BringDifferenceIntoViewExt(_comparisonRegionPage, _comparisonRegionWidth,
            _comparisonRegionHeight, _comparisonRegions[_comparisonRegionIndex]);
    }

    private void SetComparisonRegions(int page, int width, int height,
        IReadOnlyList<DifferenceRegion> regions)
    {
        _comparisonRegionPage = page;
        _comparisonRegionWidth = width;
        _comparisonRegionHeight = height;
        _comparisonRegions = regions;
        _comparisonRegionIndex = -1;
        ComparisonRegionNavigation.Visibility = regions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ComparisonRegionText.Text = regions.Count > 0 ? $"0/{regions.Count}" : string.Empty;
    }

    private async void ComparisonDetails_Click(object? sender, RoutedEventArgs e)
    {
        if (!_comparisonActive || _comparisonLeftPath is null || _comparisonRightPath is null) return;
        if (_comparisonReport is null)
        {
            ComparisonResultButton.IsEnabled = false;
            _comparisonReportCts?.Cancel();
            _comparisonReportCts?.Dispose();
            _comparisonReportCts = new CancellationTokenSource();
            try
            {
                _comparisonReport = await BuildComparisonReportAsync(
                    _comparisonLeftPath, _comparisonLeftProtection, _comparisonRightPath, _comparisonRightProtection,
                    _comparisonLeftTitle, _comparisonRightTitle,
                    _comparisonReportCts.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                _comparisonReport = string.Format(Loc("Str_Compare_Failed"), ex.Message);
            }
            finally
            {
                ComparisonResultButton.IsEnabled = true;
            }
        }
        if (_comparisonReport is not null)
        {
            ComparisonDetailsText.Text = _comparisonReport;
            ComparisonDetailsPopup.IsOpen = true;
        }
    }

    private void EndComparison(bool closeSplit)
    {
        bool restoreSplit = _comparisonWasSplit;
        PdfViewer? restoreFocus = _comparisonPreviousFocusedViewer;
        PdfViewer.DocumentSession? restoreLeft = _comparisonPreviousLeftSession;
        PdfViewer.DocumentSession? restoreRight = _comparisonPreviousRightSession;
        ComparisonViewState restoreLeftView = _comparisonPreviousLeftView;
        ComparisonViewState restoreRightView = _comparisonPreviousRightView;
        _comparisonActive = false;
        _comparisonSyncing = false;
        _comparisonCts?.Cancel();
        _comparisonCts?.Dispose();
        _comparisonCts = null;
        _comparisonReportCts?.Cancel();
        _comparisonReportCts?.Dispose();
        _comparisonReportCts = null;
        _comparisonReport = null;
        SetComparisonRegions(-1, 0, 0, []);
        _comparisonLeftPath = null;
        _comparisonRightPath = null;
        _comparisonLeftProtection = null;
        _comparisonRightProtection = null;
        Viewer.ClearDifferenceRegionsExt();
        ViewerB.ClearDifferenceRegionsExt();
        ComparePdfBtn.Tag = null;
        ComparePdfBtn.ToolTip = Loc("Str_TT_ComparePDFs");
        ComparisonBar.Visibility = Visibility.Collapsed;
        ComparisonDetailsPopup.IsOpen = false;
        ComparisonFilesText.Text = string.Empty;
        ComparisonResultText.Text = string.Empty;
        if (restoreLeft is not null)
        {
            FocusPane(Viewer);
            Viewer.SwitchToTabExt(restoreLeft);
            Viewer.RestoreComparisonViewStateExt(restoreLeftView);
        }
        if (restoreSplit && restoreRight is not null)
        {
            FocusPane(ViewerB);
            ViewerB.SwitchToTabExt(restoreRight);
            ViewerB.RestoreComparisonViewStateExt(restoreRightView);
        }
        _comparisonPreviousLeftSession = null;
        _comparisonPreviousRightSession = null;
        _comparisonPreviousFocusedViewer = null;
        _comparisonWasSplit = false;

        if (closeSplit && _isSplit && !restoreSplit) CloseSplit();
        else
        {
            if (restoreSplit && ReferenceEquals(restoreFocus, ViewerB)) FocusPane(ViewerB);
            else FocusPane(Viewer);
            SetStatus(Loc("Str_Compare_Ended"));
        }
    }

    private void ComparisonZoomChanged(PdfViewer source)
    {
        if (!_comparisonActive || _comparisonSyncing || !ReferenceEquals(source, ActiveViewer)) return;
        PdfViewer other = ReferenceEquals(source, Viewer) ? ViewerB : Viewer;
        _comparisonSyncing = true;
        try { other.ApplyComparisonZoomExt(source); }
        finally { _comparisonSyncing = false; }
    }

    private void ComparisonScrolled(PdfViewer source, double horizontalRatio, double verticalRatio)
    {
        if (!_comparisonActive || _comparisonSyncing || !ReferenceEquals(source, ActiveViewer)) return;
        PdfViewer other = ReferenceEquals(source, Viewer) ? ViewerB : Viewer;
        _comparisonSyncing = true;
        try { other.ScrollToComparisonPositionExt(source, horizontalRatio, verticalRatio); }
        finally { _comparisonSyncing = false; }
    }

    private void ComparisonPageChanged(PdfViewer source, int pageIndex)
    {
        if (!_comparisonActive || _comparisonSyncing || pageIndex < 0
            || !ReferenceEquals(source, ActiveViewer)) return;
        PdfViewer other = ReferenceEquals(source, Viewer) ? ViewerB : Viewer;
        _comparisonSyncing = true;
        try
        {
            // Continuous scrolling already carries the page and position within it. A second
            // page-jump request would snap that position to the page top after layout.
            if (other.PageCountExt > 0 && !source.CaptureComparisonViewStateExt().View.IsContinuous())
                other.NavigateToPageExt(Math.Min(pageIndex, other.PageCountExt - 1));
        }
        finally { _comparisonSyncing = false; }
        _ = RefreshComparisonAsync(pageIndex);
    }

    private async Task RefreshComparisonAsync(int pageIndex)
    {
        if (!_comparisonActive || _comparisonLeftPath is null || _comparisonRightPath is null) return;
        _comparisonCts?.Cancel();
        _comparisonCts = new CancellationTokenSource();
        CancellationToken token = _comparisonCts.Token;
        try
        {
            string left = _comparisonLeftPath, right = _comparisonRightPath;
            OpenedProtection? leftKey = _comparisonLeftProtection, rightKey = _comparisonRightProtection;
            var result = await Task.Run(() => ComparePagePair(left, leftKey, right, rightKey, pageIndex, token));
            if (token.IsCancellationRequested || !_comparisonActive) return;
            Viewer.ClearDifferenceRegionsExt();
            ViewerB.ClearDifferenceRegionsExt();
            SetComparisonRegions(-1, 0, 0, []);
            if (!result.LeftPresent || !result.RightPresent)
            {
                PdfViewer present = result.LeftPresent ? Viewer : ViewerB;
                int presentPage = Math.Min(pageIndex, Math.Max(0, present.PageCountExt - 1));
                present.ShowMissingComparisonPageExt(presentPage,
                    result.LeftPresent ? Loc("Str_Compare_MissingRight") : Loc("Str_Compare_MissingLeft"));
                SetComparisonStatus(string.Format(Loc("Str_Compare_PageOnlyOne"), pageIndex + 1,
                    result.LeftPresent ? Loc("Str_Compare_Original") : Loc("Str_Compare_Comparison")));
            }
            else if (result.Difference.DimensionsMatch)
            {
                SetComparisonRegions(pageIndex, result.Width, result.Height, result.Difference.Regions);
                Viewer.ShowDifferenceRegionsExt(pageIndex, result.Width, result.Height, result.Difference.Regions);
                ViewerB.ShowDifferenceRegionsExt(pageIndex, result.Width, result.Height, result.Difference.Regions);
                SetComparisonStatus(result.Difference.IsDifferent
                    ? string.Format(Loc(result.PageDimensionsMatch
                            ? "Str_Compare_Changed" : "Str_Compare_ChangedAndDimensions"),
                        pageIndex + 1, result.Difference.ChangedFraction.ToString("P2"))
                    : string.Format(Loc(result.PageDimensionsMatch
                            ? "Str_Compare_NoDifferences" : "Str_Compare_DimensionsDiffer"),
                        pageIndex + 1));
            }
            else SetComparisonStatus(string.Format(Loc("Str_Compare_DimensionsDiffer"), pageIndex + 1));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { SetComparisonStatus(string.Format(Loc("Str_Compare_Failed"), ex.Message)); }
    }

    private void SetComparisonStatus(string text)
    {
        ComparisonResultText.Text = text;
        SetStatus(text);
    }

    private static async Task<string> BuildComparisonReportAsync(
        string leftPath, OpenedProtection? leftKey, string rightPath, OpenedProtection? rightKey,
        string leftTitle, string rightTitle, CancellationToken token)
    {
        var leftInfo = PdfEngineIntegration.ReadPageInformation(leftPath, leftKey);
        var rightInfo = PdfEngineIntegration.ReadPageInformation(rightPath, rightKey);
        int pageCount = Math.Max(leftInfo.Count, rightInfo.Count);
        int changed = 0;
        int missing = 0;
        // Titles, not paths: an open tab is compared through a working copy with a generated name.
        var lines = new List<string>
        {
            string.Format(Loc("Str_CmpRpt_PageCount"), leftTitle, leftInfo.Count),
            string.Format(Loc("Str_CmpRpt_PageCount"), rightTitle, rightInfo.Count),
            string.Empty
        };
        for (int page = 0; page < pageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var result = await Task.Run(() => ComparePagePair(leftPath, leftKey, rightPath, rightKey, page, token));
            token.ThrowIfCancellationRequested();
            if (!result.LeftPresent || !result.RightPresent)
            {
                missing++;
                lines.Add(string.Format(Loc(result.LeftPresent ? "Str_CmpRpt_OnlyOriginal" : "Str_CmpRpt_OnlyComparison"), page + 1));
                continue;
            }
            if (!result.Difference.IsDifferent && result.PageDimensionsMatch) continue;
            changed++;
            var details = new List<string>();
            if (!result.PageDimensionsMatch) details.Add(Loc("Str_CmpRpt_DimensionsDiffer"));
            if (result.Difference.IsDifferent)
            {
                details.Add(string.Format(Loc("Str_CmpRpt_ChangedFraction"), result.Difference.ChangedFraction.ToString("P2")));
                details.Add(string.Format(Loc("Str_CmpRpt_Regions"), result.Difference.Regions.Count));
            }
            lines.Add(string.Format(Loc("Str_CmpRpt_PageLine"), page + 1, string.Join(Loc("Str_CmpRpt_ListSeparator"), details)));
        }
        if (changed == 0 && missing == 0) lines.Add(Loc("Str_CmpRpt_NoDifferences"));
        lines.Insert(3, string.Format(Loc("Str_CmpRpt_Summary"), changed, missing, pageCount - changed - missing));
        lines.Insert(4, string.Empty);
        return string.Join(Environment.NewLine, lines);
    }

    private static (PageDifferenceResult Difference, int Width, int Height,
        bool LeftPresent, bool RightPresent, bool PageDimensionsMatch) ComparePagePair(
        string leftPath, OpenedProtection? leftKey, string rightPath, OpenedProtection? rightKey,
        int pageIndex, CancellationToken token)
    {
        var leftInfo = PdfEngineIntegration.ReadPageInformation(leftPath, leftKey);
        var rightInfo = PdfEngineIntegration.ReadPageInformation(rightPath, rightKey);
        bool leftPresent = pageIndex < leftInfo.Count;
        bool rightPresent = pageIndex < rightInfo.Count;
        if (!leftPresent || !rightPresent)
            return (new PageDifferenceResult(false, 0, 1, []), 1, 1, leftPresent, rightPresent, false);
        if (token.IsCancellationRequested) return CanceledComparison();
        // Both pages render to the left page's normalized size for the pixel comparison; that
        // size says nothing about physical size, which is judged separately below.
        (int lw, int lh) = ComparisonRenderSize(leftInfo[pageIndex]);
        PdfPageInformation leftPage = leftInfo[pageIndex], rightPage = rightInfo[pageIndex];
        bool pageDimensionsMatch = Services.ComparisonGeometry.SameDisplayedSize(
            leftPage.Width, leftPage.Height, leftPage.Rotation,
            rightPage.Width, rightPage.Height, rightPage.Rotation);
        PdfRenderedPage left = PdfPageRenderSession.RenderExactPage(
            leftPath, leftKey, pageIndex, lw, lh, cancellationToken: token)
            ?? throw new InvalidOperationException("The original page could not be rendered.");
        PdfRenderedPage right = PdfPageRenderSession.RenderExactPage(
            rightPath, rightKey, pageIndex, lw, lh, cancellationToken: token)
            ?? throw new InvalidOperationException("The comparison page could not be rendered.");
        return (PdfPageDifference.Compare(
                left.Pixels, lw, lh, right.Pixels, lw, lh), lw, lh,
            true, true, pageDimensionsMatch);
    }

    private static (PageDifferenceResult Difference, int Width, int Height,
        bool LeftPresent, bool RightPresent, bool PageDimensionsMatch) CanceledComparison()
        => (new PageDifferenceResult(true, 0, 0, []), 1, 1, true, true, true);

    private static (int Width, int Height) ComparisonRenderSize(PdfPageInformation page)
    {
        double width = page.Rotation is 90 or 270 ? page.Height : page.Width;
        double height = page.Rotation is 90 or 270 ? page.Width : page.Height;
        const int longEdge = 1600;
        double scale = longEdge / Math.Max(width, height);
        return ((int)Math.Max(1, Math.Round(width * scale)),
                (int)Math.Max(1, Math.Round(height * scale)));
    }
}
