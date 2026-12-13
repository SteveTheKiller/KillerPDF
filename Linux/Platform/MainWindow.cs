// The Linux window: KillerPDF's shared viewer with the controls a reader needs. The Windows window's editing, forms,
// signing, printing and scanning panels are ported after this.
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow : Window, IViewerHost, ISearchHost
{
    private readonly PdfViewer _viewer;
    private readonly SearchController _search;
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _fileName = new(), _matches = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(6, 0) };
    private readonly TextBox _zoomBox = new() { Width = 64, TextAlignment = TextAlignment.Center },
        _searchBox = new() { Width = 200 };
    private readonly ComboBox _themes = new() { Width = 120 }, _views = new() { Width = 150 };
    private readonly Border _searchBar = new();
    private readonly Canvas _shortcuts = new();
    private readonly CheckBox _linkConfirm = new() { IsChecked = true };
    private string? _zoomTag;
    private bool _syncing;

    public MainWindow(string[] files)
    {
        Title = "KillerPDF"; Width = 1280; Height = 900; MinWidth = 480; MinHeight = 320;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://KillerPDF/Resources/kp-icon.png")));
        this.SetResourceReference(BackgroundProperty, "BackgroundBrush");
        _viewer = new PdfViewer();
        _search = new SearchController(this);
        _searchBar.Child = _searchBox;
        Content = Layout();
        _viewer.AttachHost(this);
        _viewer.InitTiles();
        _viewer.InitTabStripExt();
        _viewer.EnsureInitialSessionExt();
        if (Enum.TryParse<ViewMode>(App.GetSetting("ViewMode"), out var view)) _viewer.State.Mode = view;
        _views.SelectedIndex = (int)_viewer.State.Mode;
        BuildContextMenu();
        _viewer.WireScrollChanged();
        Controls.LongList.Watch(_viewer.ContinuousHost); Controls.LongList.Watch(_viewer.PageHost);
        Deactivated += (_, _) => { _viewer.EndPanExt(); _viewer.SyncPanCursorExt(); };   // a lost mouse-up must not leave the page stuck to the cursor
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        // The Menu key opens on release, as on Windows: the toolkit takes the release for closing a card that is already up.
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.Key != Key.Apps || e.Source is Avalonia.Controls.TextBox || _ctxMenu.IsOpen) return;
            OpenPageMenuFromKeyboard(); e.Handled = true;
        }, RoutingStrategies.Tunnel);
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
        Opened += (_, _) => { foreach (string file in files) _viewer.OpenInNewTabExt(Path.GetFullPath(file)); };
    }

    private DockPanel Layout()
    {
        Button Tool(string text, string tip, Action act)
        {
            var b = new Button { Content = text, MinWidth = 28, Padding = new(8, 4), Margin = new(1, 0) };
            b.SetResourceReference(ForegroundProperty, "TextBrush"); b.Background = Brushes.Transparent; b.BorderThickness = new(0);
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => act();
            return b;
        }
        foreach (var box in new[] { _zoomBox, _searchBox }) Paint(box);
        foreach (var label in new[] { _status, _matches }) label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        _views.ItemsSource = new[] { "Single page", "Continuous", "Two pages", "Grid", "Two pages continuous" };
        _views.SelectedIndex = (int)_viewer.State.Mode;
        _views.SelectionChanged += (_, _) => { if (!_syncing && _views.SelectedIndex >= 0) _viewer.SetViewMode((ViewMode)_views.SelectedIndex); };
        _themes.ItemsSource = Enum.GetValues<KillerPDF.Services.Theme>().Select(t => t == KillerPDF.Services.Theme.SE98 ? "98SE" : t.ToString()).ToArray();
        _themes.SelectedIndex = (int)ThemeManager.Current;
        _themes.SelectionChanged += (_, _) => { if (!_syncing && _themes.SelectedIndex >= 0) ThemeManager.Apply((Theme)_themes.SelectedIndex); };
        foreach (var box in new[] { _views, _themes }) Paint(box);
        _zoomBox.KeyDown += (_, e) => { if (e.Key == Key.Enter && double.TryParse(_zoomBox.Text?.Trim('%', ' '), out double percent)) { _viewer.SetPickedZoom(percent / 100); e.Handled = true; } };
        _searchBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) _search.Prev(); else _search.Next();
            e.Handled = true;
        };
        _searchBox.TextChanged += (_, _) => _search.Run(_searchBox.Text ?? "");
        _searchBox.PlaceholderText = Loc("Str_Lbl_Search");

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(6), Spacing = 2, Children =
        {
            Tool("New", "New blank document (Ctrl+N)", NewDocument), Tool("Open", "Open a file (Ctrl+O)", Ask), Tool("Save", "Save (Ctrl+S)", SaveInPlace),
            Tool("Save as", "Save under another name (Ctrl+Shift+S)", () => SaveAsWithName(null)),
            Tool("Undo", "Undo (Ctrl+Z)", () => Undo_Click(this, new RoutedEventArgs())), Tool("Redo", "Redo (Ctrl+Y)", () => Redo_Click(this, new RoutedEventArgs())), _views,
            Tool("−", "Zoom out (Ctrl+Minus)", () => Zoom(-1)), _zoomBox, Tool("+", "Zoom in (Ctrl+Plus)", () => Zoom(1)),
            Tool("Width", "Fit the width (Ctrl+2)", () => _viewer.FitToWidth()), Tool("Page", "Fit the page (Ctrl+0)", () => _viewer.FitToPage()),
            _searchBar, Tool("‹", "Previous match (Shift+F3)", _search.Prev), Tool("›", "Next match (F3)", _search.Next), _matches, _themes,
        } };
        var foot = new Border { Child = _status, Padding = new(10, 4), Height = 26 };
        foreach (Border edge in new[] { foot }) edge.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
        var tools = ToolRow();
        DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(tools, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        return new DockPanel { Children = { bar, tools, foot, BesideSidebar(_viewer) } };
    }
    private static void Paint(TemplatedControl box)
    {
        box.SetResourceReference(BackgroundProperty, "TextFieldBrush");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.SetResourceReference(BorderBrushProperty, "PaneBorderBrush");
        box.VerticalAlignment = VerticalAlignment.Center;
    }
    private void OnThemeChanged()
    {
        Avalonia.Application.Current!.RequestedThemeVariant = ThemeManager.Current is KillerPDF.Services.Theme.Light or KillerPDF.Services.Theme.SE98 ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        _syncing = true; _themes.SelectedIndex = (int)ThemeManager.Current; _syncing = false;
    }
    private void Zoom(int way) => _viewer.StepZoomByUser(way > 0);
    private void Ask()
    {
        var picker = new Controls.FileDialog(Controls.FileDialogMode.Open) { Filter = OpenDialogFilter.For(Loc), Title = Loc("Str_Dlg_OpenPdf"), Multiselect = true };
        if (picker.ShowDialog(this) != true) return;
        foreach (string file in picker.FileNames) _viewer.OpenInNewTabExt(file);   // one window for now, so "in a new window" opens tabs too
    }
    private void OnKeys(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control), alt = e.KeyModifiers == KeyModifiers.Alt, typing = e.Source is Avalonia.Controls.TextBox;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift), altShift = e.KeyModifiers == (KeyModifiers.Alt | KeyModifiers.Shift);
        int last = Math.Max(0, _viewer.PageCountExt - 1), page = CurrentPageIndex;
        Action? act = (ctrl, e.Key) switch
        {
            (true, Key.O) when !shift => Ask,
            (true, Key.N) when !shift => NewDocument,
            (true, Key.S) => shift ? () => SaveAsWithName(null) : SaveInPlace,
            (true, Key.Z) when !typing && !shift => () => Undo_Click(this, e),
            (true, Key.Y) when !typing => () => Redo_Click(this, e),
            (true, Key.Z) when !typing => () => Redo_Click(this, e),
            (true, Key.R) when !shift => () => RotatePages_Click(90),
            (true, Key.L) when !shift => () => RotatePages_Click(-90),
            (true, Key.U) when shift => () => RotatePages_Click(180),
            (false, Key.Delete) when !typing && PageList.IsKeyboardFocusWithin && PageList.SelectedItems!.Count > 0 => () => DeletePages(null),
            (true, Key.F) => () => { _searchBox.Focus(); _searchBox.SelectAll(); },
            (true, Key.C) when !typing && HasSelectedText => _viewer.CopySelectedTextExt,
            (true, Key.A) when !typing => _viewer.SelectAllTextExt,
            (true, Key.W) when shift => () => _viewer.CloseOtherTabsExt(),
            (true, Key.Q) when shift => _viewer.CloseAllTabsExt,
            (true, Key.T) when shift => _viewer.ReopenClosedTab,
            (_, Key.Up) when altShift => () => SetTabPlacement(false),
            (_, Key.Down) when altShift => () => SetTabPlacement(true),
            (false, Key.B) when !typing && e.KeyModifiers == KeyModifiers.None => ToggleBookMode,
            (false, Key.F10) when shift && !typing => OpenPageMenuFromKeyboard,
            (true, Key.W) => () => _viewer.CloseTabExt(_viewer.ActiveSessionExt),
            (true, Key.Tab) => () => _viewer.CycleTabExt(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1),
            (true, Key.OemPlus or Key.Add) => () => Zoom(1),
            (true, Key.OemMinus or Key.Subtract) => () => Zoom(-1),
            (true, Key.D0 or Key.NumPad0) => () => _viewer.FitToPage(),
            (true, Key.D2 or Key.NumPad2) => () => _viewer.FitToWidth(),
            (false, Key.F3) => e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _search.Prev : _search.Next,
            (false, Key.F5) => () => _viewer.SetViewMode(ViewMode.Continuous),
            (false, Key.F6) => () => _viewer.SetViewMode(ViewMode.Single),
            (false, Key.F7) => () => _viewer.SetViewMode(ViewMode.TwoPage),
            (false, Key.F8) => () => _viewer.SetViewMode(ViewMode.Grid),
            (false, Key.F9) => () => SidebarToggle_Click(this, new RoutedEventArgs()),
            (_, Key.D1 or Key.NumPad1) when alt && SidebarPagesTab.IsEnabled => () => OpenSidebarPanel(SidebarPanel.Pages),
            (_, Key.D2 or Key.NumPad2) when alt && SidebarOutlinesTab.IsEnabled => () => OpenSidebarPanel(SidebarPanel.Outlines),
            (_, Key.Left) when alt => () => NavHistoryGo(back: true),
            (_, Key.Right) when alt => () => NavHistoryGo(back: false),
            (false, Key.PageDown) when !typing => () => _viewer.NavigateToPageExt(Math.Min(last, page + 1)),
            (false, Key.PageUp) when !typing => () => _viewer.NavigateToPageExt(Math.Max(0, page - 1)),
            (_, Key.Home) when !typing => () => { RecordNavJump(); _viewer.NavigateToPageExt(0); },
            (_, Key.End) when !typing => () => { RecordNavJump(); _viewer.NavigateToPageExt(last); },
            _ => null,
        };
        // A slider, list or button in the tool's options row keeps the keys it uses itself.
        if (act == null && !typing && e.KeyModifiers == KeyModifiers.None && !ToolOptionsBar.OwnsKey(e.Source, e.Key, e.KeyModifiers) && ToolKey(e.Key)) { e.Handled = true; return; }
        if (act == null) return;
        act(); e.Handled = true;
    }

    internal bool ViewIsDrawn => _viewer.ViewIsDrawn;
    /// <summary>One step of the headless check, in the words its script uses.</summary>
    internal string Drive(string verb, string rest)
    {
        switch (verb)
        {
            case "open": _viewer.OpenInNewTabExt(Path.GetFullPath(rest)); break;
            case "page": _viewer.NavigateToPageExt(int.Parse(rest) - 1); break;
            case "zoom": _viewer.SetPickedZoom(double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture)); break;
            case "fit": if (rest == "width") _viewer.FitToWidth(); else _viewer.FitToPage(); break;
            case "view": _viewer.SetViewMode(Enum.Parse<ViewMode>(rest)); break;
            case "theme": ThemeManager.Apply(rest == "98SE" ? KillerPDF.Services.Theme.SE98 : Enum.Parse<KillerPDF.Services.Theme>(rest)); break;
            case "search": _searchBox.Text = rest; break;
            case "next": _search.Next(); break;
            case "scroll": _viewer.PreviewScroller.Offset += new Vector(0, double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture)); break;
            case "sidebar": SidebarToggle_Click(this, new RoutedEventArgs()); break;
            case "panel": OpenSidebarPanel(Enum.Parse<SidebarPanel>(rest)); break;
            case "bookmark": OutlineTree.SelectedItem = rest.Split('/').Select(int.Parse).Aggregate((Items: OutlineTree.Items, Row: (TreeViewItem?)null), (at, i) => (((TreeViewItem)at.Items[i]!).Items, (TreeViewItem)at.Items[i]!)).Row; break;
            case "expand": OutlineExpandCollapseAll_Click(this, new RoutedEventArgs()); break;
            case "history": NavHistoryGo(rest == "back"); break;
            case "new": NewDocument(); break;
            case "openfile": Ask(); break;
            case "save": SaveInPlace(); break;
            case "saveas": SaveAsWithName(null); break;
            case "rotate": RotatePages_Click(int.Parse(rest)); break;
            case "delete": DeletePages(int.Parse(rest) - 1); break;
            case "insert": InsertBlankPage(int.Parse(rest) - 1); break;
            case "duplicate": DuplicatePage(int.Parse(rest) - 1); break;
            case "movepage": MoveSelectedPage(int.Parse(rest)); break;
            case "reverse": ReversePageOrder(); break;
            case "undo": Undo_Click(this, new RoutedEventArgs()); break;
            case "redo": Redo_Click(this, new RoutedEventArgs()); break;
            case "tool": SetTool(Enum.Parse<EditTool>(rest)); break;
            case "close": Close(); break;
            case "closetab": _viewer.CloseTabExt(_viewer.ActiveSessionExt); break;
            case "state": break;
            default: throw new ArgumentException("Unknown check step: " + verb);
        }
        return $"{(_isDirty ? "UNSAVED " : "")}undo {_undoStack.Count} redo {_redoStack.Count} file '{Path.GetFileName(_originalFile)}' page {CurrentPageIndex + 1}/{_viewer.PageCountExt} zoom {_viewer.TrueZoomLevelExt:0.###} {_viewer.State.Mode} offset {_viewer.PreviewScroller.Offset.Y:0} of {_viewer.PreviewScroller.Extent.Height:0} tabs {_viewer.SessionsRef.Count} sidebar {_sidebarCol.ActualWidth:0} {_sidebarPanel} picked {PageList.SelectedIndex + 1} rows {PageList.GetRealizedContainers().Count()} pictures {PageList.GetRealizedContainers().Count(row => row.GetVisualDescendants().OfType<Image>().Any(i => i.Source != null))} matches '{_matches.Text}' status '{_status.Text}'";
    }
}
