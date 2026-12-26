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
using ContentDoc = KillerPDF.Services.PdfContentDocument;

namespace KillerPDF.Controls
{
    // Moved from Shell/Selection.cs; the namespace and class line are the only changes. Window
    // members spelled bare here resolve through PdfViewer.Bridge.cs.
    public partial class PdfViewer
    {
        // ============================================================
        // Selection
        // ============================================================

        // Resolve the active theme's "SelectionAccent" color: a per-theme color picked to stay
        // readable on the white PDF page (Accent is white in several themes, and AccentBorder is a
        // pale cream that washes out on white). Falls back to brand green.
        private Color AccentColor()
            => TryFindResource("SelectionAccent") is SolidColorBrush b ? b.Color : Color.FromRgb(30, 165, 76);
        internal SolidColorBrush AccentBrush(byte alpha = 255)
        {
            var c = AccentColor();
            return new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        }
        // A darker shade of the accent, used for a cover's selection chrome and its in-edit outline so a
        // cover reads as distinct from the lighter accent on the text box stacked over it.
        private SolidColorBrush DarkerAccentBrush(byte alpha = 255)
        {
            var c = AccentColor();
            return new SolidColorBrush(Color.FromArgb(alpha, (byte)(c.R * 0.6), (byte)(c.G * 0.6), (byte)(c.B * 0.6)));
        }

        // ============================================================
        // Flowing text selection (#127)
        // ============================================================
        // A drag that STARTS on a text character tracks the actual run of characters in reading
        // order, browser-style, instead of the rectangle marquee. Geometry comes from
        // TextRunService (engine words, the same source as search), endpoints are caret positions
        // (page, 0..N over the page's flattened chars), and the painted quads use the exact
        // PDF-to-render math AddSearchHighlight uses, so everything lands where search lands.
        // Drags that start on empty page keep the classic marquee (annotation box-select,
        // region copy, OCR region) - see Canvas_MouseLeftButtonDown.

        private readonly TextRunService _textRuns = new();
        private PageTextRuns? SelectionPageRuns(int page)
            => _nativeDoc is { } native
                ? _textRuns.GetPage(native.CaptureReadRevision(), page)
                : _currentFile is { } file ? _textRuns.GetPage(file, _protection, page) : null;

        private bool _txtSelActive;                  // drag in progress
        private bool _txtSelHasRange;                // a committed selection is on screen
        private (int Page, int Caret) _txtSelAnchor;
        private (int Page, int Caret) _txtSelFocus;
        private Point _txtSelDownPos;                // press point (gesture canvas coords)
        private bool _txtSelDragStarted;             // true once movement exceeds the click threshold
        private PageAnnotation? _txtSelClickAnnot;   // annotation under the press; selected on plain click
        private Rect _txtSelClickAnnotBounds;
        private EditTool? _txtSelCommitTool;         // #127 Phase 2: non-null while a Highlight/Strike/
                                                     // Underline tool owns the flowing drag - the release
                                                     // commits annotations instead of copying text

        /// <summary>Canvas point to PDF space (points, bottom-left origin) - the inverse of the
        /// mapping AddSearchHighlight paints with, same as ExtractTextFromRegion.</summary>
        private (double X, double Y) CanvasToPdf(int page, Point pos, double renderW, double renderH, PageTextRuns runs)
            => RedactionGeometry.CanvasPointToPage(pos, runs.PdfWidth, runs.PdfHeight, renderW, renderH, EffectiveRotation(page));

        /// <summary>Returns an I-beam only when the Select tool is over actual selectable text.
        /// Empty page remains an arrow so the cursor also explains which drag behavior will begin.</summary>
        private Cursor SelectableTextCursor(int pageIdx, Point pos)
        {
            // The marking tools also show what a drag will do: an I-beam over text, a cross elsewhere. (#485)
            if (TextMarkupToolPolicy.FollowsText(_currentTool) && _currentFile is not null)
            {
                bool erasing = _currentTool == EditTool.Highlight && _highlightErase;
                bool brushing = _currentTool == EditTool.Highlight && _highlightBrush;   // #514: the Brush ignores text
                if (erasing || brushing || !_renderDims.TryGetValue(pageIdx, out var markDims) || markDims.w <= 0 || markDims.h <= 0)
                    return CursorForTool(_currentTool);
                var markRuns = SelectionPageRuns(pageIdx);
                if (markRuns is null || markRuns.Chars.Count == 0) return CursorForTool(_currentTool);
                var (mx, my) = CanvasToPdf(pageIdx, pos, markDims.w, markDims.h, markRuns);
                return TextMarkupToolPolicy.Cursor(_currentTool, erasing, TextRunService.IsOverText(markRuns, mx, my));
            }
            if (_currentTool != EditTool.Select || _currentFile is null) return CursorForTool(_currentTool);
            if (!_renderDims.TryGetValue(pageIdx, out var rd) || rd.w <= 0 || rd.h <= 0)
                return Cursors.Arrow;
            var runs = SelectionPageRuns(pageIdx);
            if (runs is null || runs.Chars.Count == 0) return Cursors.Arrow;
            if (IsOverSourceText(pageIdx, pos)) return Cursors.SizeAll;   // #565: a drag from here moves the framed text
            var (px, py) = CanvasToPdf(pageIdx, pos, rd.w, rd.h, runs);
            return TextRunService.IsOverText(runs, px, py) ? Cursors.IBeam : Cursors.Arrow;
        }

