using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerPDF.Features;
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The viewer's outward surface: what the window still calls into.
    ///
    /// WHY A FACADE RATHER THAN WIDENING. Roughly 55 of these are private members of the seven
    /// moved files. Making them internal in place would mean 55 edits scattered through code that
    /// is otherwise VERBATIM - and "verbatim" is the property that makes the move reviewable by
    /// diff. This file is part of the same partial class, so it can see those privates and
    /// re-expose them without touching a line of the moved code.
    ///
    /// The `Ext` suffix exists only because a wrapper cannot share a name with the member it wraps
    /// inside one class. Members that were already internal (RenderAllAnnotations, ClearSelection,
    /// ClearTextSelection, AccentBrush) are absent here - the window calls those directly.
    ///
    /// Every entry is one call site away from deletion: when a caller moves into the viewer, its
    /// line here goes with it.
    /// </summary>
    public partial class PdfViewer
    {
        // ── Annotations: selection, hit-testing, geometry ────────────────────────────────────
        internal void AddAnnotationExt(PageAnnotation a) => AddAnnotation(a);
        internal static Rect AnnotBoundsExt(PageAnnotation a) => AnnotBounds(a);
        internal static Point AnnotGetPosExt(PageAnnotation a) => AnnotGetPos(a);
        internal static void AnnotSetPosExt(PageAnnotation a, Point pos) => AnnotSetPos(a, pos);
        internal Point ClampAnnotPosExt(PageAnnotation a) => ClampAnnotPos(a);
        internal static bool HitTestAnnotationExt(PageAnnotation a, Point pos, out Rect bounds)
            => HitTestAnnotation(a, pos, out bounds);
        internal static bool IsDraggableExt(PageAnnotation a) => IsDraggable(a);
        internal void SelectAnnotationExt(PageAnnotation a, Rect bounds) => SelectAnnotation(a, bounds);
        internal void ToggleMultiSelectExt(PageAnnotation a, Rect bounds, Canvas canvas)
            => ToggleMultiSelect(a, bounds, canvas);
        internal void SelectGroupExt(PageAnnotation lead) => SelectGroup(lead);
        internal void SelectReplacementGroupExt(PageAnnotation lead) => SelectGroupCore(lead, includeReplacementPair: true);
        internal PageAnnotation? SelectedPairedExt() => SelectedPaired();
        internal int SelectionCountExt() => SelectionCount();
        internal void ReattachSelectionVisualsExt() => ReattachSelectionVisuals();
        internal void ReattachMultiOutlinesExt() => ReattachMultiOutlines();
        internal bool NudgeSelectionExt(Vector requested, bool createUndo) => NudgeSelection(requested, createUndo);
        internal bool ArrangeSelectionExt(AnnotationArrange.Action action) => ArrangeSelection(action);
        internal void UnpairSelectedExt() => UnpairSelected();
        internal void GroupSelectedExt() => GroupSelected();
        internal void UngroupAnnotationExt(PageAnnotation a) => UngroupAnnotation(a);
        internal void RemoveFromGroupExt(PageAnnotation a) => RemoveFromGroup(a);
        internal void DeleteSelectedExt() => DeleteSelected();
        internal bool HasSelectedFormFieldExt => HasSelectedFormField;
        internal void DeleteSelectedFormFieldExt() => DeleteSelectedFormField();
        internal void ClearSelectedFormFieldExt() => ClearSelectedFormField();
        internal bool CanTypeIntoSelectedFormFieldExt => CanTypeIntoSelectedFormField;
        internal bool BeginTypedFormFieldEditExt() => BeginTypedFormFieldEdit();
        internal void RefreshFormFieldsExt(int pageIndex)
        {
            if (_renderDims.TryGetValue(pageIndex, out var dimensions))
                RenderFormFields(pageIndex, dimensions.w, dimensions.h);
        }
        internal bool SelectAllAnnotationsExt() => SelectAllAnnotations();
        internal void HideBrushPreviewExt() => HideBrushPreview();
        internal void ClearMeasurementExt() => ClearMeasurement();
        internal void FinishStuckGestureExt() => FinishStuckGesture();
        internal void RefreshSelectionAccentExt() => RefreshSelectionAccent();

        // ── Page canvases ────────────────────────────────────────────────────────────────────
        internal Canvas CanvasForPageExt(int page) => CanvasForPage(page);
        internal Canvas? VisibleCanvasForPageExt(int page) => VisibleCanvasForPage(page);
        internal IEnumerable<Canvas> AllPageCanvasesExt() => AllPageCanvases();
        internal void ShowDifferenceRegionsExt(int page, int sourceWidth, int sourceHeight,
            IReadOnlyList<DifferenceRegion> regions, int selectedRegion = -1)
            => ShowDifferenceRegions(page, sourceWidth, sourceHeight, regions, selectedRegion);
        internal void BringDifferenceIntoViewExt(int page, int sourceWidth, int sourceHeight, DifferenceRegion region)
            => BringDifferenceIntoView(page, sourceWidth, sourceHeight, region);
        internal void ClearDifferenceRegionsExt() => ClearDifferenceRegions();
        internal void ShowMissingComparisonPageExt(int page, string text)
            => ShowMissingComparisonPage(page, text);
        internal void PresentPageStatusExt() => PresentCurrentPageStatus(FitPageStatus(_currentPage));
        internal string? CurrentFilePathExt => _currentFile;
        internal int PageCountExt => ReadPageCount;
        internal (string Label, string Details, bool Metric, string Pixels, string Inches,
            string Millimeters, string Points)? CurrentPageSizeExt(bool? metric = null, bool imagePixels = false)
        {
            int page = State.CurrentPage;
            if (!HasReadDocument || page < 0 || page >= ReadPageCount) return null;
            var (width, height) = ReadPhysicalPageSize(page);
            return PageSizeFormatter.Format(width, height, metric,
                imagePixels && _nativeDoc is null ? EnsureEngineDocumentSession().PageImagePixels(page, _pageRotations) : null);
        }
        internal double ZoomLevelExt => _zoomLevel;
        internal void SetZoomExt(double level) => SetZoom(level);
        internal double TrueZoomLevelExt => DisplayZoomPct() / 100.0;
        internal void SetTrueZoomExt(double level) => SetTrueZoom(level);
        internal void ApplyComparisonZoomExt(PdfViewer source)
        {
            MarkViewportIntent();
            double trueZoom = source.PersistableTrueZoomExt ?? source.TrueZoomLevelExt;
            if (source._fitMode == FitMode.None && DeferTrueZoom(trueZoom)) return;
            ClearPendingTrueZoom();
            double zoom = Math.Clamp(trueZoom / DisplayZoomFactor(), ZoomMin, ZoomMax);
            // Fit Width uses each pane's page size; equal percentages can leave wide gutters
            // when the two documents have different physical widths.
            if (source._fitMode == FitMode.Width && _viewMode.IsContinuous()
                && _continuousPageW > 0 && PagePreviewPanel.ActualWidth > 40)
                zoom = Math.Clamp((PagePreviewPanel.ActualWidth - 40) / ContinuousLayoutWidth, ZoomMin, ZoomMax);
            bool changed = Math.Abs(_zoomLevel - zoom) >= 0.0001 || _fitMode != source._fitMode;
            _zoomLevel = zoom;
            _fitMode = source._fitMode;
            // The unfocused pane restores this session when it next takes focus.
            if (_active != null)
            {
                _active.ZoomLevel = zoom;
                _active.Fit = _fitMode;
            }
            if (changed) ApplyZoom(lite: true);
        }

        internal void ScrollToComparisonPositionExt(PdfViewer source, double horizontalRatio, double verticalRatio)
        {
            if (!source._viewMode.IsContinuous() || !_viewMode.IsContinuous()
                || source._continuousTops.Count == 0 || _continuousTops.Count == 0)
            {
                ScrollToRatioExt(horizontalRatio, verticalRatio);
                return;
            }
            double y = source.PagePreviewPanel.VerticalOffset / Math.Max(0.01, source._zoomLevel);
            int page = 0;
            while (page + 1 < source._continuousTops.Count && source._continuousTops[page + 1] <= y) page++;
            double sourceHeight = ((FrameworkElement)source._continuousPanel.Children[page]).Height + 12;
            double fraction = Math.Clamp((y - source._continuousTops[page]) / sourceHeight, 0, 1);
            double target;
            if (page >= _continuousTops.Count) target = PagePreviewPanel.ScrollableHeight;
            else
            {
                double height = ((FrameworkElement)_continuousPanel.Children[page]).Height + 12;
                target = (_continuousTops[page] + fraction * height) * _zoomLevel;
            }
            _sidebarSelectionPinned = -1;
            PagePreviewPanel.ScrollToHorizontalOffset(Math.Clamp(horizontalRatio, 0, 1) * PagePreviewPanel.ScrollableWidth);
            PagePreviewPanel.ScrollToVerticalOffset(target);
        }

        internal ComparisonViewState CaptureComparisonViewStateExt()
            => new(_viewMode, _fitMode, _zoomLevel, State.CurrentPage,
                PagePreviewPanel.HorizontalOffset, PagePreviewPanel.VerticalOffset,
                _active?.PreGridFit, _active?.PreGridTrueZoom);
        internal void EnterComparisonViewExt(int pageIndex)
        {
            ApplyViewMode(ViewMode.Continuous, force: true);
            NavigateToPageExt(Math.Clamp(pageIndex, 0, Math.Max(0, PageCountExt - 1)));
            FitToWidth();
            // A background pane restores its session during resize and focus changes.
            // Save the comparison view before that can restore the previous layout mode.
            CaptureActiveIfAny();
        }
        internal void RestoreComparisonViewStateExt(ComparisonViewState state)
        {
            // The page first: the view lays out at the page it finds here, after the jump below has run.
            int page = Math.Clamp(state.Page, 0, Math.Max(0, PageCountExt - 1));
            _currentPage = page;
            ApplyViewMode(state.View, force: true);
            NavigateToPageExt(page);
            _fitMode = state.Fit;
            if (state.Fit == FitMode.Width) FitToWidth();
            else if (state.Fit == FitMode.Page) FitToPage();
            else SetZoom(state.Zoom);
            // Re-entering the grid recorded the comparison's fit-width as the zoom to leave it with; put the
            // user's own pre-grid zoom back.
            if (state.View == ViewMode.Grid && _active != null)
            {
                _active.PreGridFit = state.PreGridFit;
                _active.PreGridTrueZoom = state.PreGridTrueZoom;
            }
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)(() =>
            {
                PagePreviewPanel.ScrollToHorizontalOffset(state.HorizontalOffset);
                PagePreviewPanel.ScrollToVerticalOffset(state.VerticalOffset);
            }));
        }
        internal void ScrollToRatioExt(double horizontalRatio, double verticalRatio)
        {
            PagePreviewPanel.ScrollToHorizontalOffset(
                Math.Clamp(horizontalRatio, 0, 1) * PagePreviewPanel.ScrollableWidth);
            PagePreviewPanel.ScrollToVerticalOffset(
                Math.Clamp(verticalRatio, 0, 1) * PagePreviewPanel.ScrollableHeight);
        }

        // ── Undo / commands bound from MainWindow.xaml and the context menu ──────────────────
        internal UndoEntry? CaptureDocumentUndoExt() => CaptureDocumentUndo();
        internal UndoEntry? CaptureSerializedDocumentUndoExt(string path)
            => CaptureSerializedDocumentUndo(path);
        internal void PushUndoExt(UndoEntry entry) => PushUndo(entry);
        internal void PushPageSnapshotUndoExt(int pageIdx) => PushPageSnapshotUndo(pageIdx);
        internal void PushPagesSnapshotUndoExt(IEnumerable<int> pages) => PushPagesSnapshotUndo(pages);
        internal void UndoClickExt(object? sender, RoutedEventArgs e) => Undo_Click(sender, e);
        internal void RedoClickExt(object? sender, RoutedEventArgs e) => Redo_Click(sender, e);
        internal void ClearAnnotationsClickExt(object? sender, RoutedEventArgs e) => ClearAnnotations_Click(sender, e);
        internal void ClearPageAnnotationsExt(int pageIdx) => ClearPageAnnotations(pageIdx);
        internal void ClearAllAnnotationsClickExt(object? sender, RoutedEventArgs e) => ClearAllAnnotations_Click(sender, e);

        // ── Text editing ─────────────────────────────────────────────────────────────────────
        internal void CommitActiveTextBoxExt() => CommitActiveTextBox();
        internal void CancelActiveTextEditExt() => CancelActiveTextEdit();
        internal void RemoveTextEditHandlesExt() => RemoveTextEditHandles();
        internal void EditTextAtPositionExt(Point canvasPos, int pageIdx) => EditTextAtPosition(canvasPos, pageIdx);
        internal bool IsTextAtPositionExt(int pageIdx, Point canvasPos) => IsTextAtPosition(pageIdx, canvasPos);
        internal void PlaceTextBoxExt(Point pos, int pageIdx) => PlaceTextBox(pos, pageIdx);
        internal Brush TextEditBackgroundExt() => TextEditBackground();
        internal static ControlTemplate FlatTextBoxTemplateExt() => FlatTextBoxTemplate();

        // ── Text selection ───────────────────────────────────────────────────────────────────
        internal void CopySelectedTextExt() => CopySelectedText();
        internal void SelectAllTextExt() => SelectAllText();
        internal bool HasTextSelectionRangeExt => _txtSelHasRange;
        /// <summary>The page menu's Highlight, Underline and Strikethrough on a flowing text
        /// selection: the same commit the markup tools make when their drag ends.</summary>
        internal void AnnotateTextSelectionExt(EditTool tool)
        {
            if (_txtSelHasRange) CommitFlowingHighlight(tool);
        }

        // ── Crop ─────────────────────────────────────────────────────────────────────────────
        // The window's Enter shortcut lands here with the list's selection, which is not necessarily the page
        // holding the box, so while the bar is up its own page selection decides.
        internal void ApplyCropExt(int[] pageIndices)
        {
            if (_cropApplyFromBar is not null) ApplyCropFromBar();
            else ApplyCrop(pageIndices);
        }
        internal void HideCropConfirmBarExt() => HideCropConfirmBar();
        internal void ShowDefaultCropBoxExt() => ShowDefaultCropBox();
        internal void RebuildCropBarForLocaleExt() => RebuildCropBarForLocale();

        // ── Links ────────────────────────────────────────────────────────────────────────────
        internal void CloseEngineDocumentSessionExt() => CloseEngineDocumentSession();
        internal PdfEngineDocumentSession EnsureEngineDocumentSessionExt() => EnsureEngineDocumentSession();
        internal ViewerObjectCard LinkCardExt(object target, int annotIndex, int pageIndex)
            => LinkCard(target, annotIndex, pageIndex);
        internal bool IsPanning => _isPanning;
        internal EditTool CurrentToolRef { get => _currentTool; set => _currentTool = value; }
        internal PdfWorkingDocument? DocumentRef { get => _doc; set => _doc = value; }
        internal string? CurrentFileRef { get => _currentFile; set => _currentFile = value; }
        internal Dictionary<int, List<PageAnnotation>> AnnotationsRef { get => _annotations; set => _annotations = value; }
        internal Dictionary<int, (int w, int h)> RenderDimsRef { get => _renderDims; set => _renderDims = value; }
        internal Dictionary<int, int> PageRotationsRef { get => _pageRotations; set => _pageRotations = value; }
        internal bool IsDrawingRef { get => _isDrawing; set => _isDrawing = value; }
        internal Point DrawStartRef { get => _drawStart; set => _drawStart = value; }
        internal UIElement? ActivePreviewRef { get => _activePreview; set => _activePreview = value; }
        internal System.Windows.Shapes.Rectangle? CropPreviewRectRef { get => _cropPreviewRect; set => _cropPreviewRect = value; }
        internal Border? CropConfirmBarRef { get => _cropConfirmBar; set => _cropConfirmBar = value; }
        internal PageAnnotation? SelectedAnnotationRef { get => _selectedAnnotation; set => _selectedAnnotation = value; }
        internal Border? SelectionBorderRef { get => _selectionBorder; set => _selectionBorder = value; }
        internal List<PageAnnotation> SelectedSetRef => _selectedSet;
        internal List<Border> SelectionOutlinesRef => _selectionOutlines;
        internal System.Windows.Shapes.Rectangle? PairedCoverOutlineRef { get => _pairedCoverOutline; set => _pairedCoverOutline = value; }
        internal System.Windows.Shapes.Rectangle? ReeditCoverOutlineRef { get => _reeditCoverOutline; set => _reeditCoverOutline = value; }
        internal string? SelectedTextRef { get => _selectedText; set => _selectedText = value; }
        internal List<(PageAnnotation a, Point orig)> DragGroupOrigRef => _dragGroupOrig;
        internal Color DrawColorRef { get => _drawColor; set => _drawColor = value; }
        internal double DrawWidthRef { get => _drawWidth; set => _drawWidth = value; }
        internal byte DrawOpacityRef { get => _drawOpacity; set => _drawOpacity = value; }
        internal bool LineLevelRef { get => _lineLevel; set => _lineLevel = value; }
        internal bool HighlightEraseRef { get => _highlightErase; set => _highlightErase = value; }
        internal bool HighlightBrushRef { get => _highlightBrush; set => _highlightBrush = value; }
        internal double HighlightWidthRef { get => _highlightWidth; set => _highlightWidth = value; }
        internal bool DrawEraseRef { get => _drawErase; set => _drawErase = value; }
        internal Color HighlightColorRef { get => _highlightColor; set => _highlightColor = value; }
        internal Color LineAnnotColorRef { get => _lineAnnotColor; set => _lineAnnotColor = value; }
        internal InkAnnotation? ActiveInkRef { get => _activeInk; set => _activeInk = value; }
        internal TextBox? ActiveTextBoxRef { get => _activeTextBox; set => _activeTextBox = value; }
        internal bool HasPendingTextEditExt => _activeTextBox is { } box
            && (_pendingDirectEdit is { } direct
                ? DescribeDirectTextEdit(direct, box.Text, _textFontName, _textBold, _textItalic,
                    _textFontSize, _textColor, _textLetterSpacing, _textUnderline, _textStrike).Changed
                : !string.IsNullOrWhiteSpace(box.Text) || _pendingCover is not null || _reeditOriginal is not null);
        internal bool HasPendingAnnotationExt => HasPendingTextEditExt && _pendingDirectEdit is null;
        internal double TextFontSizeRef { get => _textFontSize; set => _textFontSize = value; }
        internal double TextLetterSpacingRef { get => _textLetterSpacing; set => _textLetterSpacing = value; }
        internal string TextFontNameRef { get => _textFontName; set => _textFontName = value; }
        internal bool TextBoldRef { get => _textBold; set => _textBold = value; }
        internal bool TextItalicRef { get => _textItalic; set => _textItalic = value; }
        internal bool TextStrikeRef { get => _textStrike; set => _textStrike = value; }
        internal bool TextUnderlineRef { get => _textUnderline; set => _textUnderline = value; }
        internal Color TextColorRef { get => _textColor; set => _textColor = value; }
        internal byte TextOpacityRef { get => _textOpacity; set => _textOpacity = value; }
        internal Color TextFillColorRef { get => _textFillColor; set => _textFillColor = value; }
        internal TextAnnotation? ReeditOriginalRef { get => _reeditOriginal; set => _reeditOriginal = value; }
        internal CoverAnnotation? PendingCoverRef { get => _pendingCover; set => _pendingCover = value; }
        internal bool PendingEditWasDirtyRef { get => _pendingEditWasDirty; set => _pendingEditWasDirty = value; }
        internal Border? TextSettingsBarRef { get => _textSettingsBar; set => _textSettingsBar = value; }
        internal bool IsResizingSigRef { get => _isResizingSig; set => _isResizingSig = value; }
        internal Point ResizeSigStartRef { get => _resizeSigStart; set => _resizeSigStart = value; }
        internal double ResizeSigStartScaleRef { get => _resizeSigStartScale; set => _resizeSigStartScale = value; }
        internal PlacedAnnotation? ResizeSigAnnotRef { get => _resizeSigAnnot; set => _resizeSigAnnot = value; }
        internal TextAnnotation? ResizeTextAnnotRef { get => _resizeTextAnnot; set => _resizeTextAnnot = value; }
        internal HighlightAnnotation? ResizeHlAnnotRef { get => _resizeHlAnnot; set => _resizeHlAnnot = value; }
        internal InkAnnotation? ResizeInkAnnotRef { get => _resizeInkAnnot; set => _resizeInkAnnot = value; }
        internal List<Point>? ResizeInkOrigPointsRef { get => _resizeInkOrigPoints; set => _resizeInkOrigPoints = value; }
        internal Rect ResizeInkOrigBoundsRef { get => _resizeInkOrigBounds; set => _resizeInkOrigBounds = value; }
        internal List<System.Windows.Shapes.Rectangle> ResizeHandlesRef => _resizeHandles;
        internal string ResizeCornerRef { get => _resizeCorner; set => _resizeCorner = value; }
        internal Point ResizeAnchorRef { get => _resizeAnchor; set => _resizeAnchor = value; }
        internal List<System.Windows.Shapes.Rectangle> TextEditHandlesRef => _textEditHandles;
        internal bool DraggingTextEditHandleRef { get => _draggingTextEditHandle; set => _draggingTextEditHandle = value; }
        internal string TehCornerRef { get => _tehCorner; set => _tehCorner = value; }
        internal Point TehAnchorRef { get => _tehAnchor; set => _tehAnchor = value; }
        internal TextBox? TehBoxRef { get => _tehBox; set => _tehBox = value; }
        internal bool IsDraggingAnnotRef { get => _isDraggingAnnot; set => _isDraggingAnnot = value; }
        internal Point DragAnnotStartRef { get => _dragAnnotStart; set => _dragAnnotStart = value; }
        internal Point DragAnnotOrigPosRef { get => _dragAnnotOrigPos; set => _dragAnnotOrigPos = value; }
        internal PageAnnotation? DragAnnotRef { get => _dragAnnot; set => _dragAnnot = value; }
        internal Rect CropCanvasRectRef { get => _cropCanvasRect; set => _cropCanvasRect = value; }
        internal System.Windows.Shapes.Rectangle? CropPreviewRectBorderRef { get => _cropPreviewRectBorder; set => _cropPreviewRectBorder = value; }
        internal List<System.Windows.Shapes.Path> CropBracketsRef => _cropBrackets;
        internal List<System.Windows.Shapes.Rectangle> CropHandlesRef => _cropHandles;
        internal string? ActiveCropHandleTagRef { get => _activeCropHandleTag; set => _activeCropHandleTag = value; }
        internal Point CropHandleDragStartRef { get => _cropHandleDragStart; set => _cropHandleDragStart = value; }
        internal Rect CropRectAtHandleDragRef { get => _cropRectAtHandleDrag; set => _cropRectAtHandleDrag = value; }
        internal TextBox? CropXBoxRef { get => _cropXBox; set => _cropXBox = value; }
        internal TextBox? CropYBoxRef { get => _cropYBox; set => _cropYBox = value; }
        internal TextBox? CropWBoxRef { get => _cropWBox; set => _cropWBox = value; }
        internal TextBox? CropHBoxRef { get => _cropHBox; set => _cropHBox = value; }
        internal TextBox? CropRangeBoxRef { get => _cropRangeBox; set => _cropRangeBox = value; }
        internal string CropUnitRef { get => _cropUnit; set => _cropUnit = value; }
        internal bool UpdatingCropInputsRef { get => _updatingCropInputs; set => _updatingCropInputs = value; }
        internal Dictionary<string, string> FormTextValuesRef { get => _formTextValues; set => _formTextValues = value; }
        internal Dictionary<string, string> FormChoiceValuesRef { get => _formChoiceValues; set => _formChoiceValues = value; }
        internal Dictionary<string, IReadOnlyList<string>> FormMultiChoiceValuesRef { get => _formMultiChoiceValues; set => _formMultiChoiceValues = value; }
        internal Dictionary<string, bool> FormCheckValuesRef { get => _formCheckValues; set => _formCheckValues = value; }
        internal Dictionary<string, string> FormRadioValuesRef { get => _formRadioValues; set => _formRadioValues = value; }
        internal Dictionary<string, double> FormFontSizesRef { get => _formFontSizes; set => _formFontSizes = value; }
        internal Dictionary<string, Services.FormTextStyle> FormTextStylesRef { get => _formTextStyles; set => _formTextStyles = value; }
        internal Border? FormSizeBarRef { get => _formSizeBar; set => _formSizeBar = value; }
        internal TextBox? ActiveFormTbRef { get => _activeFormTb; set => _activeFormTb = value; }
        internal string ActiveFormNameRef { get => _activeFormName; set => _activeFormName = value; }
        internal double ActiveFormScaleRef { get => _activeFormScale; set => _activeFormScale = value; }
        internal Stack<UndoEntry> UndoStackRef { get => _undoStack; set => _undoStack = value; }
        internal Stack<UndoEntry> RedoStackRef { get => _redoStack; set => _redoStack = value; }
        internal bool IsDirtyRef { get => _isDirty; set => _isDirty = value; }
        internal string? OriginalFileRef { get => _originalFile; set => _originalFile = value; }
        internal bool OpenedFromProtectedRef { get => _openedFromProtected; set => _openedFromProtected = value; }
        internal bool RestrictedByCertificateRef { get => _restrictedByCertificate; set => _restrictedByCertificate = value; }
        internal bool RestrictedFormFillableRef { get => _restrictedFormFillable; set => _restrictedFormFillable = value; }
        internal Services.OpenedProtection ProtectionRef { get => _protection; set => _protection = value; }
        internal IReadOnlyCollection<string> FieldsThatKeptTheirValueRef { get; private set; } = [];
        internal Services.PublishedFileStamp? PublishedFileRef { get => _publishedFile; set => _publishedFile = value; }
        internal Services.CompleteDocumentSource? CompleteDocumentSourceRef { get => _completeDocumentSource; set => _completeDocumentSource = value; }
        internal string? SuggestedNameRef { get => _suggestedName; set => _suggestedName = value; }
        internal Services.FileRevision? LoadedRevisionRef { get => _loadedRevision; set => _loadedRevision = value; }
        internal bool AsyncOpenPendingRef
        {
            get => _asyncOpenPending;
            set
            {
                _asyncOpenPending = value;
                if (_active != null) _active.LoadPending = value;
            }
        }
        internal Stack<int> NavBackRef => _navBack;
        internal Stack<int> NavForwardRef => _navForward;
        internal bool OcrRegionModeRef { get => _ocrRegionMode; set => _ocrRegionMode = value; }
        internal SavedSignature? PendingSignatureRef { get => _pendingSignature; set => _pendingSignature = value; }
        internal bool TryGetSignatureDropTargetExt(DragEventArgs e, out Canvas? canvas, out int page, out Point position)
        {
            IEnumerable<Canvas> candidates = _viewMode != ViewMode.Single && _continuousCanvases.Count > 0
                ? _continuousCanvases.Values : [_annotationCanvas];
            foreach (Canvas candidate in candidates)
            {
                Point point = e.GetPosition(candidate);
                if (candidate.ActualWidth <= 0 || candidate.ActualHeight <= 0
                    || point.X < 0 || point.Y < 0 || point.X > candidate.ActualWidth || point.Y > candidate.ActualHeight) continue;
                canvas = candidate;
                page = candidate.Tag is int index ? index : _currentPage;
                position = point;
                return page >= 0;
            }
            canvas = null; page = -1; position = default;
            return false;
        }
        internal List<Point> ShapePolyPointsRef => _shapePolyPoints;
        internal EditTool? AnnotBarToolRef { get => _annotBarTool; set => _annotBarTool = value; }
        internal Border? DrawSettingsBarRef { get => _drawSettingsBar; set => _drawSettingsBar = value; }
        /// <summary>This pane's docked tool options row (ToolOptionsDock.Bar holds the active bar).</summary>
        internal ToolOptionsDock ToolOptionsDockRef => ToolOptionsDock;

        // ── Save paths ───────────────────────────────────────────────────────────────────────
        internal void WriteFormValuesToDocumentExt(string path) => WriteFormValuesToDocument(path);
        internal int RedactionMarkCountExt => _redactMarks.Count;

        // ── Handlers bound from MainWindow.xaml ──────────────────────────────────────────────
        // WPF resolves Click="X" against the XAML root's code-behind, which is still MainWindow, so
        // these keep working only because MainWindowViewerStubs.cs re-declares each name and points
        // it here. Moving them without that would throw XamlParseException at startup.
        internal void PageJumpBoxKeyDownExt(object? sender, KeyEventArgs e) => PageJumpBox_KeyDown(sender, e);
        internal void PageJumpBoxGotFocusExt(object? sender, RoutedEventArgs e) => PageJumpBox_GotFocus(sender, e);
        internal void FocusReadingSurfaceFromPointer(object? source)
        {
            if (source is DependencyObject pressed)
            {
                bool onBar = ToolOptionsDock.Bar is DependencyObject bar && IsDescendantOf(pressed, bar);
                bool inPopup = !InWindowTree(pressed, Window.GetWindow(this));
                if (!Services.PointerFocus.MovesKeyboardToPage(onBar, inPopup)) return;
            }
            FocusReadingSurfaceExt();
        }

        internal void FocusReadingSurfaceExt()
        {
            // The page, not the viewer: the tool bar is docked inside the viewer, so the keyboard sitting in its Font box
            // or a layer toggle is "within" too, and the arrows went there instead of to the selection (#467).
            // With the keyboard on the page or its text it is asked again, since a screen reader can start or stop
            // meanwhile (#582). On Linux nothing tells whether one runs, so the text keeps the keyboard there.
            bool onPage = OperatingSystem.IsWindows() && (PagePreviewPanel.IsKeyboardFocused || DocSurfacePad.IsKeyboardFocused);
            if (PagePreviewPanel.IsKeyboardFocusWithin && !onPage) return;
            if (PagePreviewPanel.IsVisible) FocusDocumentView();
            else Focus();
        }

        // The scroll panel keeps PageDown and the arrows scrolling. A screen reader needs the
        // reading surface instead, because only that exposes the page text.
        private void FocusDocumentView()
        {
            if (!Services.ScreenReader.IsRunning || DocSurfacePad.Source is null || !DocSurfacePad.Focus())
                PagePreviewPanel.Focus();
        }
        internal void PageListSelectionChangedExt(object? sender, SelectionChangedEventArgs e)
            => PageList_SelectionChanged(sender, e);
        internal void ShortcutHelpClickExt(object? sender, RoutedEventArgs e) => ShortcutHelp_Click(sender, e);
        internal void ShortcutOverlayMouseDownExt(object? sender, MouseButtonEventArgs e)
            => ShortcutOverlay_MouseLeftButtonDown(sender, e);
        internal void ShortcutOverlayCardMouseDownExt(object? sender, MouseButtonEventArgs e)
            => ShortcutOverlayCard_MouseLeftButtonDown(sender, e);
        internal void ShortcutOverlayCloseClickExt(object? sender, RoutedEventArgs e)
            => ShortcutOverlayClose_Click(sender, e);
        internal void HyperlinkRequestNavigateExt(object? sender, System.Windows.Navigation.RequestNavigateEventArgs e)
            => Hyperlink_RequestNavigate(sender, e);
    }

    internal readonly record struct ComparisonViewState(
        ViewMode View, FitMode Fit, double Zoom, int Page,
        double HorizontalOffset, double VerticalOffset,
        FitMode? PreGridFit, double? PreGridTrueZoom);
}
