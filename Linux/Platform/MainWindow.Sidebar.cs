// The sidebar: its layout is made from the Windows window's XAML and its behavior is the Windows window's own code (KEEP
// in wpf2cs.py). Here is what that code asks of the rest of the window, answered for a sidebar on the left with every
// panel but Document tools. That one and the other sides are ported with the features they belong to.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private const double SidebarRailSize = 24, _appScale = 1;
    private const bool _sidebarStripLayout = false;
    private readonly SidebarSide _sidebarSide = SidebarSide.Left;
    private bool _sidebarCollapsed, _sidebarShowingOutlines, _outlinesFitted;
    private double _savedPagesWidth = 180, _savedOutlinesWidth = 300;
    private SidebarTrack _sidebarCol = null!;
    private SidebarPageBinding _sidebarPages = null!;
    private Button _sidebarToggleBtn => SidebarToggleBtn;
    private Border _sidebarBorder => SidebarBorder;
    private readonly Grid MainContentGrid = new();
    private static double SbPx(double logical) => logical;
    private GradientStop PageListFadeTopOuter => FadeStop(0);
    private GradientStop PageListFadeTopInner => FadeStop(1);
    private GradientStop PageListFadeBottomInner => FadeStop(2);
    private GradientStop PageListFadeBottomOuter => FadeStop(3);
    private GradientStop FadeStop(int at) => _pageListEdgeMask!.GradientStops[at];

    private const bool PairedThumbnailsActive = false;
    private void ApplyPageThumbnailLayout() { }

    private Grid BesideSidebar(Avalonia.Controls.Control content)
    {
        var column = new ColumnDefinition { Width = new GridLength(_savedPagesWidth), MinWidth = SidebarRailSize, MaxWidth = SidebarMaxFor(SidebarPanel.Pages) };
        MainContentGrid.ColumnDefinitions.Add(column);
        MainContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _sidebarCol = new SidebarTrack(column);
        _sidebarPages = new SidebarPageBinding(PageList, PageTotalLabel);
        Grid.SetColumn(content, 1);
        MainContentGrid.Children.Add(_sidebar);
        MainContentGrid.Children.Add(content);
        WireSidebar();
        WirePageListEdgeFades();
        OutlineTree.SelectionChanged += (_, _) => OutlineTree_SelectedItemChanged(OutlineTree, new(null!, OutlineTree.SelectedItem!));
        PageList.MouseRightButtonUp += PageList_MouseRightButtonUp;
        SidebarBorder.MouseRightButtonUp += SidebarArea_MouseRightButtonUp;
        SidebarToggleStrip.MouseRightButtonUp += SidebarArea_MouseRightButtonUp;
        SidebarSplitter.PreviewMouseMove += SplitterMoved;   // so the shared drag code has the mouse that moved it
        static void SplitterMoved(object s, System.Windows.Input.MouseEventArgs e) { }
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            var held = e.GetCurrentPoint(this).Properties;
            if (!held.IsXButton1Pressed && !held.IsXButton2Pressed) return;
            NavHistoryGo(held.IsXButton1Pressed); e.Handled = true;
        }, RoutingStrategies.Tunnel);
        if (App.GetSetting("SidebarCollapsed") == "1")
        {
            _sidebarAutoToggling = true;
            try { CollapseSidebarToStrip(); }
            finally { _sidebarAutoToggling = false; }
        }
        SyncSidebarToDocState(hasDoc: false, startup: true);
        return MainContentGrid;
    }

    /// <summary>Opens the sidebar for a document at its full width, before the page is built. Sliding beside a page being built holds up
    /// its first fit, so it shows at 100% first, and every step fits the page again, which takes back a jump made meanwhile.</summary>
    private void OpenSidebarForDocument()
    {
        bool wasCollapsed = _sidebarCollapsed;
        SyncSidebarToDocState(hasDoc: true, startup: false);
        if (!wasCollapsed || _sidebarCollapsed) return;
        _sidebarAnimationGeneration++;   // the slide just started no longer finishes by itself
        _sidebarCol.BeginAnimation(null);
        _sidebarCol.Width = new GridLength(SavedSidebarWidth());
        _sidebarCol.MinWidth = SbPx(SidebarMinOpen);
        EndSidebarSlide();
        UpdateLayout();
    }

    /// <summary>The wheel on the page list, as far a notch as on Windows; the toolkit's own step is shorter.</summary>
    private void PageList_StripWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (FindSidebarDescendant<ScrollViewer>(PageList) is not { } list) return;
        list.ScrollToVerticalOffset(list.VerticalOffset - KillerFamily.Controls.WheelScroll.Step(e.Delta, System.Windows.SystemParameters.WheelScrollLines, list.ViewportHeight));
        e.Handled = true;
    }

    private void OpenSidebarPanel(SidebarPanel panel)
    {
        if (!_sidebarCollapsed && _sidebarPanel == panel) return;   // the menu a second click opens is about the sides, which are not here yet
        switch (panel)
        {
            case SidebarPanel.Pages: SwitchSidebarToPagesTab(); break;
            case SidebarPanel.Outlines: SwitchSidebarToOutlinesTab(); break;
            default: SwitchSidebarToListPanel(panel); break;
        }
        if (_sidebarCollapsed) SidebarToggle_Click(this, new RoutedEventArgs());
        SyncRailPanelButtons();
    }
    /// <summary>In the order of their Alt keys.</summary>
    private IEnumerable<(Button Button, SidebarPanel Panel)> RailPanelButtons() =>
    [
        (SidebarPagesTab, SidebarPanel.Pages), (SidebarOutlinesTab, SidebarPanel.Outlines), (SidebarCommentsTab, SidebarPanel.Comments),
        (SidebarAttachmentsTab, SidebarPanel.Attachments), (SidebarLayersTab, SidebarPanel.Layers), (SidebarSignaturesTab, SidebarPanel.Signatures),
        (SidebarDocumentToolsTab, SidebarPanel.DocumentTools),
    ];
    private void SyncRailPanelAvailability(bool hasDoc)
    {
        foreach (var (button, panel) in RailPanelButtons())
            if (panel is not (SidebarPanel.Outlines or SidebarPanel.DocumentTools)) button.IsEnabled = hasDoc;
        if (!hasDoc) SidebarOutlinesTab.IsEnabled = false;
        RefreshDocumentToolsPanel();
    }

    private void PageList_SelectionChanged(object? sender, SelectionChangedEventArgs e) => ActiveViewer.PageListSelectionChangedExt(PageList, e);
    private void PageJumpBox_KeyDown(object? sender, KeyEventArgs e) => ActiveViewer.PageJumpBoxKeyDownExt(PageJumpBox, e);
    private void PageJumpBox_GotFocus(object? sender, RoutedEventArgs e) => ActiveViewer.PageJumpBoxGotFocusExt(PageJumpBox, e);

    // ---- What the viewer tells the sidebar ----
    bool IViewerHost.SidebarShowingOutlines => _sidebarShowingOutlines;
    void IViewerHost.SwitchSidebarToPagesTab() => SwitchSidebarToPagesTab();
    void IViewerHost.SyncSidebarToDocState(bool hasDoc, bool startup) => SyncSidebarToDocState(hasDoc, startup);
    TreeView IViewerHost.OutlineTree => OutlineTree;
    Button IViewerHost.SidebarOutlinesTab => SidebarOutlinesTab;
    void IViewerHost.RecordNavJump() => RecordNavJump();
    private int _pageToShow = -1;
    /// <summary>Waits for the layout under way. This toolkit's list lays the whole window out again to scroll, which can scroll the document and ask for this again without end.</summary>
    void IViewerHost.EnsureSidebarPageVisible(PdfViewer viewer, int page)
    {
        if (!ReferenceEquals(ActiveViewer, viewer)) return;
        bool waiting = _pageToShow >= 0;
        if (page >= 0) _pageToShow = page;
        if (waiting || page < 0) return;
        KeepPageShown();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            int show = _pageToShow;
            if (show < PageList.Items.Count) PageList.ScrollIntoView(show);
            (_pageKept, _keepsLeft) = (show, 40);
            _pageToShow = -1;   // last, so a request made by that layout does not start another round
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }
    private int _pageKept = -1, _keepsLeft;
    private bool _pageKeepWired;
    /// <summary>A row is short until its picture is drawn, so the rows above the shown page push it out of view as theirs arrive.
    /// It is brought back each time the list's length changes, until the reader scrolls the list. The count ends a list that never settles.</summary>
    private void KeepPageShown()
    {
        if (_pageKeepWired) return;
        _pageKeepWired = true;
        bool asked = false;
        void LetGo(object? sender, RoutedEventArgs e) => _pageKept = -1;
        PageList.AddHandler(PointerWheelChangedEvent, LetGo, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PageList.AddHandler(PointerPressedEvent, LetGo, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PageList.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) =>
        {
            if (asked || _pageKept < 0 || _keepsLeft <= 0 || e.ExtentDelta == default) return;
            asked = true; _keepsLeft--;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                asked = false;
                if (_pageToShow < 0 && _pageKept >= 0 && _pageKept < PageList.Items.Count) PageList.ScrollIntoView(_pageKept);
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        });
    }
    string IViewerHost.PageJumpText { get => PageJumpBox.Text ?? ""; set => PageJumpBox.Text = value; }
    bool IViewerHost.PageJumpEnabled { set { PageJumpBox.IsEnabled = value; SyncPageNavigationButtons(); } }
    string IViewerHost.PageTotalText { set { PageTotalLabel.Text = value; SizePageJumpBox(); SyncPageNavigationButtons(); } }
    void IViewerHost.SelectAllPageJumpText() => PageJumpBox.SelectAll();
    string IViewerHost.GestureFor(string cap) => GestureFor(cap);
}
