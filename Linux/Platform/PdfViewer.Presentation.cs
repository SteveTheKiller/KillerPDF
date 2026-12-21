// Linux has no native page window: every page is a bitmap, converted to the monitor's color profile where the desktop set one
// (DisplayProfiles), as Windows converts on a profiled SDR monitor, and plain sRGB elsewhere. This takes the place of
// Controls/Viewer/PdfViewer.Presentation.cs.
using KillerPdf.Engine.ColorManagement;
using KillerPdf.Engine.Rendering;
using KillerPDF.Presentation;

namespace KillerPDF.Controls;

public partial class PdfViewer
{
    internal static readonly bool NativePrimaryViewportEnabled = false;

    private static readonly PdfDisplayDiscoverySnapshot PlainDisplay = new(0, PdfDisplayDiscoveryStatus.Unavailable,
        null, null, "ViewportWindowNotAttached", null);
    private PdfDisplayDiscoverySnapshot? _presentationDisplay = PlainDisplay;
    private PdfSdrDisplayConverter? _sdrDisplayConverter;
    private long _displayGeneration;
    private bool _watchingDisplay;
    private readonly PdfPresentationState? _primaryPresentationState = null;
    /// <summary>A zoom typed or picked in the toolbar: the middle of the view stays where it is.</summary>
    internal void SetPickedZoom(double level) => SetTrueZoomAnchored(level);

    /// <summary>Gives the page area its size before a document's first view is built. Appearing starts the wait for a resize to end, and the
    /// first fit waits with it, so the page would show at 100% first. Nothing is being resized here.</summary>
    internal void SettleForFirstFit()
    {
        (DropZone.Visibility, PagePreviewPanel.Visibility) = (Visibility.Collapsed, Visibility.Visible);
        TopLevel.GetTopLevel(this)?.UpdateLayout();
        _resizeRefitTimer?.Stop();
    }

