using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    public partial class MainWindow
    {
        // The document's current stamp configuration (one spec drives page numbers and/or a watermark).
        // Reopening the Stamp tool edits this; Apply rebuilds _stamps from it. Stamps live on their own
        // layer, painted BELOW annotations in RenderAllAnnotations.
        private StampSpec? _docStampSpec { get => ActiveViewer.StampSpecRef; set => ActiveViewer.StampSpecRef = value; }
        private Dictionary<int, List<StampInstance>> _stamps => ActiveViewer.StampInstancesRef;
        // Per-page rendered stamp bounds (render-dim/canvas space) so a double-click can hit-test a stamp and
        // reopen the editor. Repopulated every RenderStamps; the stamp visuals themselves stay non-hit-testable.
        private Dictionary<int, List<Rect>> _stampHitRects => ActiveViewer.StampHitRectsRef;

        private void ToolStamp_Click(object? sender, RoutedEventArgs e)
        {
            if (_doc is null) { SetStatus(Loc("Str_Tf_NoRender")); return; }
            OpenStampTool();
        }

        // Opens the Stamp window seeded with the current spec (so it edits the existing stamps).
        // page: the page a menu named; the preview opens on it.
        private void OpenStampTool(int? page = null)
        {
            if (_doc is null) return;
            int pageIdx = page ?? (PageList.SelectedIndex < 0 ? 0 : PageList.SelectedIndex);
            if (!TryBurnStampPreview(pageIdx, this, out string? burned)) return;
            PdfEngineDocumentSession session = EnsureEngineDocumentSession();
            var (pwpt, phpt) = session.VisualPageSize(pageIdx, _pageRotations);
            var (src, markup) = RenderStampPreviewLayers(pageIdx, burned);
            if (src is null) { SetStatus(Loc("Str_Tf_NoRender")); return; }

            StampWindow? win = null;
            win = new StampWindow(this, src, markup, pwpt, phpt, session.PageCount, pageIdx, _docStampSpec,
                idx =>   // page-render callback for the preview stepper
                {
                    var (w, h) = EnsureEngineDocumentSession().VisualPageSize(idx, _pageRotations);
                    // A refused burn has been reported; no bitmap keeps the preview on the page it shows.
                    if (!TryBurnStampPreview(idx, win ?? (Window)this, out string? stepBurned)) return (null, null, w, h);
                    var (stepSrc, stepMarkup) = RenderStampPreviewLayers(idx, stepBurned);
                    return (stepSrc, stepMarkup, w, h);
                });
            win.ShowDialog();
            if (win.Applied) ApplyStampSpec(win.Result);
        }

        // The preview burns the page's annotations into a temporary copy. A temp folder that refuses the copy
        // is reported over the window that asked, instead of escaping the toolbar click or the stepper.
        private bool TryBurnStampPreview(int pageIdx, Window owner, out string? burned)
        {
            try
            {
                burned = BurnPageAnnotationsToTemp(pageIdx).Path;
                return true;
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                burned = null;
                KillerDialog.Show(owner, string.Format(Loc("Str_Stamp_Failed"), ex.Message), "KillerPDF",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        // The preview's bottom and top layers: the page with only its highlighter marks, and the rest of the
        // markup (the file's own annotations and form fields, and the session's markup) alone, so the stamps sit
        // between them as Apply puts them (#478). _currentFile is the working copy without session markup; the
        // burn above has just saved it when the page has session markup. A page without markup, or layers that
        // cannot be written (a protected file, a damaged page tree), keep the single page bitmap as before.
        private (System.Windows.Media.Imaging.BitmapSource? Page, System.Windows.Media.Imaging.BitmapSource? Markup)
            RenderStampPreviewLayers(int pageIdx, string? burned)
        {
            if (_currentFile is null) return (RenderPageBitmap(pageIdx, 1100, burned), null);
            string pageLayer = App.MakeTempFile("xfstamppage");
            string markupLayer = App.MakeTempFile("xfstampmarks");
            // The layer files hold page content, so they go as soon as both bitmaps are drawn.
            try
            {
                System.Windows.Media.Imaging.BitmapSource markup;
                try
                {
                    if (!StampPreviewMarkup.WriteLayers(_currentFile, pageLayer, markupLayer, pageIdx, _annotations,
                            _renderDims, _pageRotations))
                        return (RenderPageBitmap(pageIdx, 1100, burned), null);
                    markup = StampPreviewMarkup.RenderLayer(markupLayer, pageIdx, 1100,
                        _pageRotations.TryGetValue(pageIdx, out int rotation) ? rotation : 0);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    return (RenderPageBitmap(pageIdx, 1100, burned), null);
                }
                return (RenderPageBitmap(pageIdx, 1100, pageLayer), markup);
            }
            finally
            {
                DeleteLayerFile(pageLayer);
                DeleteLayerFile(markupLayer);
            }

            static void DeleteLayerFile(string path)
            {
                try { System.IO.File.Delete(path); }
                catch (System.IO.IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private void ApplyStampSpec(StampSpec spec)
        {
            // Remove content in area (#541) runs first and only on this Apply: the area's settings stay for
            // next time, its switch does not, so changing a stamp later never clears the pages again.
            bool clearing = spec.ClrEnabled;
            spec.ClrEnabled = false;
            int cleared = 0;
            // A cancelled or failed clear leaves the stamps as they were, and the status bar says why.
            if (clearing && !ActiveViewer.ClearStampArea(spec, out cleared)) return;
            // A cleared file pushed its own undo entry, which brings the earlier stamps back with the content.
            if (cleared == 0)
                ActiveViewer.PushUndoExt(new UndoEntry(UndoKind.StampSpecification, StampSnapshot: _docStampSpec?.Clone()));
            _docStampSpec = (spec.NumbersEnabled || spec.WmEnabled) ? spec : null;
            UpdateStampIndicator();
            RebuildStamps();
            RerenderAllVisiblePages();
            MarkDirty();
            int pages = 0;
            foreach (var kv in _stamps) if (kv.Value.Count > 0) pages++;
            string status = string.Format(Services.Counted.Loc("Str_Stamp_Applied", pages), pages);
            if (cleared > 0)
                status = _docStampSpec is null ? string.Format(Services.Counted.Loc("Str_Stamp_Cleared", cleared), cleared)
                    : string.Format(Services.Counted.Loc("Str_Stamp_Cleared", cleared), cleared) + ". " + status;
            SetStatus(status);
        }

        // Regenerates the per-page stamp instances from the active spec.
        private void RebuildStamps() => ActiveViewer.RebuildStampInstancesExt();

        // Keeps the Stamp toolbar button showing a persistent "hovered" (gray) background while the document
        // has active stamps, as a subtle indicator. Cleared when there are no stamps.
        private void UpdateStampIndicator()
        {
            if (ToolStampBtn is null) return;
            if (_doc is not null && _docStampSpec is not null)
                ToolStampBtn.SetResourceReference(Control.BackgroundProperty, "RowHoverBrush");
            else
                ToolStampBtn.ClearValue(Control.BackgroundProperty);
        }

        private void RerenderAllVisiblePages()
        {
            if (_doc is null) return;
            // Re-render every currently-mapped page (the primary tile plus all multi-page tiles), so stamps
            // show on every visible page in Grid / Two-Page / Continuous, not just the selected one.
            foreach (int p in new List<int>(_pages.Keys)) RenderAllAnnotations(p);
        }

        // Painted by RenderAllAnnotations onto the page's annotation canvas, BEFORE the annotations, so
        // stamps sit visually beneath them. Coordinates are the same 2048-based render-dim space the page
        // numbers used originally, so placement matches the rest of the annotation layer.
        private void RenderStamps(int pageIndex)
        {
            ActiveViewer.EnsureStampInstancesExt();
            _stampHitRects[pageIndex] = [];   // reset; repopulated below as stamps render
            if (_docStampSpec is null || _doc is null) return;
            if (!_stamps.TryGetValue(pageIndex, out var list) || list.Count == 0) return;

            var (rdW, rdH, _, phpt) = StampRenderDims(pageIndex);
            if (rdW <= 0 || rdH <= 0) return;
            double mx = rdW * 0.05, my = rdH * 0.04;
            var spec = _docStampSpec;

            // First page that carries a number, so numbering starts at StartNumber there.
            int firstNumPage = -1;
            if (spec.NumbersEnabled)
                foreach (int p in PdfBurn.StampPageRange(spec.NumRange,
                    EnsureEngineDocumentSession().PageCount)) { firstNumPage = p; break; }

            foreach (var st in list)
            {
                if (st.Kind == StampKind.Watermark) RenderWatermark(spec, pageIndex, rdW, rdH, phpt, mx, my);
                else RenderPageNumber(spec, pageIndex, firstNumPage, rdW, rdH, phpt, mx, my);
            }
        }

        private void RenderPageNumber(StampSpec spec, int pageIndex, int firstNumPage, double rdW, double rdH, double phpt, double mx, double my)
        {
            double fontCanvas = spec.NumFontPt * rdH / Math.Max(1, phpt);
            int number = spec.StartNumber + Math.Max(0, pageIndex - Math.Max(0, firstNumPage));
            string text = (string.IsNullOrEmpty(spec.Format) ? "{n}" : spec.Format)
                .Replace("{n}", number.ToString())
                .Replace("{N}", EnsureEngineDocumentSession().PageCount.ToString());
            if (text.Length == 0) return;

            var tb = new TextBlock { Text = text, FontFamily = UiKit.UiFont, FontSize = Math.Max(1, fontCanvas), Foreground = new SolidColorBrush(spec.NumColor), IsHitTestVisible = false };
            var sz = MeasureEl(tb);
            int posH = spec.NumPosH;
            double x, y;
            if (posH < 0)   // custom position (center as a fraction of the page)
            {
                double cx = spec.NumCustomX;
                if (spec.NumMirror && (pageIndex % 2 == 1)) cx = 1 - cx;   // mirror flips the x-fraction
                x = cx * rdW - sz.Width / 2;
                y = spec.NumCustomY * rdH - sz.Height / 2;
            }
            else
            {
                // Mirror: on alternating pages flip left<->right so the number sits on the outer edge of a spread.
                if (spec.NumMirror && posH != 1 && (pageIndex % 2 == 1)) posH = 2 - posH;
                x = posH == 0 ? mx : posH == 2 ? rdW - sz.Width - mx : (rdW - sz.Width) / 2;
                y = spec.NumPosV == 0 ? my : spec.NumPosV == 1 ? (rdH - sz.Height) / 2 : rdH - sz.Height - my;
            }
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            _activeCanvas.Children.Add(tb);
            if (_stampHitRects.TryGetValue(pageIndex, out var rects)) rects.Add(new Rect(x, y, sz.Width, sz.Height));
        }

        private void RenderWatermark(StampSpec spec, int pageIndex, double rdW, double rdH, double phpt, double mx, double my)
        {
            FrameworkElement el;
            double w, h;
            if (spec.WmIsImage && !string.IsNullOrEmpty(spec.WmImagePath) && System.IO.File.Exists(spec.WmImagePath))
            {
                BitmapImage? bmp = LoadImageFile(spec.WmImagePath!);
                if (bmp is null) return;
                double perPoint = rdH / Math.Max(1, phpt);
                (w, h) = WatermarkImageSize.Points(bmp.PixelWidth, bmp.PixelHeight, bmp.DpiX, bmp.DpiY,
                    rdW / perPoint, spec.WmScale);
                w *= perPoint;
                h *= perPoint;
                el = new Image { Source = bmp, Width = w, Height = h, Opacity = spec.WmOpacity, Stretch = Stretch.Fill, IsHitTestVisible = false };
            }
            else
            {
                if (string.IsNullOrEmpty(spec.WmText)) return;
                double fontCanvas = spec.WmFontPt * rdH / Math.Max(1, phpt);
                var tb = new TextBlock { Text = spec.WmText, FontFamily = new FontFamily(string.IsNullOrWhiteSpace(spec.WmFont) ? "Segoe UI" : spec.WmFont), FontWeight = FontWeights.Bold, FontSize = Math.Max(1, fontCanvas), Foreground = new SolidColorBrush(spec.WmColor), Opacity = spec.WmOpacity, IsHitTestVisible = false };
                var sz = MeasureEl(tb);
                w = sz.Width; h = sz.Height;
                el = tb;
            }

            double x, y;
            if (spec.WmPosH < 0)   // custom position (center as a fraction of the page)
            {
                x = spec.WmCustomX * rdW - w / 2;
                y = spec.WmCustomY * rdH - h / 2;
            }
            else
            {
                x = spec.WmPosH == 0 ? mx : spec.WmPosH == 2 ? rdW - w - mx : (rdW - w) / 2;
                y = spec.WmPosV == 0 ? my : spec.WmPosV == 1 ? (rdH - h) / 2 : rdH - h - my;
            }
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            el.RenderTransform = new RotateTransform(-spec.WmAngle);
            Canvas.SetLeft(el, x);
            Canvas.SetTop(el, y);
            _activeCanvas.Children.Add(el);
            if (_stampHitRects.TryGetValue(pageIndex, out var rects)) rects.Add(new Rect(x, y, w, h));
        }

        // (rdW, rdH) in the 2048-based render-dim space; phpt/pwpt the page size in points (rotation-aware).
        private (double rdW, double rdH, double pwpt, double phpt) StampRenderDims(int pageIndex)
        {
            if (_doc is null) return (0, 0, 0, 0);
            var (pw, ph) = EnsureEngineDocumentSession().VisualPageSize(pageIndex, _pageRotations);
            double maxDim = Math.Max(1, Math.Max(pw, ph));
            return (2048.0 * pw / maxDim, 2048.0 * ph / maxDim, pw, ph);
        }

        private static Size MeasureEl(FrameworkElement el)
        {
            el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return el.DesiredSize;
        }

        private static BitmapImage? LoadImageFile(string path)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        // StampPageRange (shared with the burned output) lives in Services/PdfBurn.cs.

        // True when the document carries stamps that must be burned on save. The save sites used to
        // gate the whole burn block on the ANNOTATION count alone, so a document whose only markup
        // was stamps (page numbers / watermark on a fresh doc) saved without them (#147).
        private bool HasActiveStamps => _docStampSpec is { } s && (s.NumbersEnabled || s.WmEnabled);

    }
}
