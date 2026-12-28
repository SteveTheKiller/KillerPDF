"""Copies the shared C# files for the Linux build, shortening WPF names written out in full so the aliases in
Compat/Usings.cs decide what they mean. The Windows file stays the source, and #line points errors back at it.

usage: wpf2cs.py <list of source files, one per line> <output folder>"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
NAMES = open(os.path.join(HERE, 'wpfnames.txt'), encoding='utf-8').read().split()
FULL = re.compile(r'(?:global::)?\bSystem\.Windows\.(?:[A-Z]\w*\.)*?(?=(?:%s)\b)' % '|'.join(NAMES))
ALIAS = re.compile(r'^using (\w+) = System\.Windows\.[\w.]*?(\w+);', re.M)
# Avalonia's Border is sealed against drawing, so a class that draws its own derives from the compat one.
DRAWN = re.compile(r'(class RetroTab(?:Border|Lines) : )Border\b')
PEER = 'protected override AutomationPeer OnCreateAutomationPeer()'
# Avalonia's Rect, Point and Vector never change in place: their methods hand back a new value, so a bare call would
# compile and do nothing. Each is put back into the variable it was called on.
IN_PLACE = re.compile(r'(^\s*|[;){]\s*|\belse\s+)([A-Za-z_][\w.]*)\.(Inflate|Offset|Union|Intersect|Normalize)\(')
# WPF's Rect made from two corners puts them in order. Avalonia's keeps a negative size until it is asked.
CORNERS = re.compile(r'\bnew Rect\((?:a, b|(?:_start|_redactDrawStart|_pageBoxStart), end|(Map|ToReading|FromReading)\([^()]*\), \1\([^()]*\))\)')
SET_PART = re.compile(r'^(\s*)(\w+)\.([XY]) = (Math\..*);\s*$')
GRADIENT = re.compile(r'\bnew LinearGradientBrush\s*\{[^;]*?\};?', re.S)
TEXT_FAMILY = re.compile(r'\bnew FontFamily\((fontName|family|_textFontName|scanFit\.Family|style\?\.FontFamily \?\? Services\.FormTextStyle\.DefaultFamily|string\.IsNullOrEmpty\((\w+)\.FontName\) \? "[^"]+" : \2\.FontName)\)')
# KillerUI marks what only its Windows apps compile. This takes such a part in, where this build translates it.
WINDOWS_PART = (re.compile(r'^#if NET48 \|\| WINDOWS$'), '#if true')
# One-off lines, by file: the WPF spelling and what it becomes here.
LINES = {
    # Fonts come from Linux's folders, with the engine's own faces behind them (Platform/TextFonts.cs).
    'Services/PdfFonts.cs': [(re.compile(r'Add\(Environment\.ExpandEnvironmentVariables\(@"%SystemRoot%\\Fonts"\)\);'), 'AddFontFolders(Add);'), (re.compile(r'^\s*Add\(Environment\.ExpandEnvironmentVariables\(@"%LOCALAPPDATA%.*'), ''),
        (re.compile(r'(if \(!Families\.TryGetValue\(family, out var byStyle\)\) return) null;'), r'\1 StandIn(family, bold, italic);')],
    'Services/FormTextStyle.cs': [(re.compile(r'DefaultFamily = "Arial"'), 'DefaultFamily = "Liberation Sans"')],
    'Services/FontCoverage.cs': [(re.compile(r'foreach \(var family in ChainFor\(text, context\)\)'), 'foreach (var family in ChainFor(text, context).Concat(InstalledFontCatalog.Everything))')],
    'Services/AnnotationArrange.cs': [(re.compile(r'\bbox with \{ (X|Y|Width|Height) = (.*?) \}'), r'box.With\1(\2)')],
    'Services/LocaleManager.cs': [(re.compile(r'Application\.Current\.Resources\.MergedDictionaries'), 'new MergedDictionaries(Application.Current!.Resources.MergedDictionaries)')],
    # The file name's line is set lower here than by WPF; -2 puts its baseline where the Windows title bar has it.
    'Services/ThemeManager.cs': [(re.compile(r'new LinearGradientBrush\(top, bottom, 90\)'), 'GradientPoint.Down(top, bottom)'), (re.compile(r'fileNameShift = new TranslateTransform\(0, flatTitle \? 0 : 1\)'), 'fileNameShift = new TranslateTransform(0, 1)')],
    'Services/BitmapHelpers.cs': [(re.compile(r'static readonly (.*\bPngEncoder) ='), r'static \1 =>')],   # GDI+ is only asked for when used
    'Services/PdfEngineBurn.cs': [(re.compile(r'string\.IsNullOrWhiteSpace\(family\) \? "Segoe UI" : family'), 'InstalledFontCatalog.ShownAs(family)'), (re.compile(r'(?<![\w.])(Image\.FromStream|Bitmap\(source)'), r'System.Drawing.\1'), (re.compile(r'(?<![\w.])Rectangle\('), 'System.Drawing.Rectangle('), (re.compile(r'new FontFamily\('), 'new Avalonia.Media.FontFamily(')],
    'Services/PdfImageJpeg.cs': [(re.compile(r'\bPixelFormat format\b'), 'PixelFormats format'),
        (re.compile(r'=> NativeWicJpegEncoder\.EncodePhoto\('), '=> PhotoJpeg.EncodePhoto(')],   # WIC is Windows' own: Skia here
    'Controls/Viewer/PdfViewer.Redaction.cs': [(re.compile(r'\bRoutedEventHandler click\b'), 'EventHandler<RoutedEventArgs> click')],
    'Services/PrintPagePlacement.cs': [(re.compile(r'\bpage\.Format,'), 'page.PixelLayout,')],
    'Controls/CardBuilder.cs': [
        # The toolkit keeps the grid's whole height in the first row's offset, where WPF answers 0.
        (re.compile(r'RowDefinitions\[row\]\.Offset'), '(row == 0 ? 0 : RowDefinitions[row].Offset)'),
        # A menu row has its own bridge to the toolkit's peer (Compat/Menus.cs), so it keeps the WPF signature.
        (re.compile(r'private protected override FrameworkElementAutomationPeer\? WpfPeer\(\)'), PEER)],
    'Controls/GlyphInk.cs': [(re.compile(r'BindingOperations\.ClearBinding\(text, (\S+)\);'), r'text.ClearValue(\1);'), (re.compile(r'new\[\] \{ TextBlock'), 'new AvaloniaProperty[] { TextBlock'),
        (re.compile(r'new Binding \{ Path = new PropertyPath\(dp\), '), 'new Binding(dp.Name) { '), WINDOWS_PART],
    'Controls/CapCenterMargin.cs': [(re.compile(r'null, TextFormattingMode\.Display, 1\.0'), '1.0')],
    'Controls/GrainTexture.cs': [(re.compile(r'new Binding\("ImageSource"\)'), 'new Binding(nameof(ImageBrush.Source))')],
    'Controls/RetroTabBorder.cs': [(re.compile(r'linear\.RelativeTransform\.Value\.IsIdentity && linear\.Transform\.Value\.IsIdentity'), 'linear.Transform == null'),
        (re.compile(r'linear\.(Start|End)Point\b(?!\.)'), r'linear.\1Point.Point')],
    # Trash Polka's own shadow around the page, without a blur that is worked out again while the pages scroll (Platform/EdgeShadow.cs).
    'Controls/PaneShade.cs': [(re.compile(r'_own\.Effect = own \? Shadow : null;'), 'EdgeShadow.SetFrom(_own, own ? Shadow : null);'),
        (re.compile(r'private readonly Border _own'), 'private readonly Avalonia.Controls.Border _own'), (re.compile(r'\bServices\.GradientPoint\b'), 'GradientPoint')],
    # A link's peer is the toolkit's own, where this app's peer names stand for the WPF ones.
    'Controls/FooterLink.cs': [(re.compile(r'^using LinkPeer(?:Kind)? = .*'), ''), (re.compile(r'\bLinkPeerKind\b'), 'Avalonia.Automation.Peers.AutomationControlType'),
        (re.compile(r'\bLinkPeer\b'), 'Avalonia.Automation.Peers.AutomationPeer')],
    'Controls/Viewer/PdfViewer.Annotations.cs': [(re.compile(r'to\.PointFromScreen\(from\.PointToScreen\((r\.\w+)\)\)'), r'GradientPoint.Across(from, to, \1)')],
    'Controls/Viewer/PdfViewer.Forms.cs': [(re.compile(r'new Style\(typeof\(ComboBoxItem\), TryFindResource\("DarkComboItem"\) as Style\)'), 'new Avalonia.Styling.ControlTheme(typeof(ComboBoxItem)) { BasedOn = TryFindResource("DarkComboItem") as Avalonia.Styling.ControlTheme }')],
}
# Parts a file carries for screens this build does not have yet. The lines stay, empty, so every line number still matches.
CUT = {}
# A picture made from raw pixels: no GDI+ here, the toolkit takes them as they are.
CUT['Models/PageThumbnailVm.cs'] = [('        private static BitmapFrame? EncodeToBitmapSource(', '    }\n}')]
# The composite families that scale Chinese, Japanese and Korean text are a WPF file format, so each stack starts at its plain face.
LINES['Services/UiFontStack.cs'] = [(re.compile(r'"\./Fonts/#Killer Sans(?: UI)? " \+ CompositeTag\(cultureName \?\? ""\) \+ ", " \+ '), '')]
LINES['Models/PageThumbnailVm.cs'] = [(re.compile(r'\bEncodeToBitmapSource\('), 'Pixels.Picture(')]
CUT['Shell/SidebarSide.cs'] = [('        private static System.Windows.Data.Binding InheritedForeground', '#endif\n    }\n\n    /// <summary>\n    /// The grid track')]
CUT['Shell/ToolMenuIcons.cs'] = [('        private static Binding InheritedForeground', '    }\n}')]
LINES['Shell/ToolMenuIcons.cs'] = [(re.compile(r'(\w+)\.SetBinding\(Border\.(\w+), InheritedForeground\(\)\);'),
    r'\1.Bind(Border.\2, \1.GetObservable(Avalonia.Controls.Documents.TextElement.ForegroundProperty));')]
LINES['Shell/SidebarSide.cs'] = LINES['Shell/ToolMenuIcons.cs'] + [WINDOWS_PART]
# A drawn icon has the text's color until it's given another. SetBinding here (Compat/Wpf.cs) sets a value, which that first
# binding writes over once the card is up, so the glyph's color takes the binding's place.
LINES['Controls/CardBuilder.cs'] = LINES.get('Controls/CardBuilder.cs', []) + [(re.compile(r'icon\.SetBinding\(Border\.BorderBrushProperty, new Binding\(nameof\(TextBlock\.Foreground\)\) \{ Source = glyph \}\);'),
    'icon[!Border.BorderBrushProperty] = glyph[!TextBlock.ForegroundProperty];')]
LINES['Shell/ToolSelection.cs'] = [(re.compile(r'\b(From|To)( +)= new GridLength\((.*)\),'), r'\1\2= \3,'), (re.compile(r'\bEasing( +)='), r'EasingFunction\1=')]
CUT['Shell/SidebarLayout.cs'] = [('            _pageColumnTemplate ??= PageList.ItemTemplate;', '            ApplyPageThumbnailLayout();\n            ScrollViewer.SetVertical')]
LINES['Shell/SidebarLayout.cs'] = [(re.compile(r'FindName\("(Sidebar|Doc|Sb)'), r'SidebarPart("\1'), (re.compile(r'is not Grid sbOuter'), 'is not Sidebar sbOuter'),
    # The panes are a control of their own here, and that is what the sidebar stands beside.
    (re.compile(r'ContentPane is not FrameworkElement docPane'), '_fullScreen || _documentPanes is not FrameworkElement docPane'),
    (re.compile(r'docPane\.Margin = '), 'ContentPane.Margin = '),
    (re.compile(r'FlyoutPlacement\.UsePane\(ContentPane, _sidebarSide\)'), 'FlyoutPlacement.UsePane(ContentPane, _windowFrame, _sidebarSide)'),
    (re.compile(r'tree\.Tag = strip \? "strip" : null;'), 'TreeStrip.Set(tree, strip);'),
    (re.compile(r'strip \? new Point\(1, 0\) : new Point\(0, 1\)'), 'new RelativePoint(strip ? 1 : 0, strip ? 0 : 1, RelativeUnit.Relative)'), (re.compile(r'^\s*CanContentScroll = false,'), ''),
    (re.compile(r'strip \? new Point\(height, 0\) : new Point\(0, height\)'), 'strip ? GradientPoint.Px(height, 0) : GradientPoint.Px(0, height)'),
    (re.compile(r'\b(StartPoint|EndPoint) = new Point\('), r'\1 = GradientPoint.Px('),
    (re.compile(r'new MouseEventArgs\($'), 'Mouse.LastMove);'), (re.compile(r'^\s*(?:Mouse\.PrimaryDevice, Environment\.TickCount\)|\{ RoutedEvent = .*\}\);)$'), ''),
    (re.compile(r'new ScrollChangedEventHandler\(\(_, _\) => SyncPageListEdgeFades\(\)\)'), '(EventHandler<ScrollChangedEventArgs>)((_, _) => SyncPageListEdgeFades())')]
CUT['Shell/DragDrop.cs'] = [('                        var data = new DataObject();', '                        BitmapSource? thumbnail ='),
    ('                        GiveFeedbackEventHandler feedback', '                    }\n                    HidePageDropIndicator();\n                }\n            }'),
    ('            StopPageDragAutoScroll();\n            if (_doc != null\n', '            if (_doc is null || !e.Data.GetDataPresent(typeof(int[])))'),
    ('            int insertionIndex = _pageDropInsertionIndex;', '            HidePageDropIndicator();\n            IReadOnlyList<int> order')]
LINES['Shell/DragDrop.cs'] = [(re.compile(r'(_pageDragCursor = PageDragCursor\.Create\(.*\);)'), r'\1 BeginPageDrag(payload, restricted, e);'),
    (re.compile(r'if \(item == DependencyProperty\.UnsetValue\) return;'), 'if (item is null) return;'), (re.compile(r'\bGetWindow\(payload'), 'TopLevel.GetTopLevel(payload'),
    (re.compile(r'\bobject item = PageList'), 'object? item = PageList'), (re.compile(r'move = move\.WithX\((Math\.Clamp\(marker.*)\);'), r'move.SetValue(TranslateTransform.XProperty, \1);'),
    (re.compile(r'PageList_Drop\(object\? sender, DragEventArgs e\)'), 'MovePagesTo(int[] fromIndices, int insertionIndex)'),
    (re.compile(r'_doc is null \|\| !e\.Data\.GetDataPresent\(typeof\(int\[\]\)\)'), '_doc is null'), (re.compile(r'^\s*int\[\] fromIndices = .*'), '')]
LINES['Shell/ThumbnailBoxSelection.cs'] = [(re.compile(r'\bSelector\.SelectionChangedEvent'), 'Avalonia.Controls.Primitives.SelectingItemsControl.SelectionChangedEvent')]
LINES['Controls/ColumnFlowPanel.cs'] = [(re.compile(r'\bInternalChildren\b'), 'Children')]
# The bookmark ticker (a KillerUI file). Avalonia has no key-framed clock, so the same trip runs as timed steps: rest,
# scroll to the end, rest, scroll back, until the hover ends.
TICKER_STEPS = ('ScrollInSteps(overflow, travel); }\n'
    '        private int _run;   // a newer hover, or its end, stops the steps of an older one\n'
    '        private async void ScrollInSteps(double overflow, double travel)\n'
    '        {\n'
    '            int run = ++_run;\n'
    '            var pause = TimeSpan.FromSeconds(PauseSeconds);\n'
    '            var length = TimeSpan.FromSeconds(travel);\n'
    '            // A row taken out of the window while hovered never hears the mouse leave, so that ends the trip too.\n'
    '            bool Over() { if (run != _run) return true; if (VisualRoot is not null) return false; StopScrolling(); return true; }\n'
    '            while (run == _run)\n'
    '            {\n'
    '                await System.Threading.Tasks.Task.Delay(pause);\n'
    '                if (Over()) return;\n'
    '                _shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -overflow, length));\n'
    '                await System.Threading.Tasks.Task.Delay(length + pause);\n'
    '                if (Over()) return;\n'
    '                _shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-overflow, 0, length));\n'
    '                await System.Threading.Tasks.Task.Delay(length);\n'
    '            }')
LINES['Controls/HoverTicker.cs'] = [(re.compile(r'_natural - ActualWidth'), '_natural - Bounds.Width'),
    (re.compile(r'^\s*var scroll = new DoubleAnimationUsingKeyFrames.*$'), ''),
    (re.compile(r'^\s*scroll\.KeyFrames\.Add\(.*$'), ''),
    (re.compile(r'_shift\.BeginAnimation\(TranslateTransform\.XProperty, scroll\);'), lambda _: TICKER_STEPS),
    (re.compile(r'(_scrolling = false;)'), r'\1 _run++;')]
# Which page goes in which row, and the guessed heights. The rest is Platform/PageThumbnailSpreadPanel.cs.
CUT['Controls/PageThumbnailSpreadPanel.cs'] = [('    public static readonly DependencyProperty FirstPageAloneProperty', '    private const double EstimatedRowHeight'),
    ('    private readonly Dictionary<UIElement, int> _indices', '    private double _width;'), ('    private int? _bringIndex;', '    /// <summary>Counted work for tests'),
    ('    protected override Size MeasureOverride(', '}')]
LINES['Controls/PageThumbnailSpreadPanel.cs'] = [(re.compile(r'sealed class PageThumbnailSpreadPanel : VirtualizingPanel, IScrollInfo'), 'sealed partial class PageThumbnailSpreadPanel'),
    (re.compile(r'ItemsControl\.GetItemsOwner\(this\)\?\.Items\.Count'), 'Items.Count')]
# The Windows window is one class over many files. From these only the parts a reader uses are compiled, each from its
# first line up to the second one; the rest comes in with the feature that needs it.
KEEP = {
    'Shell/FullScreen.cs': [("        // The footer's full screen button.", '        private void ApplyFullScreen('), ('        // Chrome-style toast', '        private const int SW_SHOWNORMAL')],
    'Shell/SidebarOutline.cs': [('        private void SidebarPagesTab_Click(', '    }\n}')],
    # A bookmark is dragged inside the window, so that needs no desktop drag (Platform/MainWindow.OutlineDrag.cs).
    'Shell/OutlineDrag.cs': [('        private bool _outlineDragWired;', '        private void WireOutlineDrag()'), ('        private void OutlineDrag_PreviewMouseLeftButtonDown(', '        private void OutlineDrag_PreviewMouseMove('),
        ('        // Selects the bookmark where it landed', '        // Draws the drop spot over the tree')],
    'Shell/SidebarPanels.cs': [('        private SidebarPanel _sidebarPanel =', '        private IEnumerable<(Button Button, SidebarPanel Panel)> RailPanelButtons()'), ('        private void SidebarPanelEdit_Click(', '    }\n}')],
    'Shell/ExpandedShortcuts.cs': [('    private void SelectMeasurement(', '    }\n}')],
    # The page list's own panels and templates are in Platform/MainWindow.PageList.cs.
    'Shell/SidebarLayout.cs': [("        // The page list's bar sized to",'        // A Border with a CornerRadius does not clip'), ('        private double _footerMinimumWidth;', '        private DataTemplate? _pageColumnTemplate;'),
        ('        private bool PairedThumbnailsActive =>', '        private bool? _stripPairBook;'), ("        /// <summary>A strip item's padding for its place", '        private void ApplyPageThumbnailLayout()'),
        ('        private void ApplySidebarOrientation(', '        // The family rail order (RailOrder)'), ('        private static void ApplyTreeStripLayout(', '        private void PageList_StripWheel('), ('        private void WirePageListEdgeFades()', '    }\n}')],
    'Shell/ToolSelection.cs': [('        internal static Cursor CursorForTool(', '    }\n}')],
    'Shell/PageOperations.cs': [('        private static readonly TimeSpan ThumbnailRenderDeadline', '        // Cancels the previous thumbnail background load'), ('        private System.Threading.CancellationTokenSource? _thumbCts', '    }\n}')],
    'Shell/KeyboardShortcuts.cs': [('        // The keys that work while shortcuts are off', '        protected override void OnPreviewKeyDown('), ('        // Full-window overlays are mutually exclusive', '        // ── Jump history'), ('        private bool HasReadingDocument =>', '        // Mouse back / forward buttons'), ('        // One Up/Down arrow press scrolls', '        protected override void OnPreviewKeyUp('), ('        private bool TryToolShortcut(', '        // Alt+Shift+G: Film Grain'), ('        // Ctrl+Shift+N: the keyboard twin','    }\n}')],
    'Shell/ShortcutGestures.cs': [('        internal string GestureFor(', '    }\n}')],
    # The toolbar's look and its More menu, the footer's view and night mode buttons.
    'Shell/SettingsPanel.cs': [('        private void SyncPickerState()', '        // Fades a field-anchored flyout bar'), ('        // Confirm-before-opening-links', '        // Invert document colors (#135)'), ('        private void ToggleDocInvert(', '        private void OnThemeChanged()'), ('        // The rest of a language switch', '    }\n}')],
    # Besides the footer, what the window does for the pane that asks, which may not be the one with the keyboard.
    'Features/Viewer/MainWindowViewerHost.cs': [('        void IViewerHost.ReconcileHistoryDirty(', '        void IViewerHost.SetTool('), ('        void IViewerHost.ShowObjectCard(', '        void IViewerHost.CloseSearchBar('),
        ('        void IViewerHost.RenderStamps(', '        bool IViewerHost.StampHitTest('), ('        void IViewerHost.PopulateContextMenu(', '        Cursor IViewerHost.CursorForTool('),
        ('        void IViewerHost.ViewerNavigationChanged(', '        void IViewerHost.EnsureSidebarPageVisible('), ('        void IViewerHost.ScrollSidebar(', '        string IViewerHost.PageJumpText'),
        ('        internal void SizePageJumpBox()', '        void IViewerHost.SelectAllPageJumpText()'), ('        void IViewerHost.SyncZoomDisplay(', '        void IViewerHost.ViewerFocused()'),
        ('        bool IViewerHost.IsViewerFocused(', '        bool IViewerHost.IsViewportLayoutReady'), ('        void IViewerHost.FocusViewer(', '        bool IViewerHost.IsOutsideWindow('),
        ('        void IViewerHost.RunWithViewerContext(', '    }\n}')],
    'Shell/ContextMenu.cs': [('        private void AddOwnerPasswordItem(', '        // Rebuild the shared context menu for a right-click'),('        internal void PopulateContextMenu(', "        // The row's host item draws only"),
        ('        private List<CardTile> ViewTiles()', '        // Deep-copies page pageIdx'),   # the page's own menu is above
        # Through the Menu key's thumbnail card and the sidebar menu placement.
        ('        private void DuplicatePage(', '        private MenuItem MakeTransformMenuItem(')],
    # The window's names for what the viewer holds, so the files below read the same here.
    'Shell/MainWindow.xaml.cs': [('        private PdfWorkingDocument? _doc', '        private Point _dragStartPoint;'), ('        private double _zoomLevel', '        // internal: the viewer control aliases'),
        ('        private FitMode _fitMode', '        private readonly Button _toolCropBtn'), ('        private List<Rectangle> _cropHandles', '        // PDF link overlays'),
        ('        private Rectangle? _pairedCoverOutline', '        // Manual element refs.'), ('        private Canvas _annotationCanvas', '        private readonly Button _toolPanBtn'),
        ('        private bool _isDirty {', '        // Whole-document search results'), ('        internal string[] FilesForSessionRestore()', '        // Runs from the constructor, before the first show.'),
        ('        private void RestoreWindowSettings()', '        // ============================================================\n        // Core helpers'), ('        private DateTime _statusHoldUntil', '        // ============================================================\n        // Search (Ctrl+F)')],
    'Features/Viewer/MainWindowTabStubs.cs': [('        private void OpenInNewTab(', '        /// <summary>The focused pane\'s tab strip'), ('        private bool OtherPaneHasDirtyCopyOf(', '    }\n}')],
    # Which windows are open, and what the closed ones had.
    'App.xaml.cs': [('        private static readonly HashSet<string> ClosedWindowFiles', '        /// <summary>#513: Shift was down when this process started.'),
        ('        private static void DeliverExternalOpen(', '        // Release the single-instance mutex')],
    'Features/Viewer/MainWindowViewerBridge.cs': [('        internal Controls.PdfViewer.DocumentSession? ActiveSession', '        // Live gesture state, shared'), ('        private System.Threading.Tasks.Task RenderContinuousPages(', '    }\n}')],
    'Features/Viewer/MainWindowViewerStubs.cs': [('        private void RenderAllAnnotations(', '        private void PageJumpBox_KeyDown('), ('        private void ShortcutHelp_Click(', '    }\n}')],
    'Shell/WindowChrome.cs': [('        private bool SaveAllDirtyDocuments()', '    }\n}')],
    # The caption buttons and the window card's tiles. Dragging, sizing and the card's place are in Platform/MainWindow.TitleBar.cs.
    'Shell/Chrome.cs': [('        private static void SetMaximizeGlyph(', '        private bool RoundedCornersWanted()'), ('        private void MinimizeBtn_Click(', '        private void Hyperlink_RequestNavigate(')],
    'Shell/SystemMenu.cs': [('        private const int SC_SIZE ', '#if NET48 || WINDOWS\n        /// <summary>\n        /// Call from WndProc.'), ('        partial void UseSystemMenuAccessKeys(', '#if NET48 || WINDOWS\n        private void SendSysCommand(')],
    # Opening, saving, merging, exporting and printing.
    'Shell/FileOperations.cs': [('        private bool _asyncOpenPending', '        // ============================================================\n        // File toolbar handlers'),
        ('        private void New_Click(', '    }\n}')],
    # The mouse carries a page drag here instead of the desktop (Platform/MainWindow.PageDrag.cs).
    'Shell/DragDrop.cs': [('        private bool _pageDragArmed;', '        private void PageDrag_GiveFeedback('), ('        // Pages dragged out of a limited tab:', '        private void PageList_DragOver('),
        ('        private void UpdatePageDragAutoScroll(', '        private static string[] DroppedOpenablePaths('),
        ('        // #172/#233: import dropped files into the open document.', '    }\n}')],
    'Shell/TempReload.cs': [('        private void SaveTempAndReload(', '    }\n}')],
    'Shell/DirtyTracking.cs': [('        private long _documentEditRevision;', '        // RenderToPng lives in')],
}
# The command line. Platform/CommandLine.cs answers the commands that are not here yet, and leaves them out of the help.
EXE = (re.compile(r'\bKillerPDF\.exe\b'), 'killerpdf')
for name in ('BatchRenderRunner', 'BatchRunner', 'CliRunner', 'CliRunner.Content', 'CliRunner.Convert', 'CliRunner.Edits', 'CliRunner.Macros', 'CliRunner.Pages', 'CliRunner.Redact', 'CliRunner.Reports', 'CliRunner.Sign', 'CliRunner.Structure', 'PdfUaBatch'):
    LINES['Features/Cli/%s.cs' % name] = [EXE]
# Tesseract comes from the distribution, so a missing one is said before any language is downloaded for it.
LINES['Features/Cli/CliRunner.cs'] += [(re.compile(r'if \(File\.Exists\(dest\)\) return true;'), r'\g<0> if (!OcrNativeBootstrap.Installed) { con.WriteLine(OcrNativeBootstrap.Missing); return false; }'),
    (re.compile(r'WriteLine\(CliHelpText\(\)\)'), 'WriteLine(HelpHere(CliHelpText()))'),
    (re.compile(r'^(\s*)(switch \(command\.ToLowerInvariant\(\)\))'), r'\1if (NotHereYet(command) is string missing) { con.WriteLine(missing); exitCode = 1; return true; }\n\1\2'),
    (re.compile(r'queue = LocalPrintServer\.GetDefaultPrintQueue\(\);'), r'\g<0> if (queue is null) { con.WriteLine(NoDefaultPrinter); return 1; }'),
    (re.compile(r'^(\s*)double aw = pd\.PrintableAreaWidth.*'), r'\g<0> if (aw <= 0 || ah <= 0) (aw, ah) = (816, 1056);')]   # Letter, as in the print window
# A program here writes to the terminal it was started from. The pictures need the toolkit's drawing, though no window.
CUT['Features/Cli/BatchRunner.cs'] = [('        [LibraryImport("kernel32.dll"', '        /// <summary>\n        /// Entry point for CLI batch mode.')]
LINES['Features/Cli/BatchRunner.cs'] += [(re.compile(r'if \(BatchAttachConsole\(BatchAttachParentProcess\)\)'), 'Program.ReadyWithoutWindow();'), (re.compile(r'return TextWriter\.Null;'), 'return Console.Out;')]
# A book's font that is not installed gets the same stand-in as any other text (Platform/TextFonts.cs), which has a regular and a bold.
LINES['Services/PdfFonts.Epub.cs'] = [(re.compile(r'if \(best is not \{ \} chosen\) return null;'),
    'if (best is not { } chosen) return StandIn(family, requestedWeight > 500, requestedStyle == EpubFontStyle.Italic) is { } standIn ? (standIn, requestedWeight > 500 ? 700 : 400) : null;')]
# A search here minds upper and lower case and comes back in no order, so the files of a folder are asked for by FolderFiles.
for name in ('Features/Cli/BatchRenderRunner.cs', 'Features/Cli/BatchRunner.cs', 'Services/PdfFonts.cs'):
    LINES[name] += [(re.compile(r'Directory\.GetFiles\((\w+), ("\*\.pdf"|pattern), SearchOption\.AllDirectories\)'), r'FolderFiles.All(\1, \2)')]
LINES['Features/Cli/PdfUaBatch.cs'] += [(re.compile(r'files\.Distinct\(StringComparer\.OrdinalIgnoreCase\)'), 'files.Distinct()')]   # A.pdf and a.pdf are two files
# The older .doc and .xls formats go through LibreOffice here, where Windows uses Microsoft Office (Linux/Platform/LibreOffice.cs).
LINES['Services/OfficeConversion.cs'] = [(re.compile(r'return InstalledOffice\(path, .*'), 'return LibreOffice.ToPdf(path, timeout);'),
    (re.compile(r'ToPdf\(path, CreateApplication, DefaultTimeout'), 'ToPdf(path, DefaultTimeout'), (re.compile(r'string path, Func<bool, object> createApplication, TimeSpan timeout'), 'string path, TimeSpan timeout')]
CUT['Services/OfficeConversion.cs'] = [('    internal static byte[] ToPdf(string path, Func<bool, object> createApplication) =>', '    internal static byte[] ToPdf(string path, Func<bool, object> createApplication, TimeSpan timeout, '),
    ('    private static byte[] InstalledOffice(', '}')]
LINES['Features/Cli/CliProtectionGate.cs'] = [(re.compile(r'"--startup-smoke", '), r'\g<0>"--theme", "--new-window", '), (re.compile(r', ExplorerOpenServer\.Switch\]'), ']')]
# The registry, and the pipe only one Windows account may open, stay on Windows. What is left is used here too: the command
# file's name, how a killerpdf: link is read, and how a launch's message is read.
CUT['Services/CommandLinePath.cs'] = [('        private const string UserEnvironmentKey', '    }\n}')]
CUT['Services/ProtocolRegistrar.cs'] = [('        private const string RegistryPath', '        // #267 follow-up')]
CUT['Services/SingleInstanceChannel.cs'] = [('    /// <summary>\n    /// The pipe only this user account may open', '    /// <summary>\n    /// Reads one newline'), ('    internal static bool IsOwnedBy(', '}')]
LINES['Controls/FooterCorner.cs'] = [(re.compile(r'^(\s*)SetResourceReference\(MarginProperty'), r'\1this.SetResourceReference(MarginProperty'),
    (re.compile(r'\(VisibilityProperty'), '(UIElement.VisibilityProperty'), (re.compile(r'\(ToolTipProperty'), '(Avalonia.Controls.ToolTip.TipProperty')]
# The app's size. The wordmark drags the window from Platform/MainWindow.TitleBar.cs.
CUT['Shell/AppScale.cs'] = [('        // The wordmark is a client hit (for the wheel above)', '        /// <summary>Optional app hook: scale the app')]
LINES['Shell/AppScale.Extras.cs'] = [(re.compile(r'^(\s*)FitRailToColumn\(\);'), r'\1SizeTabBands(); FitRailToColumn();')]
LINES['Shell/ThemeFlyout.cs'] = [(re.compile(r'^\s*Controls\.ThemeMotif\.FinishComposes\(\);'), '')]   # the kit's ink is drawn with the window here
LINES['Shell/ToolbarLayout.cs'] = [(re.compile(r'new TextChangedEventHandler\('), 'new EventHandler<TextChangedEventArgs>('), (re.compile(r'Keyboard\.LostKeyboardFocusEvent'), 'InputElement.LostFocusEvent'),
    (re.compile(r'new KeyboardFocusChangedEventHandler\('), 'new EventHandler<FocusChangedEventArgs>('), (re.compile(r'button\.Click \+= click;'), 'button.Click += (s, e) => click(s!, e);'),
    (re.compile(r'\bPreviewKeyUp \+='), 'KeyUp +='), (re.compile(r'^(\s*)PreviewMouseUp \+='), r'\1this.PreviewMouseUp +=')]
LINES['Shell/ToolbarStyle.Extras.cs'] = [(re.compile(r'RenderTransformOrigin = new Point\(0\.5, 0\.5\)'), 'RenderTransformOrigin = RelativePoint.Center')]
# Rows are dragged inside the window, so that needs no desktop drag (Platform/CustomizeToolbarDialog.Drag.cs).
CUT['Controls/CustomizeToolbarDialog.cs'] = [('        list.PreviewMouseMove += (_, e) =>', '        // The lists sit in the family well')]
LINES['Controls/CustomizeToolbarDialog.cs'] = [(re.compile(r'sealed class CustomizeToolbarDialog'), 'sealed partial class CustomizeToolbarDialog'), (re.compile(r'list\.AllowDrop = true;'), 'DragRows(list);'),
    (re.compile(r'!= Theme\.SE98'), '!= KillerPDF.Services.Theme.SE98')]
# ContentControl is this toolkit's own base class here, which a button doesn't have, so 98SE's buttons found no mark to draw.
LINES['Controls/RetroCaptionFace.cs'] = [(re.compile(r'TemplatedParent as ContentControl'), 'TemplatedParent as Avalonia.Controls.ContentControl')]
# The tool search hands a command's key to this window's own handler (Platform/MainWindow.ToolSearch.cs).
CUT['Shell/ToolSearch.cs'] = [('        // Runs a command from the shortcut table by handing', '        private static Key? ToolSearchKeyFor(')]
LINES['Shell/ToolSearch.cs'] = [(re.compile(r'FindResource\("ChromeButton"\)'), '_windowFrame.FindResource("ChromeButton")'),
    # WPF draws a popup at the size of what it hangs from. The list grows with the box in the title bar.
    (re.compile(r'^(\s*)StaysOpen = true,'), r'\1StaysOpen = true, InheritsTransform = true,'),
    # The room for its shadow grows too, and this toolkit takes off only the plain width of it.
    (re.compile(r'^(\s*)_toolSearchPopup\.IsOpen = true;'), r'\1_toolSearchPopup.HorizontalOffset = -_toolSearchCard!.Margin.Left * (_appScale - 1); _toolSearchPopup.IsOpen = true;'), (re.compile(r'^\s*LocationChanged \+='), '            PositionChanged +='),
    (re.compile(r'Reference\(VisibilityProperty'), 'Reference(UIElement.VisibilityProperty'), (re.compile(r'^\s*PreviewMouseDown \+='), '            this.PreviewMouseDown +='),
    (re.compile(r'e\.Key == Key\.System \? e\.SystemKey : e\.Key'), 'e.Key'), (re.compile(r'^\s*private \(Key Key, ModifierKeys Modifiers, Key SystemKey\)\? _syntheticShortcut;'), '')]
# Closing asks what it asks on Windows, and nothing more once a logout was answered (Platform/SessionEnd.cs). There is no update
# restart or fade here: the desktop closes the window its own way.
CUT['Shell/WindowChrome.cs'] = CUT.get('Shell/WindowChrome.cs', []) + [('            if (App.UpdateRestartPrepared)', '            if (Application.Current is App { SessionEndingConfirmed: true })'),
    ('            // Second pass (our own Close after the fade)', '            if (_tray.HideInstead(e)) return;'),('            // Fade the whole app out before it really closes', '        }\n    }\n}')]
# The kit's HideInstead stands for an app with no tray and never hides (Kit/Later.cs). The real one is Platform/CloseToTray.cs.
LINES['Shell/WindowChrome.cs'] = LINES.get('Shell/WindowChrome.cs', []) + [(re.compile(r'\b_tray\.HideInstead\('), '_tray.HideToTray(')]
# A logout can end the window while it is in the tray, where the desktop has forgotten that it was maximized.
LINES['Shell/MainWindow.xaml.cs'] = LINES.get('Shell/MainWindow.xaml.cs', []) + [
    # The fonts that come with the app aren't among the system's here.
    (re.compile(r'\[\.\. Fonts\.SystemFontFamilies'), '[.. Fonts.SystemFontFamilies.Concat(InstalledFontCatalog.BuiltIn.Select(name => new FontFamily(name)))'),
    (re.compile(r'Decide\(WindowState, _shownState,'), 'Decide(_tray.State, _tray.ShownState,'),
    (re.compile(r'ActualHeight\), RestoreBounds\);'), 'ActualHeight), _tray.NormalPlace);')]
# What another launch hands over (Platform/SingleInstance.cs). Nothing here uninstalls the app, and bringing the window forward is in Platform/MainWindow.Startup.cs.
CUT['App.xaml.cs'] = CUT.get('App.xaml.cs', []) + [('                if (string.Equals(path, UninstallCloseCommand', '                mw.RestoreAndActivate();\n                if (!string.IsNullOrEmpty(path))')]
CUT['Shell/ExternalOpen.cs'] = [('        public void RestoreAndActivate()', '    }\n}')]
LINES['Shell/ExternalOpen.cs'] = [(re.compile(r'^\s*App\.InvalidateUpdateRestart\(\);'), ''), (re.compile(r'(InvokeAsync\(\(\) => ConfirmBrowserHost\(next\)\))\.Task;'), r'\1.GetTask();'),(re.compile(r'System\.StringComparer\.OrdinalIgnoreCase'), 'System.StringComparer.Ordinal')]
# A full path starts with the slash a Windows switch does.
LINES['Services/LaunchTarget.cs'] = LINES.get('Services/LaunchTarget.cs', []) + [(re.compile(r"argument\.StartsWith\('/'\) \|\| "), '')]
LINES['Services/ImagesToPdfPlan.cs'] = LINES.get('Services/ImagesToPdfPlan.cs', []) + [(re.compile(r" && !argument\.StartsWith\('/'\)"), ''),
    (re.compile(r'\.Distinct\(StringComparer\.OrdinalIgnoreCase\)'), '.Distinct()')]
# Two names that differ only in upper and lower case are two files here.
OWN_CASE = (re.compile(r'^(?!.*"killerpdf:")(.*)\b(StringCompar(?:ison|er))\.OrdinalIgnoreCase'), r'\1\2.Ordinal')
for name in ('Services/SessionStore.cs', 'Services/DocStateHistory.cs', 'Services/ClosedTabs.cs', 'Services/RecentFilesList.cs', 'Shell/SessionRestore.cs', 'App.xaml.cs'):
    LINES[name] = LINES.get(name, []) + [OWN_CASE]
LINES['Controls/Viewer/PdfViewer.Tabs.cs'] = LINES.get('Controls/Viewer/PdfViewer.Tabs.cs', []) + [
    (re.compile(r'(string\.Equals\((?:p\[0\], path|SafeFullPath\(s\.OriginalFile!\), full), StringComparison)\.OrdinalIgnoreCase'), r'\1.Ordinal')]
# An account that has never had a settings folder gets its path all the same: without this it is empty, and the data lands wherever the app was started.
for _file in ('Services/AppDataPaths.cs', 'Services/CrashReporter.cs'):
    LINES[_file] = LINES.get(_file, []) + [(re.compile(r'(GetFolderPath\(Environment\.SpecialFolder\.LocalApplicationData)\)'), r'\1, Environment.SpecialFolderOption.DoNotVerify)')]
# Portable mode: a KillerPDF-Data folder beside the AppImage or the KillerPDF file, found by the app itself (Platform/PortableData.cs).
LINES['Services/AppDataPaths.cs'] += [(re.compile(r'string\? launcher = Environment\.GetEnvironmentVariable\(LauncherPathVariable\);'), 'string? launcher = AppPackage.PortableLauncher;')]
LINES['Services/MergeFileList.cs'] = LINES.get('Services/MergeFileList.cs', []) + [(re.compile(r'(string\.Equals\(existing, full, StringComparison)\.OrdinalIgnoreCase'), r'\1.Ordinal')]
# Split view. How far the window can grow and how it moves is in Platform/MainWindow.SplitPane.cs.
CUT['Shell/SplitPane.cs'] = [('        /// <summary>How far the window can grow to the right', '        /// <summary>Combines the reading-pane minimum')]
LINES['Shell/SplitPane.cs'] = [(re.compile(r'\bAddHandler\(Keyboard\.GotKeyboardFocusEvent,'), 'AddHandler(InputElement.GotFocusEvent,'),
    (re.compile(r'new KeyboardFocusChangedEventHandler\(\(_, _\) => FocusPane\((\w+)\)\)'), r'(_, _) => FocusPane(\1)')]
# The open documents' rows in the Compare menu, with the picture any other file row has here.
LINES['Shell/PdfComparison.cs'] = [(re.compile(r'Services\.DocumentIcons\.MenuIcon\(Services\.DocumentIcons\.DocumentIcon\((.+?)\), this\)'), r'DocumentRowIcon(\1)')]
# Tooltips of buttons that come in with their own panels, app scaling or a second window.
LINES['Shell/ShortcutGestures.cs'] = [(re.compile(r'^\s*(?:LogoBar\.ToolTip|\+ " / " \+ GestureFor\("CtrlShift:Minus"\)).*'), '')]
# Text here has no hyphenation of its own, so the card breaks its words itself (Platform/MainWindow.TitleBar.cs).
CUT['Shell/TitleBarToolbarCard.cs'] = [('        // The kit widens every column to the longest whole word', "        // A tile this narrow can't fit a chord")]
LINES['Shell/TitleBarToolbarCard.cs'] = [(re.compile(r'^\s*(?:var language = XmlLanguage|caption\.IsHyphenationEnabled = ).*'), ''), (re.compile(r'TrimEnd\(\)\), language\);'), 'TrimEnd()));'),
    (re.compile(r'caption\.Language = language;'), 'BreakCaption(menu, caption);'), (re.compile(r'is Style tile\)'), 'is Avalonia.Styling.ControlTheme tile)'),
    (re.compile(r'new Style\(typeof\(Button\), tile\)'), 'new Avalonia.Styling.ControlTheme(typeof(Button))'), (re.compile(r'Setters = \{ new Setter\('), 'BasedOn = tile, Setters = { new Avalonia.Styling.Setter(')]
LINES['Shell/PageNavigation.cs'] = [(re.compile(r'shortcut\.SetBinding\(VisibilityProperty, .*'), 'shortcut.SetBinding(UIElement.VisibilityProperty, ShortcutHints.Current, () => ShortcutHints.Current.MenuVisibility);')]
# What covers the window while work runs goes over every row of its one grid.
LINES['Shell/DirtyTracking.cs'] = [(re.compile(r'RootGrid\?\.Children\.Add\(overlay\);'), 'CoverWindow(overlay);'),(re.compile(r'RenderTransformOrigin = new Point\('), 'RenderTransformOrigin = GradientPoint.At(')]
# The rows of the scan review are made in Platform/ScanTextReviewDialog.Row.cs.
CUT['Controls/ScanTextReviewDialog.cs'] = [('    // A row: the check box, the word as scanned', '    private sealed class Row(')]
LINES['Controls/ScanTextReviewDialog.cs'] = [(re.compile(r'sealed class ScanTextReviewDialog'), 'sealed partial class ScanTextReviewDialog'), (re.compile(r'^\s*(?:HorizontalContentAlignment = |VirtualizingPanel\.Set).*'), '')]
LINES['Services/TesseractOcrFallback.cs'] = [(re.compile(r'(?<=\()Page page\b'), 'Tesseract.Page page')]   # the toolkit has a Page too
LINES['Shell/Ocr.cs'] = [(re.compile(r'if \(missing\.Count == 0\) return true;'), r'\g<0> if (!OcrNativeBootstrap.Installed) { KillerDialog.Show(owner ?? this, OcrNativeBootstrap.MissingText,"KillerPDF", MessageBoxButton.OK, MessageBoxImage.Information); return false; }'),
    (re.compile(r'(private async Task<bool> )DownloadOcrLanguage(\(string code, string name\))'), r'\1DownloadOcrLanguage\2 { if (OcrNativeBootstrap.Installed) return await FetchOcrLanguage(code, name); KillerDialog.Show(this, OcrNativeBootstrap.MissingText,"KillerPDF", MessageBoxButton.OK, MessageBoxImage.Information); return false; } \1FetchOcrLanguage\2')]
LINES['Shell/FileOperations.cs'] = [(re.compile(r'WindowsCertificateStore\.ListEncryptionCertificates'), 'WindowsCertificateStore.ListDecryptionCertificates'),
    # A store certificate's key, a card's too, decrypts where it is kept (Platform/CertificateStore.cs).
    (re.compile(r'TryRemoveCertificateEncryption\(srcPath, tempDec, certificates, out OpenedProtection recipient\)'), 'TryRemoveCertificateEncryption(srcPath, tempDec, certificates, out OpenedProtection recipient, Services.Signing.StoreKeys.ForDecryption)'),
    (re.compile(r'Loc\("Str_Dlg_NoRecipientCertificate"\)'), 'WithoutWindows.Unnamed(Loc("Str_Dlg_NoRecipientCertificate"))'),
    # A folder here starts with a slash, which a line read from right to left would move to its far end. The mark in front keeps it.
    (re.compile(r'^(\s*Text\s+= )dir,'), r'\1"\\u200E" + dir,'),
    (re.compile(r'if \(Content is Grid rootGrid\)'), 'if (RootGrid is { } rootGrid)'), (re.compile(r'rootGrid\.Children\.Add\(overlay\);'), 'CoverWindow(overlay);'),
    # The printers are asked for while the print copy is made, and a preview page is its pixels as they are.
    (re.compile(r'if \(!TryAllowPrinting\(out double printDpi\)\) return;'), r'\g<0> System.Printing.LocalPrintServer.Warm();'),
    (re.compile(r'finally \{ DeletePrintTemp\(tempClean\); \}'), r'\g<0> await System.Printing.LocalPrintServer.Ready();'),
    (re.compile(r'^\s*(?:byte\[\] png = BitmapHelpers\.RenderToPng\(raw, w, h\);.*|using \(var ms = new MemoryStream\(png\)\))$'), ''), (re.compile(r'src = BitmapFrame\.Create\(ms, .*'), 'src = Pixels.Picture(raw, w, h);'),
    # The sidebar opens before the page is built: see OpenSidebarForDocument and SettleForFirstFit.
    (re.compile(r'^(\s*)(_viewMode = Enum\.TryParse<ViewMode>)'), r'\1OpenSidebarForDocument(); ActiveViewer.SettleForFirstFit(); \2')]
# Rows, pages and files are dragged and dropped the toolkit's way (Platform/MergeFilesDialog.Drag.cs).
CUT['Controls/MergeFilesDialog.cs'] = [('    // A tile dragged past the system drag distance takes', '    // Where a drop on the page view goes'), ('    private sealed class PageDropMarker : Adorner', '    private void Queue(string path)'),
    ('    // A row dragged past the system drag distance moves', '    private void InsertDropped(')]
LINES['Controls/MergeFilesDialog.cs'] = [(re.compile(r'sealed class MergeFilesDialog'), 'sealed partial class MergeFilesDialog'), (re.compile(r'^(\s*)DragOver \+= OnDragOver;'), r'\1WireDrops();'),
    (re.compile(r'^\s*(?:DragLeave \+=|Drop \+= OnDrop|AllowDrop = true;|var tiles = new FrameworkElementFactory).*'), ''), (re.compile(r'AllowDrop = true, '), ''), (re.compile(r'\blayer\.Add\('), 'layer.Children.Add('),
    (re.compile(r'new ItemsPanelTemplate\(tiles\)'), 'new Avalonia.Controls.Templates.FuncTemplate<Avalonia.Controls.Panel?>(() => new WrapPanel())')]
LINES['Controls/InsertPagesDialog.cs'] = [(re.compile(r'DocumentIcons\.DocumentIcon\(null\)'),'ShellIcons.Large("document.pdf", isFolder: false)')]
# The selected text's opacity is part of its brush here.
LINES['Controls/ProtectDocumentDialog.cs'] = [(re.compile(r'SelectionTextBrushProperty'), 'SelectionForegroundBrushProperty'), (re.compile(r'^\s*tb\.SetResourceReference\(TextBox\.SelectionOpacityProperty.*'), ''),
    # A choice's ring stands 3 px out to the left of its row, past the scroll area's edge.
    (re.compile(r'body\.Children\.Add\(scroll\);'), '((FrameworkElement)scroll.Content!).Margin = new Thickness(4, 0, 0, 0); body.Children.Add(scroll);')]
# Enter goes past a read-only text to the dialog's own button on Windows; a box that takes lines keeps it here.
LINES['Controls/ImportReviewDialog.cs'] = [(re.compile(r'^\s*text\.AcceptsReturn = true;'), '')]
LINES['Controls/DialogScale.cs'] = [(re.compile(r'WorkAreaFit\.Fit\(dialog, keepMargin: false\);'), 'KillerPDF.DialogFrame.KeepOnScreen(dialog);'),
    # Text that is measured before it is in a window stays black here. The window's first layout, before it is shown, measures it again.
    (re.compile(r'if \(dialog\.FollowsItsContent\)'), 'if (dialog.FollowsItsContent && Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(dialog.Content))')]
LINES['Controls/TableExportDialog.cs'] = [(re.compile(r', CanContentScroll = false'), ''), (re.compile(r'new ImageBrush\(grain\)'), 'new ImageBrush(grain as Avalonia.Media.IImageBrushSource)'),
    (re.compile(r'KillerFamily\.Windowing\.WorkAreaFit\.Fit\(this, keepMargin: false\);'), 'DialogFrame.KeepOnScreen(this);')]
# Marking a row as selected adds it to the selection here. Asking the tree for it replaces the old one.
ONE_ROW = (re.compile(r'\b(tvi|item)\.IsSelected = true;'), r'OutlineTree.SelectedItem = \1;')
LINES['Shell/SidebarOutline.cs'] = LINES.get('Shell/SidebarOutline.cs', []) + [ONE_ROW]
LINES['Shell/OutlineDrag.cs'] = [(re.compile(r'\blayer\.Add\('), 'layer.Children.Add('), ONE_ROW]
LINES['Shell/PageCard.cs'] =[(re.compile(r'new Binding\(nameof\(PageThumbnailVm\.Thumbnail\)\) \{ Source = row \}'), 'row, () => row.Thumbnail')]
# A style reads this one, and XAML here only binds to a property that says its type.
LINES['Shell/ToolBadge.cs'] = [(re.compile(r'DependencyProperty GlyphProperty = DependencyProperty\.RegisterAttached\('), 'Avalonia.AttachedProperty<string> GlyphProperty = Avalonia.AvaloniaProperty.RegisterAttached<Avalonia.Controls.Control, Avalonia.AvaloniaObject, string>('),
    (re.compile(r'"Glyph", typeof\(string\), typeof\(ToolBadge\), new PropertyMetadata\(string\.Empty\)\)'), '"Glyph", string.Empty)')]
LINES['Controls/PortfolioStructureDialog.cs'] =[(re.compile(r'OnVisualChildrenChanged\(DependencyObject visualAdded, DependencyObject visualRemoved\)'), 'ChildrenChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)'),
    (re.compile(r'base\.OnVisualChildrenChanged\(visualAdded, visualRemoved\)'), 'base.ChildrenChanged(sender, e)')]
AUTOMATION_ID = (re.compile(r'\bId\(DependencyObject '), 'Id(StyledElement ')
LINES['Controls/MacroDialog.cs'] = [(re.compile(r'^(\s*)button\.Click \+= click;'), r'\1button.Click += (s, e) => click(s!, e);')]
# Automatic folders. Platform/WatchedFolders.cs opens the folders and files, a.pdf and A.pdf are two files here, and a name may hold
# anything but a slash. A path with a link in it is used as the place it leads to.
CUT['Services/WatchedFolderService.cs'] = [('    private static FileStream OpenInput(', '    private sealed record Observation(')]
LINES['Services/WatchedFolderService.cs'] = [(re.compile(r'sealed class WatchedFolderService'), 'sealed partial class WatchedFolderService'),
    (re.compile(r'(Dictionary<string, Observation> _observations = new\(StringComparer\.Ordinal)IgnoreCase'), r'\1'),
    (re.compile(r'(string\.Equals\((?:job\.InputPath, path|input, output|first\.InputFolder, second\.InputFolder|first\.OutputFolder, second\.OutputFolder), StringComparison\.Ordinal)IgnoreCase'), r'\1'),
    (re.compile(r'(TrimEndingDirectorySeparator\(Path\.GetFullPath\(folder\)\), StringComparison\.Ordinal)IgnoreCase'), r'\1'),
    (re.compile(r'Path\.GetFullPath\((options\.(?:Input|Output)Folder)\)'), r'RealFolder.Of(\1)'),
    (re.compile(r'&& !name\.Any\(character => character < 32 .*'), "&& !name.Contains('\\\\0')"),
    # A link among the files is the file's doing and not the folders': it says it needs a manual run.
    (re.compile(r'^(        \{ lock \(_gate\) _errorCode = )"ReparsePath"; \}'), r'\1"UnsupportedOperation"; }')]
LINES['Controls/WatchedFolderDialog.cs'] = [(re.compile(r'Path\.GetFullPath\((_(?:input|output)\.Text\.Trim\(\))\)'), r'RealFolder.Of(\1)'),
    (re.compile(r'(options\.(?:Input|Output)Folder, StringComparison\.Ordinal)IgnoreCase'), r'\1'),
    (re.compile(r'^\s*(?:var row = new FrameworkElementFactory\(typeof\(TextBlock\)\);|row\.Set(?:Binding|Value)\(TextBlock\..*)$'), ''),
    (re.compile(r'new DataTemplate \{ VisualTree = row \}'), 'new Avalonia.Controls.Templates.FuncDataTemplate<string>((said, _) => new TextBlock { Text = said, TextWrapping = TextWrapping.Wrap })'),
    (re.compile(r'\bContentRendered \+= \(_, _\) => (\{)(.*\});'), r'Opened += (_, _) => Dispatcher.BeginInvoke(() => \1 Height = Bounds.Height;\2, DispatcherPriority.Background);'), (re.compile(r', CanContentScroll = false'), ''), (re.compile(r'Identify\(DependencyObject control'), 'Identify(StyledElement control')]
LINES['App.WatchedFolders.cs'] = [(re.compile(r'=> Path\.Combine\(AppDataPaths\.UserRoot, "automatic-folders"\)'), '=> Path.Combine(RealFolder.Of(AppDataPaths.UserRoot), "automatic-folders")')]
# Scanning. Platform/Scanning.cs stands in for TWAIN, and what a scanner can do is chosen in the dialog, as SANE has no window for it.
CUT['Services/TwainScan.cs'] = [('    private readonly ITwainSession _session;', '}')]
LINES['Services/TwainScan.cs'] = [(re.compile(r'sealed class TwainScan :'), 'sealed partial class TwainScan :')]
LINES['Controls/ScanDialog.cs'] = [(re.compile(r'private readonly CheckBox _showSettings;'), 'private readonly ScanSettings _settings;'),
    (re.compile(r'^\s*internal bool ShowSettings => .*'), ''), (re.compile(r'string\? lastScanner, bool showSettings\)'), 'string? lastScanner, IReadOnlyList<NTwain.DataSource> sources)'),
    (re.compile(r'Text = L\("Str_Scan_Hint"\)'), 'Text = WithoutWindows.AroundTheMiddle(L("Str_Scan_Hint"))'),
    (re.compile(r'_showSettings = UiKit\.CheckBox\(.*'), '_settings = new ScanSettings(sources, _scanners, box => { if (owner.TryFindResource(box is Slider ? "DarkSlider" : "DarkComboBox") is Style style) box.Style = style; });'),
    (re.compile(r'^\s*_showSettings\.IsChecked = showSettings;'), ''), (re.compile(r'Children\.Add\(_showSettings\)'), 'Children.Add(_settings)'),
    (re.compile(r'Confirmed = true; Close\(\);'), 'Confirmed = true; _settings.Save(); Close();')]
LINES['Shell/ScanToPdf.cs'] = [(re.compile(r'^(\s*)if \(!TwainScan\.ManagerInstalled\)'), r'\1if (TwainScan.Busy) return; if (!TwainScan.ManagerInstalled)'),
    (re.compile(r'Loc\("Str_Scan_NoManager"\)'), 'TwainScan.Missing'), (re.compile(r'Loc\("Str_Scan_NoScanners"\)'), r'\g<0>.Replace("TWAIN", "SANE")'),
    (re.compile(r'sources = scan\.Sources;'), 'sources = await FindScanners(scan);'),
    (re.compile(r'App\.GetSetting\(ScanSettingsWindowSetting\) != "0"\)'), 'sources)'), (re.compile(r'^\s*App\.SetSetting\(ScanSettingsWindowSetting, .*'), ''),
    (re.compile(r'await scan\.ScanAsync\(chosen, dialog\.ShowSettings, folder\)'), 'await ScanPages(scan, chosen, folder)')]
LINES['Features/Cli/CliRunner.Scan.cs'] = [EXE, (re.compile(r'(--scanner <name>\]) \[--show-settings\]'), r'\1 [--source <s>] [--mode <m>] [--resolution <dpi>]'),
    (re.compile(r'"  --show-settings opens the scanner.*'), '"  --source, --mode and --resolution take what --list shows; the rest are as last chosen in Scan to PDF.";'),
    # SANE has no settings window, so the command takes the scanner's choices itself (Platform/CommandLine.cs).
    (re.compile(r'^(\s*)foreach \(NTwain\.DataSource source in sources\) con\.WriteLine\("  " \+ source\.Name\);'), r'\1foreach (NTwain.DataSource source in sources) ListScanner(source, con);'),
    (re.compile(r'^(\s*)string output = Path\.GetFullPath\(pos\[0\]\);'), r'\1if (ScanChoices(chosen, options, con) is int refused) return refused;\n\1string output = Path.GetFullPath(pos[0]);'),
    (re.compile(r'if \(!list && pos\.Count != 1\)'), 'if (!list && pos.Count != 1 || options.ContainsKey("--show-settings"))'),
    (re.compile(r'"The 64-bit TWAIN manager .*"\);'), '"Scanning needs the scanimage program, which is not installed. The package is called sane-utils on Debian and Ubuntu, sane-backends on Fedora and sane on Arch.");'),
    (re.compile(r'^\s*using var window = new HwndSource\(.*'), ''), (re.compile(r'TwainScan\.Open\(window\.Handle\)'), 'TwainScan.Open(IntPtr.Zero)'),
    (re.compile(r'^\s*(?:var frame = new DispatcherFrame|Dispatcher dispatcher = |scanning\.ContinueWith|Dispatcher\.PushFrame).*'), '')]
LINES['Features/Cli/CliRunner.cs'] += [(re.compile(r'(scan <out\.pdf> \[--scanner <name>\]) \[--show-settings\]'), r'\1 [--source <s>] [--mode <m>] [--resolution <dpi>]'), (re.compile(r'through a TWAIN scanner'), 'through a SANE scanner')]
LINES['Controls/GuidedTasksDialog.cs'] = [AUTOMATION_ID]
LINES['Shell/GuidedTasks.cs'] = [(re.compile(r'\bOpenFromExternal\(path\)'), 'OpenInNewTab(path)')]
# What a page tool did stays up for a moment: the pages it changed are drawn again right after, and that writes the page number.
for tool in ('PageArrangement', 'DivideSpreads', 'RasterizeRegion', 'ExtractImage', 'DocumentTools'):
    LINES['Shell/%s.cs' % tool] = LINES.get('Shell/%s.cs' % tool, []) + [(re.compile(r'^(\s*)SetStatus\('), r'\1ShowResult(')]
GRAIN_BRUSH = (re.compile(r'new ImageBrush\(grain\)'), 'new ImageBrush(grain as Avalonia.Media.IImageBrushSource)')
CENTERED = (re.compile(r'RenderTransformOrigin = new Point\('), 'RenderTransformOrigin = GradientPoint.At(')
# Printing goes to CUPS: Compat/Printing.cs stands in for the printer types and Platform/PrintPreviewWindow.Job.cs makes the job. A Windows
# driver has a ticket in XML and a window of its own; here neither exists, so what reads them is left out, and the "..." button opens
# the printer's CUPS options instead (Platform/PrinterOptionsDialog.cs).
CUT['Services/PrintJobTicket.cs'] = [('    private static readonly XNamespace Framework', '    /// <summary>The settings the print window has controls for.'), ('    /// <summary>What a driver ticket says', '    /// <summary>The scale that fits an oversized page'),
    ('    /// <summary>Reads the settings a driver ticket implies', '}')]
LINES['Services/PrintJobTicket.cs'] = [(re.compile(r'internal static class PrintJobTicket'), 'internal static partial class PrintJobTicket')]
CUT['Controls/PrintPreviewWindow.cs'] = [('            DataObject.AddPastingHandler(box,', '            box.PreviewKeyDown += (_, ev) =>'), ('            bool confirmed = false;\n            try', '            _driverConfirmsNoColor = confirmed;'), ('                if (!ok && _queue is not null)', '            }\n            catch { /* capability query not supported'),
    ("        // Opens the printer driver's own preferences dialog", '        private async void DoPrint()'), ('                // Re-rasterize ONLY the selected pages', '                if (cancellationToken.IsCancellationRequested || !IsLoaded) return;\n                PrintedPageCount'),
    ('        /// <summary>\n        /// Composes the sheet sequence and spools it from a dedicated', '        // Body scrim with a spinner')]
LINES['Controls/PrintPreviewWindow.cs'] = [(re.compile(r'S\("Str_Dlg_NoPrinter"\)'), 'System.Printing.Cups.NoPrinter(S("Str_Dlg_NoPrinter"))'),
    # The job asks CUPS to leave its own color correction off (cm-calibration), so only a driver's own can be left on.
    (re.compile(r'"Str_Print_TurnOffDriverColor"'), '"Str_Print_TurnOffDriverColorCups"'),
    (re.compile(r'_driverConfirmsNoColor = confirmed;'), '_driverConfirmsNoColor = false;'),    (re.compile(r'if \(aw <= 0 \|\| ah <= 0\) \{ aw = _areaW; ah = _areaH; \}'), r'\g<0> bool ok = await SpoolSheets(indices, copies, aw, ah, ticket, statusText, cancellationToken);'),
    # Typing and pasting into a number box: Platform/PrintPreviewWindow.Job.cs.
    (re.compile(r'box\.PreviewTextInput \+= .*'), 'DigitsOnly(box);'), (re.compile(r'^\s*OverridesDefaultStyle = true,'), ''), (re.compile(r'\bStrokeDashCap\b'), 'StrokeStartLineCap'),
    (re.compile(r'\bAutomationLiveSetting\.'), 'System.Windows.Automation.AutomationLiveSetting.'), (re.compile(r'UIElement\.IsKeyboardFocusedProperty'), 'InputElement.IsFocusedProperty'), GRAIN_BRUSH, CENTERED]
LINES['Shell/ContextMenu.cs'] = [(re.compile(r'RenderTransformOrigin = new Point\(0\.5, 0\.5\)'), 'RenderTransformOrigin = RelativePoint.Center'),
    (re.compile(r'custom\.ClearValue\(ContextMenu\.(\w+)Property\);'), r'custom.\1 = 0;'),
    # A menu about the sidebar's side alone has nothing to show.
    (re.compile(r'\bmenu\.IsOpen = true;'), 'menu.IsOpen = menu.Items.Count > 0;'),
    (re.compile(r'item\.Click \+= click;'), 'item.Click += (s, e) => click(s!, e);')]
# The list panels: one row is selected at a time, and the panel around a tree scrolls it.
LINES['Shell/SidebarPanels.cs'] = [(re.compile(r'FlyoutPlacement\.UsePane\(ContentPane, _sidebarSide\)'), 'FlyoutPlacement.UsePane(ContentPane, _windowFrame, _sidebarSide)'),(re.compile(r'\bclicked\.IsSelected = true;'), 'if (_sidebarPanelTree is { } shown) shown.SelectedItem = clicked;'),
    (re.compile(r'tree\.SelectedItemChanged \+= SidebarPanelTree_SelectedItemChanged;'),
     'tree.SelectionChanged += (_, _) => SidebarPanelTree_SelectedItemChanged(tree, new(null!, tree.SelectedItem!)); ScrollViewer.SetHorizontalScrollBarVisibility(tree, ScrollBarVisibility.Disabled); ScrollViewer.SetVerticalScrollBarVisibility(tree, ScrollBarVisibility.Disabled);')]
for name in ('Shell/Comments.cs', 'Controls/NativeDiagnosticsDialog.cs'):
    LINES[name] = [(re.compile(r'\bClipboard\.SetText'), 'KillerFamily.Compat.Clipboard.SetText')]   # a window has a Clipboard of its own here
# A tab in another window: which window the pointer is over comes from Platform/MainWindow.TearOut.cs.
CUT['Shell/TabTearOut.cs'] = [('        internal bool TryMoveTabToWindowUnderCursor(', '    }\n}')]
LINES['Shell/TabTearOut.cs'] = [(re.compile(r'else viewer\.RenderActiveSessionExt\(\);'), 'else { OpenSidebarForDocument(); viewer.RenderActiveSessionExt(); }')]   # the sidebar opens before the page is built
CUT['Controls/Viewer/PdfViewer.TabStrip.cs'] = [('        private static void OpenContainingFolder(', '        private void CloseTab_Click(')]   # Platform/PdfViewer.Folder.cs
# The file picker carries its own Linux branches; only this message still needs Windows.
LINES['Controls/FileDialog.NewFolder.cs'] = [(re.compile(r'new System\.ComponentModel\.Win32Exception\(1460\)\.Message'), 'new TimeoutException().Message')]
CUT['Controls/UiKit.cs'] = [('    // WPF has no built-in animation for GridLength', '    // Design tokens (fonts, radii, shadows)')]   # Compat/SystemWindows.cs
CUT['Services/AnnotationRotate.cs'] = [('            var path = System.Windows.Media.PathGeometry.CreateFromGeometry(', '        }\n    }\n}')]
LINES['Services/AnnotationRotate.cs'] = [(re.compile(r'^(\s*private static string TurnPath\(.*\))$'), r'\1 => OutlineTurn.Apply(data, matrix); private static void Turned()')]   # Platform/OutlineTurn.cs
LINES['Controls/Viewer/PdfViewer.Forms.cs'].append((re.compile(r'itemStyle\.Setters\.Add\(new Setter\('), 'itemStyle.Setters.Add(new Avalonia.Styling.Setter('))
# An extension needs its receiver written out, and the wheel over a slider hooks the toolkit's own event.
LINES['Controls/UiKit.cs'] = [(re.compile(r'(?<![.\w])(SetResourceReference|TryFindResource)\('), r'this.\1('), (re.compile(r'^(\s*)(MouseEnter|MouseLeave) \+='), r'\1this.\2 +='), (re.compile(r'= IsMouseOver;'), '= this.IsMouseOver;'),
    (re.compile(r'^\s*FocusVisualStyle = null;'), ''), (re.compile(r'SelectionTextBrushProperty'), 'SelectionForegroundBrushProperty'), (re.compile(r'^\s*tb\.SetResourceReference\(TextBox\.SelectionOpacityProperty.*'), ''),
    (re.compile(r'^(\s*)EventManager\.RegisterClassHandler\(typeof\(Slider\), .*'), r'\1InputElement.PointerWheelChangedEvent.AddClassHandler<Slider>((s, e) => { var wheel = new MouseWheelEventArgs(e); SliderWheelAdjust(s, wheel); }, RoutingStrategies.Tunnel);'),
    (re.compile(r'^\s*new MouseWheelEventHandler\(SliderWheelAdjust\)\);'), '')]
# The dialog card is shared. Its window plumbing is in Platform/DialogFrame.Linux.cs, and windows sized from a page come in with printing.
CUT['Controls/DialogFrame.cs'] = [('        // ---- Page windows: resizable', '        private static Border FrameRing('),
    ('            listStyle.Setters.Add(new Setter(Control.BackgroundProperty', '            TextOptions.SetTextFormattingMode(win,')]
LINES['Controls/DialogFrame.cs'] = [(re.compile(r'internal static class DialogFrame'), 'internal static partial class DialogFrame'), (re.compile(r'internal static Image TitleIcon'), 'internal static Controls.AppIcon TitleIcon'),
    (re.compile(r'var frames = BitmapDecoder\.Create\(.*'), 'var frames = new[] { Controls.AppIcon.Main };'), (re.compile(r'^\s*BitmapCreateOptions\.None, BitmapCacheOption\.OnLoad\)\.Frames;'), ''),
    (re.compile(r'internal static ImageSource\? GrainTexture'), 'internal static BitmapSource? GrainTexture'), (re.compile(r'return main\.GrainTextureSource;'), 'return main.GrainTextureSource as BitmapSource;'),
    (re.compile(r'^\s*WindowChrome\.SetIsHitTestVisibleInChrome\(.*'), ''), (re.compile(r'^\s*RenderOptions\.SetClearTypeHint\(.*'), ''),
    (re.compile(r'var listStyle = new Style\(typeof\(ListBox\)\);'), 'ListColors(win);'), (re.compile(r'SetBinding\(shadow\.Effect,'), 'SetBinding((AvaloniaObject)shadow.Effect!,')]
LINES['Controls/KillerDialog.cs'] = [(re.compile(r'private static Image TitleIcon'), 'private static Controls.AppIcon TitleIcon'), (re.compile(r'KillerPDF\.Controls\.PageWindowLayout\.ThemeBrush\((.*)\);'), r'\1 as Brush ?? Brushes.Transparent;')]
LINES['Controls/DeletePagesDialog.cs'] = [(re.compile(r'new Binding\(nameof\(PageThumbnailVm\.Thumbnail\)\) \{ Source = vm \}'), 'vm, () => vm.Thumbnail')]
LINES['Controls/DialogParts.cs'] = [(re.compile(r'button\.Click \+= click;'), 'button.Click += (s, e) => click(s!, e);')]
# The icon draws itself here (Kit/AppIcon.cs).
# Image already has a meaning in every file here (Compat/Missing.cs), so the one place that wants the app's icon says so.
LINES['Controls/DialogChrome.cs'] = [(re.compile(r'^using Image = KillerPDF\.Controls\.AppIcon;.*'), ''), (re.compile(r'SetTitleIcon\(Image icon\)'), 'SetTitleIcon(AppIcon icon)'), (re.compile(r'BitmapDecoder\.Create\(.*\)\.Frames;'), 'new[] { AppIcon.Main };')]
# The tool options rows.
LINES['Shell/AnnotationBars.cs'] = [(re.compile(r'where T : Freezable'), 'where T : Avalonia.Media.Brush')]
LINES['Controls/ToolOptionsBar.cs'] = [(re.compile(r'OnPropertyChanged\(DependencyPropertyChangedEventArgs e\)'), 'OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)'),
    (re.compile(r'^(\s*)(SetResourceReference|AddHandler)\('), r'\1this.\2('), (re.compile(r'\(PreviewMouseLeftButtonDownEvent'), '(UIElement.PreviewMouseLeftButtonDownEvent'), (re.compile(r'^\s*SnapsToDevicePixels = true;'), '')]
LINES['Shell/ReplacementLayerBar.cs'] = [(re.compile(r'RoutedEventHandler changed ='), 'Action<object, RoutedEventArgs> changed =')]
CLIPBOARD = (re.compile(r'(?<![.\w])Clipboard\.(?=[A-Z])'), 'KillerFamily.Compat.Clipboard.')   # a window has a Clipboard of its own here
LINES['Shell/TextSettingsBar.cs'] = [CLIPBOARD, (re.compile(r'SelectionTextBrushProperty'), 'SelectionForegroundBrushProperty'), (re.compile(r'^\s*\w+\.SetResourceReference\(TextBox\.SelectionOpacityProperty.*'), '')]
LINES['Controls/DocumentReportDialog.cs'] = LINES['Controls/MeasurementReportDialog.cs'] = LINES['Shell/KeyboardShortcuts.cs'] = LINES['Shell/AnnotationCard.cs'] = [CLIPBOARD]
LINES['Controls/AccessibilityReviewDialog.cs'] = [CLIPBOARD, AUTOMATION_ID]
LINES['Controls/FormRecognitionReviewDialog.cs'] = LINES['Controls/SeparationPreviewDialog.cs'] = [GRAIN_BRUSH]
# Marks copied here stay the ones to paste until something else is copied. Linux keeps no count of that, so what is on the clipboard is compared.
LINES['Services/MarkupClipboard.cs'] = [(re.compile(r'GetClipboardSequenceNumber\(\);$'), 'ClipboardPictures.Fingerprint();'), (re.compile(r'^\s*\[DllImport.*'), '')]
# A section header says whether it is open through the toolkit's own peer (Platform/SectionPeer.cs).
CUT['Controls/PageWindowLayout.cs'] = [('        private sealed class Peer(SectionHeader owner)', '    }\n\n    /// <summary>\n    /// Lays its children out row-major')]
LINES['Controls/PageWindowLayout.cs'] = [(re.compile(r'private protected override FrameworkElementAutomationPeer\? WpfPeer\(\) => new Peer\(this\)'), 'protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new SectionPeer(this)'),
    (re.compile(r'UIElementAutomationPeer\.FromElement\(this\) is Peer peer'), 'Avalonia.Automation.Peers.ControlAutomationPeer.FromElement(this) is SectionPeer peer'),
    (re.compile(r'^(\s*)(Checked|Unchecked) \+='), r'\1this.\2 +='), (re.compile(r'\bInternalChildren\b'), 'Children')]
# A class made from a toolkit button needs telling that it looks like one.
BUTTON_LOOK = 'protected override Type StyleKeyOverride => typeof(Button); '
LINES['Services/SavedSignatureButton.cs'] = [(re.compile(r'^(\s*)(public SavedSignatureButton\()'), r'\1' + BUTTON_LOOK + r'\2'), (re.compile(r'^(\s*)PreviewMouseLeftButtonDown \+='), r'\1this.PreviewMouseLeftButtonDown +=')]
LINES['Controls/PageNavButtons.cs'] = [(re.compile(r'^(\s*)(internal PageNavButton\()'), r'\1' + BUTTON_LOOK + r'\2'), (re.compile(r'(?<![.\w])(SetResourceReference|IsMouseOver|IsPressed)\b(?! ?=>)'), r'this.\1'),
    (re.compile(r'OnPropertyChanged\(DependencyPropertyChangedEventArgs e\)'), 'OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)'),
    (re.compile(r'\(StyleProperty,'), '(ThemeProperty,'), (re.compile(r'== IsMouseOverProperty'), '== IsPointerOverProperty')]
LINES['Controls/SwatchRow.cs'] = [(re.compile(r'\(FrameworkElement\.StyleProperty,'), '(ThemeProperty,')]
# The rows of a page window's size that the toolkit keeps its own way (Platform/DialogFrame.Linux.cs).
CUT['Controls/PageWindowSizing.cs'] = [('        /// <summary>Restores the saved placement', '        /// <summary>The top-left corner'), ("        /// <summary>Saves this window type's size", '    }\n}')]
LINES['Controls/StampWindow.cs'] = [GRAIN_BRUSH, CENTERED]
LINES['Controls/SpreadDivideDialog.cs'] = [GRAIN_BRUSH]
# A matrix is fixed once made here, a picture turns around its middle unless told otherwise, and a drag holds the pointer itself.
LINES['Controls/TransformWindow.cs'] = [(re.compile(r'new ImageBrush\(pgGrain\)'), 'new ImageBrush(pgGrain as Avalonia.Media.IImageBrushSource)'),
    (re.compile(r'\bMouse\.(PreviewMouse(?:Move|Up)Event)'), r'UIElement.\1'),
    (re.compile(r'Mouse\.Capture\(_perspectiveCanvas, CaptureMode\.SubTree\);'), '_perspectiveCanvas.CaptureMouse();'), (re.compile(r'Mouse\.Capture\(null\);'), '_perspectiveCanvas.ReleaseMouseCapture();'),
    (re.compile(r'_preview\.RenderTransform = _previewTransform;'), r'_preview.RenderTransformOrigin = RelativePoint.TopLeft; \g<0>'),
    (re.compile(r'\bmatrix\.Translate\((.*)\);'), r'matrix *= Avalonia.Matrix.CreateTranslation(\1);'),
    (re.compile(r'\bmatrix\.ScaleAt\(factor, factor, anchor\.X, anchor\.Y\);'), 'matrix = matrix * Avalonia.Matrix.CreateTranslation(-anchor.X, -anchor.Y) * Avalonia.Matrix.CreateScale(factor, factor) * Avalonia.Matrix.CreateTranslation(anchor.X, anchor.Y);'),
    (re.compile(r'\bmatrix\.OffsetX = Offset\(matrix\.OffsetX, (.*)\);'), r'matrix = new Matrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, Offset(matrix.M31, \1), matrix.M32);'),
    (re.compile(r'\bmatrix\.OffsetY = Offset\(matrix\.OffsetY, (.*)\);'), r'matrix = new Matrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, Offset(matrix.M32, \1));')]
# The picture of the selection is made again by its first write, and the toolkit redraws it only when told to.
LINES['Controls/ExtractImageDialog.cs'] = [GRAIN_BRUSH, (re.compile(r'^\s*_overlay\.Source = _overlayBitmap;'), ''),
    (re.compile(r'(_overlayBitmap\.WritePixels\(.*\);)'), r'\1 _overlay.Source = (BitmapSource)_overlayBitmap; _overlay.InvalidateVisual();'),
    (re.compile(r'_keyPointer\.X ([-+])= step;'), r'_keyPointer = new Point(_keyPointer.X \1 step, _keyPointer.Y);'), (re.compile(r'_keyPointer\.Y ([-+])= step;'), r'_keyPointer = new Point(_keyPointer.X, _keyPointer.Y \1 step);')]
LINES['Shell/Stamps.cs'] = [CENTERED]
LINES['Controls/ParagraphEditDialog.cs'] = [GRAIN_BRUSH, (re.compile(r'\bId\(DependencyObject element'), 'Id(StyledElement element')]
# The second line of a row takes the row's own text color while it is selected (Platform/RowInk.cs).
CUT['Controls/TextFieldPresetsDialog.cs'] = [('            var detailStyle = new Style(typeof(TextBlock));', '            detail.Style = detailStyle;')]
LINES['Controls/TextFieldPresetsDialog.cs'] = [(re.compile(r'detail\.Style = detailStyle;'), 'RowInk.Follow(detail);')]
CUT['Controls/CertificateCatalogDialog.cs'] = [('            var style = new Style(typeof(TextBlock));', '            detail.Style = style;')]
LINES['Controls/CertificateCatalogDialog.cs'] = [(re.compile(r'detail\.Style = style;'), 'RowInk.Follow(detail);'), (re.compile(r'^\s*_list\.HorizontalContentAlignment = .*'), ''),   # rows fill a dialog's list here
    (re.compile(r'L\("Str_CertCatalog_Hint"\)'), 'WithoutWindows.AfterFirstSentence(L("Str_CertCatalog_Hint"))')]   # its first sentence is about the Windows stores
# A store certificate signs inside the store (Platform/CertificateStore.cs), so its key travels beside it and not in it.
LINES['Services/Signing/KillerCmsSigner.cs'] = [(re.compile(r'new CmsSigner\(cert\)'), 'new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, cert, StoreKeys.For(cert))')]
LINES['Services/Signing/PdfSigner.cs'] = [(re.compile(r'if \(!cert\.HasPrivateKey\)'), 'if (!cert.HasPrivateKey && StoreKeys.For(cert) is null)')]
# Roots added to the desktop's NSS stores count as Windows' added roots do: tried after the system's.
LINES['Services/Signing/CertificateCatalog.cs'] = [(re.compile(r'^(\s*)var policy = new PdfSignatureTrustOptions$'),
    r'\1foreach (X509Certificate2 nss in Nss.TrustedAuthorities()) { certificates.Add(nss); roots.Add(nss); }\n\g<0>')]
LINES['Features/Cli/CliRunner.Sign.cs'] += [(re.compile(r'if \(!certificate\.HasPrivateKey\)'), 'if (!certificate.HasPrivateKey && StoreKeys.For(certificate) is null)'),
    # Here the certificates are NSS's (~/.pki/nssdb, which Chrome shares) and any smart card's.
    (re.compile(r'from your Windows personal store by thumbprint or name\.'), 'from your NSS store (~/.pki/nssdb) or smart card by thumbprint or name.\\\\n"\n            + "  A locked store or card reads its password or PIN from the next line of standard input.')]
LINES['Controls/SignDocumentDialog.cs'] = [(re.compile(r'L\("(Str_Sign_FromStore|Str_Sign_NoStoreCert)"\)'), r'WithoutWindows.Unnamed(L("\1"))'),
    (re.compile(r'^\s*KillerFamily\.Windowing\.WorkAreaFit\.Fit\(this, keepMargin: false\);'), '')]
LINES['Controls/SignaturePlacer.cs'] = [GRAIN_BRUSH]
LINES['Controls/TextStampDialogs.cs'] = [(re.compile(r'combo\.AddHandler\(TextBoxBase\.TextChangedEvent, new TextChangedEventHandler\(\(_, _\) => Refresh\(\)\)\);'), 'combo.PropertyChanged += (_, e) => { if (e.Property == ComboBox.TextProperty) Refresh(); };')]
LINES['Shell/SignatureEditor.cs'] = [(re.compile(r'new LinearGradientBrush\(new GradientStopCollection'), 'GradientPoint.Sweep(new List<GradientStop>')]
LINES['Shell/Signing.cs'] = [(re.compile(r'SizeChangedEventHandler refit'), 'EventHandler<SizeChangedEventArgs> refit')]
# Dragging a signature from the picker onto the page stays inside the window, so it needs no desktop drag (Platform/MainWindow.Signing.cs).
CUT['Shell/SignaturePlacement.cs'] = [('    private void InitializeSignaturePlacement(', '    private bool SignatureDragIsCurrent(')]
LINES['Shell/SignaturePlacement.cs'] = [(re.compile(r'^\s*(?:private bool SignatureDropIsCurrent|_signatureDragOrigin is \{ \} origin && Ref|&& SignatureDragIsCurrent\(origin\) && ReferenceEquals\(e\.Data).*'), '')]
# Reading a color off the screen goes through the desktop and takes as long as the user does (Platform/ScreenColor.cs).
CUT['Controls/ColorPickerDialog.cs'] = [('        private void RunEyedropperCore()', '        private static List<Color> LoadSaved()'), ('        [StructLayout(LayoutKind.Sequential)]', '    }\n}')]
LINES['Controls/ColorPickerDialog.cs'] = [(re.compile(r'RunEyedropperCore\(\);'), 'if (await KillerPDF.Services.ScreenColor.PickAsync(this) is { } picked && IsVisible) SetFromColor(picked);'), (re.compile(r'private void RunEyedropper\(\)'), 'private async void RunEyedropper()'),
    (re.compile(r'new LinearGradientBrush\((Color.*?\)), (Color.*?\)), 0\)'), r'GradientPoint.Along(\1, \2)'), (re.compile(r'new LinearGradientBrush\((Color.*?\)), (Color.*?\)), 90\)'), r'GradientPoint.Down(\1, \2)')]
# App Settings shows the choices that do something here (Platform/MainWindow.AppSettings.cs): no updates yet, and the tray only where the desktop has one.
CUT['Shell/AppSettings.cs'] = [('        private static void Bind(', '    }\n}')]
LINES['Shell/AppSettings.cs'] = [(re.compile(r'^\s*new Binding\(nameof\(ComboBox\.SelectedIndex\).*'), ''),
    (re.compile(r'dlg\.RestoreSession\.SetBinding\(Selector\.SelectedIndexProperty,'), 'Bind(dlg.RestoreSession, RestoreSessionCombo);')]
CUT['Controls/AppSettingsDialog.cs'] = [('        ShowShortcuts.SetBinding(', '        LinkConfirm = Check(')]
LINES['Controls/AppSettingsDialog.cs'] = [(re.compile(r'^(\s*)LinkConfirm = Check\('), r'\1Shell.MainWindow.BindShortcutHints(ShowShortcuts); LinkConfirm = Check('),
    (re.compile(r'Rows\(CloseToTray, (ShowShortcuts, LinkConfirm, AskOpenTabs, RasterWarn, Animations), startToolRow\)'), r'Rows(KillerFamily.Shell.CloseToTray.Available ? [CloseToTray, \1, GnomeFiles, startToolRow] : [\1, GnomeFiles, startToolRow])'),
    # Linux only: GNOME Files' right-click menu (Platform/NautilusScripts.cs), the last box in Behavior.
    (re.compile(r'^(\s*)RasterWarn = Check\((.*)$'), r'\1RasterWarn = Check(\2 var GnomeFiles = NautilusScripts.Box(Check("Str_Settings_GnomeFilesMenu", "AppSettingsGnomeFilesMenu"));'),
    (re.compile(r'Rows\(StartupUpdateCheck, WhatsNew, restoreRow\)'), 'Rows(WhatsNew, restoreRow)'),
    (re.compile(r'CloseToTray\.Focus\(\)'), '(CloseToTray.Parent is null ? ShowShortcuts : CloseToTray).Focus()'),(re.compile(r'\(StyleProperty,'), '(ThemeProperty,'),
    (re.compile(r'is Style comboStyle\) RestoreSession\.Style ='), 'is Avalonia.Styling.ControlTheme comboStyle) RestoreSession.Theme =')]
# The About card, and above a dialog (Platform/MainWindow.AboutHost.cs). What updates the app comes in once there is a release to update to.
CUT['Shell/About.Extras.cs'] = [('        // ---- About above dialogs and tool windows', '        // ---- Card content that never varies')]
LINES['Shell/About.Extras.cs'] = [(re.compile(r'IAboutTray, IAboutUpdateRestart'), 'IAboutTray'),
    (re.compile(r'^\s*Controls\.GrainTexture\.Track\((?:About|WhatsNew)GrainBrush\);'), ''),
    (re.compile(r'Loc\("Str_Tagline"\)'), lambda _: r'Loc("Str_Tagline").Replace("Windows", "Linux").Replace("উইন্ডোজ", "লিনাক্স")'),   # the Bengali text spells the name in its own letters
    (re.compile(r'new Hyperlink\(new Run\(text\)\)'), 'new Hyperlink'), (re.compile(r'^(\s*)TextDecorations = null$'), r'\1TextDecorations = null, Text = text'),
]
KEEP['Features/About/AboutController.Extras.cs'] = [('        // An unsigned build has no thumbprint', '        partial void UpdateNotVerified(')]
LINES['Features/About/AboutController.Extras.cs'] = [(re.compile(r'string\.IsNullOrEmpty\(value\)'), 'value is null or "" or "(none)"')]   # what the kit's Linux stand-in says
LINES['Features/About/AboutController.cs'] = [(re.compile(r'CodeSignature\.ExeSha256\(\)'), 'AppPackage.Sha256()')]   # Platform/AppPackage.cs
# The shortcuts card, its map and the window that moves keys leave out commands that are not here yet, as the tool search does.
LINES['Shell/ShortcutsOverlay.cs'] = [(re.compile(r'KsGroups\.Where\(g => g\.Right == right\)'), 'KsGroups.Where(g => g.Right == right && ShortcutTable.Rows(false).Any(b => b.Cat == g.Cat))')]
# The button follows a language switch, and the map keeps its lit layer after a key moves.
LINES['Shell/ShortcutCustomize.cs'] = [(re.compile(r'customize\.Tag = "customize";'), 'customize.Tag = "customize"; customize.SetResourceReference(ContentProperty, "Str_KS_Customize");')]
LINES['Controls/ShortcutCustomizeDialog.cs'] = [GRAIN_BRUSH,
    (re.compile(r'is Style overlay\) scroll\.Style = overlay;'), 'is Avalonia.Styling.ControlTheme overlay) scroll.Theme = overlay;')]
# The window that reports a crash, its words and its buttons. Platform/Crash.cs catches the error.
KEEP['App.xaml.cs'] += [('        private static string CrashText(', '        private static Button MakeTitleBarCloseButton('),
    ('        private static Button MakeCrashButton(', '        // ============================================================\n        // Public surface used by MainWindow')]
LINES.setdefault('App.xaml.cs', []).extend([(re.compile(r'as System\.Windows\.Media\.Effects\.Effect;'), 'as Avalonia.Media.DropShadowDirectionEffect;'),
    (re.compile(r'\bServices\.CrashTextScrub\.Paths\('), 'ScrubPaths(')])
# A key pressed with Alt arrives as itself here, not as a system key.
LINES.setdefault('Shell/Search.cs', []).extend([(re.compile(r' \|\| e\.Key != Key\.System\) return false;'), ') return false;'),
    (re.compile(r'\(e\.Key == Key\.Enter \|\| \(e\.Key == Key\.System && e\.SystemKey == Key\.Enter\)\)'), '(e.Key == Key.Enter)')])
SKIP = re.compile(r'\s*(?:using\s+(?:static\s+)?[\w.]+;|namespace |//)')


def gradient(match):
    """Gradient ends are points with a unit here."""
    text = match.group(0)
    return re.sub(r'\bnew Point\(', 'GradientPoint.Px(' if 'BrushMappingMode.Absolute' in text else 'GradientPoint.At(', text)


def keep(text, parts):
    """Empties every line of the window's class, or of the file's own, outside the parts asked for."""
    at = text.index('{\n', text.index(' partial class ' + ('MainWindow' if ' partial class MainWindow' in text else ''))) + 2
    end = text.rindex('    }\n}')
    out = [text[:at]]
    for first, after in parts:
        a = text.index(first, at)
        b = end if after == '    }\n}' else text.index(after, a)
        out += ['\n' * text.count('\n', at, a), text[a:b]]
        at = b
    return ''.join(out) + '\n' * text.count('\n', at, end) + text[end:]


# Each LINES rule that changed a line, by file and place in its list. A rule that changes nothing means the Windows line it
# was written for was reworded, and the Linux build would quietly lose what the rule gave it.
MATCHED = set()


def translate(text, rel=''):
    if rel in KEEP:
        text = keep(text, KEEP[rel])
    # A kit file that names a Linux type of its own for an alias (#else using BorderBase = KillerFamily.Compat.DrawnBorder) keeps
    # that name. Renamed to the Windows type's, it made every Border in the file the Linux type, and no card with tiles opened.
    used = {a: 'ShapePath' if n == 'Path' else n for a, n in ALIAS.findall(text)
            if not re.search(r'^using %s = KillerFamily\.' % a, text, re.M)}
    shapes = 'using System.Windows.Shapes;' in text and 'using System.IO;' not in text
    text = GRADIENT.sub(gradient, ALIAS.sub('', text))
    for first, after in CUT.get(rel, []):
        a, b = text.index(first), text.rindex(after)
        text = text[:a] + '\n' * text.count('\n', a, b) + text[b:]
    own = LINES.get(rel, [])
    out = []
    for line in text.split('\n'):
        if not SKIP.match(line):
            # System.IO.Path keeps the bare name, so WPF's path shape takes another.
            line = re.sub(r'(?:System\.Windows\.Shapes|Shapes)\.Path\b', 'ShapePath', line)
            if shapes:
                line = re.sub(r'(?<![.\w"])Path\b(?=\s*[>{(?,\[]|\s+\w|\.\w+Property)', 'ShapePath', line)
            line = DRAWN.sub(r'\1DrawnBorder', line)
            line = FULL.sub('', line).replace(PEER, 'private protected override FrameworkElementAutomationPeer? WpfPeer()')
            # Compat/Missing.cs has this build's GradientPoint.
            line = line.replace('KillerPDF.Services.GradientPoint.', 'GradientPoint.')
            line = re.sub(r'\.Format == PixelFormats\b', '.PixelLayout == PixelFormats', line)
            line = line.replace('.ItemContainerGenerator.ContainerFromItem(', '.ContainerFromItem(').replace('.ItemContainerGenerator.ContainerFromIndex(', '.ContainerFromIndex(')
            line = re.sub(r'\bnew MatrixTransform\((?=[^()]*,)', 'GradientPoint.Matrix(', line)
            line = IN_PLACE.sub(lambda m: m[0] if m[2] in ('Rect', 'Vector') else '%s%s = %s.Wpf%s(' % (m[1], m[2], m[2], m[3]), line)
            line = CORNERS.sub(r'\g<0>.Normalize()', line)
            line = SET_PART.sub(r'\1\2 = \2.With\3(\4);', line)
            line = re.sub(r'\bRect\.(Intersect|Offset|Transform)\(', r'GradientPoint.\1(', line)
            # The app's table gives only its own entries here, without the theme's files under it.
            line = re.sub(r'\bApplication\.Current\.Resources\[([^\]]+)\](?!\s*=[^=])', r'Application.Current.TryFindResource(\1)', line)
            for at, (find, put) in enumerate(own):
                line, made = find.subn(put, line)
                if made:
                    MATCHED.add((rel, at))
            # WPF's right is the far side of a window read from right to left too; here only End is.
            line = line.replace('TextAlignment.Right', 'TextAlignment.End').replace('TextAlignment.Left', 'TextAlignment.Start')
            # The app's own faces by the path this toolkit knows. A name it cannot find falls to the next one in the list, whose size differs.
            line = line.replace('"./Fonts/#', '"avares://KillerPDF/Fonts/#')
            # Text starts out in the family that is always here, and any other is shown in the one it is saved in.
            # A table that names the font a PDF uses is data, not a default: a PDF set in Segoe UI still says Segoe UI.
            if '["segoeui"]' not in line:
                line = line.replace('"Segoe UI"', '"Liberation Sans"')
            if rel.startswith('Controls/Viewer/') or rel == 'Shell/TextSettingsBar.cs':
                line = TEXT_FAMILY.sub(r'new FontFamily(Services.InstalledFontCatalog.ShownAs(\1))', line)
            for alias, name in used.items():
                line = re.sub(r'\b%s\b' % alias, name, line)
        out.append(line)
    return '\n'.join(out)


def main():
    listing, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    wanted = set()
    for rel in open(listing, encoding='utf-8-sig').read().splitlines():
        rel = rel.strip()
        # A whole path is the same file named from the repository, which the lists above use.
        if os.path.isabs(rel):
            rel = os.path.relpath(rel, ROOT)
        rel = rel.replace('\\', '/').removeprefix('../')
        if not rel:
            continue
        path = os.path.join(ROOT, rel)
        name = rel.replace('/', '__')
        wanted.add(name)
        source = open(path, encoding='utf-8-sig').read()
        text = '#line 1 "%s"\n%s' % (path.replace('\\', '/'), translate(source, rel))
        target = os.path.join(out, name)
        # An unchanged file keeps its time, so the compiler can skip it.
        if not os.path.exists(target) or open(target, encoding='utf-8').read() != text:
            with open(target, 'w', encoding='utf-8', newline='\n') as f:
                f.write(text)
    for name in os.listdir(out):
        if name.endswith('.cs') and name not in wanted:
            os.remove(os.path.join(out, name))
    done = {name.replace('__', '/') for name in wanted}
    stale = [(rel, at, find.pattern) for rel, rules in LINES.items() if rel in done
             for at, (find, _) in enumerate(rules) if (rel, at) not in MATCHED]
    for rel, at, pattern in stale:
        print('wpf2cs: rule %d for %s changed nothing: %s' % (at, rel, pattern), file=sys.stderr)
    if stale:
        sys.exit(1)


main()
