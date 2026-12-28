using System.Diagnostics;
using KillerPDF.Controls;
using KillerPDF.Shell;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using KillerFamily.Windowing;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    public partial class MainWindow : Window
    {
        private PdfWorkingDocument? _doc { get => ActiveViewer?.DocumentRef; set { ActiveViewer?.DocumentRef = value; } }
        private string? _currentFile { get => ActiveViewer?.CurrentFileRef; set { ActiveViewer?.CurrentFileRef = value; } }
        private string? _originalFile { get => ActiveViewer?.OriginalFileRef; set { ActiveViewer?.OriginalFileRef = value; } }
        private Point _dragStartPoint;

        // Zoom
        private double _zoomLevel { get => _view.ZoomLevel; set => _view.ZoomLevel = value; }
        private double _lastRenderZoom { get => _view.LastRenderZoom; set => _view.LastRenderZoom = value; }
        private int _renderedPrimaryPage { get => _view.RenderedPrimaryPage; set => _view.RenderedPrimaryPage = value; }
        // internal: the viewer control aliases these as its own consts (PdfViewer.Bridge.cs).
        // They stay declared here because MainWindow.xaml.cs and KeyboardShortcuts.cs read them
        // too, and a const costs nothing to alias but would drift if duplicated.
        internal const double ZoomMin = 0.05;
        internal const double ZoomMax = 5.0;
        internal const double ZoomStep = 0.15;
        private FitMode _fitMode { get => _view.Fit; set => _view.Fit = value; }
        private System.Windows.Threading.DispatcherTimer? _rerenderTimer { get => _view.RerenderTimer; set => _view.RerenderTimer = value; }
        private System.Threading.CancellationTokenSource? _secondaryRenderCts { get => _view.SecondaryRenderCts; set => _view.SecondaryRenderCts = value; }
        // ── Split pane ─────────────────────────────────────────────────────────────────────
        // The per-view state lives in one object (Models/ViewerState.cs) so a second pane can have
        // its own, and the VIEWER owns it, not the window. The window reads it back through here,
        // so the forwarding properties below (and the ~500 call sites behind them) stay as they
        // are. See BACKLOG.md "Split pane (F10)".
        // ActiveViewer, NOT Viewer: with two panes this has to be the FOCUSED pane's state, or every
        // forwarding property behind it (view mode, zoom, page maps - ~500 call sites) would keep
        // reporting pane A no matter which pane the user is working in.
        private ViewerState _view => ActiveViewer.State;

        private ViewMode _viewMode { get => _view.Mode; set => _view.Mode = value; }
        private Canvas _continuousPanel { get => _view.ContinuousPanel; set => _view.ContinuousPanel = value; }
        private System.Threading.CancellationTokenSource? _continuousRenderCts { get => _view.ContinuousRenderCts; set => _view.ContinuousRenderCts = value; }
        private System.Threading.CancellationTokenSource? _continuousSharpenCts { get => _view.ContinuousSharpenCts; set => _view.ContinuousSharpenCts = value; }
        private HashSet<int> _continuousSharpPages => _view.ContinuousSharpPages;
        private int _continuousSharpW { get => _view.ContinuousSharpW; set => _view.ContinuousSharpW = value; }
        private List<double> _continuousTops => _view.ContinuousTops;
        private int _gridScrollToPage { get => _view.GridScrollToPage; set => _view.GridScrollToPage = value; }
        private int _continuousScrollTarget { get => _view.ContinuousScrollTarget; set => _view.ContinuousScrollTarget = value; }
        private double _continuousPageW { get => _view.ContinuousPageW; set => _view.ContinuousPageW = value; }

        // Editing
        private EditTool _currentTool
        {
            get => ActiveViewer?.CurrentToolRef ?? EditTool.Select;
            set { ActiveViewer?.CurrentToolRef = value; }
        }
        // Per-document state. Not readonly: tab switching swaps these by reference so each
        // open document keeps its own annotations, undo history, form values, and search hits.
        private Dictionary<int, List<PageAnnotation>> _annotations { get => ActiveViewer.AnnotationsRef; set => ActiveViewer.AnnotationsRef = value; }
        private Dictionary<int, (int w, int h)> _renderDims { get => ActiveViewer.RenderDimsRef; set => ActiveViewer.RenderDimsRef = value; }
        // Stores the PDF /Rotate value for each page. The temporary working copy has
        // rotation stripped to zero so page operations use stable MediaBox dimensions and
        // the content isn't clipped; RotateBitmap is applied at render time instead.
        private Dictionary<int, int> _pageRotations { get => ActiveViewer.PageRotationsRef; set => ActiveViewer.PageRotationsRef = value; }

        // Form filling, keyed by each field's qualified name.
        private Dictionary<string, string> _formTextValues { get => ActiveViewer.FormTextValuesRef; set => ActiveViewer.FormTextValuesRef = value; }
        private Dictionary<string, string> _formChoiceValues { get => ActiveViewer.FormChoiceValuesRef; set => ActiveViewer.FormChoiceValuesRef = value; }
        private Dictionary<string, bool> _formCheckValues { get => ActiveViewer.FormCheckValuesRef; set => ActiveViewer.FormCheckValuesRef = value; }
        private Dictionary<string, string> _formRadioValues { get => ActiveViewer.FormRadioValuesRef; set => ActiveViewer.FormRadioValuesRef = value; }
        private Dictionary<string, double> _formFontSizes { get => ActiveViewer.FormFontSizesRef; set => ActiveViewer.FormFontSizesRef = value; }
        private Dictionary<string, Services.FormTextStyle> _formTextStyles { get => ActiveViewer.FormTextStylesRef; set => ActiveViewer.FormTextStylesRef = value; }
        // Floating font-size stepper shown while a form text field is focused.
        private Border? _formSizeBar { get => ActiveViewer.FormSizeBarRef; set => ActiveViewer.FormSizeBarRef = value; }
        private TextBox? _activeFormTb { get => ActiveViewer.ActiveFormTbRef; set => ActiveViewer.ActiveFormTbRef = value; }
        private string _activeFormName { get => ActiveViewer.ActiveFormNameRef; set => ActiveViewer.ActiveFormNameRef = value; }
        private double _activeFormScale { get => ActiveViewer.ActiveFormScaleRef; set => ActiveViewer.ActiveFormScaleRef = value; }
        private const string FormOverlayTag = "FormFieldOverlay";

        // Undo stack - each entry is either an annotation removal or a full document snapshot.
        // AnnotationGroup removes a specific set of annotations in one step (a text edit = cover + text).
        // UndoKind / UndoEntry live in Models/UndoTypes.cs, not here - the undo stack is pushed from
        // Annotations.cs and TextEditing.cs, which live in the viewer control.
        private Stack<UndoEntry> _undoStack { get => ActiveViewer.UndoStackRef; set => ActiveViewer.UndoStackRef = value; }
        // Redo: inverses captured by Undo_Click land here; any NEW edit clears it (PushUndo).
        // Swapped per tab alongside _undoStack (Tabs.cs) so redo can never replay another document.
        private Stack<UndoEntry> _redoStack { get => ActiveViewer.RedoStackRef; set => ActiveViewer.RedoStackRef = value; }
        // Jump history for Alt+Left / Alt+Right and the mouse back/forward buttons. Page-granular,
        // recorded at the long-jump sites (bookmark, internal link, jump box, Home/End); cleared on
        // document open and tab switch.
        private Stack<int> _navBack => ActiveViewer.NavBackRef;
        private Stack<int> _navForward => ActiveViewer.NavForwardRef;
        private bool _isDrawing { get => ActiveViewer.IsDrawingRef; set => ActiveViewer.IsDrawingRef = value; }
        private Point _drawStart { get => ActiveViewer.DrawStartRef; set => ActiveViewer.DrawStartRef = value; }
        private UIElement? _activePreview { get => ActiveViewer.ActivePreviewRef; set => ActiveViewer.ActivePreviewRef = value; }
        private InkAnnotation? _activeInk { get => ActiveViewer.ActiveInkRef; set => ActiveViewer.ActiveInkRef = value; }
        private TextBox? _activeTextBox { get => ActiveViewer.ActiveTextBoxRef; set => ActiveViewer.ActiveTextBoxRef = value; }
        private PageAnnotation? _selectedAnnotation { get => ActiveViewer.SelectedAnnotationRef; set => ActiveViewer.SelectedAnnotationRef = value; }
        private Border? _selectionBorder { get => ActiveViewer.SelectionBorderRef; set => ActiveViewer.SelectionBorderRef = value; }
        // Shift+click multi-selection (Select tool): extra annotations selected alongside the
        // primary _selectedAnnotation. Each gets its own outline. Delete removes the whole set.
        private List<PageAnnotation> _selectedSet => ActiveViewer.SelectedSetRef;
        private List<Border> _selectionOutlines => ActiveViewer.SelectionOutlinesRef;

        // Draw/Highlight settings
        private Color _drawColor { get => ActiveViewer.DrawColorRef; set => ActiveViewer.DrawColorRef = value; }
        private double _drawWidth { get => ActiveViewer.DrawWidthRef; set => ActiveViewer.DrawWidthRef = value; }
        private byte _drawOpacity { get => ActiveViewer.DrawOpacityRef; set => ActiveViewer.DrawOpacityRef = value; }
        private bool _lineLevel { get => ActiveViewer.LineLevelRef; set => ActiveViewer.LineLevelRef = value; }
        private bool _highlightErase { get => ActiveViewer.HighlightEraseRef; set => ActiveViewer.HighlightEraseRef = value; }
        private bool _highlightBrush { get => ActiveViewer.HighlightBrushRef; set => ActiveViewer.HighlightBrushRef = value; }
        private double _highlightWidth { get => ActiveViewer.HighlightWidthRef; set => ActiveViewer.HighlightWidthRef = value; }
        private bool _drawErase { get => ActiveViewer.DrawEraseRef; set => ActiveViewer.DrawEraseRef = value; }
        private Color _highlightColor { get => ActiveViewer.HighlightColorRef; set => ActiveViewer.HighlightColorRef = value; }
        // Strikethrough / underline lines: opaque red by default.
        private Color _lineAnnotColor { get => ActiveViewer.LineAnnotColorRef; set => ActiveViewer.LineAnnotColorRef = value; }
        private Border? _drawSettingsBar { get => ActiveViewer.DrawSettingsBarRef; set => ActiveViewer.DrawSettingsBarRef = value; }

        // Text (typewriter) tool settings
        private double _textFontSize { get => ActiveViewer.TextFontSizeRef; set => ActiveViewer.TextFontSizeRef = value; }
        private double _textLetterSpacing { get => ActiveViewer.TextLetterSpacingRef; set => ActiveViewer.TextLetterSpacingRef = value; }
        // Current text-tool typeface and style (mirrors the text bar; carried onto each new/edited box).
        private string _textFontName { get => ActiveViewer.TextFontNameRef; set => ActiveViewer.TextFontNameRef = value; }
        private bool _textBold { get => ActiveViewer.TextBoldRef; set => ActiveViewer.TextBoldRef = value; }
        private bool _textItalic { get => ActiveViewer.TextItalicRef; set => ActiveViewer.TextItalicRef = value; }
        private bool _textStrike { get => ActiveViewer.TextStrikeRef; set => ActiveViewer.TextStrikeRef = value; }
        private bool _textUnderline { get => ActiveViewer.TextUnderlineRef; set => ActiveViewer.TextUnderlineRef = value; }
        // Installed font-family names, sorted, computed once (the text bar rebuilds often).
        private static List<string>? _systemFontNamesCache;
        internal static List<string> SystemFontNames => _systemFontNamesCache ??=
            [.. System.Windows.Media.Fonts.SystemFontFamilies
                .Select(f => f.Source).Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct().OrderBy(s => s, StringComparer.OrdinalIgnoreCase)];
        private bool _suppressSizeSync;   // guards the slider<->size-box two-way binding from feedback loops
        private TextAnnotation? _reeditOriginal { get => ActiveViewer.ReeditOriginalRef; set => ActiveViewer.ReeditOriginalRef = value; }
        // The opaque cover dropped when starting an existing-text edit, awaiting its paired text commit.
        // Held so the text commit can group both into one undo, and so cancel/empty removes the cover.
        private CoverAnnotation? _pendingCover { get => ActiveViewer.PendingCoverRef; set => ActiveViewer.PendingCoverRef = value; }
        // Dirty state captured before the cover was dropped, so undoing the grouped edit restores it.
        private bool _pendingEditWasDirty { get => ActiveViewer.PendingEditWasDirtyRef; set => ActiveViewer.PendingEditWasDirtyRef = value; }
        private Color _textColor { get => ActiveViewer.TextColorRef; set => ActiveViewer.TextColorRef = value; }
        private byte _textOpacity { get => ActiveViewer.TextOpacityRef; set => ActiveViewer.TextOpacityRef = value; }
        private Color _textFillColor { get => ActiveViewer.TextFillColorRef; set => ActiveViewer.TextFillColorRef = value; }
        private Border? _textSettingsBar { get => ActiveViewer.TextSettingsBarRef; set => ActiveViewer.TextSettingsBarRef = value; }

        // Signature / image resize
        private bool _isResizingSig { get => ActiveViewer.IsResizingSigRef; set => ActiveViewer.IsResizingSigRef = value; }
        private Point _resizeSigStart { get => ActiveViewer.ResizeSigStartRef; set => ActiveViewer.ResizeSigStartRef = value; }
        private double _resizeSigStartScale { get => ActiveViewer.ResizeSigStartScaleRef; set => ActiveViewer.ResizeSigStartScaleRef = value; }
        private PlacedAnnotation? _resizeSigAnnot { get => ActiveViewer.ResizeSigAnnotRef; set => ActiveViewer.ResizeSigAnnotRef = value; }
        private TextAnnotation? _resizeTextAnnot { get => ActiveViewer.ResizeTextAnnotRef; set => ActiveViewer.ResizeTextAnnotRef = value; }
        private HighlightAnnotation? _resizeHlAnnot { get => ActiveViewer.ResizeHlAnnotRef; set => ActiveViewer.ResizeHlAnnotRef = value; }
        private InkAnnotation? _resizeInkAnnot { get => ActiveViewer.ResizeInkAnnotRef; set => ActiveViewer.ResizeInkAnnotRef = value; }
        private List<Point>? _resizeInkOrigPoints { get => ActiveViewer.ResizeInkOrigPointsRef; set => ActiveViewer.ResizeInkOrigPointsRef = value; }
        private Rect _resizeInkOrigBounds { get => ActiveViewer.ResizeInkOrigBoundsRef; set => ActiveViewer.ResizeInkOrigBoundsRef = value; }
        private List<Rectangle> _resizeHandles => ActiveViewer.ResizeHandlesRef;
        private string _resizeCorner { get => ActiveViewer.ResizeCornerRef; set => ActiveViewer.ResizeCornerRef = value; }
        private Point _resizeAnchor { get => ActiveViewer.ResizeAnchorRef; set => ActiveViewer.ResizeAnchorRef = value; }

        // Mid-edit resize handles: 4 corners shown around the live editing TextBox so the user can
        // resize the box (and continue typing) without committing and re-selecting first.
        private List<Rectangle> _textEditHandles => ActiveViewer.TextEditHandlesRef;
        private bool _draggingTextEditHandle { get => ActiveViewer.DraggingTextEditHandleRef; set => ActiveViewer.DraggingTextEditHandleRef = value; }
        private string _tehCorner { get => ActiveViewer.TehCornerRef; set => ActiveViewer.TehCornerRef = value; }
        private Point _tehAnchor { get => ActiveViewer.TehAnchorRef; set => ActiveViewer.TehAnchorRef = value; }
        private TextBox? _tehBox { get => ActiveViewer.TehBoxRef; set => ActiveViewer.TehBoxRef = value; }

        // Placed annotation drag-to-move
        private bool _isDraggingAnnot { get => ActiveViewer.IsDraggingAnnotRef; set => ActiveViewer.IsDraggingAnnotRef = value; }
        private Point _dragAnnotStart { get => ActiveViewer.DragAnnotStartRef; set => ActiveViewer.DragAnnotStartRef = value; }

#if !LINUX
        // Middle-mouse / spacebar pan. Linux asks the keyboard itself.
        private bool _spaceHeld;
#endif
        private Point _dragAnnotOrigPos { get => ActiveViewer.DragAnnotOrigPosRef; set => ActiveViewer.DragAnnotOrigPosRef = value; }
        private PageAnnotation? _dragAnnot { get => ActiveViewer.DragAnnotRef; set => ActiveViewer.DragAnnotRef = value; }

        // Crop tool
        private Rect _cropCanvasRect { get => ActiveViewer.CropCanvasRectRef; set => ActiveViewer.CropCanvasRectRef = value; }
        private Rectangle? _cropPreviewRect { get => ActiveViewer.CropPreviewRectRef; set => ActiveViewer.CropPreviewRectRef = value; }
        private Rectangle? _cropPreviewRectBorder { get => ActiveViewer.CropPreviewRectBorderRef; set => ActiveViewer.CropPreviewRectBorderRef = value; }
        private List<System.Windows.Shapes.Path> _cropBrackets => ActiveViewer.CropBracketsRef;
        private Border? _cropConfirmBar { get => ActiveViewer.CropConfirmBarRef; set => ActiveViewer.CropConfirmBarRef = value; }
        private readonly Button _toolCropBtn = null!;
        private readonly Button _toolRotateBtn = null!;
        private readonly Button _toolMeasureBtn = null!;
        private List<Rectangle> _cropHandles => ActiveViewer.CropHandlesRef;
        private string? _activeCropHandleTag { get => ActiveViewer.ActiveCropHandleTagRef; set => ActiveViewer.ActiveCropHandleTagRef = value; }
        private Point _cropHandleDragStart { get => ActiveViewer.CropHandleDragStartRef; set => ActiveViewer.CropHandleDragStartRef = value; }
        private Rect _cropRectAtHandleDrag { get => ActiveViewer.CropRectAtHandleDragRef; set => ActiveViewer.CropRectAtHandleDragRef = value; }
        private TextBox? _cropXBox { get => ActiveViewer.CropXBoxRef; set => ActiveViewer.CropXBoxRef = value; }
        private TextBox? _cropYBox { get => ActiveViewer.CropYBoxRef; set => ActiveViewer.CropYBoxRef = value; }
        private TextBox? _cropWBox { get => ActiveViewer.CropWBoxRef; set => ActiveViewer.CropWBoxRef = value; }
        private TextBox? _cropHBox { get => ActiveViewer.CropHBoxRef; set => ActiveViewer.CropHBoxRef = value; }
        private TextBox? _cropRangeBox { get => ActiveViewer.CropRangeBoxRef; set => ActiveViewer.CropRangeBoxRef = value; }
        private string _cropUnit { get => ActiveViewer.CropUnitRef; set => ActiveViewer.CropUnitRef = value; }
        private bool _updatingCropInputs { get => ActiveViewer.UpdatingCropInputsRef; set => ActiveViewer.UpdatingCropInputsRef = value; }

        // PDF link overlays (rendered on top of the annotation canvas)

        // Sidebar + multi-page view
        private bool _sidebarCollapsed;
        private SidebarSide _sidebarSide;   // the edge the sidebar docks to (left by default)
        private bool   _sidebarShowingOutlines;
        private bool   _outlinesFitted     = false;
        private double _savedPagesWidth    = 180;
        private double _savedOutlinesWidth = 300;
        private readonly Button _sidebarToggleBtn = null!;
        private readonly Border _sidebarBorder = null!;
        private SidebarTrack _sidebarCol = null!;   // the sized column or row (per _sidebarSide)
        private WrapPanel _pageContentPanel { get => _view.PageContentPanel; set => _view.PageContentPanel = value; }

        // Text selection
        private Rectangle? _pairedCoverOutline { get => ActiveViewer.PairedCoverOutlineRef; set => ActiveViewer.PairedCoverOutlineRef = value; }
        private Rectangle? _reeditCoverOutline { get => ActiveViewer.ReeditCoverOutlineRef; set => ActiveViewer.ReeditCoverOutlineRef = value; }
        private string? _selectedText { get => ActiveViewer.SelectedTextRef; set => ActiveViewer.SelectedTextRef = value; }

        // Search
        private Border? _searchBar;
        private TextBox? _searchBox;
        private TextBlock? _searchStatus;
        private readonly List<Rect> _searchHighlights = [];

        // Signatures
        private readonly SignatureStore _signatureStore = new();
        private SavedSignature? _pendingSignature
        {
            get => ActiveViewer.PendingSignatureRef;
            set
            {
                // Arming a signature drops an armed text stamp, so one click never places both.
                if (value is not null)
                {
                    _pendingTextStampTemplate = null;
                    _pendingTextStampText = null;
                }
                ActiveViewer.PendingSignatureRef = value;
                ActiveViewer.ResetSignatureGhost();
                UpdateSignaturePlacementHint();
            }
        }
        private Border? _signaturePopup;
        // Guided AcroForm signing: "pick once, reuse" - the chosen signature/initials are remembered
        // and dropped into every matching field. _pendingSignField, when set, routes the next pick from
        // the popup into that field instead of free placement.
        private SavedSignature? _activeSignatureChoice;
        private SavedSignature? _activeInitialsChoice;
        private (bool Initials, int ObjNum, int Page, double X, double Y, double W, double H)? _pendingSignField;

        // Manual element refs. Tile-0's Image + overlay are built in code (BuildPrimaryTile) now that the
        // primary page is no longer a hardcoded XAML singleton - both are reassignable.
        private Canvas _annotationCanvas { get => _view.AnnotationCanvas; set => _view.AnnotationCanvas = value; }
        private Image PageImage { get => _view.PageImage; set => _view.PageImage = value; }
        // Active annotation surface. Single view: always _annotationCanvas. Continuous view:
        // set on mouse-down to the clicked page's overlay. Shared handlers target this.
        private Canvas _activeCanvas { get => _view.ActiveCanvas; set => _view.ActiveCanvas = value; }
        // The page surface a pointer gesture started on, captured on mouse-down. Kept separate
        // from _activeCanvas because RenderAllAnnotations reuses _activeCanvas as its render
        // target; in Grid view tiles stream in asynchronously and each one re-points _activeCanvas
        // mid-gesture, which previously committed annotations to the wrong page and broke
        // select/delete. Mouse-move/up resolve the gesture page and surface from these instead.
        private Canvas? _gestureCanvas { get => _view.GestureCanvas; set => _view.GestureCanvas = value; }
        private int _gesturePage { get => _view.GesturePage; set => _view.GesturePage = value; }
        // Per-page overlay canvases for Continuous view, keyed by page index.
        private Dictionary<int, Canvas> _continuousCanvases => _view.ContinuousCanvases;
        // Unified page -> overlay map covering EVERY rendered page, the primary included (unlike
        // _continuousCanvases, which holds only secondary tiles and is driven by the tile-recycling
        // machinery). This is the single source of truth the canvas accessors read from, so the
        // primary stops being a special case in routing/search/links.
        private Dictionary<int, Canvas> _pages => _view.Pages;
        private Grid _pageContentGrid { get => _view.PageContentGrid; set => _view.PageContentGrid = value; }
        // The page this view is showing. See ViewerState.CurrentPage for why this exists at all
        // (reading the sidebar's SelectedIndex as the current page cannot survive a second pane).
        // The setter drives the sidebar, which is what actually triggers navigation today via
        // PageList_SelectionChanged; the handler mirrors the value
        // straight back, so the two never disagree.
        private int _currentPage
        {
            get => _view.CurrentPage;
            set { _view.CurrentPage = value; if (PageList.SelectedIndex != value) PageList.SelectedIndex = value; }
        }
        private readonly Button _toolPanBtn = null!;
        private readonly Button _toolSelectBtn = null!;
        private readonly Button _toolFormFieldBtn = null!;
        private readonly Button _toolTextBtn = null!;
        private readonly Button _toolHighlightBtn = null!;
        private readonly Button _toolUnderlineBtn = null!;
        private readonly Button _toolDrawBtn = null!;
        private readonly Button _toolShapeBtn = null!;
        private readonly Button _toolSignatureBtn = null!;
        private readonly Button _toolImageBtn = null!;
        private readonly Button _saveAsBtnRef = null!;
        private readonly Button _closeFileBtnRef = null!;
        private readonly ComboBox _zoomBox = null!;
        private readonly TextBox _pageJumpBox = null!;
        private readonly TextBlock _pageTotalLabel = null!;
        /// <summary>The sidebar list and the total above it, so the two cannot be set apart.</summary>
        private readonly Controls.SidebarPageBinding _sidebarPages = null!;

        // Dirty / unsaved-change tracking
        private bool _isDirty { get => ActiveViewer.IsDirtyRef; set => ActiveViewer.IsDirtyRef = value; }
        private Services.PublishedFileStamp? _publishedFile { get => ActiveViewer.PublishedFileRef; set => ActiveViewer.PublishedFileRef = value; }
        private Services.CompleteDocumentSource? _completeDocumentSource { get => ActiveViewer.CompleteDocumentSourceRef; set => ActiveViewer.CompleteDocumentSourceRef = value; }
        private Services.FileRevision? _loadedRevision { get => ActiveViewer.LoadedRevisionRef; set => ActiveViewer.LoadedRevisionRef = value; }
        private string? _suggestedName { get => ActiveViewer.SuggestedNameRef; set => ActiveViewer.SuggestedNameRef = value; }

        // Whole-document search results now live on SearchController (Features/Search); Tabs.cs
        // parks and restores them per tab through its AllSearchRects/ResultPages/PageCursor.

        private readonly Controls.PdfViewer.DocumentSession? _startupTearOutSession;
        private readonly KillerFamily.Shell.CloseToTray _tray;
        private readonly bool _ownsWindowGeometry;

        /// <summary>The footer version label, which lives in the kit's FooterCorner.</summary>
        private System.Windows.Controls.TextBlock VersionLabel => FooterVersionCell.VersionText;

        /// <summary>The portable link, between the version and the copyright in the kit's FooterCorner.</summary>
        private System.Windows.Controls.TextBlock PortableBadge => FooterVersionCell.PortableText;

        public MainWindow() : this((Controls.PdfViewer.DocumentSession?)null)
        {
        }

        // #513: a window opened for files picked with Shift in the Open dialog starts with them, not the last session.
        private readonly string[]? _startupFiles;

        internal MainWindow(string[] startupFiles) : this(null, startupFiles)
        {
        }

        internal MainWindow(Controls.PdfViewer.DocumentSession? startupTearOutSession) : this(startupTearOutSession, null)
        {
        }

        // Both start-up sources are set before the window restores its bounds, which places either one like a torn-out tab.
        private MainWindow(Controls.PdfViewer.DocumentSession? startupTearOutSession, string[]? startupFiles)
        {
            _startupTearOutSession = startupTearOutSession;
            _startupFiles = startupFiles;
            InitializeComponent();
            // Drawn over the page in the main window, so a native page window cuts them out of itself (ViewportOcclusion).
            foreach (FrameworkElement over in new FrameworkElement[]
                { TabDragGhost, TabDropCaret, ShortcutsOverlay, AboutOverlay, WhatsNewOverlay })
                KillerPDF.Presentation.ViewportOcclusion.SetOccludes(over, true);
            // Trash Polka: the second pane (card and active tab) carries its own piece, pinned to the window like the first.
            Controls.ThemeMotif.SetSecondPane(ViewerB, true);
            // The footer version is the kit FooterCorner's; the name keeps FindName("VersionLabel") working.
            RegisterName("VersionLabel", VersionLabel);
            // The copyright line is English, so it keeps its own reading order when the interface reads right to
            // left. Mirrored with the rest, its © would land at the far end (LayoutDirection.cs).
            FooterVersionCell.Copyright.FlowDirection = FlowDirection.LeftToRight;
            // A click, Enter or Space on the version opens About. The link's Click covers all three; the kit's
            // VersionClick is a mouse event and cannot carry this RoutedEventArgs handler.
            KillerFamily.Controls.FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
            RestoreWindowBounds();
            _about = new Features.About.AboutController(this);
            _ownsWindowGeometry = App.RegisterDocumentWindow(this);
            _tray = KillerFamily.Shell.CloseToTray.Attach(this, "KillerPDF", Loc,
                () => App.GetSetting(KillerFamily.Shell.CloseToTray.SettingName) == "1",
                brand: () => KillerFamily.Shell.CloseToTray.Brand(new AppIcon { Source = TitleIcon.Source }, "Killer", "PDF"));
            // Ctrl+Q quits the app through the tray's Exit, so the save and quit prompts still run.
            KillerFamily.Shell.QuitShortcut.Attach(this, _tray.Exit);
            new KillerFamily.Accessibility.OverlayFocus(this).Track(ShortcutsOverlay, AboutOverlay, WhatsNewOverlay);
            InitRailOrder();
            HookPageRowWrap();
            var titleFrames = BitmapDecoder.Create(
                new Uri("pack://application:,,,/Resources/kp-icon.ico"),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            TitleIcon.Source = titleFrames[0];
            VersionLabel.Text = $"v{AppVersion.Display}";
            // Accept dropped files/folders/archives anywhere on the window (not just the empty drop zone),
            // so dropping onto an open document works too. The empty-state DropZone marks its own drop
            // handled, so a drop there isn't processed twice.
            AllowDrop = true;
            DragOver += DropZone_DragOver;
            Drop     += DropZone_Drop;
            // Safety net: if the window loses focus mid-drag/resize (e.g. Alt-Tab away to type elsewhere),
            // the mouse-up can be lost and the dragged annotation would stay glued to the cursor with the
            // canvas still holding mouse capture. End any in-progress gesture on deactivate so control is
            // restored the moment the user comes back.
            Deactivated += (_, _) =>
            {
                if (_isDraggingAnnot || _isResizingSig) FinishStuckGesture();
                _spaceHeld = false;
                Viewer.EndPanExt();
                ViewerB.EndPanExt();
                Viewer.SyncPanCursorExt();
                ViewerB.SyncPanCursorExt();
            };
            // These three live inside the PdfViewer control, and a UserControl is its own
            // namescope - FindName would return NULL SILENTLY rather than throw, so the failure
            // would surface much later as an unrelated NullReference. Take them off the control
            // directly; they land in ViewerState through the forwarding properties.
            // Both panes get an Owner and pane A becomes the active one (Shell/SplitPane.cs).
            // Replaces the single `Viewer.Owner = this` - ViewerB exists from startup, collapsed,
            // so its bridge would NullReference the moment anything touched it otherwise.
            InitSplitPanes();
            RetireFloatingBarSettings();   // the docked options row keeps no position (AnnotationBars.cs)
            InitToolMenuPlacement();       // docked or floating options row, Alt+B (ToolMenuPlacement.cs)
            InitTabPlacement();
            WirePageListEdgeFades();   // sidebar page-list edge fades (SidebarLayout.cs)
            _pageContentGrid  = ActiveViewer.PageGrid;
            _pageContentPanel = ActiveViewer.PageHost;
            _continuousPanel  = ActiveViewer.ContinuousHost;
            _toolPanBtn = (Button)FindName("ToolPanBtn")!;
            _toolSelectBtn = (Button)FindName("ToolSelectBtn")!;
            _toolFormFieldBtn = (Button)FindName("ToolFormFieldBtn")!;
            _toolTextBtn = (Button)FindName("ToolTextBtn")!;
            _toolHighlightBtn = (Button)FindName("ToolHighlightBtn")!;
            _toolUnderlineBtn = (Button)FindName("ToolUnderlineBtn")!;
            _toolDrawBtn = (Button)FindName("ToolDrawBtn")!;
            _toolShapeBtn = (Button)FindName("ToolShapeBtn")!;
            _toolSignatureBtn = (Button)FindName("ToolSignatureBtn")!;
            _toolImageBtn = (Button)FindName("ToolImageBtn")!;
            _toolCropBtn = (Button)FindName("ToolCropBtn")!;
            _toolRotateBtn = (Button)FindName("ToolRotateBtn")!;
            _toolMeasureBtn = (Button)FindName("ToolMeasureBtn")!;
            _sidebarToggleBtn = (Button)FindName("SidebarToggleBtn")!;
            _sidebarBorder = (Border)FindName("SidebarBorder")!;
            _sidebarCol = new SidebarTrack((ColumnDefinition)FindName("SidebarCol")!);
            // BuildPrimaryTile + _activeCanvas were here. Both panes now do it for themselves in
            // InitSplitPanes above (PdfViewer.InitTiles) - calling it here as well would build pane
            // A a SECOND tile.
            _saveAsBtnRef = (Button)FindName("SaveAsBtn")!;
            _closeFileBtnRef = (Button)FindName("CloseFileBtn")!;
            _zoomBox = (ComboBox)FindName("ZoomBox")!;
            // Read-only editable combo: hide its text-selection highlight so the displayed % never
            // looks like selected text after a pick.
            _zoomBox.Loaded += (_, _) =>
            {
                if (_zoomBox.Template?.FindName("PART_EditableTextBox", _zoomBox) is TextBox etb)
                    etb.SelectionBrush = System.Windows.Media.Brushes.Transparent;
            };
            _pageJumpBox = (TextBox)FindName("PageJumpBox")!;
            _pageTotalLabel = (TextBlock)FindName("PageTotalLabel")!;
            _sidebarPages = new Controls.SidebarPageBinding(PageList, _pageTotalLabel);
            // Both panes: each tracks the page under its own viewport. Pane B was never wired, so
            // its page counter, jump box and sidebar selection never moved as it scrolled.
            Viewer.WireScrollChanged();      // handler moved into the control with the render pipeline
            ViewerB.WireScrollChanged();
            PreviewMouseDown += (_, e) => { if (ActiveViewer.CommitSourceTextNudgeForPress(e.OriginalSource)) e.Handled = true; };
            PreviewMouseDown += NavHistory_PreviewMouseDown;        // mouse back/forward buttons retrace jumps
            MainContentGrid.SizeChanged += (_, _) => ScheduleFadeRefresh();
            // The sidebar column resizes via the splitter / collapse; track its width so the tab-strip
            // shadow gradient stays clipped to the document column.
            if (FindName("SidebarOuterGrid") is FrameworkElement sidebarOuter)
                sidebarOuter.SizeChanged += (_, _) => ScheduleFadeRefresh();
            // The footer shadow tracks the document pane's actual position; re-anchor when it (or the
            // tab strip, which shifts the document) changes size.
            DocPaneBorder.SizeChanged += (_, _) => ScheduleFadeRefresh();
            Viewer.SizeChanged += (_, _) => ScheduleFadeRefresh();
            ViewerB.SizeChanged += (_, _) => ScheduleFadeRefresh();
            TabStripBorder.SizeChanged += (_, _) => { ScheduleFadeRefresh(); ScheduleTabReflow(); };
            // After a sidebar-splitter drag, snap fully closed if dragged too narrow, else save the width.
            SidebarSplitter.PreviewMouseLeftButtonUp += (_, _) => OnSidebarResized();
            // Grabbing the splitter while collapsed reveals the page list so it can be pulled open.
            SidebarSplitter.PreviewMouseLeftButtonDown += (_, _) => { _sidebarWantClose = false; OnSidebarSplitterPress(); };
            // Pull the splitter well past the minimum mid-drag to close (the column itself can't clip).
            SidebarSplitter.PreviewMouseMove += OnSidebarSplitterMove;
            // If a drag is interrupted (alt-tab, focus loss, taking a screenshot), finalize it so the
            // sidebar can't get stuck half-open with its content hidden.
            SidebarSplitter.LostMouseCapture += (_, _) => OnSidebarResized();
            if (Enum.TryParse<ViewMode>(App.GetSetting("ViewMode"), out var savedVm))
                _viewMode = savedVm;
            InitToolbarStyle();   // two-axis toolbar appearance (+ migration from the old five-way key)
            InitAppScale();   // AppScale.cs: restore the app-wide size (scroll the logo to change it)
            InitSizeResetKey();   // KeyboardShortcuts.cs
            // #135: document dark mode. Per PANE now; the saved setting seeds the primary pane
            // (a split's second pane starts normal - inverting it is a per-pane choice).
            Viewer.DocInvert = App.GetSetting("DocInvert") == "1";
            BitmapHelpers.DocInvertImages = App.GetSetting("DocInvertImages") == "1";   // moon right-click opt-in
            DocInvertBtn.Tag = Viewer.DocInvert ? "on" : null;              // rail moon lit while active
            // App Settings (AppSettings.cs): hook the values' handlers, then read them once. Only their own
            // handlers change them afterwards, and those are change-guarded, so this init is a no-op there.
            InitAppSettingsValues();
            SyncAppSettingsValues();
            _sidebarSide = SidebarSides.Parse(App.GetSetting(SidebarSides.SettingName));
            RestoreToolSettings();   // Draw + Text tool styles carry across sessions
            Loaded += (_, _) => AdjustZoomBoxWidth();   // fit the zoom box to the longest localized term
            InitToolbarLayout();        // arrange both bars from the saved layout (ToolbarLayout.cs)
            IndexToolbarButtons();
            OutlineTree.SelectedItemChanged += OutlineTree_SelectedItemChanged;
            LoadSignatures();
            LoadTextStamps();
            BuildContextMenu();
            SetTool(EditTool.Select);
            TrackGrainBrushes();
            BuildToolSearch();           // the title bar's magnifier and search box (ToolSearch.cs)
            ApplyShortcutTooltips();     // every tooltip that names a key, from the live bindings
            BuildShortcutsOverlay();     // generate the shortcuts card from the single-source table (ShortcutsOverlay.cs)
            FollowShortcutRemapChanges();   // a key moved in another window refreshes this one (ShortcutCustomize.cs)
            InitThemePicker();           // ThemeFlyout.cs: the kit's theme menu on the rail's theme button
            InitLanguageMenu();          // Language.cs: the kit's language menu on the rail's language button
            FollowLanguageOfOtherWindows();   // Language.Extras.cs: a language picked in another window
            SourceInitialized += MainWindow_SourceInitialized;   // Chrome.cs: hook, snap layouts, corners
            SourceInitialized += ChromeExtras_SourceInitialized;
            Closed += MainWindow_Closed;

            // Open a file passed via command-line / file association (e.g. double-clicking a .pdf)
            // Also show the portable badge when running outside the install location.
            bool contentRevealed = false;
            bool startupSidebarSynced = false;
            ContentRendered += (_, _) =>
            {
                Services.StartupTrace.Mark("MainWindow first ContentRendered");
                // Warm the installed-font catalog off the UI and render threads so the first page
                // that needs a non-standard face does not pay for the scan.
                _ = System.Threading.Tasks.Task.Run(Services.InstalledFontCatalog.Warm);
                // The first RGB paint into a CMYK surface fits a table for the working profile (about a second);
                // build it now on a low-priority thread instead.
                Services.WorkingCmykProfiles.WarmDisplayTableInBackground();
                Services.AppTheme.RefreshIcons();
                // Startup can restore pane B, process a relaunch/open-file handoff, and change
                // ActiveViewer several times before the first frame. Each transition is valid on
                // its own, but the shared sidebar ItemsSource can still be the preceding pane's
                // cache (or null) when layout finally wins the race. A click appeared to "bring
                // thumbnails back" because FocusPane performs this same synchronization. Do it
                // once here for the pane whose focus halo actually reaches the screen.
                if (!startupSidebarSynced)
                {
                    startupSidebarSynced = true;
                    RestorePageListForActivePane();
                }
                // Final pass once the layout has real widths. The tab-strip / footer shadow gradients
                // were intermittently blank at startup (their feather mask + margin were computed
                // before the sidebar column had measured), and only a manual sidebar tweak forced a
                // correct re-layout. Re-running it here reproduces that fix automatically.
                UpdateTabStripFade();
                // The content is held invisible (RootGrid.Opacity=0 in XAML) until this final
                // positioning pass has run; fade it in once so the brief unpositioned first frame
                // (the "load deform" - shadows/toolbars snapping into place) is never visible.
                if (!contentRevealed)
                {
                    contentRevealed = true;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, (Action)(() =>
                    {
                        RootGrid.Opacity = 1;
                        var reveal = new System.Windows.Media.Animation.DoubleAnimation(0, 1,
                            Anim.Length(140))
                        { FillBehavior = FillBehavior.Stop };
                        RootGrid.BeginAnimation(OpacityProperty, reveal);
                        Services.StartupTrace.Mark("MainWindow ready");
                    }));
                }
            };
            Services.ThemeManager.ThemeChanged += OnThemeChanged;
            DpiChanged += (_, _) => SizeTitleBar();

            Loaded += (_, _) =>
            {
                RestoreWindowSettings();
                SizeTitleBar();
                ApplySidebarSide();   // place the sidebar on the saved side (default left)
                if (App.GetSetting("SidebarCollapsed") == "1")
                {
                    _sidebarAutoToggling = true;
                    try { CollapseSidebarToStrip(); }
                    finally { _sidebarAutoToggling = false; }
                }
                BuildToolbarMenu();   // right-click appearance picker on the toolbar
                // Unconditional: the XAML default is small icons / no text, but the family default
                // is Large/Under, so a first run needs the apply pass too.
                ApplyToolbarStyle();
                WireSessionStore();   // #502: tab opens, closes and switches keep the stored session fresh

                // The release startup check initializes the real empty window without restoring
                // documents, accepting handoffs, or starting update UI/network work.
                if (App.IsStartupSmoke)
                {
                    SyncSidebarToDocState(hasDoc: false, startup: true);
                    return;
                }

                FlushPendingExternalOpen();   // a forward that landed before the panes were wired

                var args = Environment.GetCommandLineArgs();
                // #555: the document this launch names, with the page it asks for (--page N or file.pdf#page=N).
                Services.LaunchTarget? launch = args.Length > 1
                    && Services.LaunchTarget.FromArguments(args[1..], File.Exists) is { } named
                    && File.Exists(named.Path) ? named : null;
                // #513: the files of an Explorer open that started KillerPDF as its command handler.
                IReadOnlyList<string> explorerFiles = [.. (App.TakeExplorerLaunch()?.Paths ?? []).Skip(App.TakenByOther)];
                // #267 follow-up: route every killerpdf: launch to OpenFromExternal, valid or not.
                // Gating on a usable target here swallowed a refused handoff before anything could
                // report it, and restored the last session instead, so a cold launch looked like a
                // handoff that had simply done nothing.
                if (_startupTearOutSession is { } tornOut)
                {
                    SetRestoredSessions([tornOut], tornOut);
                    ApplySessionState(tornOut);
                    RebuildTabStrip();
                    // A restored tab that was never clicked arrives deferred, and nothing else
                    // loads the active tab, so it is materialized here as the update restart does.
                    if (tornOut.Doc == null && tornOut.DeferredPath != null) MaterializeDeferred(tornOut);
                    else RenderActiveSession();
                }
                else if (_startupFiles is { Length: > 0 } startupFiles)
                {
                    foreach (string file in startupFiles) OpenFromExternal(file);
                }
                // An update restart from a window with no tabs (the restore bar still up, say) carries no
                // files, so this launch falls through to the plain-launch path and offers the stored session.
                else if (App.TakeUpdateRestart() is { Files.Length: > 0 } updateRestart)
                {
                    var restored = updateRestart.Files.Where(File.Exists)
                        .Select(Controls.PdfViewer.MakeDeferredSession).ToList();
                    var active = restored.FirstOrDefault(session => string.Equals(session.OriginalFile,
                        updateRestart.ActiveFile, StringComparison.OrdinalIgnoreCase)) ?? restored.FirstOrDefault();
                    SetRestoredSessions(restored, active);
                    if (active is not null)
                    {
                        ApplySessionState(active);
                        MaterializeDeferred(active);
                    }
                    else
                    {
                        PopulateRecentFilesList();
                        EnsureInitialSession();
                    }
                    RebuildTabStrip();
                    if (launch is { } restartLaunch
                        && !updateRestart.Files.Contains(restartLaunch.Path, StringComparer.OrdinalIgnoreCase))
                        OpenFromExternal(restartLaunch.Message);
                    else if (launch is null && args.Length > 1 && Services.ProtocolRegistrar.IsHandoffLaunch(args[1]))
                        OpenFromExternal(args[1]);
                    foreach (string file in explorerFiles)
                        if (!updateRestart.Files.Contains(file, StringComparer.OrdinalIgnoreCase)) OpenFromExternal(file);
                    if (restored.Count != updateRestart.Files.Length)
                        SetStatus(Loc("Str_UpdateRestartRestoreFailed"));
                }
                else if (explorerFiles.Count > 0)
                {
                    foreach (string file in explorerFiles) OpenFromExternal(file);
                }
                else if (args.Length > 1 && Services.ImagesToPdfPlan.OpenWithImages(args[1..]) is { } openedImages
                    && openedImages.Any(System.IO.File.Exists))
                {
                    // #480: images opened with KillerPDF become one new PDF, together with any that
                    // later launches of the same selection forward.
                    foreach (string image in openedImages.Skip(App.TakenByOther)) OpenFromExternal(image);
                }
                else if (launch is not null || args.Length > 1 && Services.ProtocolRegistrar.IsHandoffLaunch(args[1]))
                {
                    OpenFromExternal(launch?.Message ?? args[1]);
                }
                else
                {
                    // #502: the last session comes back as the Restore last session setting says:
                    // silently, after the bar asks, or not at all (Shell/SessionRestore.cs).
                    RestoreLastSession(args);
                }
                // Every other launch path has settled its tabs by now, so the store may follow them.
                // An unanswered restore bar keeps it held, so the offered list is not overwritten.
                if (!_sessionPromptPending) App.ReleaseSessionWrites();
                OpenRenderRecovery();   // #456: no-op unless this launch replaced a failed window
                if (App.TakeUpdateRestartReadFailure())
                    SetStatus(Loc("Str_UpdateRestartRestoreFailed"));
                TellAboutOtherCopy();

                RefreshPortableBadge();

                // Start with the sidebar collapsed when no PDF is open (nothing to show); a document
                // opened above will have expanded it via FinishOpenFile.
                SyncSidebarToDocState(hasDoc: _doc != null, startup: true);
                // Once after an update, the new version's changelog (Shell/WhatsNew.cs).
                Dispatcher.BeginInvoke(new Action(ShowWhatsNewAfterUpdate),
                    System.Windows.Threading.DispatcherPriority.Background);
                Dispatcher.BeginInvoke(new Action(() => _about.CheckOnStartup()),
                    System.Windows.Threading.DispatcherPriority.Background);
                // #509: below Windows 10 the icon font is missing and .NET 10 is unsupported, so
                // every launch says so once; a torn-out tab's window does not repeat it. The
                // themed dialog sets no Segoe MDL2 glyph with the family close styles in place
                // (its X is U+2715 or the drawn 98SE path, its notice mark a plain "!"). OK only
                // closes it; the app keeps running.
                if (Services.LegacyWindowsNotice.TryClaim(Environment.OSVersion.Version, Services.LaunchSurface.Window))
                    Dispatcher.BeginInvoke(new Action(() => KillerDialog.Show(this, Loc("Str_LegacyWindowsNotice"),
                        image: MessageBoxImage.Warning)), System.Windows.Threading.DispatcherPriority.Background);
            };
        }

        // ============================================================
        // Maximize-respects-taskbar fix (WindowStyle=None needs WM_GETMINMAXINFO)
        // ============================================================

        // Runs after the kit's MainWindow_SourceInitialized (Chrome.cs), which adds the window hook
        // that hands every message to FrameWndProc and attaches snap layouts after it.
        private void ChromeExtras_SourceInitialized(object? sender, EventArgs e)
        {
            // The kit's fit, just before this, keeps a 10 percent margin on a window that opens centered. A size
            // the user saved is theirs to keep whole, so it is put back and fitted again without the margin.
            if (_restoredWindowSize is { } restored && WindowStartupLocation != WindowStartupLocation.Manual
                && WindowState == WindowState.Normal)
            {
                Width = restored.Width;
                Height = restored.Height;
                WorkAreaFit.Fit(this, keepMargin: false);
            }
            var hwnd = new WindowInteropHelper(this).Handle;
            InitializeTaskbarIcons(hwnd);
            AppTheme.ApplyDwm(hwnd);
            // Snapping moves the window without changing WindowState, so re-evaluate the rounded vs
            // squared chrome on every move (and once now that the handle exists).
            LocationChanged += OnWindowLocationChanged;
            UpdateWindowChrome();
        }

        // ============================================================
        // Settings persistence (window size, zoom, last file)
        // ============================================================

        internal string[] FilesForSessionRestore()
        {
            Viewer.CaptureActiveIfAny();
            ViewerB.CaptureActiveIfAny();
            return [.. AllSessions().Select(session => session.OriginalFile)
                .Where(path => !string.IsNullOrEmpty(path) && File.Exists(path)).Select(path => path!)];
        }

        private WindowState _shownState;   // the window's state when it was last not minimized

        private void SaveWindowSettings()
        {
            try
            {
                // In F11 full screen the window is a Normal window stretched over the monitor,
                // so the bounds and state to keep are the ones from before it was entered.
                if (_ownsWindowGeometry && _fullScreen)
                {
                    App.SetSetting("WindowState", _fsPrevState.ToString());
                    if (_fsPrevState == WindowState.Normal && _fsPrevW > 0 && _fsPrevH > 0)
                    {
                        App.SetSetting("WindowWidth",  ((int)_fsPrevW).ToString());
                        App.SetSetting("WindowHeight", ((int)_fsPrevH).ToString());
                        App.SetSetting("WindowTop",  ((int)_fsPrevTop).ToString());
                        App.SetSetting("WindowLeft", ((int)_fsPrevLeft).ToString());
                    }
                }
                else if (_ownsWindowGeometry)
                {
                    var (state, place) = Services.ClosingWindowPlacement.Decide(WindowState, _shownState,
                        new Rect(Left, Top, ActualWidth, ActualHeight), RestoreBounds);
                    App.SetSetting("WindowState", state.ToString());
                    if (place is { } kept)
                    {
                        App.SetSetting("WindowWidth",  ((int)kept.Width).ToString());
                        App.SetSetting("WindowHeight", ((int)kept.Height).ToString());
                        App.SetSetting("WindowTop",  ((int)kept.Y).ToString());
                        App.SetSetting("WindowLeft", ((int)kept.X).ToString());
                    }
                }
                App.SetSetting("FitMode",   _fitMode.ToString());
                App.SetSetting("ZoomLevel", _zoomLevel.ToString(System.Globalization.CultureInfo.InvariantCulture));
                // #105: honor the "remember open files" privacy choice. Unset or "1" = remember
                // (default, preserves prior behavior); "0" = forget the session so nothing persists.
                bool rememberFiles = App.GetSetting("RememberOpenFiles") != "0";
                // #502: while the restore bar is still unanswered, or with Never chosen, the stored
                // session is left exactly as it is, so quitting from the empty window keeps the list
                // the bar offered.
                bool keepStoredSession = App.SessionWritesHeld
                    || App.SessionRestoreMode == Services.SessionRestoreMode.Never;
                if (App.Alongside || rememberFiles && keepStoredSession)
                {
                    // Nothing about the open tabs is written: the older session keys stay as the
                    // store left them too, so an upgrade's first session is not lost either.
                }
                else if (rememberFiles)
                {
                    App.SaveSessionNow();
                    if (_originalFile is not null)
                        App.SetSetting("LastFile", _originalFile);
                    else
                        App.RemoveSetting("LastFile");
                    // Remember every open tab so the whole session restores next launch. Manually-closed
                    // tabs are already gone from _sessions, so they won't come back (Issue #75 still holds).
                    // Saved PER PANE. `OpenTabs` / `ActiveTab` keep their old meaning - pane A - so
                    // settings written before the split existed still restore; pane B gets its own
                    // `OpenTabsB` / `ActiveTabB`, and the split itself gets `SplitOpen` and the
                    // divider position. Without this a split window reopened with everything
                    // stacked in pane A.
                    static List<string> FilesOf(Controls.PdfViewer pane) => [.. pane.SessionsRef
                        .Select(ss => ss.OriginalFile)
                        .Where(f => !string.IsNullOrEmpty(f) && System.IO.File.Exists(f))
                        .Distinct()
                        .Select(f => f!)];

                    static void SavePane(string tabsKey, string activeKey,
                                         List<string> files, Controls.PdfViewer pane)
                    {
                        if (files.Count > 0) App.SetSetting(tabsKey, string.Join("|", files));
                        else                 App.RemoveSetting(tabsKey);
                        if (pane.ActiveSessionRef?.OriginalFile is { Length: > 0 } af
                            && System.IO.File.Exists(af)) App.SetSetting(activeKey, af);
                        else                              App.RemoveSetting(activeKey);
                    }

                    bool combined = App.HadMultipleDocumentWindows;
                    SavePane("OpenTabs", "ActiveTab",
                        combined ? [.. App.RestorableWindowFiles()] : FilesOf(Viewer), Viewer);
                    if (combined)
                    {
                        App.RemoveSetting("OpenTabsB");
                        App.RemoveSetting("ActiveTabB");
                    }
                    else SavePane("OpenTabsB", "ActiveTabB", FilesOf(ViewerB), ViewerB);

                    if (!combined && IsSplit)
                    {
                        App.SetSetting("SplitOpen", "1");
                        // The pixel width of pane A - the fixed column; pane B is star-sized and
                        // takes the remainder, so one number describes the divider whatever the
                        // window is resized to. (Used to save pane B's width instead, which is the
                        // derived/remainder side and not what the restore path needs to seed pane A
                        // with before the window has laid out - #161, split pane not remembering
                        // its size across a restart.)
                        double aw = Viewer.ActualWidth;
                        if (aw > 0) App.SetSetting("SplitPaneAWidth",
                            aw.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        App.RemoveSetting("SplitOpen");
                    }
                }
                else
                {
                    // Privacy: drop any remembered session so no file paths linger on disk.
                    App.ForgetClosedWindowFiles();
                    Services.SessionStore.Delete(Services.SessionStore.DefaultFile);
                    App.RemoveSetting("LastFile");
                    App.RemoveSetting("OpenTabs");
                    App.RemoveSetting("ActiveTab");
                    App.RemoveSetting("OpenTabsB");
                    App.RemoveSetting("ActiveTabB");
                    App.RemoveSetting("SplitOpen");
                }
                PersistToolSettings();
                // The active tab may not have been captured yet at exit; persist its view state directly.
                if (_active != null && ActiveViewer.CanPersistViewportExt)
                    SaveDocState(_originalFile, _fitMode, _zoomLevel, _viewMode,
                        _active.PageIndex,
                        _active.ScrollH, _active.ScrollV, ActiveViewer.PersistableTrueZoomExt);
            }
            catch { /* best-effort */ }
        }

        // Persist the Draw and Text tool styles so they carry across sessions. The eraser toggle is
        // deliberately NOT saved (it's a transient mode, not a style).
        private void PersistToolSettings()
        {
            try
            {
                // A selected mark lends the draw bar its look; the tool's own look is what gets saved.
                var draw = ActiveViewer.DrawLookToSave();
                App.SetSetting("DrawColor",     ToolColorHex(draw.Draw));
                App.SetSetting("DrawWidth",     draw.Width.ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.SetSetting("DrawOpacity",   draw.Opacity.ToString());
                App.SetSetting("HighlightWidth", draw.HighlightWidth.ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.SetSetting("HighlightBrush", _highlightBrush ? "1" : "0");
                App.SetSetting("TextFontSize",  _textFontSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.SetSetting("TextFontName",  _textFontName);
                App.SetSetting("TextBold",      _textBold ? "1" : "0");
                App.SetSetting("TextItalic",    _textItalic ? "1" : "0");
                App.SetSetting("TextStrike",    _textStrike ? "1" : "0");
                App.SetSetting("TextUnderline", _textUnderline ? "1" : "0");
                App.SetSetting("TextColor",     ToolColorHex(_textColor));
                App.SetSetting("TextOpacity",   _textOpacity.ToString());
                App.SetSetting("TextFillColor", ToolColorHexA(_textFillColor));
            }
            catch { /* best-effort */ }
        }

        private void RestoreToolSettings()
        {
            try
            {
                if (ParseToolColor(App.GetSetting("DrawColor")) is Color dc) _drawColor = dc;
                if (double.TryParse(App.GetSetting("DrawWidth"), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double dw) && dw > 0) _drawWidth = dw;
                if (byte.TryParse(App.GetSetting("DrawOpacity"), out byte dop)) _drawOpacity = dop;
                if (double.TryParse(App.GetSetting("HighlightWidth"), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double hw) && hw > 0) _highlightWidth = hw;
                _highlightBrush = App.GetSetting("HighlightBrush") == "1";

                if (double.TryParse(App.GetSetting("TextFontSize"), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double tfs) && tfs > 0) _textFontSize = tfs;
                if (App.GetSetting("TextFontName") is { Length: > 0 } tfn) _textFontName = tfn;
                _textBold      = App.GetSetting("TextBold") == "1";
                _textItalic    = App.GetSetting("TextItalic") == "1";
                _textStrike    = App.GetSetting("TextStrike") == "1";
                _textUnderline = App.GetSetting("TextUnderline") == "1";
                if (ParseToolColor(App.GetSetting("TextColor")) is Color tc) _textColor = tc;
                if (byte.TryParse(App.GetSetting("TextOpacity"), out byte top)) _textOpacity = top;
                if (ParseToolColorA(App.GetSetting("TextFillColor")) is Color tfc) _textFillColor = tfc;

                // Keep each color's alpha in sync with its opacity byte (the bars store them coupled).
                _drawColor = Color.FromArgb(_drawOpacity, _drawColor.R, _drawColor.G, _drawColor.B);
                _textColor = Color.FromArgb(_textOpacity, _textColor.R, _textColor.G, _textColor.B);
            }
            catch { /* best-effort */ }
        }

        private static string ToolColorHex(Color c)  => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        private static string ToolColorHexA(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

        private static Color? ParseToolColor(string? s)
        {
            if (s is null || s.Length != 7 || s[0] != '#') return null;
            try
            {
                return Color.FromRgb(Convert.ToByte(s.Substring(1, 2), 16),
                                     Convert.ToByte(s.Substring(3, 2), 16),
                                     Convert.ToByte(s.Substring(5, 2), 16));
            }
            catch { return null; }
        }

        private static Color? ParseToolColorA(string? s)
        {
            if (s is null || s.Length != 9 || s[0] != '#') return null;
            try
            {
                return Color.FromArgb(Convert.ToByte(s.Substring(1, 2), 16),
                                      Convert.ToByte(s.Substring(3, 2), 16),
                                      Convert.ToByte(s.Substring(5, 2), 16),
                                      Convert.ToByte(s.Substring(7, 2), 16));
            }
            catch { return null; }
        }

        // Runs from the constructor, before the first show. Restored from Loaded instead, the
        // window had already opened CenterScreen on the monitor under the pointer and been fitted
        // to it, so opening a PDF from a file manager on another screen dragged the app there.
        // WorkAreaFit then runs from SourceInitialized against the restored rect.
        // The size a saved window opens at, kept whole by the fit when no saved position places the window.
        private Size? _restoredWindowSize;

        private void RestoreWindowBounds()
        {
            try
            {
                // The saved position is used only while it is still on the virtual desktop (all
                // monitors); otherwise the window keeps CenterScreen, the XAML default. A torn-out
                // window takes nothing: the window it came from sizes and places it.
                var placement = Services.StartupWindowPlacement.Decide(App.GetSetting, Width, Height,
                    SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight,
                    tornOut: _startupTearOutSession is not null || _startupFiles is not null);
                if (placement.Width is { } width && placement.Height is { } height)
                {
                    Width  = width;
                    Height = height;
                    _restoredWindowSize = new Size(width, height);
                }
                if (placement.Left is { } left && placement.Top is { } top)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = left;
                    Top  = top;
                }
                if (placement.Maximized) WindowState = WindowState.Maximized;
            }
            catch { /* best-effort */ }
        }

        private void RestoreWindowSettings()
        {
            try
            {
                if (double.TryParse(App.GetSetting("ZoomLevel"),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double z) && z > 0)
                {
                    _zoomLevel = Math.Max(ZoomMin, Math.Min(ZoomMax, z));
                }
                if (Enum.TryParse<FitMode>(App.GetSetting("FitMode"), out var fm))
                    _fitMode = fm;
            }
            catch { /* best-effort */ }
        }

        // ============================================================
        // Core helpers (localization, status, PDF object refs)
        // ============================================================

        /// <summary>Look up a localized string. Falls back to the key name if missing.</summary>
        private static string Loc(string key)
            => key.StartsWith(ButtonCaption) ? MenuCommandCaption(key[1..]) : Application.Current.TryFindResource(key) as string ?? key;

        // A "held" status message briefly wins over routine updates: scrolling the logo to
        // resize the app must show "App size N%", but the chrome resize immediately re-runs
        // the fit pipeline, whose "Page x of y - Fit Page" status stomped it the same frame.
        // While the hold is active, plain SetStatus calls are ignored; the hold refreshes on
        // every wheel notch and expires on its own, after which normal statuses flow again.
        private DateTime _statusHoldUntil = DateTime.MinValue;

        private void SetStatus(string text)
        {
            if (DateTime.UtcNow < _statusHoldUntil) return;   // a held message is showing
            StatusText.Text = text;
            CrashReporter.PushStatusMessage(text);
        }

        private void SetStatusHeld(string text, int holdMs = 1200)
        {
            _statusHoldUntil = DateTime.UtcNow.AddMilliseconds(holdMs);
            StatusText.Text = text;
            CrashReporter.PushStatusMessage(text);
        }

        // Clicking the status line flashes the open document's file size for a beat, then puts
        // back whatever was showing (requested on Reddit). Held so page-change chatter can't
        // overwrite it mid-read; the restore stands down if a newer held message took over.
        private void StatusText_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
            => ShowCurrentFileSize();

        private void ShowCurrentFileSize()
        {
            string? path = _originalFile ?? _currentFile;
            if (path is null || !System.IO.File.Exists(path)) return;
            string prior = StatusText.Text ?? "";
            long bytes = new System.IO.FileInfo(path).Length;
            string size = Services.ByteSizeText.Format(bytes);
            SetStatusHeld($"{System.IO.Path.GetFileName(path)} - {size}", 2500);
            var restore = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(2550) };
            restore.Tick += (_, _) =>
            {
                restore.Stop();
                if (DateTime.UtcNow >= _statusHoldUntil) SetStatus(prior);
            };
            restore.Start();
        }

        // ============================================================
        // Search (Ctrl+F)
        // ============================================================

        /// <summary>
        /// Converts a collection of engine words to a properly ordered string.
        /// Sorts top-to-bottom then left-to-right, groups into lines using a
        /// dynamic threshold (~40% of average word height) so words at slightly
        /// different baselines still land on the correct line.
        /// </summary>
        private static string WordsToText(IEnumerable<KillerPdf.Engine.Documents.PdfExtractedWord> source)
        {
            var words = source
                .OrderByDescending(w => w.BoundingBox.Top)
                .ThenBy(w => w.BoundingBox.Left)
                .ToList();
            if (words.Count == 0) return string.Empty;

            // Dynamic threshold: 40% of average word height, minimum 4 PDF units
            double avgH   = words.Average(w => w.BoundingBox.Height);
            double thresh = Math.Max(4.0, avgH * 0.4);

            var lines = new List<List<KillerPdf.Engine.Documents.PdfExtractedWord>>();
            double lineY = double.MaxValue;
            foreach (var w in words)
            {
                if (Math.Abs(w.BoundingBox.Top - lineY) > thresh)
                {
                    lines.Add([]);
                    lineY = w.BoundingBox.Top;
                }
                lines[^1].Add(w);
            }

            // Re-sort each line by X in case the top-Y sort caused any grouping
            // to pull words into the wrong order within a line.
            return string.Join("\n", lines.Select(l =>
                string.Join(" ", l.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text))));
        }
    }
}
