// Linux has no native page window: every page is the sRGB bitmap the Windows build falls back to on a display it cannot
// read. This takes the place of Controls/Viewer/PdfViewer.Presentation.cs.
using KillerPdf.Engine.ColorManagement;
using KillerPdf.Engine.Rendering;
using KillerPDF.Presentation;

namespace KillerPDF.Controls;

public partial class PdfViewer
{
    internal static readonly bool NativePrimaryViewportEnabled = false;

    private static readonly PdfDisplayDiscoverySnapshot PlainDisplay = new(0, PdfDisplayDiscoveryStatus.Unavailable,
        null, null, "ViewportWindowNotAttached", null);
    private readonly PdfDisplayDiscoverySnapshot? _presentationDisplay = PlainDisplay;
    private readonly PdfSdrDisplayConverter? _sdrDisplayConverter = null;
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

    private PdfDisplayDiscoverySnapshot CapturePrimaryDisplay() => PlainDisplay;
    internal PdfSdrDisplayConverter? CaptureThumbnailMonitor() => null;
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
