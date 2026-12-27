// The Linux window: KillerPDF's shared viewer inside the Windows window's own frame, title bar, toolbar, sidebar and footer.
using Avalonia.Platform;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow : Window, IViewerHost, ISearchHost
{
    private PdfViewer[] Panes => [Viewer, ViewerB];

    internal MainWindow(LaunchTarget[] files) : this(files, null) { }
    internal MainWindow(string[] files) : this([.. files.Select(file => LaunchTarget.FromText(file, File.Exists))], null) { }
    internal MainWindow(PdfViewer.DocumentSession? tornOut) : this([], tornOut) { }

    private MainWindow(LaunchTarget[] files, PdfViewer.DocumentSession? tornOut)
    {
        Title = "KillerPDF"; Width = 1280; Height = 900; MinWidth = 480; MinHeight = 320;
        _ownsWindowGeometry = App.RegisterDocumentWindow(this);
        RestoreWindowBounds();
        RestoreToolSettings();
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://KillerPDF/Resources/kp-icon.png")));
        this.SetResourceReference(BackgroundProperty, "BackgroundBrush");
        ShareGrain();
        ActiveViewer = Viewer;
        Content = Layout();
        InitSplitPanes();
        EnsureInitialSession();
        if (Enum.TryParse<ViewMode>(App.GetSetting("ViewMode"), out var view)) _viewMode = view;
        BuildContextMenu();
        InitTabPlacement();
        LoadSignatures();
        LoadTextStamps();
        foreach (var pane in Panes)
        {
            pane.WireScrollChanged();
            Controls.LongList.Watch(pane.ContinuousHost); Controls.LongList.Watch(pane.PageHost);
        }
        StartToolbar();
        InitAppScale();
        AltDrag.Register();
        foreach (var pane in Panes) { pane.FollowPinch(); pane.FollowTilt(); }
        Deactivated += (_, _) =>
        {
            foreach (var pane in Panes) { pane.EndPanExt(); pane.SyncPanCursorExt(); }   // a lost mouse-up must not leave the page stuck to the cursor
            // Nor a lost key-up a key held down: Space let go in another window would make every click here pan, and an arrow would
            // fold the next nudge into the last one's undo step.
            System.Windows.Input.Keyboard.Down.Clear();
            _heldArrow = Key.None;
        };
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        // The Menu key opens on release, as on Windows: the toolkit takes the release for closing a card that is already up.
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.Key != Key.Apps || e.Source is Avalonia.Controls.TextBox || _ctxMenu.IsOpen) return;
            // In the page list, the focused thumbnail's card, as on Windows.
            if (!OpenPageCardFromKeyboard()) OpenPageMenuFromKeyboard();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => ReleaseKey(e.Key), RoutingStrategies.Tunnel, handledEventsToo: true);
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += MainWindow_Closed;
        Activated += (_, _) => _lastUsed = ++_uses;
        Opened += (_, _) => { OpenStartupTabs(files, tornOut); Controls.Anim.FadeIn(RootGrid); };
        SourceInitialized += (_, _) => KillerFamily.Windowing.WorkAreaFit.Fit(this);
    }

    private void OnThemeChanged()
    {
        Avalonia.Application.Current!.RequestedThemeVariant = ThemeManager.Current is KillerPDF.Services.Theme.Light or KillerPDF.Services.Theme.SE98 ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        ShareGrain();
        ToneToolbar();
        SizeTabBands();
        if (!_fullScreen) ContentPane.Margin = DocPaneInsetMargin();   // 98SE's pane reaches the frame
        SpaceWhatsNewNotes();
        ClipWhatsNewNotes();
        foreach (var pane in Panes)
        {
            pane.RefreshSelectionAccentExt();
            pane.RebuildTabStripExt();   // 98SE has its own face for the pane and its active tab
        }
        // A new font can need more room than the old one, and a label inside a box that keeps its size would stay as wide as before.
        foreach (var part in this.GetVisualDescendants().OfType<Avalonia.Layout.Layoutable>()) part.InvalidateMeasure();
        if (!_kbBuilt) return;
        KbLayer layer = _kbLayer;   // the drawn keyboard takes its colors as it is built
        BuildKeyboardView();
        SetKbLayer(layer);
    }
    /// <summary>Trash Polka's ink sits on the title bar's color in the toolbar; every other theme has the window's there.</summary>
    private void ToneToolbar() => ThemeMotif.SetBaseBrush(ToolbarRowBorder, this.TryFindResource("ThemeMotif") is true ? "TitleBarBrush" : "BackgroundBrush");
    /// <summary>The Windows window has its own copy of the grain brush under this name, and the shared panels ask for it.</summary>
    private void ShareGrain() => Resources["GrainBrushShared"] = Avalonia.Application.Current!.TryFindResource("GrainTileBrush");
    private void Zoom(int way) => ActiveViewer.StepZoomByUser(way > 0);
    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (ArmedKey(e.Key, e.KeyModifiers)) { e.Handled = true; return; }
        if (WhatsNewOwnsKey(e) || HandleSignaturePickerKey(e) ||HandleToolSearchKey(e) || HandleDocumentToolsKey(e)) return;
        // The document's text takes these while it has the keyboard, but a selected mark moves with the arrow keys.
        if (DocumentSurface.Reading(e.Source) is not null && DocumentSurface.IsReadingNavigation(e.Key, e.KeyModifiers)
            && !((SelectionCount() > 0 || ActiveViewer.SourceTextTakesArrows) && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)) return;
        if (AsShortcut(e) is not { } shortcut) return;
        RunKey(shortcut);
        if (shortcut.Handled) e.Handled = true;
    }

    /// <summary>What a key does, once it is the key its command was made with (<see cref="AsShortcut"/>).</summary>
    private void RunKey(KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control), alt = e.KeyModifiers == KeyModifiers.Alt, typing = e.Source is Avalonia.Controls.TextBox;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift), altShift = e.KeyModifiers == (KeyModifiers.Alt | KeyModifiers.Shift);
        // Plain keys belong to the card that covers the page: they scroll it and press its buttons, and change nothing behind it.
        if ((ShortcutsOverlay.IsVisible || AboutOverlay.IsVisible) && !ctrl && (e.KeyModifiers & KeyModifiers.Alt) == 0
            && e.Key is not (Key.Escape or >= Key.F1 and <= Key.F24)) return;
        if (EditKey(e, typing)) { e.Handled = true; return; }
        if (e.Key == Key.Space && !typing) ActiveViewer.SyncPanCursorExt();   // held, it pans; a focused button still gets it
        int last = Math.Max(0, ActiveViewer.PageCountExt - 1), page = CurrentPageIndex;
        // One press is one step, as on Windows: a held key's auto-repeats are taken and do nothing.
        static Action Once(Action step) => () => { if (!System.Windows.Input.Keyboard.Repeating) step(); };
        Action? act = WindowKey(e) ?? ToolbarKey(e, typing) ?? (ctrl, e.Key) switch
        {
            (true, Key.O) when !shift => () => Open_Click(this, e),
            (true, Key.O) => OcrSelectedPagesToClipboard,
            (true, Key.I) when shift => BeginOcrRegion,
            (true, Key.R) when shift => ConvertScanToText,
            (true, Key.N) when !shift => NewDocument,
            (true, Key.N) => MoveActiveTabToNewWindow,
            (true, Key.S) => shift ? () => SaveAsWithName(null) : SaveInPlace,
            (true, Key.Z) when !typing && !shift => Once(() => Undo_Click(this, e)),
            (true, Key.Y) when !typing => Once(() => Redo_Click(this, e)),
            (true, Key.Z) when !typing => Once(() => Redo_Click(this, e)),
            (true, Key.R) when !shift => Once(() => RotatePages_Click(90)),
            (true, Key.L) when !shift => Once(() => RotatePages_Click(-90)),
            (true, Key.U) when shift => Once(() => RotatePages_Click(180)),
            (true, Key.E) when shift => () => ExportDocument_Click(this, e),
            (true, Key.P) when shift => OpenProtectDialog,
            (false, Key.Delete) when !typing && PageList.IsKeyboardFocusWithin && PageList.SelectedItems!.Count > 0 => () => DeletePages(null),
            (false, Key.Delete) when !typing && ActiveViewer.HasSelectedFormFieldExt => ActiveViewer.DeleteSelectedFormFieldExt,
            (false, Key.Delete) when !typing && HasSelectedMark => DeleteSelected,
            (true, Key.C) when !typing && HasSelectedMark => CopySelectedAnnotations,
            (true, Key.C) when !typing && HasSelectedText => ActiveViewer.CopySelectedTextExt,
            (true, Key.X) when !typing && !shift && ActiveViewer.HasSelectedSourceImageExt => CutSelectedSourceImage,
            (true, Key.V) when !typing && _doc is not null => () => PasteInView(page),
            (true, Key.A) when !typing => PageList.IsKeyboardFocusWithin ? PageList.SelectAll : SelectAllInView,
            (true, Key.W) when shift => () => ActiveViewer.CloseOtherTabsExt(),
            (true, Key.Q) when shift => ActiveViewer.CloseAllTabsExt,
            (true, Key.Q) => _tray.Exit,
            (true, Key.D) when !shift => () => DocInfo_Click(this, e),
            (false, Key.F1) when e.KeyModifiers == KeyModifiers.None => ToggleShortcutsCard,
            (true, _) when !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && (e.KeySymbol == "?" || e.Key == Key.OemQuestion) => ToggleShortcutsCard,
            (false, Key.F12) when e.KeyModifiers == KeyModifiers.None => ToggleAboutCard,
            (true, Key.OemComma) when !shift => ShowAppSettings,
            (false, Key.F4) when e.KeyModifiers == KeyModifiers.None => () => DocInfo_Click(this, e),
            (false, Key.F4) when e.KeyModifiers == KeyModifiers.Shift => ShowCurrentFileSize,
            (true, Key.T) when shift => Once(ActiveViewer.ReopenClosedTab),
            (_, Key.Up) when altShift => () => SetTabPlacement(false),
            (_, Key.Down) when altShift => () => SetTabPlacement(true),
            (false, Key.B) when !typing && e.KeyModifiers == KeyModifiers.None => ToggleBookMode,
            (false, Key.F10) when shift && !typing => () => { if (!OpenPageCardFromKeyboard()) OpenPageMenuFromKeyboard(); },
            (false, Key.F10) when e.KeyModifiers == KeyModifiers.None => ToggleSplit,
            (true, Key.W) => () => ActiveViewer.CloseTabExt(ActiveViewer.ActiveSessionExt),
            (true, Key.Tab) => () => ActiveViewer.CycleTabExt(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1),
            (true, Key.OemPlus or Key.Add) => () => Zoom(1),
            (true, Key.OemMinus or Key.Subtract) => () => Zoom(-1),
            // A layout with + or - on a key X does not call plus, equal or minus, such as + over ; on a Japanese keyboard,
            // where Windows still reports the zoom key: what the key types decides.
            (true, _) when !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && e.KeySymbol == "+" => () => Zoom(1),
            (true, _) when !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && e.KeySymbol == "-" => () => Zoom(-1),
            (true, Key.D0 or Key.NumPad0 or Key.D1) => () => ActiveViewer.SetTrueZoom(1),
            (true, Key.D2 or Key.NumPad2) => () => { App.SetSetting("DefaultFitMode", nameof(FitMode.Width)); ActiveViewer.FitToWidth(); },
            (true, Key.D3) => () => { App.SetSetting("DefaultFitMode", nameof(FitMode.Page)); ActiveViewer.FitToPage(); },
            // With Find closed, F3 opens it like Ctrl+F; open, it goes to the next or previous match, as on Windows.
            (false, Key.F3) when _searchBar is not { IsVisible: true } => ToggleSearchBar,
            (false, Key.F3) => () => { if (Search.HasResults) (shift ? (Action)SearchPrevResult : SearchNextResult)(); },
            (false, Key.F5) => () => SetViewMode(ViewMode.Continuous),
            (false, Key.F6) => () => SetViewMode(ViewMode.Single),
            (false, Key.F7) => () => SetViewMode(ViewMode.TwoPage),
            (false, Key.F8) => () => SetViewMode(ViewMode.Grid),
            (false, Key.F11) => ToggleFullScreen,
            (false, Key.F9) when !_fullScreen => () =>SidebarToggle_Click(this, new RoutedEventArgs()),
            (_, >= Key.D1 and <= Key.D7) when alt && RailPanelButtons().ElementAt(e.Key - Key.D1) is { Button.IsEnabled: true } rail => () => OpenSidebarPanel(rail.Panel),
            (_, >= Key.NumPad1 and <= Key.NumPad7) when alt && RailPanelButtons().ElementAt(e.Key - Key.NumPad1) is { Button.IsEnabled: true } rail => () => OpenSidebarPanel(rail.Panel),
            (_, Key.Left) when alt => () => NavHistoryGo(back: true),
            (_, Key.Right) when alt => () => NavHistoryGo(back: false),
            // One page, or one spread in Two-Page view, the way Windows steps (#120).
            (false, Key.PageDown) when !typing => () => ActiveViewer.NavigatePageStep(1),
            (false, Key.PageUp) when !typing => () => ActiveViewer.NavigatePageStep(-1),
            (_, Key.Home) when !typing => () => { ActiveViewer.CancelPaginationWaitExt(); RecordNavJump(); ActiveViewer.NavigateToPageExt(0); },
            (_, Key.End) when !typing => () =>
            {
                // A book still being paginated has its last page once pagination ends.
                var viewer = ActiveViewer;
                if (viewer.GoToPageWhenPaginatedExt(0, end => { if (ActiveViewer == viewer) { RecordNavJump(); viewer.NavigateToPageExt(end); } }, last: true)) return;
                RecordNavJump(); viewer.NavigateToPageExt(last);
            },
            _ => null,
        };
        // A slider, list or button in the tool's options row keeps the keys it uses itself.
        if (act == null && !typing && e.KeyModifiers == KeyModifiers.None && !ToolOptionsBar.OwnsKey(e.Source, e.Key, e.KeyModifiers) && TryToolShortcut(e.Key)) { e.Handled = true; return; }
        if (act == null) return;
        act(); e.Handled = true;
    }

    internal bool ViewIsDrawn => ActiveViewer.ViewIsDrawn;
    /// <summary>One step of the headless check, in the words its script uses.</summary>
    internal string Drive(string verb, string rest)
    {
        switch (verb)
        {
            case "open": ActiveViewer.OpenInNewTabExt(Path.GetFullPath(rest)); break;
            case "page": ActiveViewer.NavigateToPageExt(int.Parse(rest) - 1); break;
            case "zoom": ActiveViewer.SetPickedZoom(double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture)); break;
            case "fit": if (rest == "width") ActiveViewer.FitToWidth(); else ActiveViewer.FitToPage(); break;
            case "view": SetViewMode(Enum.Parse<ViewMode>(rest)); break;
            case "theme": ThemeManager.Apply(rest == "98SE" ? KillerPDF.Services.Theme.SE98 : Enum.Parse<KillerPDF.Services.Theme>(rest)); break;
            case "language":   // picked in the language menu, as a person does
                if (!LangMenu.IsOpen) LangButton_Click(LangButton, new RoutedEventArgs());
                Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(LangMenu).OfType<RadioButton>().First(row => row.Tag is Locale one && one == Enum.Parse<Locale>(rest)).IsChecked = true;
                LangMenu.IsOpen = false; break;
            case "size":   // the width, and the height too if it is given
                double[] size = [.. rest.Split(' ').Select(part => double.Parse(part, System.Globalization.CultureInfo.InvariantCulture))];
                Width = size[0];
                if (size.Length > 1) Height = size[1];
                break;
            case "look": SetIconSize(Enum.Parse<IconSize>(rest.Split(' ')[0])); SetLabelMode(Enum.Parse<LabelMode>(rest.Split(' ')[1])); break;
            case "search": if (_searchBar is not { IsVisible: true }) ShowSearchBar(); _searchBox!.Text = rest; break;
            case "next": SearchNextResult(); break;
            case "scroll": ActiveViewer.PreviewScroller.Offset += new Vector(0, double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture)); break;
            case "sidebar": SidebarToggle_Click(this, new RoutedEventArgs()); break;
            case "panel": OpenSidebarPanel(Enum.Parse<SidebarPanel>(rest)); break;
            case "bookmark": OutlineTree.SelectedItem = rest.Split('/').Select(int.Parse).Aggregate((Items: OutlineTree.Items, Row: (TreeViewItem?)null), (at, i) => (((TreeViewItem)at.Items[i]!).Items, (TreeViewItem)at.Items[i]!)).Row; break;
            case "expand": OutlineExpandCollapseAll_Click(this, new RoutedEventArgs()); break;
            case "history": NavHistoryGo(rest == "back"); break;
            case "new": NewDocument(); break;
            case "openfile": Open_Click(this, new RoutedEventArgs()); break;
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
            case "closetab": ActiveViewer.CloseTabExt(ActiveViewer.ActiveSessionExt); break;
            case "split": ToggleSplit(); break;
            case "place": { var at = rest.Split(' ').Select(int.Parse).ToArray(); Position = new(at[0], at[1]); break; }
            case "activate": Activate(); break;
            case "pane": FocusPane(rest == "B" ? ViewerB : Viewer); break;
            case "compare": ActiveViewer.CaptureActiveIfAny(); BeginComparison(ActiveViewer.ActiveComparisonDocumentExt()!.Value, new(Path.GetFullPath(rest), Path.GetFullPath(rest), Path.GetFileName(rest))); break;
            case "movetab":   // into another window, counted from 1 in the order they opened
                MoveTabToWindow(ActiveViewer, ActiveViewer.ActiveSessionExt!, App.DocumentWindows.ElementAt(int.Parse(rest) - 1)); break;
            case "crash": App.CatchCrashes(); Avalonia.Threading.Dispatcher.UIThread.Post(() => throw new InvalidOperationException(rest)); break;
            case "crashthread": App.CatchCrashes(); new Thread(() => throw new InvalidOperationException(rest)).Start(); break;   // ends the app
            case "defaultoffer": DefaultPdfApp.OfferOnce(this); break;   // the first start's offer, which a check run skips
            case "state": break;
            default: throw new ArgumentException("Unknown check step: " + verb);
        }
        string panes = !_isSplit ? "" : $"split {(ReferenceEquals(ActiveViewer, ViewerB) ? "B" : "A")} [{string.Join(" | ", Panes.Select(p => $"{p.Bounds.Width:0}: {string.Join(", ", p.SessionsRef.Select(s => (s.IsDirty ? "*" : "") + Path.GetFileName(s.OriginalFile ?? "-")))}"))}] in {Bounds.Width:0} min {MinWidth:0} {(_comparisonActive ? $"comparing '{ComparisonResultText.Text}' {ComparisonRegionText.Text} " : "")}";
        return $"{panes}{WindowState} {(_isDirty ? "UNSAVED " : "")}undo {_undoStack.Count} redo {_redoStack.Count} file '{Path.GetFileName(_originalFile)}' page {CurrentPageIndex + 1}/{ActiveViewer.PageCountExt} zoom {ActiveViewer.TrueZoomLevelExt:0.###} {ActiveViewer.State.Mode} offset {ActiveViewer.PreviewScroller.Offset.Y:0} of {ActiveViewer.PreviewScroller.Extent.Height:0} across {ActiveViewer.PreviewScroller.Offset.X:0} tabs {ActiveViewer.SessionsRef.Count} sidebar {_sidebarCol.ActualWidth:0} {_sidebarPanel} picked {PageList.SelectedIndex + 1} rows {PageList.GetRealizedContainers().Count()} pictures {PageList.GetRealizedContainers().Count(row => row.GetVisualDescendants().OfType<Image>().Any(i => i.Source != null))} more {_toolbarUnits.Count(u => u.Overflow.IsVisible)} matches '{_searchStatus?.Text}' status '{StatusText.Text}'";
    }
}
