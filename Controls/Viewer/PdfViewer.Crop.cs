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
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    // Moved from Shell/Crop.cs; the namespace and class line are the only changes. Window members
    // spelled bare here resolve through PdfViewer.Bridge.cs.
    public partial class PdfViewer
    {
        // ============================================================
        // Crop tool
        // ============================================================

        // Crop coordinate helpers
        //
        // The rendered canvas already incorporates the user-applied rotation stored
        // in _pageRotations.  These helpers invert / apply the same transforms that
        // the link-overlay code uses (lines ~1925-1957), so canvas<->PDF coords are
        // consistent with how the engine drew the bitmap.
        //
        //  rot=0:   canvas_x = native_x * cW/pW,  canvas_y = (pH - native_y) * cH/pH
        //  rot=90:  canvas_x = native_y * cW/pH,  canvas_y = native_x * cH/pW
        //  rot=180: canvas_x = (pW - nx) * cW/pW, canvas_y = ny * cH/pH
        //  rot=270: canvas_x = (pH - ny) * cW/pH, canvas_y = (pW - nx) * cH/pW

        /// <summary>
        /// Convert a canvas-space <see cref="Rect"/> to PDF CropBox coordinates
        /// (bottom-left origin, points) with rotation awareness.
        /// </summary>
        private static (double x1, double y1, double x2, double y2) CanvasToPdfRect(
            Rect cr, double pdfW, double pdfH, double canvasW, double canvasH, int rot)
            => RedactionGeometry.CanvasToPage(cr, pdfW, pdfH, canvasW, canvasH, rot);

        /// <summary>
        /// Inverse of <see cref="CanvasToPdfRect"/> - map PDF CropBox coords back to a canvas-space
        /// <see cref="Rect"/>.
        /// </summary>
        private static Rect PdfToCanvasRect(
            double x1, double y1, double x2, double y2,
            double pdfW, double pdfH, double canvasW, double canvasH, int rot)
        {
            Rect r = RedactionGeometry.PageToCanvas(x1, y1, x2, y2, pdfW, pdfH, canvasW, canvasH, rot);
            return new Rect(Math.Max(0, r.X), Math.Max(0, r.Y),
                            Math.Max(10, r.Width), Math.Max(10, r.Height));
        }

        // The displayed page's point dimensions (width across the canvas, height down it). For a 90/270
        // rotation the rendered bitmap is turned, so the point dims are swapped relative to the raw page.
        private (double dispW, double dispH, double sx, double sy) CropDisplayDims(int pi, (double w, double h) dims)
        {
            var (dispW, dispH) = EnsureEngineDocumentSession()
                .VisualPageSize(pi, _pageRotations);
            return (dispW, dispH, dispW / dims.w, dispH / dims.h);   // sx,sy: page-points per canvas-unit
        }

        // points -> the active display unit (relative to the page dimension for "%").
        private double FromPoints(double pts, double pageDim) => _cropUnit switch
        {
            "in" => pts / 72.0,
            "%"  => pageDim > 0 ? pts / pageDim * 100.0 : 0,
            _    => pts,
        };

        // active display unit -> points.
        private double ToPoints(double val, double pageDim) => _cropUnit switch
        {
            "in" => val * 72.0,
            "%"  => val / 100.0 * pageDim,
            _    => val,
        };

        /// <summary>
        /// Push <see cref="_cropCanvasRect"/> into the X/Y/W/H boxes as a top-left origin rectangle
        /// (GIMP style) in the active unit. No-ops when the bar isn't showing.
        /// </summary>
        private void SyncCropBoxInputs()
        {
            if (_cropXBox is null || _doc is null) return;
            int pi = CropMath.BoxPage(_cropPageIndex, _currentPage);
            if (pi < 0 || !_renderDims.TryGetValue(pi, out var dims)) return;
            var (dispW, dispH, sx, sy) = CropDisplayDims(pi, dims);

            var r = _cropCanvasRect;
            double xPt = Math.Max(0, r.X) * sx;
            double yPt = Math.Max(0, r.Y) * sy;
            double wPt = r.Width  * sx;
            double hPt = r.Height * sy;
            xPt = Math.Min(xPt, dispW); yPt = Math.Min(yPt, dispH);
            wPt = Math.Min(wPt, dispW - xPt); hPt = Math.Min(hPt, dispH - yPt);

            string fmt = _cropUnit == "in" ? "F2" : "F1";
            _updatingCropInputs = true;
            _cropXBox.Text  = FromPoints(xPt, dispW).ToString(fmt);
            _cropYBox!.Text = FromPoints(yPt, dispH).ToString(fmt);
            _cropWBox!.Text = FromPoints(wPt, dispW).ToString(fmt);
            _cropHBox!.Text = FromPoints(hPt, dispH).ToString(fmt);
            _updatingCropInputs = false;
        }

        /// <summary>
        /// Read the X/Y/W/H boxes (top-left origin, active unit) -> update <see cref="_cropCanvasRect"/>.
        /// Called on Enter or LostFocus inside a box.
        /// </summary>
        private void CommitCropBoxInput()
        {
            if (_updatingCropInputs || _cropXBox is null || _doc is null) return;
            int pi = CropMath.BoxPage(_cropPageIndex, _currentPage);
            if (pi < 0 || !_renderDims.TryGetValue(pi, out var dims)) return;
            if (!double.TryParse(_cropXBox.Text,  out double x)) return;
            if (!double.TryParse(_cropYBox!.Text, out double y)) return;
            if (!double.TryParse(_cropWBox!.Text, out double w)) return;
            if (!double.TryParse(_cropHBox!.Text, out double h)) return;

            var (dispW, dispH, sx, sy) = CropDisplayDims(pi, dims);
            double xPt = ToPoints(x, dispW), yPt = ToPoints(y, dispH);
            double wPt = ToPoints(w, dispW), hPt = ToPoints(h, dispH);

            xPt = Math.Max(0, Math.Min(dispW - 1, xPt));
            yPt = Math.Max(0, Math.Min(dispH - 1, yPt));
            wPt = Math.Max(1, Math.Min(dispW - xPt, wPt));
            hPt = Math.Max(1, Math.Min(dispH - yPt, hPt));

            _cropCanvasRect = new Rect(xPt / sx, yPt / sy, Math.Max(10, wPt / sx), Math.Max(10, hPt / sy));
            UpdateCropRectVisuals();
        }

        // Entering the Crop tool drops a default crop box (inset from the page edges) and shows the bar
        // straight away, so the box is visible without the user having to draw one first.
        private void ShowDefaultCropBox()
        {
            if (_doc is null) return;
            int pi = _currentPage;
            if (pi < 0) return;
            var canvas = VisibleCanvasForPage(pi) ?? CanvasForPage(pi);
            if (canvas is null || CropMath.DefaultBox(canvas.Width, canvas.Height) is not Rect box) return;

            _cropPageIndex = pi;
            _activeCanvas  = canvas;
            _gestureCanvas = canvas;
            _gesturePage   = pi;
            _cropCanvasRect = box;

            _cropPreviewRect = new Rectangle
            {
                Stroke = Brushes.White, StrokeThickness = 1.5, StrokeDashArray = [5, 3],
                Fill = AccentBrush(55), Width = _cropCanvasRect.Width, Height = _cropCanvasRect.Height,
                IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 3, Opacity = 0.7 }
            };
            Canvas.SetLeft(_cropPreviewRect, _cropCanvasRect.X);
            Canvas.SetTop(_cropPreviewRect, _cropCanvasRect.Y);
            Panel.SetZIndex(_cropPreviewRect, 1);
            canvas.Children.Add(_cropPreviewRect);

            ShowCropConfirmBar();
        }

        // Rebuilds the crop bar (and its box) from the current rect so a language switch picks up the new
        // locale - the bar is built once with Loc() snapshots and would otherwise stay in the old language.
        // No-op if the bar isn't showing.
        private void RebuildCropBarForLocale()
        {
            if (_cropConfirmBar is null) return;
            var rect = _cropCanvasRect;
            var canvas = _activeCanvas;
            HideCropConfirmBar();
            if (canvas is null || !CropMath.HasSize(canvas.Width, canvas.Height) || rect.Width <= 1 || rect.Height <= 1) return;
            _cropCanvasRect = rect;
            _cropPreviewRect = new Rectangle
            {
                Stroke = Brushes.White, StrokeThickness = 1.5, StrokeDashArray = [5, 3],
                Fill = Brushes.Transparent, Width = rect.Width, Height = rect.Height,
                IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 3, Opacity = 0.7 }
            };
            Canvas.SetLeft(_cropPreviewRect, rect.X);
            Canvas.SetTop(_cropPreviewRect, rect.Y);
            Panel.SetZIndex(_cropPreviewRect, 1);
            canvas.Children.Add(_cropPreviewRect);
            ShowCropConfirmBar();
        }

        // Set while the Crop bar is up; applies the crop to the pages the bar's All and Pages inputs select.
        private Action? _cropApplyFromBar;

        // The page index the Crop box was on before a press started a new one, so a click without a drag
        // on another page can put it back.
        private int _cropPrevPageIndex = -1;

        /// <summary>Applies the crop as the bar's Crop button would, or does nothing when no bar is up.</summary>
        internal void ApplyCropFromBar() => _cropApplyFromBar?.Invoke();

        private void ShowCropConfirmBar()
        {
            if (_doc is null) return;
            if (_cropPreviewRect is not null)
            {
                // Committed box: outline only, but darker + a touch thicker so it reads on light scans.
                _cropPreviewRect.Fill = Brushes.Transparent;
                _cropPreviewRect.Stroke = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
                _cropPreviewRect.StrokeThickness = 2;
            }

            // Bar already up: do NOT rebuild it (that flickers it and wipes the Pages/All inputs). Just
            // refresh the corner handles and the X/Y/W/H fields so the values track the box.
            if (_cropConfirmBar is not null)
            {
                AddCropHandles();
                SyncCropBoxInputs();
                return;
            }

            // The Crop tool's options dock in the pane's options row like every other tool's, as
            // groups: Position, Size, the unit, the pages to crop, and the Crop button.
            var bar = new ToolOptionsBar(EditTool.Crop, Loc("Str_Lbl_Crop"), Loc("Str_Bar_More"));
            static Button CropBtn(Button b)
            {
                b.Padding = new Thickness(10, 0, 10, 0);
                b.Height = ToolOptionsControls.ControlHeight;
                b.VerticalAlignment = VerticalAlignment.Center;
                return b;
            }

            TextBlock LocalizedText(string key, FontWeight? weight = null)
            {
                var text = new TextBlock
                {
                    FontFamily = UiKit.UiFont,
                    FontSize = 11,
                    FontWeight = weight ?? FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                text.SetResourceReference(TextBlock.TextProperty, key);
                text.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                return text;
            }

            // label + themed field. Enter applies the crop; LostFocus just updates the rect from the values.
            TextBox AddField(Panel group, string lbl, double width, string nameKey)
            {
                var label = new TextBlock
                {
                    Text = lbl, FontFamily = UiKit.UiFont, FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0)
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                group.Children.Add(label);
                var tb = new TextBox
                {
                    Width = width, Height = ToolOptionsControls.ControlHeight, FontFamily = UiKit.UiFont, FontSize = 11,
                    BorderThickness = new Thickness(1), Padding = new Thickness(3, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0), Style = (Style)FindResource("FormFieldTextBox")
                };
                tb.SetResourceReference(TextBox.BackgroundProperty,  "TextFieldBrush");
                tb.SetResourceReference(TextBox.ForegroundProperty,  "TextBrush");
                tb.SetResourceReference(TextBox.BorderBrushProperty, "CardBorderBrush");
                System.Windows.Automation.AutomationProperties.SetName(tb, Loc(nameKey).Trim().TrimEnd(':') + " " + lbl);
                System.Windows.Automation.AutomationProperties.SetAutomationId(tb, "Crop" + lbl);
                tb.KeyDown   += (_, e) => { if (e.Key == Key.Enter) { CommitCropBoxInput(); ApplyCropFromBar(); e.Handled = true; } };
                tb.LostFocus += (_, _) => CommitCropBoxInput();
                group.Children.Add(tb);
                return tb;
            }

            // Group labels (GIMP-style "Position" / "Size") so the single-letter fields read clearly.
            StackPanel LabeledGroup(string key)
            {
                var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var label = LocalizedText(key, FontWeights.SemiBold);
                label.Margin = new Thickness(0, 0, 6, 0);
                group.Children.Add(label);
                return group;
            }

            var position = LabeledGroup("Str_Crop_Position");
            _cropXBox = AddField(position, "X", 50, "Str_Crop_Position");
            _cropYBox = AddField(position, "Y", 50, "Str_Crop_Position");
            var size = LabeledGroup("Str_Crop_Size");
            _cropWBox = AddField(size, "W", 50, "Str_Crop_Size");
            _cropHBox = AddField(size, "H", 50, "Str_Crop_Size");
            bar.Add(ToolOptionGroup.Position, position);
            bar.Add(ToolOptionGroup.Size, size);

            // Unit picker (pt / in / %); re-formats the fields on change.
            var unitCombo = new ComboBox
            {
                Width = 54, Height = ToolOptionsControls.ControlHeight,
                VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Style = (Style)FindResource("DarkComboBox")
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(unitCombo, "CropUnits");
            System.Windows.Automation.AutomationProperties.SetName(unitCombo, Loc("Str_Crop_Units"));
            unitCombo.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_Crop_Units");
            foreach (var u in new[] { "pt", "in", "%" }) unitCombo.Items.Add(u);
            unitCombo.SelectedItem = _cropUnit;
            unitCombo.SelectionChanged += (_, _) => { _cropUnit = unitCombo.SelectedItem as string ?? "pt"; SyncCropBoxInputs(); };
            bar.Add(ToolOptionGroup.Units, unitCombo);

            // Pages range + "All", then a single Crop button on the far right. Crop logic:
            // All checked -> every page; else a typed range like "1-3,5"; else just the current page.
            var pagesGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var pagesLabel = LocalizedText("Str_Crop_Pages");
            pagesLabel.Margin = new Thickness(0, 0, 3, 0);
            pagesGroup.Children.Add(pagesLabel);
            _cropRangeBox = new TextBox
            {
                Width = 64, Height = ToolOptionsControls.ControlHeight, FontFamily = UiKit.UiFont, FontSize = 11,
                BorderThickness = new Thickness(1), Padding = new Thickness(3, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Style = (Style)FindResource("FormFieldTextBox")
            };
            _cropRangeBox.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_Crop_RangeTip");
            _cropRangeBox.SetResourceReference(TextBox.BackgroundProperty,  "TextFieldBrush");
            _cropRangeBox.SetResourceReference(TextBox.ForegroundProperty,  "TextBrush");
            _cropRangeBox.SetResourceReference(TextBox.BorderBrushProperty, "CardBorderBrush");
            System.Windows.Automation.AutomationProperties.SetName(_cropRangeBox, Loc("Str_Crop_Pages").Trim().TrimEnd(':'));
            System.Windows.Automation.AutomationProperties.SetAutomationId(_cropRangeBox, "CropPages");
            pagesGroup.Children.Add(_cropRangeBox);

            // "All" is the bar's compact check, a real CheckBox the keyboard reaches.
            bool cropAll = false;
            var allCheck = ToolOptionsControls.Check(Loc("Str_Crop_All"), false, Loc("Str_Crop_All"),
                value => cropAll = value, Loc("Str_Crop_AllTip"));
            System.Windows.Automation.AutomationProperties.SetAutomationId(allCheck, "CropAll");
            pagesGroup.Children.Add(allCheck);
            bar.Add(ToolOptionGroup.Pages, pagesGroup);

            // Single Crop button on the right.
            var cropBtn = CropBtn(UiKit.Make(Loc("Str_Crop_Apply"), true));
            cropBtn.SetResourceReference(ContentControl.ContentProperty, "Str_Crop_Apply");
            cropBtn.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_TT_CropThisPage");
            // One page-selection path for the button and Enter in a field: All, else the typed range,
            // else the page that holds the box, read now rather than when the bar was built.
            _cropApplyFromBar = () =>
            {
                int pc = _doc?.PageCount ?? 0;
                int[]? pages = CropMath.SelectPages(cropAll, _cropRangeBox?.Text, pc, CropMath.BoxPage(_cropPageIndex, _currentPage));
                if (pages is null) { SetStatus(Loc("Str_InvalidRange")); return; }
                ApplyCrop(pages);
            };
            cropBtn.Click += (_, _) => ApplyCropFromBar();
            System.Windows.Automation.AutomationProperties.SetAutomationId(cropBtn, "CropApply");
            bar.Add(ToolOptionGroup.Apply, cropBtn);

            // Docked above the document, outside the native page window, so it needs no
            // presentation layer of its own to show over the page.
            _cropConfirmBar = bar;
            ToolOptionsDock.Bar = bar;
            _annotBarTool = EditTool.Crop;
            AddCropHandles();
            SyncCropBoxInputs();
        }

        private void HideCropConfirmBar()
        {
            _cropApplyFromBar = null;
            if (_cropConfirmBar is not null)
            {
                if (ReferenceEquals(ToolOptionsDock.Bar, _cropConfirmBar)) ToolOptionsDock.Bar = null;
                _cropConfirmBar = null;
            }
            if (_cropPreviewRectBorder is not null)
            {
                (_cropPreviewRectBorder.Parent as Panel)?.Children.Remove(_cropPreviewRectBorder);
                _annotationCanvas.Children.Remove(_cropPreviewRectBorder);
                _cropPreviewRectBorder = null;
            }
            if (_cropPreviewRect is not null)
            {
                (_cropPreviewRect.Parent as Panel)?.Children.Remove(_cropPreviewRect);
                _annotationCanvas.Children.Remove(_cropPreviewRect);
                _cropPreviewRect = null;
            }
            RemoveCropHandles();
            _cropXBox = _cropYBox = _cropWBox = _cropHBox = null;
            _cropRangeBox = null;
            if (_annotBarTool == EditTool.Crop) _annotBarTool = null;   // release the shared annotate-bar slot
        }

        private Panel CropHandleLayer()
        {
            var outer = PagePreviewPanel.Parent as Panel ?? _annotationCanvas;
            return PresentationSource.FromVisual(_activeCanvas) is { } source
                && !ReferenceEquals(source, PresentationSource.FromVisual(outer)) ? _activeCanvas : outer;
        }

        private void AddCropHandles()
        {
            RemoveCropHandles();
            const double hSize = 24;
            var tags    = new[] { "NW", "NE", "SE", "SW" };
            var cursors = new[] { Cursors.SizeNWSE, Cursors.SizeNESW, Cursors.SizeNWSE, Cursors.SizeNESW };
            // Native pages need handles in their editing root, above the image window.
            // Positioning compensates its scale to retain the outer panel's handle size.
            var layer = CropHandleLayer();

            for (int i = 0; i < 4; i++)
            {
                var tag = tags[i];
                var h = new Rectangle
                {
                    Width  = hSize, Height = hSize,
                    Fill   = Brushes.Transparent,
                    Stroke = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88)),
                    StrokeThickness = 1.5,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                        { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 3, Opacity = 0.6 },
                    Tag    = tag,
                    Cursor = cursors[i],
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment   = VerticalAlignment.Top,
                };
                Panel.SetZIndex(h, 101);
                // Attach drag directly on the handle so clicks don't need to reach _annotationCanvas.
                h.MouseLeftButtonDown += (_, e) =>
                {
                    _activeCropHandleTag  = tag;
                    // Measure and capture against the active surface (per-page overlay in
                    // Continuous view) so the drag delta matches the crop rect's coordinate space.
                    _cropHandleDragStart  = e.GetPosition(_activeCanvas);
                    _cropRectAtHandleDrag = _cropCanvasRect;
                    _activeCanvas.CaptureMouse();
                    e.Handled = true;
                };
                _cropHandles.Add(h);
                layer.Children.Add(h);
            }
            PositionCropHandles();
        }

        private void RemoveCropHandles()
        {
            foreach (var h in _cropHandles)
                (h.Parent as Panel)?.Children.Remove(h);
            _cropHandles.Clear();
            _activeCropHandleTag = null;
            RemoveCropBrackets();   // no-op - list is always empty now, kept for safety
        }

        private void RemoveCropBrackets()
        {
            foreach (var b in _cropBrackets) _annotationCanvas.Children.Remove(b);
            _cropBrackets.Clear();
        }

        private void PositionCropHandles()
        {
            if (_cropHandles.Count < 4) return;
            const double hSize = 24;
            var outerGrid = PagePreviewPanel.Parent as UIElement ?? _annotationCanvas;
            var layer = CropHandleLayer();
            Point origin = outerGrid.TranslatePoint(new Point(), layer);
            double scaleX = (outerGrid.TranslatePoint(new Point(1, 0), layer) - origin).Length;
            double scaleY = (outerGrid.TranslatePoint(new Point(0, 1), layer) - origin).Length;
            // Map corners and handle extents into the layer that actually draws the handles.
            var canvasCorners = new Point[]
            {
                new(_cropCanvasRect.X,      _cropCanvasRect.Y),
                new(_cropCanvasRect.Right,   _cropCanvasRect.Y),
                new(_cropCanvasRect.Right,   _cropCanvasRect.Bottom),
                new(_cropCanvasRect.X,       _cropCanvasRect.Bottom),
            };
            var offsets = new (double dx, double dy)[]
            {
                (0,       0      ),   // NW: top-left at top-left corner
                (-hSize * scaleX,  0      ),   // NE: top-right at top-right corner
                (-hSize * scaleX, -hSize * scaleY),   // SE: bottom-right at bottom-right corner
                (0,      -hSize * scaleY),   // SW: bottom-left at bottom-left corner
            };
            for (int i = 0; i < 4; i++)
            {
                var handle = _cropHandles[i];
                if (!ReferenceEquals(handle.Parent, layer))
                {
                    (handle.Parent as Panel)?.Children.Remove(handle);
                    layer.Children.Add(handle);
                }
                handle.LayoutTransform = new ScaleTransform(scaleX, scaleY);
                Point corner = _activeCanvas.TranslatePoint(canvasCorners[i], layer);
                double left = corner.X + offsets[i].dx, top = corner.Y + offsets[i].dy;
                // A page not laid out yet maps to NaN, which Margin refuses (#544): leave that handle where it is.
                if (!double.IsFinite(left) || !double.IsFinite(top)) continue;
                if (layer is Canvas)
                {
                    handle.Margin = new Thickness();
                    Canvas.SetLeft(handle, left);
                    Canvas.SetTop(handle, top);
                }
                else handle.Margin = new Thickness(left, top, 0, 0);
            }
        }

        private void UpdateCropRectVisuals()
        {
            if (_cropPreviewRect is null) return;
            var r = _cropCanvasRect;
            Canvas.SetLeft(_cropPreviewRect, r.X); Canvas.SetTop(_cropPreviewRect, r.Y);
            _cropPreviewRect.Width = r.Width;       _cropPreviewRect.Height = r.Height;
            PositionCropHandles();
            SyncCropBoxInputs();
        }

        private void ApplyCrop(int[] pageIndices)
        {
            if (_doc is null || _currentFile is null) { SetStatus(Loc("Str_CropNoDoc")); return; }
            PdfEngineDocumentSession engineSession = EnsureEngineDocumentSession();
            int currentPage = CropMath.BoxPage(_cropPageIndex, _currentPage);
            if (currentPage < 0) { SetStatus(Loc("Str_CropNoPage")); return; }
            if (!_renderDims.TryGetValue(currentPage, out var refDims))
            { SetStatus(Loc("Str_CropNoDims")); return; }

            try
            {
                // Convert canvas rect to PDF CropBox coords using the rotation-aware helper.
                // This is the correct inversion of how the engine renders the rotated bitmap.
                // Before rotations are captured the page still shows its file /Rotate.
                int rot = EffectiveRotation(currentPage);
                var refPage = engineSession.Pages[currentPage];
                double refPdfW = refPage.Width;
                double refPdfH = refPage.Height;

                var crops = new Dictionary<int, PdfEngineIntegration.PageRectangle?>();
                foreach (int pi in pageIndices)
                {
                    if (pi < 0 || pi >= engineSession.PageCount) continue;
                    var page = engineSession.Pages[pi];

                    // The box is absolute user space, so a page whose box does not start at 0,0 needs its
                    // Left/Bottom added (CropMath.ToCropBox).
                    var (x, y, w, h) = CropMath.ToCropBox(_cropCanvasRect, refPdfW, refPdfH, refDims.w, refDims.h,
                        rot, page.Left, page.Bottom, page.Width, page.Height);
                    crops[pi] = new PdfEngineIntegration.PageRectangle(x, y, w, h);
                }

                HideCropConfirmBar();
                SetTool(EditTool.Select);
                SaveTempAndReload(keepAnnotations: true, preserveZoom: true,
                    path => PdfEngineIntegration.ApplyCropBoxes(path, crops));
                SetStatus(string.Format(Services.Counted.Loc("Str_Cropped", pageIndices.Length), pageIndices.Length));
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(Loc("Str_CropFailed"), ex.Message));
            }
        }

        private void RemoveCropBox(int[] pageIndices)
        {
            if (_doc is null || _currentFile is null) return;
            PdfEngineDocumentSession engineSession = EnsureEngineDocumentSession();
            try
            {
                var crops = pageIndices
                    .Where(pi => pi >= 0 && pi < engineSession.PageCount)
                    .Distinct()
                    .ToDictionary(pi => pi,
                        _ => (PdfEngineIntegration.PageRectangle?)null);
                HideCropConfirmBar();
                SetTool(EditTool.Select);
                SaveTempAndReload(keepAnnotations: true,
                    finalizeSavedFile: path => PdfEngineIntegration.ApplyCropBoxes(path, crops));
                SetStatus(string.Format(Services.Counted.Loc("Str_RemovedCrop", pageIndices.Length), pageIndices.Length));
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(Loc("Str_RemoveCropFailed"), ex.Message));
            }
        }
    }
}