        /// <summary>Called from the Select tool's mouse-down. Returns true (and arms the drag) only
        /// when the press lands ON text; empty page falls through to the marquee.</summary>
        private bool TryBeginTextSelection(int pageIdx, Point pos)
        {
            if (_currentFile is null) return false;
            if (!_renderDims.TryGetValue(pageIdx, out var rd)) return false;
            var runs = SelectionPageRuns(pageIdx);
            if (runs is null || runs.Chars.Count == 0) return false;

            var (px, py) = CanvasToPdf(pageIdx, pos, rd.w, rd.h, runs);
            if (!TextRunService.IsOverText(runs, px, py)) return false;

            ClearTextSelection();
            int caret = TextRunService.CaretFromPoint(runs, px, py);
            _txtSelAnchor = _txtSelFocus = (pageIdx, caret);
            _txtSelDownPos = pos;
            _txtSelDragStarted = false;
            _txtSelActive = true;
            return true;
        }

        private bool IsTextAtPosition(int pageIdx, Point pos)
        {
            if (_currentFile is null || !_renderDims.TryGetValue(pageIdx, out var rd)) return false;
            var runs = SelectionPageRuns(pageIdx);
            if (runs is null || runs.Chars.Count == 0) return false;
            var (px, py) = CanvasToPdf(pageIdx, pos, rd.w, rd.h, runs);
            return TextRunService.IsOverText(runs, px, py);
        }

        private bool TrySelectWordAtPosition(int pageIdx, Point pos)
        {
            if (_currentFile is null || !_renderDims.TryGetValue(pageIdx, out var rd)) return false;
            var runs = SelectionPageRuns(pageIdx);
            if (runs is null || runs.Chars.Count == 0) return false;
            var (px, py) = CanvasToPdf(pageIdx, pos, rd.w, rd.h, runs);
            var range = TextRunService.WordRangeFromPoint(runs, px, py);
            if (range is null) return false;

            ClearTextSelection();
            _txtSelAnchor = (pageIdx, range.Value.Start);
            _txtSelFocus = (pageIdx, range.Value.End);
            _txtSelHasRange = true;
            RepaintTextSelection();
            _selectedText = TextRunService.TextForRange(
                runs, range.Value.Start, range.Value.End, out int words);
            try { Clipboard.SetText(_selectedText); } catch { }
            SetStatus(string.Format(Loc("Str_St_CopiedWords"), words));
            return true;
        }

        /// <summary>Mouse-move while a flowing selection drag is live. Resolves which page the
        /// pointer is over (cross-page tracking in Continuous, where every overlay is a live tile),
        /// moves the focus caret, and repaints.</summary>
        private void UpdateTextSelectionDrag(MouseEventArgs e)
        {
            if (_currentFile is null) return;
            // Click-vs-drag threshold: below ~4px of movement this is still a click (which selects
            // the annotation under the press, if any, on mouse-up) - not a text drag.
            if (!_txtSelDragStarted)
            {
                var tcv = _gestureCanvas ?? _activeCanvas;
                if (tcv is null) return;
                var tp = e.GetPosition(tcv);
                if (Math.Abs(tp.X - _txtSelDownPos.X) < 4 && Math.Abs(tp.Y - _txtSelDownPos.Y) < 4) return;
                _txtSelDragStarted = true;
            }
            int page = _gesturePage;
            Canvas? cv = _gestureCanvas ?? _activeCanvas;

            if (_viewMode.IsContinuous())
            {
                foreach (var kv in _pages)
                {
                    var c = kv.Value;
                    double cw = double.IsNaN(c.Width) ? c.ActualWidth : c.Width;
                    double ch = double.IsNaN(c.Height) ? c.ActualHeight : c.Height;
                    var p = e.GetPosition(c);
                    if (p.X >= 0 && p.X <= cw && p.Y >= 0 && p.Y <= ch) { page = kv.Key; cv = c; break; }
                }
            }
            if (cv is null) return;

            // Clamp into the canvas so dragging past an edge clamps to the start/end of lines
            // instead of losing the selection.
            double cvW = double.IsNaN(cv.Width) ? cv.ActualWidth : cv.Width;
            double cvH = double.IsNaN(cv.Height) ? cv.ActualHeight : cv.Height;
            var pos = e.GetPosition(cv);
            pos = new Point(Math.Max(0, Math.Min(cvW, pos.X)), Math.Max(0, Math.Min(cvH, pos.Y)));

            if (!_renderDims.TryGetValue(page, out var rd)) return;
            var runs = SelectionPageRuns(page);
            if (runs is null) return;

            var (px, py) = CanvasToPdf(page, pos, rd.w, rd.h, runs);
            var focus = (page, TextRunService.CaretFromPoint(runs, px, py));
            if (focus == _txtSelFocus) return;
            _txtSelFocus = focus;
            RepaintTextSelection();
        }

