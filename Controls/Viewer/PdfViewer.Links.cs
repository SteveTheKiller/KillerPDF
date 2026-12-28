using System.Diagnostics;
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
using KillerPDF.Features;
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    // Moved from Shell/Links.cs; the namespace and class line are the only changes. Window members
    // spelled bare here resolve through PdfViewer.Bridge.cs.
    public partial class PdfViewer
    {
        // ============================================================
        // PDF Link Annotation Overlays
        // ============================================================

        // LinkInfo lives in Models/LinkTypes.cs, not here - ContextMenu.cs is on the window and also
        // reads the link rects, so the type cannot be nested in whichever class owns them.

        // Per-page link rects for the tiled views (continuous / grid / two-page), keyed by page index.
        // Clicks and the hover cursor are resolved by bounds-testing these in Canvas_MouseLeftButtonDown
        // and Canvas_MouseMove: a per-link overlay swallows the click in the tiled layout but its own
        // handler never fires, so no visual overlay is created - these rects are the source of truth.
        private readonly Dictionary<int, List<LinkInfo>> _continuousLinks = [];

        // What a page's cached links were read for: the bitmap size their rects are measured in, and the document.
        // A redraw at the same size of the same document reuses them; anything else reads the page again. The document
        // is held weakly so a closed document is not kept alive by a page nobody draws again. The key also holds the list
        // it was made for, so a list the continuous layout cleared or refilled elsewhere never matches a stale key.
        private readonly Dictionary<int, LinkCacheKey> _continuousLinkKeys = [];

        /// <summary>The link-rect map, for the window side. ContextMenu.cs bounds-tests it to build
        /// the right-click menu and FileOperations.cs clears it on document change; both live on the
        /// window while Links.cs lives here.</summary>
        internal Dictionary<int, List<LinkInfo>> ContinuousLinks => _continuousLinks;

        /// <summary>Hit-slop around a link rect, shared with ContextMenu.cs so the menu targets the
        /// same links the click and hover paths do.</summary>
        internal const double LinkHitPadShared = LinkHitPad;

        // Small hit-slop (render-dim units) added around a link rect for click / hover / right-click
        // hit-testing so thin one-line link strips are easy to hit without over-reaching neighbors.
        // Applied identically in single-page (grows the overlay in RenderPageLinks) and tiled views
        // (bounds-checks) so both feel the same.
        private const double LinkHitPad = 5;

        // Persisted opt-IN for the click-safety confirmation prompt, surfaced as the
        // "Confirm before opening links" toggle in App Settings (Ctrl+,), under Behavior.
        //
        // Positive sense and default OFF: links keep opening immediately unless you ask for the
        // prompt. ONE key, deliberately - a hardcoded master switch plus an inverted
        // "SkipLinkConfirm" opt-out can disagree with each other. The dialog's "Don't ask again" is
        // the same switch as the checkbox.
        internal const string ConfirmLinksSetting = "ConfirmLinks";

        // Confirms before opening an external link in the browser, unless the user opted out. Returns true
        // to proceed. Internal go-to-page links never call this.
        private bool ConfirmOpenLink(string url)
        {
            if (App.GetSetting(ConfirmLinksSetting) != "1") return true;
            var (result, dontAsk) = KillerDialog.ShowWithCheckbox(
                Host!.Window,
                $"{Loc("Str_LinkConfirmBody")}\n\n{url}",
                Loc("Str_LinkDontAsk"),
                Loc("Str_LinkConfirmTitle"),
                MessageBoxButton.OKCancel);
            if (result != MessageBoxResult.OK) return false;
            // "Don't ask again" IS the toggle, so turn it off rather than setting a second key the
            // About checkbox knows nothing about - that is how the two could drift apart before.
            if (dontAsk)
            {
                App.SetSetting(ConfirmLinksSetting, "0");
                LinkConfirmCheck?.IsChecked = false;
            }
            return true;
        }

        // Which link schemes reach the shell, and the exact launched text, live in Services/ExternalLink.cs.
        private static bool IsAllowedLinkUri(string url) => ExternalLink.IsAllowed(url);

        // Maps a PDF rectangle (points, origin bottom-left, already min/max-normalized) to a canvas-space
        // rectangle (pixels, origin top-left) for a page rendered at bitmapW x bitmapH. Shared by the
        // Engine link geometry and the WPF viewer stay pixel-identical through this mapping.
        private static (double x, double y, double w, double h) PdfRectToCanvas(
            double rx1, double ry1, double rx2, double ry2,
            double pageWidthPt, double pageHeightPt, int bitmapW, int bitmapH)
        {
            double x = rx1 / pageWidthPt * bitmapW;
            double y = (pageHeightPt - ry2) / pageHeightPt * bitmapH;
            double w = (rx2 - rx1) / pageWidthPt * bitmapW;
            double h = (ry2 - ry1) / pageHeightPt * bitmapH;
            return (x, y, w, h);
        }

        /// <summary>Retains a native hyperlink with its captured document owner.</summary>
        private sealed record NativeLinkTarget(NativeWorkingDocument Owner, string Target)
        {
            public override string ToString() => Target;
        }

        private void FollowNativeLinkAtPointer(object? sender, MouseButtonEventArgs e)
        {
            if (_currentTool != EditTool.Select || sender is not Canvas canvas) return;
            if (FollowNativeLinkAt(canvas, e.GetPosition(canvas))) e.Handled = true;
        }

        private bool FollowNativeLinkAt(Canvas canvas, Point position)
        {
            if (_nativeDoc is null) return false;
            int page = canvas.Tag is int index ? index : _currentPage;
            if (!_renderDims.TryGetValue(page, out var dimensions)) return false;
            foreach (var link in GetPageLinks(page, dimensions.w, dimensions.h))
            {
                if (position.X < link.Cx - LinkHitPad || position.X > link.Cx + link.Cw + LinkHitPad
                    || position.Y < link.Cy - LinkHitPad || position.Y > link.Cy + link.Ch + LinkHitPad) continue;
                FollowLinkTarget(link.Tag);
                return true;
            }
            return false;
        }

        /// <summary>
        /// The link at a place on a page, for a click. We do an explicit bounds check rather than relying on WPF
        /// hit-testing through nested transparent canvases, which is unreliable. A mark over a link takes the click, so
        /// marks stay selectable (orphan-scan PDFs embed a page-spanning site link that otherwise eats every click).
        /// </summary>
        private bool TryLinkAt(int page, Point at, out object? target)
        {
            target = null;
            if (_annotations.TryGetValue(page, out var marks) && marks.Any(mark => HitTestAnnotation(mark, at, out _))) return false;
            foreach (var overlay in _linkOverlays)
            {
                double left = Canvas.GetLeft(overlay), top = Canvas.GetTop(overlay);
                if (at.X < left || at.X > left + overlay.Width || at.Y < top || at.Y > top + overlay.Height) continue;
                target = overlay.Tag is LinkAnnotInfo info ? info.Target : overlay.Tag;
                return true;
            }
            // Tiled views (continuous / grid / two-page) have no overlay: a per-link overlay swallows the click there but its
            // own handler never fires, so the page's stored rects are the source of truth.
            if (_viewMode == ViewMode.Single || !_continuousLinks.TryGetValue(page, out var links)) return false;
            const double pad = LinkHitPad;   // shared with hover + the single-page overlay so all views match
            foreach (var link in links)
                if (at.X >= link.Cx - pad && at.X <= link.Cx + link.Cw + pad && at.Y >= link.Cy - pad && at.Y <= link.Cy + link.Ch + pad)
                {
                    target = link.Tag;
                    return true;
                }
            return false;
        }

        /// <summary>Follows an owner-bound native target, PDF page, or scheme-checked external URI.</summary>
        private void FollowLinkTarget(object? target)
        {
            if (target is NativeLinkTarget native)
            {
                if (!ReferenceEquals(native.Owner, _nativeDoc)) return;
                if (IsAllowedLinkUri(native.Target))
                {
                    FollowLinkTarget(native.Target);
                    return;
                }
                // In a book still being paginated, a link into a later chapter waits for that chapter's page numbers.
                GoToNativeTargetExt(native.Owner, native.Target, _currentPage, destination =>
                {
                    RecordNavJump();
                    _currentPage = destination.PageIndex;
                    _ = RevealNativeNavigationExt(native.Owner, destination);
                });
                return;
            }

            if (target is int pageIndex)
            {
                if (_doc != null && pageIndex >= 0 && pageIndex < _doc.PageCount)
                {
                    RecordNavJump();   // Alt+Left retraces the link hop
                    _currentPage = pageIndex;
                }
                return;
            }

            if (target is not string raw || string.IsNullOrWhiteSpace(raw)) return;

            // Scheme-less but domain-shaped targets (e.g. "www.example.com") become https:// here.
            // The shell gets the parsed AbsoluteUri, the same text that passed the scheme check.
            if (ExternalLink.LaunchTarget(raw) is not { } url)
            {
                SetStatus($"{Loc("Str_LinkBlocked")} {raw}");
                return;
            }

            if (!ConfirmOpenLink(url)) return;

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Open link failed: {ex}");
                SetStatus(Loc("Str_LinkOpenFailed"));
            }
        }

        // A link's right-click card, the same in the single-page overlay and the tiled views: one row of three tiles,
        // Open Link (through the safe FollowLinkTarget path), Copy Link Address or Copy Email Address, and Remove Link
        // from PDF. A tile that can't apply (no address on a page link, no annotation index) stays in place, dimmed.
        // None of them shows a shortcut: Ctrl+C and Delete act on the text or annotation selection, never on a link.
        internal ViewerObjectCard LinkCard(object target, int annotIndex, int pageIndex)
        {
            var open = new ViewerCardTile(GlyphText(0xE8A7), Loc("Str_Ctx_OpenLink"), null, () => FollowLinkTarget(target), true);
            ViewerCardTile copy = target is string uri && uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                ? new(GlyphText(0xE8C8), Loc("Str_Ctx_CopyEmail"), null, () => TrySetClipboard(uri["mailto:".Length..]), true)
                : new(GlyphText(0xE8C8), Loc("Str_Ctx_CopyLink"), null, () => { if (target is string address) TrySetClipboard(address); }, target is string)
                    { Drawing = KillerFamily.Controls.IconDrawing.CopyLink };
            var remove = new ViewerCardTile(GlyphText(0xE74D), Loc("Str_Ctx_RemoveLink"), null,
                () => RemoveLinkAnnotation(pageIndex, annotIndex), annotIndex >= 0);
            return new ViewerObjectCard(pageIndex, "", "", [[open, copy, remove]]) { TilesOnly = true };
        }

        // Clipboard COM calls throw when another app is holding the clipboard open; swallow so a copy
        // never crashes the app (the worst case is the copy silently not happening).
        private static void TrySetClipboard(string text)
        {
            try { Clipboard.SetText(text); } catch { }
        }

        // Status-bar hover feedback: shows the hovered link's target, restoring the prior status on exit.
        private string? _preHoverStatus;
        private void ShowLinkHoverStatus(string? target)
        {
            if (target != null)
            {
                _preHoverStatus ??= StatusText.Text;
                StatusText.Text = target;
            }
            else if (_preHoverStatus != null)
            {
                StatusText.Text = _preHoverStatus;
                _preHoverStatus = null;
            }
        }

        /// <summary>
        /// Carries the link target (page index or URI string) plus the annotation's location in
        /// the PDF so the overlay can be used to remove the native annotation on demand.
        /// </summary>
        private sealed class LinkAnnotInfo(object target, int pageIndex, int annotIndex)
        {
            public object   Target     { get; } = target;      // int pageIndex or string URI
            public int      PageIndex  { get; } = pageIndex;   // 0-based page in _doc
            public int      AnnotIndex { get; } = annotIndex;  // index inside page /Annots array
        }

        /// <summary>
        /// Parses all link annotations from a PDF page and converts them to canvas-space
        /// rectangles. Works for both primary and secondary page renders.
        /// </summary>
        private List<LinkInfo> GetPageLinks(int pageIndex, int bitmapW, int bitmapH) =>
            GetPageLinks(pageIndex, bitmapW, bitmapH, out _);

        /// <param name="unresolved">True when some link's label could not name its page because the target's chapter
        /// is not paginated yet.</param>
        private List<LinkInfo> GetPageLinks(int pageIndex, int bitmapW, int bitmapH, out bool unresolved)
        {
            unresolved = false;
            var links = new List<LinkInfo>();
            if (_currentFile is null) return links;
            try
            {
                if (_nativeDoc is { } owner)
                {
                    if (owner.Format != KillerPdf.Engine.Documents.PdfDocumentFormat.Epub) return links;
                    var geometry = owner.GetNativePageGeometry(pageIndex);
                    foreach (var link in owner.ReadLinkRegions(pageIndex))
                    {
                        var bounds = link.Bounds;
                        var (x, y, w, h) = PdfRectToCanvas(
                            bounds.Left, bounds.Bottom, bounds.Right, bounds.Top,
                            geometry.Width * 72 / geometry.DpiX,
                            geometry.Height * 72 / geometry.DpiY, bitmapW, bitmapH);
                        if (w < 1 || h < 1) continue;
                        string tip = Loc("Str_Ctx_OpenLink");
                        try
                        {
                            var destination = owner.ResolveNavigationTarget(link.Target, pageIndex);
                            tip = string.Format(Loc("Str_Link_GoToPage"), destination.PageIndex + 1);
                        }
                        // InvalidOperationException: the target's chapter is not paginated yet, so its page is unknown.
                        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException
                            or InvalidOperationException)
                        {
                            if (error is InvalidOperationException) unresolved = true;
                            System.Diagnostics.Debug.WriteLine($"Native link label: {error.Message}");
                        }
                        links.Add(new LinkInfo(x, y, w, h,
                            new NativeLinkTarget(owner, link.Target), tip, -1));
                    }
                    return links;
                }
                PdfEngineDocumentSession session = EnsureEngineDocumentSession();
                if (pageIndex < 0 || pageIndex >= session.Pages.Count) return links;
                var page = session.Pages[pageIndex];
                double pageWidthPt  = page.Width;
                double pageHeightPt = page.Height;
                if (pageWidthPt  <= 0) pageWidthPt  = 595.28;
                if (pageHeightPt <= 0) pageHeightPt = 841.89;
                foreach (KillerPdf.Engine.Documents.PdfLinkInfo link in
                    session.LinkReader.ReadPage(pageIndex))
                {
                    var (cx, cy, cw, ch) = PdfRectToCanvas(
                        link.Left, link.Bottom, link.Right, link.Top,
                        pageWidthPt, pageHeightPt, bitmapW, bitmapH);
                    if (cw < 1 || ch < 1) continue;
                    int? targetPage = link.DestinationPageIndex;
                    string? uri = link.Uri;
                    if (targetPage is null && uri is null) continue;
                    object tag = targetPage.HasValue ? (object)targetPage.Value : uri!;
                    string tip = targetPage.HasValue
                        ? string.Format(Loc("Str_Link_GoToPage"), targetPage.Value + 1)
                        : uri!;
                    links.Add(new LinkInfo(cx, cy, cw, ch, tag, tip, link.AnnotationIndex));
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"GetPageLinks (engine): {ex}"); }
            return links;
        }

        private PdfEngineDocumentSession? _engineDocumentSession;
        private readonly PdfPrimaryRenderSession _primaryRenderSession = new();
        private readonly PdfBackgroundRenderCache _backgroundRenderCache = new();

        private PdfEngineDocumentSession EnsureEngineDocumentSession()
        {
            if (_currentFile is null) throw new InvalidOperationException("No PDF is open.");
            if (_engineDocumentSession is not null && _engineDocumentSession.Path == _currentFile)
                return _engineDocumentSession;
            return _engineDocumentSession = PdfEngineDocumentSession.Open(_currentFile, _protection);
        }

        private void CloseEngineDocumentSession()
        {
            HideCommentTip();   // the document it spoke for is closing or being replaced
            _engineDocumentSession = null;
            ReleasePlacementCache();   // the closed document's strict parse must not stay reachable from here
            _primaryRenderSession.Clear();
            _backgroundRenderCache.Clear();
        }

        /// <summary>
        /// Renders link overlays for the primary page onto the annotation canvas.
        /// Uses a manual bounds-check in Canvas_MouseLeftButtonDown for hit detection
        /// (transparent Canvas children are unreliable for WPF hit-testing alone).
        /// </summary>
        internal void RenderPageLinks(int pageIndex, int bitmapW, int bitmapH)
        {
            if (!HasReadDocument || _currentFile is null) return;

            var links = GetPageLinks(pageIndex, bitmapW, bitmapH);
            foreach (var lnk in links)
            {
                var info = new LinkAnnotInfo(lnk.Tag, pageIndex, lnk.AnnotIndex);
                // Grow the overlay by LinkHitPad on every side so the hand cursor, right-click menu, and the
                // click bounds-check all share the padded hit area the tiled views use - thin one-line link
                // strips are easy to hit in single-page view too.
                object? target = lnk.Tag;
                var overlay = new LinkOverlay(() => FollowLinkTarget(target))
                {
                    Width            = lnk.Cw + LinkHitPad * 2,
                    Height           = lnk.Ch + LinkHitPad * 2,
                    Background       = Brushes.Transparent,
                    Cursor           = (_isPanning || _spaceHeld)
                        ? (_isPanning ? DragCursors.Closed : DragCursors.Open)
                        : Cursors.Hand,
                    ToolTip          = lnk.Tip,
                    Tag              = info,
                    IsHitTestVisible = true,
                };
                Canvas.SetLeft(overlay, lnk.Cx - LinkHitPad);
                Canvas.SetTop(overlay, lnk.Cy - LinkHitPad);

                // Right-click: the link card the tiled views show too. Handling the opening here keeps the page
                // menu on the canvas below from opening as well.
                int annotIndex = lnk.AnnotIndex;
                overlay.ContextMenuOpening += (_, e) =>
                {
                    e.Handled = true;
                    if (Host is { } host) host.ShowObjectCard(this, LinkCard(target!, annotIndex, pageIndex), overlay);
                };

                _annotationCanvas.Children.Add(overlay);
                _linkOverlays.Add(overlay);
            }

            if (links.Count > 0)
                SetStatus(string.Format(Loc("Str_PageOfLinks"), pageIndex + 1, ReadPageTotal, links.Count));
        }

        /// <summary>
        /// Removes a native PDF link annotation from the page /Annots array and persists the change.
        /// Called from the Remove Link from PDF tile on a link's right-click card.
        /// </summary>
        private void RemoveLinkAnnotation(int pageIndex, int annotIndex)
        {
            if (_doc is null || annotIndex < 0) return;
            // A restricted PDF asks for the owner password; the user removes the link again after.
            if (IsOwnerRestricted) { Host?.UnlockOwnerRestrictions(); return; }
            PdfEngineDocumentSession session = EnsureEngineDocumentSession();
            if (pageIndex < 0 || pageIndex >= session.PageCount) return;
            try
            {
                MarkDirty();
                SaveTempAndReload(keepAnnotations: true, finalizeSavedFile: path =>
                    PdfEngineIntegration.RemoveAnnotation(path, pageIndex, annotIndex));
                // Refresh the current page view so the overlay disappears.
                int sel = _currentPage;
                _currentPage = -1;
                _currentPage = sel;
                SetStatus(Loc("Str_LinkRemoved"));
            }
            catch (Exception ex)
            {
                KillerDialog.Show(Host!.Window, $"{Loc("Str_LinkRemoveFailed")}\n{ex.Message}", "KillerPDF",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Save and Save As normalize native link appearances through PdfEngineIntegration.

        /// <summary>
        /// Records a page's link rectangles for the tiled views (continuous, grid, two-page). No
        /// clickable overlay is created: in the tiled layout a per-link overlay swallows the click
        /// but its own handler never fires, so clicks and the hover cursor are resolved by bounds-
        /// testing these rects in Canvas_MouseLeftButtonDown and Canvas_MouseMove instead.
        /// </summary>
        internal void AddSecondaryPageLinks(int pageIndex, int bitmapW, int bitmapH)
        {
            object? owner = (object?)_nativeDoc ?? _doc;
            // A book label read before pagination reached its target says "Open link"; the list is read again once
            // pagination has moved on, so the label can name the page.
            int pagination = _nativeDoc?.PaginationProgress.Paginated ?? 0;
            if (!(_continuousLinks.TryGetValue(pageIndex, out var links)
                && _continuousLinkKeys.TryGetValue(pageIndex, out var key)
                && key.Matches(links, bitmapW, bitmapH, owner, pagination)))
            {
                links = GetPageLinks(pageIndex, bitmapW, bitmapH, out bool unresolved);
                _continuousLinks[pageIndex] = links;
                _continuousLinkKeys[pageIndex] = LinkCacheKey.For(bitmapW, bitmapH, owner, links,
                    unresolved ? pagination : null);
            }

            // Keyboard and screen-reader access (BF-U001). These overlays ignore the mouse, so
            // clicks keep resolving through the bounds-test above, but Tab reaches each link,
            // Enter follows it, and UI Automation sees a named Hyperlink.
            // Only a page's own live tile; the primary page already gets clickable overlays.
            if (VisibleCanvasForPage(pageIndex) is not { } canvas || ReferenceEquals(canvas, _annotationCanvas)) return;
            for (int i = canvas.Children.Count - 1; i >= 0; i--)
                if (canvas.Children[i] is LinkOverlay { IsHitTestVisible: false }) canvas.Children.RemoveAt(i);
            foreach (var lnk in links)
            {
                object? target = lnk.Tag;
                var overlay = new LinkOverlay(() => FollowLinkTarget(target))
                {
                    Width            = lnk.Cw,
                    Height           = lnk.Ch,
                    Background       = Brushes.Transparent,
                    ToolTip          = lnk.Tip,
                    Tag              = new LinkAnnotInfo(lnk.Tag, pageIndex, lnk.AnnotIndex),
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(overlay, lnk.Cx);
                Canvas.SetTop(overlay, lnk.Cy);
                canvas.Children.Add(overlay);
            }
        }

    }
}
