using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    // Tabbed document support. KillerPDF keeps one window and one live "working set" of
    // per-document fields (in MainWindow.xaml.cs). Each open PDF is a DocumentSession that
    // owns its own copy of those fields. Switching tabs captures the live fields into the
    // outgoing session and applies the incoming session's fields, then re-renders.
    // Moved from Shell/Tabs.cs. THIS PANE's open documents and its own tab strip - `_sessions` and
    // `_active` are per-pane, NOT one window-level list serving one window-level strip. That single
    // ownership is what puts a document opened in the second pane's tab above the first one, and
    // what makes the two panes fight over which shows a document; both symptoms are the same bug.
    //
    // DocumentSession deliberately carries VIEW state (zoom, page, scroll, view mode) alongside
    // document state. That is correct because a session belongs to exactly one pane, so there is no
    // second viewer to disagree with it. Opening the same file in both panes gives two independent
    // copies, which is what makes that true - see the duplicate-file save guard, because two copies
    // can otherwise save over each other.
    //
    // The tab STRIP - the band, the drag physics and the focus ring - lives in
    // PdfViewer.TabStrip.cs. This file is the session model and its lifecycle.
    public partial class PdfViewer
    {
        internal readonly record struct TabLoadRollback(DocumentSession? Previous, bool CreatedNew);

        // One open document. Holds the per-document state that the rest of MainWindow reads
        // and writes through its instance fields. The collection references here ARE the live
        // collections while this session is active.
        // internal, not private: PdfViewer.Bridge.cs types the active session as
        // MainWindow.DocumentSession so the moved render pipeline can pass it to the render cache
        // unchanged. Still nested, so it is only reachable as MainWindow.DocumentSession.
        internal sealed class DocumentSession : System.ComponentModel.INotifyPropertyChanged
        {
            public PdfWorkingDocument? Doc;
            public NativeWorkingDocument? NativeDoc;
            public bool HasReadDocument => Doc != null || NativeDoc != null;
            public KillerPdf.Engine.ColorManagement.PdfDocumentProofView ProofView =
                new(new KillerPdf.Engine.Documents.PdfLogicalDocument());
            public (string Path, string SourceSha256)? ProofPreferenceSource;
            public string? ProofPreferenceNoticeKey;
            public IReadOnlyList<DocumentProofReview>? PreviousProofPreferences;
            public bool PreserveInitialProofOnLoad;
            public string? CurrentFile;
            public string? OriginalFile;
            // Set on a restored tab that hasn't been loaded yet (lazy tabs): Doc stays null until the
            // user first switches to it, so startup doesn't render every reopened PDF.
            public string? DeferredPath;
            // The temp copies this tab has worked on: opens, decrypted copies, edits and saves. Closing
            // the tab deletes the ones nothing else names, so Temp holds only what is open (#495).
            public readonly HashSet<string> OwnedTemps = new(StringComparer.OrdinalIgnoreCase);

            public double ZoomLevel = 1.0;
            public DeferredManualZoom? PendingZoom;
            public double? PendingTrueZoomRestore => PendingZoom?.TrueZoom;
            public FitMode? PendingFitRestore;
            public long ViewportIntentRevision;
            public double LastRenderZoom = 1.0;
            public FitMode Fit = FitMode.None;
            public ViewMode View = ViewMode.Continuous;
            public int GridColumns = 3;                // grid column count; grid zoom is derived from this, so it must be per-tab too
            public FitMode? PreGridFit;
            public double? PreGridTrueZoom;
            public EditTool Tool = EditTool.Select;   // active editing tool, remembered per document
            public int PageIndex;
            public KeptView? KeptView;                 // where the version this tab replaces was left, until this one is up
            public int? LaunchPage;                   // #555: page a launch asked for, counted from 1, until the first layout shows it
            public bool IsDirty;
            public bool CopyHoldsEdits;                // #499: a copy saved under a new name has every change made here so far
            public bool AsksBeforeClosing => IsDirty && !CopyHoldsEdits;
            public string? SavedStateIdentity;
            public StampSpec? StampSpec;
            public bool ProtectedSource;               // #149: source file had a password/encryption when opened
            public bool RestrictedByCertificate;       // read-only because its certificate recipient may not edit
            public bool RestrictedFormFillable;        // restricted form whose author allows filling, read once per open
            public Services.OpenedProtection Protection = Services.OpenedProtection.None;   // what the protected file allowed at open
            public Services.PublishedFileStamp? PublishedFile; // the bytes the last save wrote, when they differ from CurrentFile
            public Services.CompleteDocumentSource? CompleteDocumentSource;
            public string? SuggestedName;              // file name offered on the first save of an import with no saved home
            public bool LoadPending;                   // a background open or merge will fill this tab; never reuse it
            public TabLoadRollback? LoadRollback;
            public System.Threading.Tasks.TaskCompletionSource<bool>? OpenCompletion;
            public Services.FileRevision? LoadedRevision; // the version of OriginalFile this document last read or wrote
            public readonly Services.ChangedFileLook DiskLook = new();
            public Services.FileRevision? NewerOnDisk;    // what another program put there since
            public string? DismissedOnDisk;               // the version whose notice was closed
            public double ScrollH;
            public double ScrollV;
            public int SearchPageCursor = -1;

            public Dictionary<int, List<PageAnnotation>> Annotations = [];
            public Dictionary<int, (int w, int h)> RenderDims = [];
            // Cache keys separate natural Continuous dimensions from canonical tile dimensions. Lets a
            // switch back to a recent tab reuse the bitmaps instead of re-running pdfium. Concurrent because
            // the continuous/secondary streamers read it from a background thread. Cleared on edits that change
            // a page's pixels or page order, and dropped entirely when the tab falls out of the LRU window.
            // workingCmyk is the working CMYK choice generation the bitmap was drawn with. monitor names the application
            // monitor conversion baked into its pixels (the profile's content hash and the transform owner), or is null
            // for pixels drawn without one; a replaced profile has another hash, a second monitor with the same profile
            // has the same one.
            public readonly System.Collections.Concurrent.ConcurrentDictionary<(int page, int bucket, int rot, bool continuous, KillerPdf.Engine.ColorManagement.PdfDocumentProofViewStamp? proofStamp, long workingCmyk, string? monitor), System.Windows.Media.Imaging.BitmapSource> RenderCache = new();
            // #189: each entry's byte size, recorded by the INSERTING thread. The budget must
            // never be computed by reading PixelWidth/Height off the cached bitmaps - an entry
            // that could not freeze throws cross-thread from whatever renderer is evicting,
            // which killed the background render tasks (vanishing thumbnails after invert).
            public readonly System.Collections.Concurrent.ConcurrentDictionary<(int page, int bucket, int rot, bool continuous, KillerPdf.Engine.ColorManagement.PdfDocumentProofViewStamp? proofStamp, long workingCmyk, string? monitor), long> RenderCacheSize = new();
            public long RenderRevision;
            // #478: the active stamps burned into a copy of the document, which the covered pages render from, and the
            // RenderRevision it holds for (PdfViewer.StampLayering.cs).
            public KillerPDF.Services.ViewerStampBurn? StampBurn;
            public long StampBurnRevision = -1;
            public Dictionary<int, int> PageRotations = [];
            public Dictionary<string, string> FormTextValues = [];
            public Dictionary<string, string> FormChoiceValues = [];
            public Dictionary<string, IReadOnlyList<string>> FormMultiChoiceValues = [];
            public Dictionary<string, bool> FormCheckValues = [];
            public Dictionary<string, string> FormRadioValues = [];
            public Dictionary<string, double> FormFontSizes = [];
            public Dictionary<string, Services.FormTextStyle> FormTextStyles = [];
            // Unapplied redaction marks. They stay with the document until applied, cleared or
            // saved into the file as /Redact annotations.
            public List<RedactionMark> RedactionMarks = [];
            public string? RedactionSourceFingerprint;
            public Stack<UndoEntry> UndoStack = new();
            public Stack<UndoEntry> RedoStack = new();
            public Dictionary<int, List<(double left, double bottom, double right, double top)>> AllSearchRects = [];
            public List<int> SearchResultPages = [];
            public IReadOnlyList<int> SearchUnreadablePages = [];
            public Features.SearchController.ParkedSearch? SearchMatches;

            // Sidebar decoding belongs to the document tab, not merely the pane. A pane can host
            // several documents, and sharing one cache/token let a newly opened tab replace or
            // cancel the thumbnails that an existing tab still owned.
            public PageThumbnailVm[]? ThumbCache;
            public string? ThumbCacheFile;
            public System.Threading.CancellationTokenSource? ThumbCts;
            public volatile bool ThumbCacheComplete;

            public string Title =>
                string.IsNullOrEmpty(OriginalFile)
                    ? Untitled
                    : System.IO.Path.GetFileNameWithoutExtension(OriginalFile);

            // The title of a document with no saved home. Sessions are also built where no
            // application is running (tests), so the English word stands in for the resource there.
            private static string Untitled =>
                Application.Current?.TryFindResource("Str_Untitled") as string ?? "Untitled";

            // ── Tab-strip presentation state ─────────────────────────────────────────────────
            // Everything below is bound by the tab template (PdfViewer.xaml) and nothing else
            // reads it. It has to NOTIFY: a strip row is only rebuilt when the collection itself
            // changes, so a property edited in place on a live row would otherwise never repaint.
            // (The same trap as KillerNotes issue #13.)

            private string _tabLabel = Untitled;
            /// <summary>Title with the dirty dot, as the tab shows it.</summary>
            public string TabLabel { get => _tabLabel; private set { if (_tabLabel != value) { _tabLabel = value; Notify(); } } }

            private string _tabTip = Untitled;
            /// <summary>The tab's tooltip: the full path this document came from.</summary>
            public string TabTip { get => _tabTip; private set { if (_tabTip != value) { _tabTip = value; Notify(); } } }

            /// <summary>Re-read the label and tooltip off the document. Called from RebuildTabStrip,
            /// which is the one funnel every add, close, save and load already goes through, so
            /// there is no second place that has to remember to keep the strip current.</summary>
            internal void RefreshTabLabel()
            {
                TabLabel = (IsDirty ? "• " : "") + Title;
                TabTip   = OriginalFile ?? Untitled;
            }

            private bool _isActive;
            /// <summary>The front tab of its pane.</summary>
            public bool IsActive { get => _isActive; set { if (_isActive != value) { _isActive = value; Notify(); } } }

            // Leftmost and rightmost tabs in the visible strip. Their templates use these flags to
            // join the tab face cleanly to the pane and to suppress dividers at a filled band edge.
            private bool _isFirst;
            public bool IsFirst { get => _isFirst; set { if (_isFirst != value) { _isFirst = value; Notify(); } } }

            // Sitting on the strip's right EDGE - the last visible tab, but only while the overflow
            // chevron is hidden. The tab's 1px right border is a divider BETWEEN tabs, so a tab on
            // the edge drops it, where it would read as a stray rule; a tab with the chevron beside
            // it still wants it. It also decides who owns the ring's right vertical.
            private bool _isLast;
            public bool IsLast { get => _isLast; set { if (_isLast != value) { _isLast = value; Notify(); } } }

            // The tab just left of the active tab. Its right divider would stand against the active tab's own edge as a
            // stray second line, so the template drops it there.
            private bool _beforeActive;
            public bool BeforeActive { get => _beforeActive; set { if (_beforeActive != value) { _beforeActive = value; Notify(); } } }

            // Win98 tabs overlap their immediate neighbor by one pixel, like the native tab
            // control. These flags are only enabled by RebuildTabStrip while the retro theme is
            // active, so the modern themes retain their existing edge-to-edge geometry.
            private bool _retroBeforeActive;
            public bool RetroBeforeActive { get => _retroBeforeActive; set { if (_retroBeforeActive != value) { _retroBeforeActive = value; Notify(); } } }

            private bool _retroAfterActive;
            public bool RetroAfterActive { get => _retroAfterActive; set { if (_retroAfterActive != value) { _retroAfterActive = value; Notify(); } } }

            // Theme gate for chrome that must never leak into the shared tab template. Modern
            // tabs keep their ShadowBar and normal canvas fills; 98SE replaces those with crisp
            // pixel bevels and pane-focus shading.
            private bool _useRetroTabChrome;
            public bool UseRetroTabChrome { get => _useRetroTabChrome; set { if (_useRetroTabChrome != value) { _useRetroTabChrome = value; Notify(); } } }

            // True only for the ACTIVE tab of the FOCUSED pane, and only while split. The focus ring
            // has to continue around the active tab - the tab and the card are one surface, so a
            // ring that stops at the strip reads as broken.
            private bool _paneFocused;
            public bool PaneFocused { get => _paneFocused; set { if (_paneFocused != value) { _paneFocused = value; Notify(); } } }

            // Active tab of the pane that does NOT have focus. Not simply !PaneFocused: with one
            // pane open there is no focused/unfocused distinction to draw, and the single pane's lip
            // stays bright.
            private bool _paneDimmed;
            public bool PaneDimmed { get => _paneDimmed; set { if (_paneDimmed != value) { _paneDimmed = value; Notify(); } } }

            // In the strip right now, as opposed to behind the chevron. The strip caps the NUMBER of
            // tabs rather than letting them shrink without limit (ApplyTabWindow), and a tab outside
            // the window collapses - UniformGrid ignores a collapsed child when it divides the band,
            // so the ones left still fill it edge to edge. True by default: a tab is in the strip
            // until something works out that it does not fit.
            private bool _isStripVisible = true;
            public bool IsStripVisible { get => _isStripVisible; set { if (_isStripVisible != value) { _isStripVisible = value; Notify(); } } }

            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
            private void Notify([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
                => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
        }

        // ObservableCollection, not List: the strip is an ItemsControl bound straight to this, so an
        // add, a close or a drag-reorder repaints on its own. That binding is the whole point of the
        // port - the strip used to be code-built Borders kept in step by hand.
        private readonly System.Collections.ObjectModel.ObservableCollection<DocumentSession> _sessions = [];
        private DocumentSession? _active;

        // ============================================================
        // Session state capture / apply
        // ============================================================

        // Copy the live working set INTO the session (call before switching away from it).
        private void CaptureSessionState(DocumentSession s)
        {
            s.Doc            = _doc;
            s.NativeDoc      = _nativeDoc;
            s.CurrentFile    = _currentFile;
            s.OriginalFile   = _originalFile;
            s.ZoomLevel      = _zoomLevel;
            s.LastRenderZoom = _lastRenderZoom;
            s.Fit            = _fitMode;
            s.View           = _viewMode;
            s.GridColumns    = _gridColumns;
            s.Tool           = _currentTool;
            s.IsDirty        = _isDirty;
            s.SavedStateIdentity = _savedStateIdentity;
            s.StampSpec = _docStampSpec;
            s.ProtectedSource = _openedFromProtected;
            s.RestrictedByCertificate = _restrictedByCertificate;
            s.RestrictedFormFillable = _restrictedFormFillable;
            s.Protection = _protection;
            s.PublishedFile = _publishedFile;
            s.CompleteDocumentSource = _completeDocumentSource;
            s.SuggestedName = _suggestedName;
            s.LoadedRevision = _loadedRevision;
            // State.CurrentPage, not PageList.SelectedIndex: the sidebar is a window singleton
            // that follows the FOCUSED pane, so an unfocused pane capturing (the close path, the
            // save path's dirty check) was parking the OTHER pane's page number into its session.
            // Identical for the focused pane by the stage-3a sync.
            s.PageIndex      = State.CurrentPage >= 0 ? State.CurrentPage : s.PageIndex;
            s.ScrollH        = PagePreviewPanel?.HorizontalOffset ?? 0;
            s.ScrollV        = PagePreviewPanel?.VerticalOffset ?? 0;

            s.Annotations      = _annotations;
            s.RenderDims       = _renderDims;
            s.PageRotations    = _pageRotations;
            s.FormTextValues   = _formTextValues;
            s.FormChoiceValues = _formChoiceValues;
            s.FormMultiChoiceValues = _formMultiChoiceValues;
            s.FormCheckValues  = _formCheckValues;
            s.FormRadioValues  = _formRadioValues;
            s.RedactionMarks   = _redactMarks;
            s.RedactionSourceFingerprint = _redactionSourceFingerprint;
            s.FormFontSizes    = _formFontSizes;
            s.FormTextStyles   = _formTextStyles;
            s.UndoStack        = _undoStack;
            s.RedoStack        = _redoStack;
            // The search controller is the window's and holds the focused pane's results, so an
            // unfocused pane capturing (the close path, the save path's dirty check) leaves them.
            if (Host!.IsViewerFocused(this))
            {
                s.SearchPageCursor = Search.PageCursor;
                s.AllSearchRects   = Search.AllSearchRects;
                s.SearchResultPages = Search.ResultPages;
                s.SearchUnreadablePages = Search.UnreadablePages;
                s.SearchMatches = Search.Capture();
            }
            // Persist this document's fit/zoom/view/page so reopening it (even after a restart) restores it.
            // Two-pane guard: DocStates is keyed by file path, so the SAME file open in BOTH panes
            // (two independent copies) is two writers on one entry - whichever pane captured last
            // silently overwrote the state the user actually left the file in, and on quit that was
            // just the close path's fixed A-then-B capture order. Only the focused pane writes when
            // the other pane also holds the file. FocusPane captures the outgoing pane BEFORE the
            // swap, so the pane being LEFT still counts as focused here - the rule this yields is
            // "the most recently used pane wins". A pane holding the only copy always writes.
            // A restored lazy tab has a path but no loaded document yet. Theme and locale refreshes
            // can briefly enter its pane before materialization; its placeholder 100% view must not
            // replace the real saved view state that OpenFile is about to restore.
            if (s.HasReadDocument && CanPersistViewportExt
                && (Host == null || Host.IsViewerFocused(this) || !Host.OtherViewerHasFile(this, s.OriginalFile)))
                SaveDocState(s.OriginalFile, s.Fit, s.ZoomLevel, s.View, s.PageIndex,
                    s.ScrollH, s.ScrollV, PersistableTrueZoomExt);
        }

        // ── Per-document view state (persisted across restarts, keyed by file path) ──────────────────
        // So reopening a file restores how you left it (fit mode, zoom, view mode, page) instead of the
        // per-view-mode default. Services/DocStateHistory.cs keeps the list, and keeps nothing while
        // "Don't remember recently opened files" is on.

        private static void SaveDocState(string? path, FitMode fit, double zoom, ViewMode view, int page,
            double scrollH, double scrollV, double? trueZoom = null)
        {
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;   // skip Untitled/imported
            string entry = string.Join("|", path,
                fit.ToString(),
                zoom.ToString(System.Globalization.CultureInfo.InvariantCulture),
                view.ToString(),
                page.ToString(System.Globalization.CultureInfo.InvariantCulture),
                scrollH.ToString(System.Globalization.CultureInfo.InvariantCulture),
                scrollV.ToString(System.Globalization.CultureInfo.InvariantCulture));
            entry = DocumentViewportState.AppendTrueZoom(entry, trueZoom);
            string? kept = DocStateHistory.Remember(App.GetSetting(DocStateHistory.Setting), path, entry,
                noRecentFiles: App.GetSetting(App.NoRecentFilesSetting) == "1");
            if (kept == null) App.RemoveSetting(DocStateHistory.Setting);
            else App.SetSetting(DocStateHistory.Setting, kept);
        }

        private static bool TryGetDocState(string? path, out FitMode fit, out double zoom,
            out ViewMode view, out int page, out double scrollH, out double scrollV, out double? trueZoom)
        {
            fit = FitMode.None; zoom = 1.0; view = ViewMode.Continuous; page = 0;
            scrollH = 0; scrollV = 0; trueZoom = null;
            if (string.IsNullOrEmpty(path)) return false;
            var raw = App.GetSetting(DocStateHistory.Setting);
            if (string.IsNullOrEmpty(raw)) return false;
            foreach (var line in raw!.Split('\n'))
            {
                var p = line.Split('|');
                if (p.Length < 5 || !string.Equals(p[0], path, StringComparison.OrdinalIgnoreCase)) continue;
                _ = Enum.TryParse(p[1], out fit);
                _ = double.TryParse(p[2], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out zoom);
                _ = Enum.TryParse(p[3], out view);
                _ = int.TryParse(p[4], out page);
                if (p.Length >= 7)
                {
                    _ = double.TryParse(p[5], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out scrollH);
                    _ = double.TryParse(p[6], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out scrollV);
                }
                trueZoom = DocumentViewportState.ReadTrueZoom(p, zoom, view.IsContinuous());
                if (!double.IsFinite(zoom) || zoom <= 0) zoom = 1.0;
                return true;
            }
            return false;
        }

        // Point the live working set AT the session's state. Pure field assignment - no UI.
        private void ApplySessionState(DocumentSession s)
        {
            _doc            = s.Doc;
            _nativeDoc      = s.NativeDoc;
            _currentFile    = s.CurrentFile;
            _originalFile   = s.OriginalFile;
            // The immutable engine view belongs to the file we are switching away from. This is the
            // chokepoint for every active-document swap, so it cannot outlive its serialized source.
            CloseEngineDocumentSession();
            _zoomLevel      = s.ZoomLevel;
            _lastRenderZoom = s.LastRenderZoom;
            _fitMode        = s.Fit;
            _viewMode       = s.View;
            _gridColumns    = s.GridColumns;
            _currentTool    = s.Tool;
            _isDirty        = s.IsDirty;
            _savedStateIdentity = s.SavedStateIdentity;
            ApplyStampSession(s);
            _openedFromProtected = s.ProtectedSource;
            _restrictedByCertificate = s.RestrictedByCertificate;
            _restrictedFormFillable = s.RestrictedFormFillable;
            _protection = s.Protection;
            _publishedFile = s.PublishedFile;
            _completeDocumentSource = s.CompleteDocumentSource;
            _suggestedName = s.SuggestedName;
            _loadedRevision = s.LoadedRevision;
            Search.PageCursor = s.SearchPageCursor;

            _annotations      = s.Annotations;
            _renderDims       = s.RenderDims;
            _pageRotations    = s.PageRotations;
            _formTextValues   = s.FormTextValues;
            _formChoiceValues = s.FormChoiceValues;
            _formMultiChoiceValues = s.FormMultiChoiceValues;
            _formCheckValues  = s.FormCheckValues;
            _formRadioValues  = s.FormRadioValues;
            _redactMarks      = s.RedactionMarks;
            _redactionSourceFingerprint = s.RedactionSourceFingerprint;
            _formFontSizes    = s.FormFontSizes;
            _formTextStyles   = s.FormTextStyles;
            _undoStack        = s.UndoStack;
            _redoStack        = s.RedoStack;
            _navBack.Clear();      // jump history is per-view-session: a tab switch starts fresh
            _navForward.Clear();
            Search.AllSearchRects = s.AllSearchRects;
            Search.ResultPages    = s.SearchResultPages;
            Search.UnreadablePages = s.SearchUnreadablePages;
            Search.Restore(s.SearchMatches);
            TouchRenderLru(s);   // this tab is now active: keep its render cache, evict tabs beyond the window
        }

        // ── LRU render-bitmap cache ───────────────────────────────────────────────────────────────────
        // Keeps the rasterized page bitmaps of the most-recent few tabs so switching back skips pdfium and
        // fills instantly. The render paths (single / secondary tiles / continuous) check the active tab's
        // cache before rasterizing and store the frozen bitmap after building it.
        private readonly List<DocumentSession> _renderLru = [];
        private readonly DeferredActionGate _tabViewportRestoreGate = new();
        private const int RenderCacheTabCap = 3;

        // Background-thread safe: a cached frozen bitmap for this render, or null (the caller must rasterize).
        internal static System.Windows.Media.Imaging.BitmapSource? TryGetCachedRender(DocumentSession? s, int page, int bucket, int rot, bool continuous = false,
            KillerPdf.Engine.ColorManagement.PdfDocumentProofViewStamp? proofStamp = null, string? monitorIdentity = null)
            => (s != null && s.RenderCache.TryGetValue((page, bucket, rot, continuous, proofStamp,
                KillerPDF.Services.WorkingCmykProfiles.Generation, monitorIdentity), out var b)) ? b : null;

        private static readonly KillerPdf.Engine.Rendering.PdfRenderedFrame MonitorIdentityProbe =
            new(1, 1, [0f, 0f, 0f, 1f], KillerPdf.Engine.Rendering.PdfFrameColorEncoding.SrgbD65);
        private (KillerPdf.Engine.Rendering.PdfDisplayDiscoverySnapshot Display, string Identity)? _monitorIdentityMemo;

        /// <summary>The identity of the monitor conversion that pixels drawn for <paramref name="display"/> carry, for the
        /// render cache key. Null with no application conversion (the pixels are plain, as before). Under one it is the
        /// monitor profile's content hash and the transform owner, never the display generation, so a display change that
        /// leaves the profile alone keeps the cache and a replaced profile does not. The hash comes from converting one
        /// pixel, which reads the profile once per display observation exactly as the first page conversion would have;
        /// UI thread only. False when the identity cannot be established (the profile will not convert), and the page is
        /// then neither read from nor stored in the cache, as it was for every monitor profile before.</summary>
        internal bool TryMonitorCacheIdentity(KillerPDF.Presentation.PdfSdrDisplayConverter? monitor,
            KillerPdf.Engine.Rendering.PdfDisplayDiscoverySnapshot display, out string? identity)
        {
            identity = null;
            if (monitor is null) return true;
            if (_monitorIdentityMemo is { } memo && ReferenceEquals(memo.Display, display))
            {
                identity = memo.Identity;
                return true;
            }
            KillerPDF.Presentation.PdfSdrDisplayConversion probe;
            try { probe = monitor.Convert(MonitorIdentityProbe); }
            catch (Exception error) when (error is not OutOfMemoryException) { return false; }
            // A probe answered for another observation than the one asked about would name the wrong profile.
            if (probe.Outcome != KillerPDF.Presentation.PdfSdrConversionOutcome.Converted
                || probe.ProfileContentSha256 is not { } sha || probe.DisplayGeneration != display.Generation) return false;
            string known = KillerPdf.Engine.Rendering.PdfMonitorTransformOwner.Application + ":" + sha;
            _monitorIdentityMemo = (display, known);
            identity = known;
            return true;
        }

        // #122: cap the number of cached page bitmaps per tab. The cache used to grow without
        // bound (one bitmap per page ever rendered, several MB each), so scrolling a large
        // image-heavy document in Continuous view pinned gigabytes in one tab.
        private const int RenderCachePageCap = 48;

        // #189: the count cap alone was not enough - an entry's size scales with the page and the
        // base render budget, so 48 cached Letter pages held ~630 MB in one tab. Budget the cache
        // in BYTES too, retaining the current page and evicting distant or obsolete entries.
        // Frozen BitmapSources are safe to measure from any thread.
        private const long RenderCacheByteBudget = 160L << 20;   // ~160 MB per tab

        private static long RenderCacheBytes(DocumentSession s)
        {
            long total = 0;
            foreach (var size in s.RenderCacheSize.Values) total += size;
            return total;
        }

        internal static void CacheRender(DocumentSession? s, int page, int bucket, int rot, System.Windows.Media.Imaging.BitmapSource bmp, bool continuous = false,
            KillerPdf.Engine.ColorManagement.PdfDocumentProofViewStamp? proofStamp = null, string? monitorIdentity = null)
        {
            if (s == null) return;
            if (bmp.CanFreeze && !bmp.IsFrozen) bmp.Freeze();
            // Measured HERE, on the thread that made the bitmap - see RenderCacheSize.
            long workingCmyk = KillerPDF.Services.WorkingCmykProfiles.Generation;
            s.RenderCacheSize[(page, bucket, rot, continuous, proofStamp, workingCmyk, monitorIdentity)] = 4L * bmp.PixelWidth * bmp.PixelHeight;
            s.RenderCache[(page, bucket, rot, continuous, proofStamp, workingCmyk, monitorIdentity)] = bmp;
            // Evict the entries farthest from the page just cached: renders arrive around the
            // viewport, so this keeps a moving window of nearby pages hot and stays safe to run
            // from any thread (no UI state needed).
            while (true)
            {
                int count = s.RenderCache.Count;
                bool overCount = count > RenderCachePageCap;
                bool overBytes = count > 1 && RenderCacheBytes(s) > RenderCacheByteBudget;
                if (!overCount && !overBytes) break;
                var farthest = default((int page, int bucket, int rot, bool continuous, KillerPdf.Engine.ColorManagement.PdfDocumentProofViewStamp? proofStamp, long workingCmyk, string? monitor));
                int bestDist = -1;
                foreach (var key in s.RenderCache.Keys)
                {
                    int d = Math.Abs(key.page - page);
                    if (key.page == page && key != (page, bucket, rot, continuous, proofStamp, workingCmyk, monitorIdentity)) d = 1;
                    if (d > bestDist) { bestDist = d; farthest = key; }
                }
                if (bestDist <= 0) break;   // only current-page entries left; nothing sane to evict
                s.RenderCache.TryRemove(farthest, out _);
                s.RenderCacheSize.TryRemove(farthest, out _);
            }
        }

        // #135: the invert state is baked into cached pixels - drop every cached tab's page
        // bitmaps when it flips so no stale-colored bitmap survives the toggle. The image-rect
        // cache (the carve-out that keeps pictures uninverted) goes with it; it re-fills lazily.
        private void FlushAllRenderCaches()
        {
            // The page list stays, so its thumbnail window keeps running; a caller whose thumbnails changed rebuilds it.
            CancelRenderWork(includeThumbnails: false);
            _primaryRenderSession.Clear();
            _backgroundRenderCache.Clear();
            foreach (var s in _renderLru) { s.RenderCache.Clear(); s.RenderCacheSize.Clear(); }
            // THIS pane's rect cache - the bare call, NOT `Viewer.FlushImageRectCache()`, which
            // hardcodes pane A and leaves pane B's night-mode carve-out cache serving rects from
            // the previous state after an invert toggle.
            FlushImageRectCache();
        }

        // Mark a tab most-recently-used; drop the bitmap caches of tabs that fall outside the LRU window.
        private void TouchRenderLru(DocumentSession? s)
        {
            if (s == null) return;
            _renderLru.Remove(s);
            _renderLru.Add(s);
            bool dropped = false;
            while (_renderLru.Count > RenderCacheTabCap)
            {
                var old = _renderLru[0];
                _renderLru.RemoveAt(0);
                old.RenderCache.Clear();
                old.RenderCacheSize.Clear();
                dropped = true;
            }
            if (dropped) CompactLohSoon();
        }

        // #122: .NET Framework never compacts the Large Object Heap on its own, so even after the
        // page-bitmap caches are dropped the process keeps its peak RAM (the classic "closed the
        // tab, Task Manager still shows gigabytes"). Request a one-shot LOH compaction at idle,
        // deferred so it never janks the close/switch animation itself.
        private void CompactLohSoon()
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, (Action)(() =>
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                    System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
            }));
        }

        // Drop a tab's cached bitmaps after an edit that changes page pixels or page order.
        private static void InvalidateRenderCache(DocumentSession? s)
        {
            if (s is not null) s.RenderRevision++;
            s?.RenderCache.Clear();
            s?.RenderCacheSize.Clear();
        }

        // Make sure there is always at least one session, adopting whatever is currently live.
        private void EnsureInitialSession()
        {
            if (_sessions.Count > 0) return;
            var s = new DocumentSession();
            _sessions.Add(s);
            _active = s;
            // Only adopt the live working set when this pane actually owns it. CaptureSessionState
            // copies _doc, _annotations, _undoStack and the rest BY REFERENCE, so capturing while
            // the shared fields still describe the other pane makes this session an alias of that
            // pane's live document - the same trap ApplyActiveSessionIfAny guards against. An
            // unfocused pane's first session stays genuinely blank instead.
            if (Host == null || Host.IsViewerFocused(this)) CaptureSessionState(s);
        }

        // Commit / cancel any in-progress interaction so it doesn't bleed onto another document.
        private void CancelTransientForSwitch()
        {
            CommitActiveTextBox();
            RemoveTextEditHandles();
            ClearSelection();
            ClearTextSelection();
            CloseSearchBar();
            HideDrawSettings();
            HideTextSettings();
            HideSignaturePopup();
        }

        // Stop every deferred or background renderer owned by this pane before its live document
        // fields are replaced. Each callback already observes its token; canceling them together
        // prevents pixels and thumbnails from the departing document reaching the incoming view.
        // includeThumbnails is false for a change that keeps the document, such as a view mode: the page list is not
        // rebuilt afterwards, so its thumbnail window must keep drawing the rows the list asks for.
        private void CancelRenderWork(bool includeThumbnails = true)
        {
            CancelPrimaryRender();
            CancelVisibleRefinement();
            _viewportRenderQueue.CancelAll();
            _tabViewportRestoreGate.Cancel();
            _rerenderTimer?.Stop();
            CancelAdjacentPrefetch();

            CancelAndRelease(_secondaryRenderCts);
            _secondaryRenderCts = null;
            CancelAndRelease(_continuousRenderCts);
            _continuousRenderCts = null;
            CancelAndRelease(_continuousSharpenCts);
            _continuousSharpenCts = null;

            if (includeThumbnails)
            {
                _thumbCts?.Cancel();
                _thumbCts?.Dispose();
                _thumbCts = null;
            }
        }

        private bool _windowResourcesReleased;

        internal void ReleaseWindowResourcesExt()
        {
            if (_windowResourcesReleased) return;
            _windowResourcesReleased = true;
            CancelRenderWork();
            ReleasePresentationResources();
            CloseEngineDocumentSession();
            foreach (var session in _sessions)
            {
                CancelAndRelease(session.ThumbCts);
                session.ThumbCts = null;
                Services.TabRelease.Release(session.Doc, session.Protection);
                session.NativeDoc?.Close();
                session.NativeDoc = null;
            }
            Services.TabRelease.Release(_doc, _protection);   // the front tab's live state may be newer than its session
            _doc = null;
            _nativeDoc?.Close();
            _nativeDoc = null;
            _active = null;
            _sessions.Clear();
            _annotations.Clear();
            _undoStack.Clear();
            _redoStack.Clear();
            _stamps.Clear();
            _stampHitRects.Clear();
            _docStampSpec = null;
            _stampSession = null;
        }

        private static void CancelAndRelease(System.Threading.CancellationTokenSource? source)
        {
            source?.Cancel();
            source?.Dispose();
        }

        // ============================================================
        // Rendering the active session
        // ============================================================

        // Re-render whatever document the active session holds (or show the empty drop zone).
        // The shared page context menu, attached per pane by MainWindow.BuildContextMenu. The
        // opening hook rebuilds items at the cursor; per-tile overlays populate programmatically
        // (which does not raise ContextMenuOpening), same contract as before.
        internal void AttachContextMenuExt(System.Windows.Controls.ContextMenu menu)
        {
            _annotationCanvas.ContextMenu = menu;
            _annotationCanvas.ContextMenuOpening += (s, e) =>
            {
                // The menu is for the page under the click. In Grid and Two-Page the current page can be another
                // tile, and building for it offered that page's links on this one.
                int page = _annotationCanvas.Tag is int shown ? shown : Math.Max(0, _currentPage);
                if (_viewMode == ViewMode.Grid) _currentPage = page;
                _activeCanvas = _annotationCanvas;
                PopulateContextMenu(System.Windows.Input.Mouse.GetPosition(_annotationCanvas), page);
            };
        }

        // Per-pane cache flush for the per-pane invert toggle: only THIS pane's sessions hold
        // stale pixels, and flushing every pane's cache made the untouched pane visibly
        // re-render on the other pane's toggle (2026-08-15).
        internal void FlushOwnRenderCaches()
        {
            _primaryRenderSession.Clear();
            _backgroundRenderCache.Clear();
            foreach (var s in _sessions) { s.RenderCache.Clear(); s.RenderCacheSize.Clear(); }
            FlushImageRectCache();
        }

        // Invert repaint for an UNFOCUSED pane: PIXELS ONLY. RenderActiveSession here ran
        // BootstrapDocumentView / ShowEmptyState, whose Host chrome mutations (sidebar rebuild
        // with this pane's thumbnails - or ClearSidebarPages and control-disabling when this
        // pane is EMPTY) trashed the focused pane's shared sidebar (2026-08-15). An empty pane
        // has no pixels to repaint and must cause no side effects at all.
        internal void RepaintPixelsExt()
        {
            if (!HasReadDocument) return;
            if (_viewMode.IsContinuous())
            {
                CancelAndRelease(_continuousSharpenCts);
                _continuousSharpenCts = null;
                _continuousSharpPages.Clear();
                foreach (var child in _continuousPanel.Children)
                    if (child is Border b && b.Child is Grid g
                        && g.Children.Count > 0 && g.Children[0] is System.Windows.Controls.Image img)
                        img.Source = null;
                _ = RenderContinuousPages(Math.Max(0, _currentPage));
                StartRerenderTimer();
            }
            else
            {
                RenderPage(_viewMode == ViewMode.Grid ? 0 : Math.Max(0, _currentPage), keepTiles: true);
            }
        }

        private void RenderActiveSession()
        {
            if (_active == null || !_active.HasReadDocument) { ShowEmptyState(); return; }

            DocumentSession session = _active;
            int viewportRestore = _tabViewportRestoreGate.Begin();
            // Snapshot before rebuilding the viewport. The rebuild raises ScrollChanged while the
            // incoming session is already active, so those layout-only events can overwrite its
            // saved offsets with the outgoing tab's position before the deferred restore runs.
            double sh = session.ScrollH, sv = session.ScrollV;
            bool launched = session.LaunchPage is not null;

            FileNameLabel.Text = System.IO.Path.GetFileName(_active.OriginalFile ?? "");
            _annotationCanvas.Children.Clear();
            bool copyHoldsEdits = session.CopyHoldsEdits;
            MarkDirty(_isDirty);   // sync the Save button color to this tab's dirty state
            session.CopyHoldsEdits = copyHoldsEdits;   // showing the tab again is not an edit
            // A Fit Page tab fits the viewport it returns to: opening another tab adds the tab strip,
            // so the zoom it was fitted at no longer shows the whole page.
            BootstrapDocumentView(session.PageIndex, autoFit: false, restoreFitMode: session.Fit == FitMode.Page,
                restoreVerticalOffset: session.View.IsContinuous() ? session.ScrollV : null);
            Host?.ViewerNavigationChanged(this);
            SetTool(_active.Tool); // restore this document's active editing tool (and its tool bar)
            if (launched) return;  // a launch named its own page, so the place the tab was left at stays behind

            // Restore the saved scroll position after the Background zoom pass queued inside
            // BootstrapDocumentView has run (ContextIdle is lower priority than Background).
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)(() =>
            {
                if (!ReferenceEquals(_active, session) || !_tabViewportRestoreGate.IsCurrent(viewportRestore)) return;
                try
                {
                    PagePreviewPanel.ScrollToHorizontalOffset(sh);
                    PagePreviewPanel.ScrollToVerticalOffset(sv);
                }
                catch { }
            }));
        }

        // Visual reset to the no-document drop-zone state. It does not close the document or
        // touch session bookkeeping (callers handle that).
        private void ShowEmptyState()
        {
            CancelRenderWork();
            RestoreTextToolDefaultsForExit();
            ReleaseSelectedDrawLook(refreshBar: false);
            _activeTextBox = null;
            RemoveTextEditHandles();
            Host?.ClearSidebarPages(this);
            PageImage.Source = null;
            _annotationCanvas.Children.Clear();
            FileNameLabel.Text = "";
            DropZone.Visibility = Visibility.Visible;
            PopulateRecentFilesList();
            PagePreviewPanel.Visibility = Visibility.Collapsed;
            CloseSearchBar();
            HideDrawSettings();
            HideTextSettings();
            HideSignaturePopup();
            SetTool(EditTool.Select);
            // A tab shown while its file still loads keeps the tool the file will open with.
            if (_active is { LoadPending: true } loading) _currentTool = loading.Tool;
            if (Host != null)
            {
                Host.CloseFileEnabled = false;
                Host.PageJumpEnabled = false;
            }
            _continuousPanel.Children.Clear();
            _continuousTops.Clear();
            if (Host != null)
            {
                Host.PageJumpText = "";
                Host.PageTotalText = "/ -";
            }
            OutlineTree.Items.Clear();
            SidebarOutlinesTab.IsEnabled = false;
            if (_sidebarShowingOutlines) SwitchSidebarToPagesTab();
            SyncSidebarToDocState(hasDoc: false, startup: false);   // nothing open: collapse the rail, hide page controls
            MarkDirty(false);
            SetStatus(Loc("Str_Ready"));
        }

        // ============================================================
        // Opening / switching / closing tabs
        // ============================================================

        // Prepare a tab to receive a document load: capture the current tab, then either reuse
        // the active tab if it's empty or create a new one, and blank the live working set.
        private DocumentSession BeginTabLoad(out DocumentSession? prev, out bool createdNew)
        {
            EnsureInitialSession();
            CommitActiveTextBox();
            CancelTransientForSwitch();
            CancelRenderWork();
            prev = _active;
            if (_active != null) CaptureSessionState(_active);

            DocumentSession target;
            if (_active != null && !_active.HasReadDocument && _active.DeferredPath == null && !_active.LoadPending)
            {
                target = _active;          // reuse the current empty tab (never a deferred or loading one)
                createdNew = false;
                // Its page list belonged to the document it held before, so the next file starts a list of its own.
                target.ThumbCache = null;
                target.ThumbCacheComplete = false;
                target.PreGridFit = null;
                target.PreGridTrueZoom = null;
            }
            else
            {
                target = new DocumentSession();
                // Inherit the current view mode so a newly opened PDF doesn't snap back to the
                // default (Continuous) when the user prefers Single / Two-Page / Grid.
                if (prev != null) { target.View = prev.View; target.Fit = prev.Fit; }
                _sessions.Add(target);
                createdNew = true;
            }
            target.ProofPreferenceSource = null;
            target.ProofPreferenceNoticeKey = null;
            target.PreviousProofPreferences = null;
            target.PreserveInitialProofOnLoad = false;
            target.LaunchPage = null;
            target.Tool = Shell.MainWindow.ToolPdfsOpenWith;
            SetActiveSession(target);
            ApplySessionState(target);     // blank live fields (target has no document yet)
            target.LoadRollback = new TabLoadRollback(prev, createdNew);
            return target;
        }

        /// <summary>
        /// Runs <paramref name="action"/> with another tab's document as the live working set and
        /// puts the active tab back afterwards, without switching the visible tab or rendering.
        /// Used when the window can no longer draw, to save each unsaved tab aside (#456).
        /// </summary>
        internal void WithSessionLive(DocumentSession session, Action action)
        {
            DocumentSession? active = _active;
            if (active != null) CaptureSessionState(active);
            if (ReferenceEquals(session, active)) { action(); return; }
            ApplySessionState(session);
            try { action(); }
            finally
            {
                CaptureSessionState(session);
                if (active != null) ApplySessionState(active);
            }
        }

        // Roll back a failed / canceled load started by BeginTabLoad.
        private void AbortTabLoad(DocumentSession target, DocumentSession? prev, bool createdNew)
        {
            target.LoadRollback = null;
            target.LoadPending = false;
            if (createdNew) _sessions.Remove(target);
            if (prev == null || !_sessions.Contains(prev))
                prev = _sessions.LastOrDefault(session => !ReferenceEquals(session, target)
                    && (session.HasReadDocument || session.DeferredPath != null));
            if (prev == null)
            {
                prev = !createdNew && _sessions.Contains(target) ? target : new DocumentSession();
                if (!_sessions.Contains(prev)) _sessions.Add(prev);
            }
            SetActiveSession(prev);
            ApplySessionState(prev);
            _asyncOpenPending = _sessions.Any(session => session.LoadPending);
            if (!prev.HasReadDocument && prev.DeferredPath != null) MaterializeDeferred(prev);
            else RenderActiveSession();
            RebuildTabStrip();
        }

        private void AbortPendingTabLoad(DocumentSession target)
        {
            if (!_sessions.Contains(target) || !ReferenceEquals(_active, target)) return;
            target.LoadPending = false;
            if (target.LoadRollback is { } rollback)
                AbortTabLoad(target, rollback.Previous, rollback.CreatedNew);
            else
            {
                ApplySessionState(target);
                _asyncOpenPending = _sessions.Any(session => session.LoadPending);
                RenderActiveSession();
                RebuildTabStrip();
            }
        }

        // Returns an open session for the given file path (case-insensitive full-path match), or null.
        private DocumentSession? FindOpenSession(string path)
        {
            string full;
            try { full = System.IO.Path.GetFullPath(path); } catch { full = path; }
            return _sessions.FirstOrDefault(s =>
                (s.HasReadDocument || s.DeferredPath != null) &&
                !string.IsNullOrEmpty(s.OriginalFile) &&
                string.Equals(SafeFullPath(s.OriginalFile!), full, StringComparison.OrdinalIgnoreCase));
        }

        private static string SafeFullPath(string p)
        {
            try { return System.IO.Path.GetFullPath(p); } catch { return p; }
        }

        // Open a PDF in its own tab (reusing the current tab if it is empty). If the same file is
        // already open in an unedited tab, switch to that tab instead of opening a duplicate.
        // Says whether the tab it opened into is still loading on a background thread.
        // A page, counted from 1, opens the file there in place of where it was left.
        private Services.TabOpen OpenInNewTab(string path,
            KillerPdf.Engine.ColorManagement.PdfDocumentProofSettings? initialProof = null, int? page = null)
        {
            EnsureInitialSession();
            CommitActiveTextBox();
            if (_active != null) CaptureSessionState(_active);   // keep dirty / path current for the check

            var existing = FindOpenSession(path);
            if (existing is { HasReadDocument: true } && Services.FileRevision.IsAnotherVersion(existing.LoadedRevision, path))
            {
                if (!existing.IsDirty || AsksToReload(existing)) return Reload(existing, path, page);
                SwitchToTab(existing);
                return new Services.TabOpen(false, _asyncOpenPending, System.Threading.Tasks.Task.FromResult(true));
            }
            if (existing != null && !existing.IsDirty)
            {
                if (!ReferenceEquals(existing, _active)) existing.LaunchPage = page;
                else if (page is int wanted)
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, (Action)(() =>
                    {
                        if (ReferenceEquals(existing, _active)) NavigateToPageExt(LaunchTarget.PageIndex(wanted, ReadPageCount));
                    }));
                SwitchToTab(existing);
                SetStatus(string.Format(Loc("Str_St_AlreadyOpen"), System.IO.Path.GetFileName(path)));
                return new Services.TabOpen(existing.LoadPending, _asyncOpenPending,
                    existing.OpenCompletion?.Task ?? System.Threading.Tasks.Task.FromResult(existing.HasReadDocument));
            }

            return LoadInNewTab(path, initialProof, page, keptView: null, out _);
        }

        /// <summary>Where somebody was in a document, for the newer version of its file that takes its tab.</summary>
        internal sealed record KeptView(FitMode Fit, double Zoom, double? TrueZoom, ViewMode View, int Page, double ScrollH, double ScrollV);

        // Keeping the changes is what Enter, Esc and closing the question answer.
        private bool AsksToReload(DocumentSession s) => KillerDialog.ShowChoices(Host!.Window,
            string.Format(Loc("Str_ChangedOnDisk"), System.IO.Path.GetFileName(s.OriginalFile)) + "\n\n" + Loc("Str_ReloadDropsChanges"),
            [Loc("Str_Btn_KeepChanges"), Loc("Str_Btn_Reload")]) == 1;

        // The new version opens beside the old one and takes its place once it is up. One that can't be opened, or whose
        // password isn't given, leaves the old one as it was.
        private Services.TabOpen Reload(DocumentSession old, string path, int? page = null)
        {
            // Read before the switch: a tab coming forward is at the top of its first page until it has been laid out.
            bool inFront = ReferenceEquals(old, _active);
            if (inFront) CaptureSessionState(old);
            var view = new KeptView(old.Fit, old.ZoomLevel, inFront ? PersistableTrueZoomExt : null, old.View, old.PageIndex, old.ScrollH, old.ScrollV);
            SwitchToTab(old);
            var opened = LoadInNewTab(path, null, page, view, out DocumentSession target);
            if (opened.TabLoading) _ = TakePlaceWhenLoaded();
            else if (target.HasReadDocument && _sessions.Contains(target)) TakePlaceOf(old, target);
            return opened;

            async System.Threading.Tasks.Task TakePlaceWhenLoaded()
            {
                if (await opened.Completion! && _sessions.Contains(target)) TakePlaceOf(old, target);
            }
        }

        private void TakePlaceOf(DocumentSession old, DocumentSession target)
        {
            if (_sessions.IndexOf(old) is >= 0 and int at)
            {
                _sessions.Move(_sessions.IndexOf(target), at);
                _leaving.Add(old);
                RemoveClosedTab(old, comesBack: false);
            }
            RebuildTabStrip();
            if (ReferenceEquals(_active, target))
                SetStatus(string.Format(Loc("Str_St_Reloaded"), System.IO.Path.GetFileName(target.OriginalFile)));
        }

        private Services.TabOpen LoadInNewTab(string path, KillerPdf.Engine.ColorManagement.PdfDocumentProofSettings? initialProof,
            int? page, KeptView? keptView, out DocumentSession target)
        {
            target = BeginTabLoad(out var prev, out bool createdNew);
            target.LaunchPage = page;
            target.KeptView = keptView;
            if (initialProof is not null)
            {
                target.ProofView.Document.Proof = initialProof;
                target.PreserveInitialProofOnLoad = true;
            }
            var completion = new System.Threading.Tasks.TaskCompletionSource<bool>(
                System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            target.OpenCompletion = completion;
            OpenFile(path);
            var opened = new Services.TabOpen(target.LoadPending, _asyncOpenPending, completion.Task);
            if (!HasReadDocument)
            {
                // A background open (encryption strip / repair) finalizes this tab itself, so the
                // not-yet-loaded _doc isn't a failure - leave the tab in place. Another tab's open
                // still running in this pane is no reason to keep this one.
                if (target.LoadPending) return opened;
                // Open failed, was canceled, or a password prompt was dismissed.
                AbortTabLoad(target, prev, createdNew);
                completion.TrySetResult(false);
                return opened;
            }
            CaptureSessionState(_active!);
            SetTool(_currentTool);   // sync the tool UI to this (new) tab's tool
            RebuildTabStrip();
            completion.TrySetResult(true);
            return opened;
        }

        // Cycle to the next (dir = +1) or previous (dir = -1) open document tab.
        private void CycleTab(int dir)
        {
            var docTabs = _sessions.Where(t => (t.HasReadDocument || t.DeferredPath != null) && !_leaving.Contains(t)).ToList();
            if (docTabs.Count < 2 || _active == null) return;
            int i = docTabs.IndexOf(_active);
            if (i < 0) return;
            int next = (i + dir + docTabs.Count) % docTabs.Count;
            SwitchToTab(docTabs[next]);
        }

        /// <summary>Make <paramref name="s"/> this pane's active session and mark its tab.
        ///
        /// The IsActive flags are what the strip template triggers on, so every write to _active
        /// goes through here - a raw assignment leaves the old tab drawn as the front one.</summary>
        private void SetActiveSession(DocumentSession? s)
        {
            bool changed = !ReferenceEquals(_active, s);
            _active = s;
            // A tab that is opened again while it fades out isn't closing any more. Closing it once more asks once more.
            if (s != null) _leaving.Remove(s);
            foreach (var t in _sessions) t.IsActive = ReferenceEquals(t, s);
            if (changed) ActiveSessionChanged?.Invoke();
        }

        /// <summary>#502: the front tab changed, so the stored session is due a fresh copy.</summary>
        internal event Action? ActiveSessionChanged;

        // Save, Don't Save or Cancel for closing a document with unsaved changes.
        private MessageBoxResult AskToSaveBeforeClose(string message)
            => KillerDialog.AskToSave(Host!.Window, message,
                Loc("Str_Btn_Save"), Loc("Str_Btn_DontSave"), Loc("Str_Btn_CancelDlg"));

        // Saves one of this pane's documents for a close prompt's Save. A save works on the live
        // document of the focused pane, so this pane takes focus and the tab comes forward first.
        // True when the document has no unsaved changes left.
        private bool SaveSessionForClose(DocumentSession s)
        {
            Host?.FocusViewer(this);
            if (!ReferenceEquals(s, _active)) SwitchToTab(s);
            if (!ReferenceEquals(s, _active)) return false;
            bool saved = Host!.SaveActiveDocument();
            CaptureSessionState(s);
            return saved;
        }

        // Switch the active tab to an already-loaded session.
        private void SwitchToTab(DocumentSession target)
        {
            if (target == _active) return;
            // _doc, _annotations and the rest of the "live working set" are window fields shared by
            // BOTH panes (see PdfViewer.Bridge.cs) - they describe whichever pane is ActiveViewer,
            // not this pane specifically. Clicking a tab in a pane that is not (yet) focused must
            // claim that ownership FIRST, or CaptureSessionState/ApplySessionState below read and
            // write the OTHER pane's fields: this pane's tab strip ends up showing the right tab
            // while its canvas gets repainted with whatever the actually-focused pane rendered next.
            // FocusPane no-ops when this pane already owns focus. (#161 - "clicking a tab on one
            // pane is making it show up in the other one again", 2026-08-01.)
            Host?.FocusViewer(this);
            CommitActiveTextBox();
            CancelTransientForSwitch();
            CancelRenderWork();
            if (_active != null) CaptureSessionState(_active);
            SetActiveSession(target);
            ApplySessionState(target);
            // Hide the document content while the new tab renders and restores its scroll position, then fade
            // it in. This masks the rebuild and the "loads at the top then snaps to my place" jump - the user
            // only sees the final, correctly-scrolled view fade in. PageContentGrid is the parent of BOTH the
            // single/grid panel and the continuous panel, so one fade covers every view mode.
            PageContentGrid.BeginAnimation(UIElement.OpacityProperty, null);
            PageContentGrid.Opacity = 0;
            if (!target.HasReadDocument && target.DeferredPath != null)
                MaterializeDeferred(target);
            else
                RenderActiveSession();
            // The switch can move the overflow window (the incoming tab may have been behind the
            // chevron), which changes which tab sits on each edge - and that is the card's corner
            // rounding and the ring's outer verticals, not just the strip.
            RebuildTabStrip();
            FadeInDocContent();
        }

        // Fade the document pane content back in after a switch. Queued at ContextIdle so it runs AFTER the
        // scroll-position restore (also ContextIdle, queued earlier by RenderActiveSession) - the snap to
        // position happens while hidden, so it's never seen. Always lands at full opacity.
        private void FadeInDocContent()
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)(() =>
            {
                var fade = new System.Windows.Media.Animation.DoubleAnimation(
                    0, 1, Anim.Length(140))
                { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
                fade.Completed += (_, _) =>
                {
                    PageContentGrid.BeginAnimation(UIElement.OpacityProperty, null);
                    PageContentGrid.Opacity = 1;
                };
                PageContentGrid.BeginAnimation(UIElement.OpacityProperty, fade);
            }));
        }

        // Load a restored-but-deferred tab's PDF the first time it is viewed (lazy tabs). The session
        // must already be the live working set (ApplySessionState called) before this runs.
        private void MaterializeDeferred(DocumentSession target)
        {
            var path = target.DeferredPath;
            target.DeferredPath = null;
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            {
                RenderActiveSession();        // file vanished since last session - show the empty state
                return;
            }
            _currentTool = Shell.MainWindow.ToolPdfsOpenWith;
            OpenFile(path!);                  // loads into the live fields and renders the view
            if (!HasReadDocument)
            {
                // Its background strip/repair finalizes the tab itself. The pending flag reaches the
                // tab through the active session, so a target that is not active falls back to the pane's.
                if (target.LoadPending || !ReferenceEquals(_active, target) && _asyncOpenPending) return;
                RenderActiveSession(); return;
            }
            CaptureSessionState(target);      // persist the now-loaded document back into the session
            SetTool(_currentTool);            // sync the tool UI to this tab's tool
        }

        // Close a tab. Prompts to save if that tab has unsaved changes, then switches to a
        // neighboring tab (or the empty state when the last tab closes).
        // Closes every open document tab except `keep` (each may prompt to save if dirty, like a manual close).
        private void CloseOtherTabs(DocumentSession keep)
        {
            foreach (var s in _sessions.Where(z => !ReferenceEquals(z, keep) && (z.HasReadDocument || z.DeferredPath != null)).ToList())
                CloseTab(s, fade: false);
        }

        private bool _closingTab;

        // Tabs that are closed for the user and still fade out. Each leaves _sessions when its fade ends.
        private readonly HashSet<DocumentSession> _leaving = [];

        private void CloseTab(DocumentSession? s) => CloseTab(s, fade: true);

        private void CloseTab(DocumentSession? s, bool fade)
        {
            if (s == null || _closingTab || _leaving.Contains(s) || !_sessions.Contains(s)) return;
            _closingTab = true;
            try { CloseTabCore(s, fade); }
            finally { _closingTab = false; }
        }

        // Every question has been answered: fade the tab out, then let it go. It is never the open tab, so nothing can
        // change its document meanwhile.
        private void LetGo(DocumentSession s, bool fade)
        {
            _leaving.Add(s);
            if (fade && TabStrip != null) TabGlide.Close(TabStrip, s, () => RemoveClosedTab(s));
            else RemoveClosedTab(s);
        }

        /// <summary>Ends the fade of every tab that is closing, for a change that needs the list as it will be.</summary>
        private void FinishClosingTabs()
        {
            foreach (var s in _leaving.ToList()) RemoveClosedTab(s);
        }
        internal void FinishClosingTabsExt() => FinishClosingTabs();

        // Runs when the fade is over, so it looks at the tabs again. A tab somebody went back to meanwhile stays.
        private void RemoveClosedTab(DocumentSession s, bool comesBack = true)
        {
            if (!_leaving.Remove(s) || !_sessions.Contains(s) || ReferenceEquals(s, _active)) return;

            CancelAndRelease(s.ThumbCts);
            s.ThumbCts = null;
            Services.TabRelease.Release(s.Doc, s.Protection);   // its key decrypts nothing more
            s.NativeDoc?.Close();
            s.NativeDoc = null;
            _sessions.Remove(s);
            if (comesBack)
            {
                App.ForgetClosedWindowFile(s.OriginalFile);
                Services.ClosedTabs.Remember(s.OriginalFile ?? s.DeferredPath);
            }
            _renderLru.Remove(s);    // don't pin a closed tab's render cache in the LRU list
            s.RenderCache.Clear();
            s.RenderCacheSize.Clear();
            CompactLohSoon();        // #122: give the freed bitmap memory back to the OS
            ReleaseClosedTab(s);
            RebuildTabStrip();
        }

        // The tab that opens when this one closes: the one to its right, or else the one to its left.
        private DocumentSession? NextTo(DocumentSession s)
        {
            int idx = _sessions.IndexOf(s);
            return _sessions.Skip(idx + 1).Concat(_sessions.Take(idx).Reverse()).FirstOrDefault(other => !_leaving.Contains(other));
        }

        private void CloseTabCore(DocumentSession s, bool fade)
        {
            EnsureInitialSession();
            if (!_sessions.Contains(s)) return;

            // An inactive session already owns its saved state. Closing it must not replace
            // the live document or render a deferred tab as the empty state.
            bool saveFirst = false;
            if (!ReferenceEquals(s, _active) && s.AsksBeforeClosing)
            {
                var res = AskToSaveBeforeClose(Loc("Str_Dlg_UnsavedClose"));
                if (res == MessageBoxResult.Cancel) return;
                if (res == MessageBoxResult.Yes)
                {
                    // A save works on the live document, so bring the tab forward and close it
                    // from there, where the active path below saves it first.
                    SwitchToTab(s);
                    if (!ReferenceEquals(s, _active)) return;
                    saveFirst = true;
                }
            }
            if (!ReferenceEquals(s, _active))
            {
                if (_sessions.Contains(s)) LetGo(s, fade);
                return;
            }

            // Same reason as the top of SwitchToTab: claim the shared fields for this pane before
            // touching them below, in case this pane is not (yet) ActiveViewer - e.g. the tab
            // context menu's Close Tab / Close Other Tabs, invoked directly on this pane's own
            // instance. No-ops when already focused.
            Host?.FocusViewer(this);

            // The active session's live edits must be captured before checking its dirty state.
            if (!_sessions.Contains(s)) return;
            CommitActiveTextBox();
            CaptureSessionState(s);

            if (s.AsksBeforeClosing)
            {
                var res = saveFirst ? MessageBoxResult.Yes : AskToSaveBeforeClose(Loc("Str_Dlg_UnsavedClose"));
                if (res == MessageBoxResult.Cancel) { RebuildTabStrip(); return; }
                if (res == MessageBoxResult.Yes && !Host!.SaveActiveDocument()) { RebuildTabStrip(); return; }
            }

            if (!_sessions.Contains(s) || !ReferenceEquals(_active, s)) return;

            CancelRenderWork();
            if (NextTo(s) is { } next)
            {
                // The next document shows at once, and the closed one fades out as a tab in the background.
                CaptureSessionState(s);
                _leaving.Add(s);
                SetActiveSession(next);
                ApplySessionState(next);
                if (!next.HasReadDocument && next.DeferredPath != null) MaterializeDeferred(next);
                else RenderActiveSession();
                RebuildTabStrip();
                LetGo(s, fade);
                return;
            }

            FinishClosingTabs();
            Services.TabRelease.Release(_doc, s.Protection);   // its key decrypts nothing more
            _doc = null;
            _nativeDoc?.Close();
            _nativeDoc = null;
            s.NativeDoc = null;

            _sessions.Remove(s);
            App.ForgetClosedWindowFile(s.OriginalFile);
            Services.ClosedTabs.Remember(s.OriginalFile ?? s.DeferredPath);
            _renderLru.Remove(s);
            s.RenderCache.Clear();
            s.RenderCacheSize.Clear();
            CompactLohSoon();

            App.RemoveSetting("LastFile");   // a manually emptied window won't reopen on launch
            var blank = new DocumentSession();
            _sessions.Add(blank);
            SetActiveSession(blank);
            ApplySessionState(blank);
            ShowEmptyState();
            // After the blank tab is applied, so the live fields no longer name the closed tab's copies.
            ReleaseClosedTab(s);
            RebuildTabStrip();
        }

        private void RecordOwnedTemp(string? path)
        {
            if (_active is { } session && !string.IsNullOrEmpty(path) && App.IsCleanupOwnedPath(path))
                session.OwnedTemps.Add(path);
        }

        // #495: a closed tab's copies go now rather than at exit, unless another tab or pane still
        // names them. The file it was opened from stays, because Reopen Closed Tab may open it again.
        private static void ReleaseClosedTab(DocumentSession s)
            => Shell.MainWindow.ReleaseUnreferencedTemps(TakeReleasableTemps(s));

        // The copies a closing tab may give back. Its OriginalFile and DeferredPath never count, since
        // Reopen Closed Tab and Reopen Closed Window open those names again.
        internal static List<string> TakeReleasableTemps(DocumentSession s)
        {
            var candidates = s.OwnedTemps.Append(s.CurrentFile).Append(s.CompleteDocumentSource?.Path)
                .OfType<string>()
                .Where(path => !string.Equals(path, s.OriginalFile, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(path, s.DeferredPath, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            s.OwnedTemps.Clear();
            return candidates;
        }

        // Ctrl+Shift+Q: close every open document and reset to a single blank tab, with one combined warning
        // if anything is unsaved (rather than a prompt per tab).
        private void CloseAllTabs()
        {
            FinishClosingTabs();
            EnsureInitialSession();
            CommitActiveTextBox();
            if (_active != null) CaptureSessionState(_active);

            var docTabs = _sessions.Where(t => t.HasReadDocument || t.DeferredPath != null).ToList();
            if (docTabs.Count == 0) return;

            if (docTabs.Any(t => t.AsksBeforeClosing))
            {
                var res = AskToSaveBeforeClose(Loc("Str_Dlg_UnsavedCloseAll"));
                if (res == MessageBoxResult.Cancel) { RebuildTabStrip(); return; }
                if (res == MessageBoxResult.Yes)
                {
                    foreach (var dirty in docTabs.Where(t => t.AsksBeforeClosing).ToList())
                    {
                        if (!SaveSessionForClose(dirty)) { RebuildTabStrip(); return; }
                    }
                }
            }

            CancelRenderWork();
            foreach (var s in docTabs)
            {
                App.ForgetClosedWindowFile(s.OriginalFile);
                CancelAndRelease(s.ThumbCts);
                s.ThumbCts = null;
                Services.TabRelease.Release(s.Doc, s.Protection);
                s.NativeDoc?.Close();
                s.NativeDoc = null;
            }
            try { _doc?.Close(); } catch { }
            _doc = null;
            _nativeDoc?.Close();
            _nativeDoc = null;

            _sessions.Clear();
            App.RemoveSetting("LastFile");   // a manually emptied window won't reopen on launch
            var blank2 = new DocumentSession();
            _sessions.Add(blank2);
            SetActiveSession(blank2);
            ApplySessionState(blank2);
            ShowEmptyState();
            foreach (var s in docTabs) ReleaseClosedTab(s);
            RebuildTabStrip();
        }

        // OpenFromExternal / RestoreAndActivate moved BACK to Shell/ExternalOpen.cs on MainWindow.
        // They are window chrome, not pane behavior: RestoreAndActivate drives WindowState,
        // Activate() and Topmost, none of which exist on a UserControl, and App calls both on the
        // window. Only the OpenInNewTab call inside them belongs to a pane, and that now routes
        // through ActiveViewer like every other window -> viewer call.
    }
}