        /// <summary>Mouse-up: commit the range, copy it (matching the app's existing
        /// select-copies-immediately behavior), and leave the quads on screen.</summary>
        private void FinishTextSelection()
        {
            _txtSelActive = false;
            var clickAnnot = _txtSelClickAnnot;
            var clickBounds = _txtSelClickAnnotBounds;
            var commitTool = _txtSelCommitTool;
            _txtSelClickAnnot = null;
            _txtSelCommitTool = null;
            if (!_txtSelDragStarted || _txtSelAnchor == _txtSelFocus)
            {
                // Plain click: the annotation under the press (e.g. a highlight box covering this
                // paragraph) gets selected, exactly as it did before flowing selection existed.
                // (Select tool only - a highlight-tool click just drops the empty gesture.)
                int clickPage = _txtSelAnchor.Page;
                ClearTextSelection();
                if (commitTool is not null) return;
                if (clickAnnot is not null) SelectAnnotation(clickAnnot, clickBounds);
                else if (!_txtSelDragStarted) SelectSourceTextAt(clickPage, _txtSelDownPos);
                return;
            }
            if (commitTool is EditTool hlTool)
            {
                CommitFlowingHighlight(hlTool);
                return;
            }
            _txtSelHasRange = true;
            NotifyReadingSelectionChanged();

            _selectedText = BuildSelectedText(out int words);
            if (string.IsNullOrWhiteSpace(_selectedText))
            {
                SetStatus(Loc("Str_St_NoTextInSelection"));
                ClearTextSelection();
                return;
            }
            try { Clipboard.SetText(_selectedText); } catch { /* clipboard momentarily locked by another app */ }
            SetStatus(string.Format(Loc("Str_St_CopiedWords"), words));
        }

        private ((int Page, int Caret) Start, (int Page, int Caret) End) OrderedSelection()
        {
            var a = _txtSelAnchor;
            var f = _txtSelFocus;
            bool aFirst = a.Page < f.Page || (a.Page == f.Page && a.Caret <= f.Caret);
            return aFirst ? (a, f) : (f, a);
        }

        /// <summary>The caret slice of the selection that falls on one page, or (0,0) when none.</summary>
        private (int Start, int End) SelectionSliceForPage(int page, int charCount)
        {
            var (s, e) = OrderedSelection();
            if (page < s.Page || page > e.Page) return (0, 0);
            int start = page == s.Page ? s.Caret : 0;
            int end = page == e.Page ? e.Caret : charCount;
            return (start, end);
        }

        private string BuildSelectedText(out int wordCount)
        {
            wordCount = 0;
            if (_currentFile is null) return string.Empty;
            var (s, e) = OrderedSelection();
            var sb = new System.Text.StringBuilder();
            for (int p = s.Page; p <= e.Page; p++)
            {
                var runs = SelectionPageRuns(p);
                if (runs is null || runs.Chars.Count == 0) continue;
                var (start, end) = SelectionSliceForPage(p, runs.Chars.Count);
                if (start >= end) continue;
                string t = TextRunService.TextForRange(runs, start, end, out int w);
                if (t.Length == 0) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(t);
                wordCount += w;
            }
            return sb.ToString();
        }

