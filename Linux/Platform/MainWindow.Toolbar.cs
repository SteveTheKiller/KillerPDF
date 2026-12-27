// The toolbar, the find bar, the footer and the theme picker are the Windows window's own: the layout is made from its XAML
// (wpf2ava.py) and the behavior is its own code (wpf2cs.py). Here is what that code asks of the rest of the window.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    // ---- The names the shared code has for these controls ----
    private Button _toolPanBtn => ToolPanBtn;
    private Button _toolSelectBtn => ToolSelectBtn;
    private Button _toolTextBtn => ToolTextBtn;
    private Button _toolFormFieldBtn => ToolFormFieldBtn;
    private Button _toolHighlightBtn => ToolHighlightBtn;
    private Button _toolUnderlineBtn => ToolUnderlineBtn;
    private Button _toolDrawBtn => ToolDrawBtn;
    private Button _toolShapeBtn => ToolShapeBtn;
    private Button _toolSignatureBtn => ToolSignatureBtn;
    private Button _toolImageBtn => ToolImageBtn;
    private Button _toolCropBtn => ToolCropBtn;
    private Button _toolRotateBtn => ToolRotateBtn;
    private Button _toolMeasureBtn => ToolMeasureBtn;
    private Button _saveAsBtnRef => SaveAsBtn;
    private Button _closeFileBtnRef => CloseFileBtn;
    private ComboBox _zoomBox => ZoomBox;
    private TextBox _pageJumpBox => PageJumpBox;
    private TextBlock _pageTotalLabel => PageTotalLabel;
    private TextBlock VersionLabel => FooterVersionCell.VersionText;

    /// <summary>The window's frame with the title bar on top, then the toolbar, the sidebar and the document, and the footer, in the
    /// Windows window's own rows.</summary>
    private WindowFrame Layout()
    {
        ShowAnyZoom();
        WireToolbarRow();
        WireFooterRow();
        WireDocumentPanes();
        WireTabDragSheet();
        var middle = new Border { Child = BesideSidebar(_documentPanes) };
        middle.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
        ThemeMotif.SetBaseBrush(middle, "BackgroundBrush"); ThemeMotif.SetPart(middle, MotifPart.Chrome);
        foreach (var (row, part) in new (int, Avalonia.Controls.Control)[] { (1, _toolbarRow), (3, middle), (4, _footerRow) })
        {
            Grid.SetRow(part, row);
            RootGrid.Children.Add(part);
        }
        // As in the Windows window, so the document's shadow lands on the footer. The toolkit cuts a UserControl off at its own edge.
        _footerRow.ZIndex = -1;
        _documentPanes.ClipToBounds = Viewer.ClipToBounds = ViewerB.ClipToBounds = false;
        Grid.SetRowSpan(DragLayer, RootGrid.RowDefinitions.Count);
        RootGrid.Children.Add(DragLayer);   // a tab on its way to the other pane passes over everything
        StartTitleBar();
        return _windowFrame;
    }

    /// <summary>In the Windows window's order. The captions, the tooltips and the saved arrangement need the viewer and its first tab.</summary>
    private void StartToolbar()
    {
        VersionLabel.Text = $"v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        // English, so it keeps its own reading order in a right-to-left window. Mirrored, the © lands at the far end.
        FooterVersionCell.Copyright.FlowDirection = FlowDirection.LeftToRight;
        ToneToolbar();
        InitToolbarStyle();
        Viewer.DocInvert = App.GetSetting("DocInvert") == "1";
        BitmapHelpers.DocInvertImages = App.GetSetting("DocInvertImages") == "1";
        DocInvertBtn.Tag = Viewer.DocInvert ? "on" : null;
        InitToolbarLayout();
        IndexToolbarButtons();
        ApplyToolbarStyle();
        BuildToolSearch();
        ApplyShortcutTooltips();
        BuildShortcutsOverlay();
        FollowShortcutRemapChanges();
        InitThemePicker();
        InitLanguageMenu();
        FollowLanguageOfOtherWindows();
        InitAppSettingsValues();
        SyncAppSettingsValues();
        _about = new Features.About.AboutController(this);
        KillerFamily.Controls.FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
        new KillerFamily.Accessibility.OverlayFocus(this).Track(ShortcutsOverlay, AboutOverlay, WhatsNewOverlay);
        _tray = KillerFamily.Shell.CloseToTray.Attach(this, "KillerPDF", Loc, () => Features.About.AboutController.CloseToTrayEnabled);
        SyncPickerState();
        SetTool(EditTool.Select);
        Loaded += (_, _) => { AdjustZoomBoxWidth(); UpdateFooterFade(); PopulateRecentFilesList(); };
    }

    /// <summary>The zoom box shows zooms that are not in its list, and takes no typing. Windows uses an editable box set to read only;
    /// this toolkit's has no read only, so here it is a plain list with its own line of text. It starts at 100% from here, because a
    /// row marked as selected in the layout would be picked again each time the list opens.</summary>
    private void ShowAnyZoom()
    {
        ZoomBox.IsEditable = false;
        ZoomBox.SelectedItem = ZoomBox.Items.OfType<ComboBoxItem>().First(i => i.Tag as string == "1.0");
        ZoomBox.Text = "100%";
        void Follow() { if (ZoomBox.SelectedItem is ComboBoxItem { Content: string picked }) ZoomBox.Text = picked; }
        ZoomBox.SelectionChanged += (_, _) => Follow();
        foreach (var item in ZoomBox.Items.OfType<ComboBoxItem>())
            item.PropertyChanged += (_, e) => { if (e.Property == ContentControl.ContentProperty) Follow(); };   // another language
        ZoomBox.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<Avalonia.Controls.Presenters.ContentPresenter>("ContentSite") is not { Parent: Avalonia.Controls.Panel place } site) return;
            site.IsVisible = false;
            place.Children.Add(new Avalonia.Controls.TextBlock
            {
                [!Avalonia.Controls.TextBlock.TextProperty] = ZoomBox[!ComboBox.TextProperty], FontSize = 11, Margin = new(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            });
        };
    }

    private void UpdateTabStripFade() => UpdateFooterFade();

    /// <summary>The window's keys for these parts, as Shell/KeyboardShortcuts.cs has them.</summary>
    private Action? ToolbarKey(KeyEventArgs e, bool typing) => (e.KeyModifiers, e.Key) switch
    {
        (KeyModifiers.Control, Key.K) => ToggleToolSearch,
        (KeyModifiers.Control, Key.F) => ToggleSearchBar,
        (KeyModifiers.Control, Key.H) => ShowReplaceBar,
        (KeyModifiers.Control, Key.P) => () => Print_Click(this, e),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.G) => OpenSidebarSigning,
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D) => ShowDocumentToolsPanel,
        // Guided tasks (X) and Macros (M), the document tools with a key of their own (Shell/ExpandedShortcuts.cs).
        (KeyModifiers.Control | KeyModifiers.Shift, _) when ShortcutTable.DocumentToolForDirectKey(e.Key.ToString()) is string tool
            => () => RunDocumentTool(ShortcutTable.DocumentToolKey(tool)),
        (KeyModifiers.Alt, Key.M) => ToggleToolbarHidden,
        (KeyModifiers.Alt, Key.B) => ToggleToolMenuFloating,
        (KeyModifiers.Alt | KeyModifiers.Shift, Key.M) => ToggleToolMenuMinimized,
        (KeyModifiers.Alt, Key.T) => SelectPageTextToMove,
        (KeyModifiers.Alt | KeyModifiers.Shift, Key.G) => _themePicker.ToggleFilmGrain,
        (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, Key.Left) when !_fullScreen => () => SelectSidebarSide(SidebarSide.Left),
        (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, Key.Right) when !_fullScreen => () => SelectSidebarSide(SidebarSide.Right),
        (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, Key.Up) when !_fullScreen => () => SelectSidebarSide(SidebarSide.Top),
        (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, Key.Down) when !_fullScreen => () => SelectSidebarSide(SidebarSide.Bottom),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.OemPlus or Key.Add) => () => ApplyAppScale(_appScale + AppScaleStep, persist: true),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.OemMinus or Key.Subtract) => () => ApplyAppScale(_appScale - AppScaleStep, persist: true),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D0 or Key.NumPad0) => () => ApplyAppScale(1, persist: true),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D1) => () => SetIconSize(IconSize.Small),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D2) => () => SetIconSize(IconSize.Large),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D3) => () => SetLabelMode(LabelMode.None),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D4) => () => SetLabelMode(LabelMode.Beside),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D5) => () => SetLabelMode(LabelMode.Under),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D6) => () => SetLabelMode(LabelMode.Only),
        (KeyModifiers.None, Key.N) when !typing => () => ToggleDocInvert(!ActiveViewer.DocInvert),
        (KeyModifiers.Shift, Key.N) when !typing => () => ToggleInvertImages(!BitmapHelpers.DocInvertImages),
        (KeyModifiers.Alt | KeyModifiers.Shift, _) when ExpandedShortcutGate.Runs(_doc is not null, HasReadingDocument, false, e.Key, e.KeyModifiers) => DocumentKey(e.Key),
        _ => null,
    };
    /// <summary>Alt+Shift and a key, as Shell/ExpandedShortcuts.cs has them.</summary>
    private Action? DocumentKey(Key key) => key switch
    {
        Key.P => () => EditParagraph(CurrentPageIndex),
        Key.N => TogglePageNavigationButtons,
        Key.A => AddBlankPageAtEnd,
        Key.R => ReversePageOrder,
        Key.O => FixPageOrientation,
        Key.S => StraightenScannedPages,
        Key.D => DivideSpreads,
        Key.L => () => RasterizeRegion(CurrentPageIndex),
        Key.T => () => ExportTable(CurrentPageIndex),
        Key.E => () => ExportImages_Click(this, new RoutedEventArgs()),
        Key.Z => () => ReduceFileSize_Click(this, new RoutedEventArgs()),
        Key.C => () => CompressToZip_Click(this, new RoutedEventArgs()),
        Key.F => () => SaveFlattened_Click(this, new RoutedEventArgs()),
        Key.B => () => Merge_Click(this, new RoutedEventArgs()),
        Key.X => () => Split_Click(this, new RoutedEventArgs()),
        Key.V => () => ComparePdf_Click(this, new RoutedEventArgs()),
        Key.W => () => OpenWatchedFolders(this),
        Key.D1 => () => SelectMeasurement(MeasurementKind.Distance),
        Key.D2 => () => SelectMeasurement(MeasurementKind.Perimeter),
        Key.D3 => () => SelectMeasurement(MeasurementKind.Area),
        Key.D4 => () => SelectMeasurement(MeasurementKind.Angle),
        Key.D5 => () => OpenMeasureScale(),
        _ => null,
    };

    private void ShowResult(string text) => SetStatusHeld(text);
    private void Install_Click(object sender, RoutedEventArgs e) { }   // the portable link never shows here
}