    /// <summary>In full screen the page area has no card around it: no corners, edge or shadow, on a dark backdrop. Otherwise the tab
    /// strip has just given the card its corners.</summary>
    internal void FillWindow(bool fill)
    {
        PaneShadow.IsVisible = !fill;
        PaneBorder.BorderThickness = new Thickness(fill ? 0 : 1);
        if (fill)
        {
            CardRow.Margin = default;
            PaneBorder.CornerRadius = default;
            PaneBorder.Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26));
        }
        else PaneBorder.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
        ClipToCard(DocPaneContent);
    }

    /// <summary>True when every page in view has its picture. The headless check times pages with it.</summary>
    internal bool ViewIsDrawn
    {
        get
        {
            if (!HasReadDocument || _pendingViewMode is not null) return false;
            if (!_viewMode.IsContinuous() && _viewMode != ViewMode.Grid) return PageImage.Source != null;
            var slots = _viewMode == ViewMode.Grid ? _pageContentPanel.Children : _continuousPanel.Children;
            int seen = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!IsPageOnScreen(i)) continue;
                seen++;
                if (_viewMode == ViewMode.Grid && i == 0 ? PageImage.Source == null
                    : slots[i] is not Border { Child: Grid g } || !g.Children.OfType<Image>().Any(picture => picture.Source != null)) return false;
            }
            return seen > 0;
        }
    }

    /// <summary>The page window this build never makes.</summary>
    private sealed class NoViewport : Avalonia.Controls.Control { internal void HideDetail() { } }
    private readonly NoViewport? _primaryViewport = null;
    private readonly bool _nativeViewportUnavailable = false;

    // Named inside a property or a brush, where the toolkit makes no field for it. The grain itself comes from the theme.
    private TranslateTransform PageBadgeSlide => (TranslateTransform)PageBadge.RenderTransform!;
    private ImageBrush GrainBrush => field ??= new();
    private PdfDocumentProofViewStamp? _primaryProofStamp;
    private long _primaryProofGeneration;

    /// <summary>The monitor the window is on, with the profile the desktop set for it, or plain sRGB where it set none.</summary>
    private PdfDisplayDiscoverySnapshot CapturePrimaryDisplay()
    {
        if (TopLevel.GetTopLevel(this) is not Avalonia.Controls.Window window) return PlainDisplay;
        if (!_watchingDisplay)
        {
            _watchingDisplay = true;
            DisplayProfiles.Changed += ShowOnNewDisplay;
            void Moved(object? sender, Avalonia.Controls.PixelPointEventArgs e) => ShowOnNewDisplay();
            window.PositionChanged += Moved;
            // A closed tab's viewer leaves the window, so it stops listening then, not only when the window closes.
            // Stop takes all four handlers off, its own two included, so a viewer that comes back adds one set, not another.
            void Stop()
            {
                DisplayProfiles.Changed -= ShowOnNewDisplay;
                window.PositionChanged -= Moved;
                window.Closed -= Closed;
                DetachedFromVisualTree -= Detached;
                _watchingDisplay = false;
            }
            void Closed(object? sender, EventArgs e) => Stop();
            void Detached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e) => Stop();
            window.Closed += Closed;
            DetachedFromVisualTree += Detached;
        }
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        var files = DisplayProfiles.Files;
        string? name = screen?.DisplayName;
        // A desktop whose window system names its screens differently from colord (XWayland calls them XWAYLAND0) still
        // gets the profile when it has only one screen and colord one profiled monitor.
        string? file = name is not null && files.TryGetValue(name, out string? named) ? named
            : files.Count == 1 && window.Screens.ScreenCount == 1 ? files.Values.First() : null;
        if (file is null) return _presentationDisplay = PlainDisplay;
        string monitor = name ?? "screen";
        if (_presentationDisplay is { Status: PdfDisplayDiscoveryStatus.Available } shown && shown.MonitorIdentity == monitor
            && shown.TargetAssociation?.Targets[0].StandardProfile?.Name == file)
            return shown;
        var display = new PdfDisplayDiscoverySnapshot(++_displayGeneration, PdfDisplayDiscoveryStatus.Available, monitor, null, null, null)
        {
            TargetAssociation = new PdfDisplayTargetAssociation(PdfDisplayTargetStatus.SingleTarget,
            [
                new PdfDisplayTarget(monitor, monitor)
                {
                    ColorState = new PdfDisplayColorState(PdfDisplayColorMode.ConventionalSdr, null, null, null, null, null, null, null),
                    StandardProfile = new PdfDisplayProfileAssociation(PdfDisplayProfileStatus.Named, null, file, null, null),
                }
            ])
        };
        _sdrDisplayConverter ??= new(ReadProfile);
        _sdrDisplayConverter.UpdateDisplay(display);
        return _presentationDisplay = display;
    }

    // An ICC file from the desktop's color settings. The engine refuses a profile it can't use, and pages stay sRGB.
    private static PdfColorProfile ReadProfile(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException("The monitor profile is over the 32 MiB limit.");
        return PdfColorProfile.Load(File.ReadAllBytes(path));
    }

    /// <summary>Draws the pages again when the window's monitor or its profile changed since they were drawn.</summary>
    private void ShowOnNewDisplay()
    {
        var before = _presentationDisplay;
        if (ReferenceEquals(CapturePrimaryDisplay(), before) || !HasReadDocument) return;
        CancelVisibleRefinement();
        if (_viewMode.IsContinuous())
        {
            CancelAndRelease(_continuousRenderCts);
            _continuousRenderCts = null;
            foreach (var slot in _continuousPanel.Children.OfType<Border>())
                if (slot.Child is Grid grid && grid.Children.Count > 0 && grid.Children[0] is Image image) image.Source = null;
            _continuousSharpPages.Clear();
            _ = RenderContinuousPages(State.CurrentPage);
            StartRerenderTimer();
        }
        else RenderPage(_viewMode == ViewMode.Grid ? 0 : _currentPage);
    }

    /// <summary>The monitor conversion pages take on the viewer's display, or null when they are plain sRGB there.</summary>
    internal PdfSdrDisplayConverter? CaptureThumbnailMonitor() =>
        PdfDisplayPresentationPolicy.Resolve(CapturePrimaryDisplay()).TransformOwner == PdfMonitorTransformOwner.Application
            ? _sdrDisplayConverter : null;
    private void ShowPrimaryCompatibility() { }
    private void ReleasePresentationResources() { }

    private long CapturePrimaryProofGeneration(PdfDocumentProofViewSnapshot? proof)
    {
        if (_primaryProofStamp != proof?.Stamp)
        {
            _primaryProofGeneration = checked(_primaryProofGeneration + 1);
            _primaryProofStamp = proof?.Stamp;
        }
        return _primaryProofGeneration;
    }

    // Only a linear-light display asks for these two, and PlainDisplay never is one.
    private static Task PresentPrimaryFrameAsync(PdfRenderedFrame frame, PdfDisplayDiscoverySnapshot display,
        PdfDisplayPresentationDecision policy, int page, long revision, long renderGeneration, long proofGeneration,
        Func<bool> current, CancellationToken token) => Task.CompletedTask;
    private static Task RefinePrimaryFrameAsync(object request, int page, Image image, BitmapSource source,
        PdfDocumentProofSettings? proof, Func<bool> current, CancellationToken token) => Task.CompletedTask;
}