        /// <summary>Per-line rects (canvas render-dim space) of the current selection on one page -
        /// one rect per line, first selected char to last, browser-style. Shared by the selection
        /// quad painter and the flowing-highlight commit (#127 Phase 2) so a committed highlight
        /// lands exactly where the drag preview showed it.</summary>
        private List<Rect> SelectionLineRectsForPage(int page)
        {
            var result = new List<Rect>();
            if (_currentFile is null) return result;
            var (s, e) = OrderedSelection();
            if (page < s.Page || page > e.Page) return result;
            if (!_renderDims.TryGetValue(page, out var rd)) return result;
            var runs = SelectionPageRuns(page);
            if (runs is null || runs.Chars.Count == 0) return result;
            var (start, end) = SelectionSliceForPage(page, runs.Chars.Count);
            return CaretRangeRects(page, runs, start, end, rd);
        }

        /// <summary>Canvas rects, one per line, covering carets [start, end) of a page. Shared by the
        /// selection quads and the screen-reader text ranges, so both outline the same text.</summary>
        private List<Rect> CaretRangeRects(int page, PageTextRuns runs, int start, int end, (int w, int h) rd)
        {
            var result = new List<Rect>();
            if (start >= end) return result;

            int rotation = EffectiveRotation(page);

            foreach (var bounds in TextRunService.SelectionBounds(runs, start, end))
            {
                Rect quad = RedactionGeometry.PageToCanvas(bounds.Left, bounds.Bottom, bounds.Right, bounds.Top,
                    runs.PdfWidth, runs.PdfHeight, rd.w, rd.h, rotation);
                result.Add(new Rect(quad.X, quad.Y, Math.Max(quad.Width, 2), Math.Max(quad.Height, 2)));
            }
            return result;
        }

        /// <summary>Paints one page's selection quads onto its overlay. Called while dragging and
        /// from the tail of RenderAllAnnotations so the quads survive re-renders, exactly like
        /// search highlights do.</summary>
        private void ApplyTextSelectionQuads(int page, Canvas canvas)
        {
            if (!_txtSelActive && !_txtSelHasRange) return;
            foreach (var r in SelectionLineRectsForPage(page))
            {
                var rect = new Rectangle
                {
                    Opacity = KillerFamily.Theming.Marker.ThemeHasInk() ? 0.3 : 60.0 / 255.0,
                    Width = r.Width,
                    Height = r.Height,
                    IsHitTestVisible = false,
                    Tag = "TextSelQuad"
                };
                // Live theme binding: a plain brush snapshot will not follow a theme
                // switch) - the quads recolor the moment the theme or accent changes.
                rect.SetResourceReference(Shape.FillProperty, "SelectionFillBrush");
                Canvas.SetLeft(rect, r.X);
                Canvas.SetTop(rect, r.Y);
                canvas.Children.Add(rect);
            }
        }

        /// <summary>#127 Phase 2: turns the flowing selection into Highlight / Strikethrough /
        /// Underline annotations - one per selected line, grouped per page so one gesture behaves
        /// as one annotation (select, move, delete together), and one page-snapshot undo entry so
        /// Ctrl+Z reverts the whole gesture in a single step.</summary>
        private void CommitFlowingHighlight(EditTool tool)
        {
            var (s, e) = OrderedSelection();
            var perPage = new List<(int Page, List<Rect> Rects)>();
            for (int p = s.Page; p <= e.Page; p++)
            {
                var rects = SelectionLineRectsForPage(p);
                if (rects.Count > 0) perPage.Add((p, rects));
            }
            if (perPage.Count == 0) { ClearTextSelection(); return; }

            PushPagesSnapshotUndo(perPage.Select(pp => pp.Page));
            var style = tool == EditTool.Strikethrough ? HighlightStyle.Strikethrough
                      : tool == EditTool.Underline    ? HighlightStyle.Underline
                      : HighlightStyle.Fill;
            int total = 0;
            foreach (var (page, rects) in perPage)
            {
                // One group per page; a single-line highlight stays ungrouped.
                string gid = rects.Count > 1 ? Guid.NewGuid().ToString("N") : "";
                if (!_annotations.ContainsKey(page)) _annotations[page] = [];
                foreach (var r in rects)
                {
                    var ha = new HighlightAnnotation { PageIndex = page, Bounds = r, Style = style, GroupId = gid };
                    ha.SetColor(tool == EditTool.Highlight ? _highlightColor : _lineAnnotColor);
                    _annotations[page].Add(ha);
                    total++;
                }
            }
            MarkDirty();
            ClearTextSelection();
            foreach (var (page, _) in perPage) RenderAllAnnotations(page);
            SetStatus(string.Format(Loc(style == HighlightStyle.Fill ? "Str_St_HighlightedLines" : style == HighlightStyle.Strikethrough ? "Str_St_StruckLines" : "Str_St_UnderlinedLines"), total));
        }

