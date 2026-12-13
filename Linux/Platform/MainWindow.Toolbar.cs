// The toolbar, the find bar, the footer and the theme picker are the Windows window's own: the layout is made from its XAML
// (wpf2ava.py) and the behavior is its own code (wpf2cs.py). Here is what that code asks of the rest of the window, and the
// buttons whose features are not ported yet. They keep their place and say so.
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
    private PdfViewer ContentPane => _viewer;

    /// <summary>The window's frame with the title bar on top, then the toolbar, the sidebar and the document, and the footer, in the
    /// Windows window's own rows.</summary>
    private WindowFrame Layout()
    {
        ShowAnyZoom();
        WireToolbarRow();
        WireFooterRow();
        var middle = new Border { Child = BesideSidebar(_viewer) };
        middle.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
        ThemeMotif.SetBaseBrush(middle, "BackgroundBrush"); ThemeMotif.SetPart(middle, MotifPart.Chrome);
        foreach (var (row, part) in new (int, Avalonia.Controls.Control)[] { (1, _toolbarRow), (3, middle), (4, _footerRow) })
        {
            Grid.SetRow(part, row);
            RootGrid.Children.Add(part);
        }
        StartTitleBar();
        return _windowFrame;
    }

    /// <summary>In the Windows window's order. The captions, the tooltips and the saved arrangement need the viewer and its first tab.</summary>
    private void StartToolbar()
    {
        VersionLabel.Text = $"v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        // English, so it keeps its own reading order in a right-to-left window. Mirrored, the © lands at the far end.
        FooterVersionCell.Copyright.FlowDirection = FlowDirection.LeftToRight;
        FlyoutPlacement.UsePane(ContentPane, _windowFrame, SidebarSide.Left);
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
        InitThemePicker();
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

    private void SyncSplitMinWidth() => MinWidth = Math.Max(480, _footerMinimumWidth);
    private void UpdateTabStripFade() => UpdateFooterFade();
    private void FlushAllRenderCaches() => _viewer.FlushAllRenderCachesExt();
    private const bool _comparisonActive = false;
    /// <summary>The tool's options row only docks for now.</summary>
    private const bool ToolMenuFloating = false;
    private void ToggleToolMenuFloating() => NotPorted("The floating tool menu");

    /// <summary>The window's keys for these parts, as Shell/KeyboardShortcuts.cs has them.</summary>
    private Action? ToolbarKey(KeyEventArgs e, bool typing) => (e.KeyModifiers, e.Key) switch
    {
        (KeyModifiers.Control, Key.K) => ToggleToolSearch,
        (KeyModifiers.Control, Key.F) => ToggleSearchBar,
        (KeyModifiers.Control, Key.H) => ShowReplaceBar,
        (KeyModifiers.Control, Key.P) => () => Print_Click(this, e),
        (KeyModifiers.Alt, Key.M) => ToggleToolbarHidden,
        (KeyModifiers.Alt, Key.B) => ToggleToolMenuFloating,
        (KeyModifiers.Alt | KeyModifiers.Shift, Key.G) => _themePicker.ToggleFilmGrain,
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D1) => () => SetIconSize(IconSize.Small),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D2) => () => SetIconSize(IconSize.Large),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D3) => () => SetLabelMode(LabelMode.None),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D4) => () => SetLabelMode(LabelMode.Beside),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D5) => () => SetLabelMode(LabelMode.Under),
        (KeyModifiers.Control | KeyModifiers.Shift, Key.D6) => () => SetLabelMode(LabelMode.Only),
        (KeyModifiers.None, Key.N) when !typing => () => ToggleDocInvert(!ActiveViewer.DocInvert),
        (KeyModifiers.Shift, Key.N) when !typing => () => ToggleInvertImages(!BitmapHelpers.DocInvertImages),
        (KeyModifiers.Alt | KeyModifiers.Shift, _) when _doc is not null => DocumentKey(e.Key),
        _ => null,
    };
    /// <summary>Alt+Shift and a key, for an open document, as Shell/ExpandedShortcuts.cs has them.</summary>
    private Action? DocumentKey(Key key) => key switch
    {
        Key.P => () => EditParagraph(CurrentPageIndex),
        Key.N => TogglePageNavigationButtons,
        Key.A => AddBlankPageAtEnd,
        Key.R => ReversePageOrder,
        Key.T => () => ExportTable(CurrentPageIndex),
        Key.E => () => ExportImages_Click(this, new RoutedEventArgs()),
        Key.Z => () => ReduceFileSize_Click(this, new RoutedEventArgs()),
        Key.C => () => CompressToZip_Click(this, new RoutedEventArgs()),
        Key.F => () => SaveFlattened_Click(this, new RoutedEventArgs()),
        Key.B => () => Merge_Click(this, new RoutedEventArgs()),
        Key.X => () => Split_Click(this, new RoutedEventArgs()),
        Key.V => () => ComparePdf_Click(this, new RoutedEventArgs()),
        Key.D1 => () => MeasureWith(MeasurementKind.Distance),
        Key.D2 => () => MeasureWith(MeasurementKind.Perimeter),
        Key.D3 => () => MeasureWith(MeasurementKind.Area),
        Key.D4 => () => MeasureWith(MeasurementKind.Angle),
        Key.D5 => () => OpenMeasureScale(),
        _ => null,
    };
    private void MeasureWith(MeasurementKind kind)
    {
        ActiveViewer.MeasureMode = kind;
        if (_currentTool == EditTool.Measure) ShowDrawSettings(EditTool.Measure); else SetTool(EditTool.Measure);
    }

    // ---- Buttons whose features are not ported yet ----
    private void Ocr_Click(object sender, RoutedEventArgs e) => NotPorted("Reading scanned pages");
    private void OcrMenu_Click(object sender, RoutedEventArgs e) { e.Handled = true; NotPorted("Reading scanned pages"); }
    private void SaveFlattened_Click(object sender, RoutedEventArgs e) => NotPorted("Saving a flattened copy");
    private void Print_Click(object sender, RoutedEventArgs e) => NotPorted("Printing");
    private void ComparePdf_Click(object sender, RoutedEventArgs e) => NotPorted("Comparing documents");
    private void Merge_Click(object sender, RoutedEventArgs e) => NotPorted("Merging documents");
    private void Split_Click(object sender, RoutedEventArgs e) => NotPorted("Extracting pages");
    private void ToolRotate_Click(object sender, RoutedEventArgs e) => NotPorted("The Transform window");
    private void ToolColorCorrection_Click(object sender, RoutedEventArgs e) => NotPorted("Color correction");
    private void FullScreenRailBtn_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();
    private void ToggleFullScreen() => NotPorted("Full screen");
    private void Install_Click(object sender, RoutedEventArgs e) { }   // the portable link never shows here
    private void ScanToPdf() => NotPorted("Scanning");
    private void ConvertOfficeDocument() => NotPorted("Converting Office files");
    private void CompressToZip_Click(object sender, RoutedEventArgs e) => NotPorted("Saving to a ZIP file");
    private void ExportImages_Click(object sender, RoutedEventArgs e) => NotPorted("Exporting pages as images");
    private void ExportDocument_Click(object sender, RoutedEventArgs e) => NotPorted("Exporting");
    private void ReduceFileSize_Click(object sender, RoutedEventArgs e) => NotPorted("Reducing the file size");
    private void ExportTable(int page) => NotPorted("Exporting a table");
    private void OpenProtectDialog() => NotPorted("Adding a password");
    /// <summary>One window for now, so files asked for in a new one open as tabs.</summary>
    private void OpenInNewWindow(IReadOnlyList<string> files) { foreach (string file in files) OpenInNewTab(file); }
}