        /// <summary>Drops and repaints the quads on every page the selection touches.</summary>
        private void RepaintTextSelection()
        {
            RemoveTextSelQuads();
            var (s, e) = OrderedSelection();
            for (int p = s.Page; p <= e.Page; p++)
            {
                var canvas = VisibleCanvasForPage(p);
                if (canvas is not null) ApplyTextSelectionQuads(p, canvas);
            }
        }

        private void RemoveTextSelQuads()
        {
            foreach (var canvas in AllPageCanvases())
            {
                var toRemove = canvas.Children.OfType<Rectangle>()
                    .Where(r => r.Tag is string s && s == "TextSelQuad").ToList();
                foreach (var r in toRemove)
                    canvas.Children.Remove(r);
            }
        }

        /// <summary>Ctrl+A: flowing select-all on the current page (quads over every line) and copy.</summary>
        private void SelectAllText()
        {
            if (_currentFile is null) return;
            int pageIdx = _currentPage;
            if (pageIdx < 0) return;

            try
            {
                var runs = SelectionPageRuns(pageIdx);
                if (runs is null || runs.Chars.Count == 0)
                {
                    SetStatus(Loc("Str_St_NoTextOnPage"));
                    return;
                }
                ClearTextSelection();
                _txtSelAnchor = (pageIdx, 0);
                _txtSelFocus = (pageIdx, runs.Chars.Count);
                _txtSelHasRange = true;
                RepaintTextSelection();

                _selectedText = TextRunService.TextForRange(runs, 0, runs.Chars.Count, out _);
                if (string.IsNullOrWhiteSpace(_selectedText))
                {
                    SetStatus(Loc("Str_St_NoTextOnPage"));
                    ClearTextSelection();
                    return;
                }
                Clipboard.SetText(_selectedText);
                SetStatus(Loc("Str_St_SelectAllCopied"));
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(Loc("Str_St_SelectAllError"), ex.Message));
            }
        }

        private void CopySelectedText()
        {
            if (!string.IsNullOrEmpty(_selectedText))
            {
                Clipboard.SetText(_selectedText);
                SetStatus(Loc("Str_St_Copied"));
            }
            else
            {
                SetStatus(Loc("Str_St_NoTextSelected"));
            }
        }

        internal void ClearTextSelection()
        {
            RemoveSelectionMarquee();
            _selectedText = null;
            _txtSelActive = false;
            _txtSelHasRange = false;
            _txtSelDragStarted = false;
            _txtSelCommitTool = null;
            RemoveTextSelQuads();
            NotifyReadingSelectionChanged();
        }

        /// <summary>Marquee fallback: rectangle region copy, used when a drag starts on EMPTY page
        /// (scans, margins). Kept word-box based on purpose - on pages with no text layer there is
        /// nothing to flow along, and this is also what the annotation box-select falls back to.</summary>
        private void ExtractTextFromRegion(int pageIdx, Rect canvasBounds)
        {
            if (_currentFile is null || pageIdx < 0)
            {
                ClearTextSelection();
                return;
            }
            if (!_renderDims.TryGetValue(pageIdx, out var renderDimensions))
            {
                ClearTextSelection();
                return;
            }

            try
            {
                var (renderW, renderH) = renderDimensions;

                using var contentDoc = ContentDoc.Open(_currentFile, _protection);
                if (pageIdx >= contentDoc.NumberOfPages)
                {
                    ClearTextSelection();
                    return;
                }
                var page = contentDoc.GetPage(pageIdx + 1); // The app facade is 1-based

                // Convert the canvas rect to page points through the page's effective rotation.
                var (pdfLeft, pdfMinY, pdfRight, pdfMaxY) = RedactionGeometry.CanvasToPage(
                    canvasBounds, page.Width, page.Height, renderW, renderH, EffectiveRotation(pageIdx));

                var words = page.GetWords()
                    .Where(w =>
                    {
                        var bb = w.BoundingBox;
                        double cx = (bb.Left + bb.Right) / 2;
                        double cy = (bb.Bottom + bb.Top) / 2;
                        return cx >= pdfLeft && cx <= pdfRight && cy >= pdfMinY && cy <= pdfMaxY;
                    })
                    .ToList();

                if (words.Count == 0)
                {
                    SetStatus(Loc("Str_St_NoTextInSelection"));
                    ClearTextSelection();
                    return;
                }

                _selectedText = TextRunService.TurnedRegionText(page, words) ?? WordsToText(words);

                Clipboard.SetText(_selectedText);
                int wordCount = words.Count;
                SetStatus(string.Format(Loc("Str_St_CopiedWords"), wordCount));
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(Loc("Str_St_ExtractError"), ex.Message));
                ClearTextSelection();
            }
        }
    }
}
