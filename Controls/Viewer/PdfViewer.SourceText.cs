using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Controls;

// Moving the page's own text (#565). A click with the Select tool frames the line under it, and a drag that
// starts on the framed line moves it. A drag from any other line still selects text to copy.
public partial class PdfViewer
{
    // Line is the line first clicked, so a click can go from its paragraph back to it.
    private sealed record SourceTextSelection(PdfWorkingDocument Owner, int Page, SourceTextPick Pick, SourceTextPick Line);
    private SourceTextSelection? _sourceText;
    // A click on a page is also how a reader gives it the keyboard before scrolling with the arrows, so they only
    // move text that was clicked again or has already been moved.
    private bool _sourceTextArrows;
    // ScreenStart is in the viewer's own units, which zoom does not scale.
    private (Canvas Canvas, Point Start, Point ScreenStart, Vector Moved)? _sourceTextDrag;
    // Arrow presses collect here and rewrite the page once, as one undo step.
    private Vector _sourceTextNudge;
    private DispatcherTimer? _sourceTextNudgeTimer;
    private readonly List<Rectangle> _sourceTextFrame = [];

    private bool HasSourceText => _sourceText is { } text && ReferenceEquals(text.Owner, _doc);

    /// <summary>Frames the line under a click on the page.</summary>
    private void SelectSourceTextAt(int page, Point point)
    {
        if (_currentTool != EditTool.Select || _nativeDoc is not null || _doc is not { IsReadOnly: false }
            || !_renderDims.TryGetValue(page, out var dims) || SelectionPageRuns(page) is not { } runs) return;
        var (x, y) = CanvasToPdf(page, point, dims.w, dims.h, runs);
        if (SourceTextMove.LineAt(runs, x, y) is not { Text.Length: > 0 } line) return;
        ClearSelection();
        _sourceText = new SourceTextSelection(_doc, page, line, line);
        DrawSourceTextFrame();
        SetStatus(Loc("Str_St_TextLineSelected"));
    }

    /// <summary>True once the arrow keys move the framed text instead of the view or the reading position.</summary>
    internal bool SourceTextTakesArrows => HasSourceText && _sourceTextArrows;

    /// <summary>Frames a line of the current page with no mouse, ready for the arrow keys: the first one in view, then
    /// the one after it on every press.</summary>
    internal void SelectNextSourceText(string status)
    {
        if (_currentTool != EditTool.Select || _nativeDoc is not null || _doc is not { IsReadOnly: false } document) return;
        int page = _currentPage;
        SourceTextPick? current = HasSourceText && _sourceText is { } framed && framed.Page == page ? framed.Line : null;
        if (VisibleCanvasForPage(page) is not { } canvas || !_renderDims.ContainsKey(page) || SelectionPageRuns(page) is not { } runs
            || SourceTextMove.NextLine(runs, current, InView) is not { } line)
        {
            SetStatus(Loc("Str_St_NoTextOnPage"));
            return;
        }
        ClearTextSelection();
        ClearSelection();
        var text = new SourceTextSelection(document, page, line, line);
        _sourceText = text;
        _sourceTextArrows = true;
        DrawSourceTextFrame();
        if (SourceTextRect(text) is { } frame)
        {
            frame.Inflate(8, 8);
            frame.Intersect(new Rect(0, 0, canvas.ActualWidth, canvas.ActualHeight));
            if (!frame.IsEmpty) canvas.BringIntoView(frame);
        }
        FocusReadingSurfaceExt();
        SetStatus(status);

        bool InView(PdfContentBounds region)
        {
            if (SourceTextRect(new SourceTextSelection(document, page, new SourceTextPick(region, "", false), new SourceTextPick(region, "", false)))
                is not { } at) return false;
            double y = canvas.TranslatePoint(new Point(at.Left, (at.Top + at.Bottom) / 2), PagePreviewPanel).Y;
            return y >= 0 && y <= PagePreviewPanel.ActualHeight;
        }
    }

    /// <summary>Enter on the page: the framed line takes in its paragraph, or goes back to the line.</summary>
    internal bool SwitchSourceTextScopeByKey()
    {
        if (!SourceTextTakesArrows || IsMovingSourceText || !PagePreviewPanel.IsKeyboardFocusWithin) return false;
        SwitchSourceTextScope();
        return true;
    }

    private void ClearSourceText()
    {
        _sourceTextNudgeTimer?.Stop();
        _sourceTextNudge = default;
        EndSourceTextDrag();
        _sourceText = null;
        _sourceTextArrows = false;
        RemoveSourceTextFrame();
    }

    private void EndSourceTextDrag()
    {
        if (_sourceTextDrag is not { } drag) return;
        _sourceTextDrag = null;
        if (ReferenceEquals(Mouse.Captured, drag.Canvas)) drag.Canvas.ReleaseMouseCapture();
    }

    // Where the text shows on its page canvas, without the room its area has around the glyphs.
    private Rect? SourceTextRect(SourceTextSelection text)
    {
        if (!TryPageGeometry(text.Page, out double pw, out double ph, out double cw, out double ch, out int rotation)) return null;
        PdfContentBounds area = text.Pick.Region;
        return RedactionGeometry.PageToCanvas(area.Left + 0.5, area.Bottom + 0.5, area.Right - 0.5, area.Top - 0.5,
            pw, ph, cw, ch, rotation);
    }

    private bool IsOverSourceText(int page, Point point) => HasSourceText && _sourceText is { } text
        && text.Page == page && SourceTextRect(text) is { } frame && frame.Contains(point);

    /// <summary>Starts a move when the press lands on the framed text.</summary>
    private bool TryBeginSourceTextDrag(int page, Point point)
    {
        if (!IsOverSourceText(page, point) || _doc is not { IsReadOnly: false }) return false;
        Canvas canvas = _gestureCanvas ?? _activeCanvas;
        ClearTextSelection();
        _sourceTextDrag = (canvas, point, Mouse.GetPosition(this), default);
        canvas.CaptureMouse();
        FocusReadingSurfaceExt();
        return true;
    }

    private bool MoveSourceTextDrag(MouseEventArgs e)
    {
        if (_sourceTextDrag is not { } drag) return false;
        if (e.LeftButton != MouseButtonState.Pressed || !HasSourceText)
        {
            EndSourceTextDrag();
            DrawSourceTextFrame();
            return true;
        }
        Vector onScreen = e.GetPosition(this) - drag.ScreenStart;
        if (drag.Moved == default && Math.Abs(onScreen.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(onScreen.Y) < SystemParameters.MinimumVerticalDragDistance) return true;
        _sourceTextDrag = drag with { Moved = e.GetPosition(drag.Canvas) - drag.Start };
        DrawSourceTextFrame();
        return true;
    }

    private bool FinishSourceTextDrag()
    {
        if (_sourceTextDrag is not { } drag) return false;
        EndSourceTextDrag();
        if (drag.Moved == default) SwitchSourceTextScope();
        else MoveSourceText(drag.Moved);
        return true;
    }

    // A click on the framed line takes in its paragraph, and another click goes back to the line.
    private void SwitchSourceTextScope()
    {
        if (!HasSourceText || _sourceText is not { } text || _currentFile is null) return;
        _sourceTextArrows = true;
        SourceTextPick next = text.Pick.Paragraph ? text.Line
            : SelectionPageRuns(text.Page) is { } runs
                && PdfEngineIntegration.FindParagraph(_currentFile, text.Page, runs, text.Line) is { } paragraph
                ? paragraph : text.Line;
        _sourceText = text with { Pick = next };
        DrawSourceTextFrame();
        SetStatus(Loc(next.Paragraph ? "Str_St_TextParagraphSelected" : "Str_St_TextLineReady"));
    }

    /// <summary>Moves the framed text with the arrow keys. Returns false when they should scroll instead.</summary>
    private bool NudgeSourceText(Vector requested)
    {
        if (!HasSourceText || !_sourceTextArrows || _sourceText is not { } text) return false;
        // The move under way owns the keys, so they neither add to it nor scroll the page under it.
        if (_sourceTextDrag is not null) return true;
        if (SourceTextRect(text) is not { } frame || !_renderDims.TryGetValue(text.Page, out var dims)) return false;
        Vector next = _sourceTextNudge + requested;
        if (!SourceTextMove.StaysOnPage(frame, next, dims.w, dims.h)) return true;
        _sourceTextNudge = next;
        if (_sourceTextNudgeTimer is null)
        {
            _sourceTextNudgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _sourceTextNudgeTimer.Tick += (_, _) => CommitSourceTextNudge();
        }
        _sourceTextNudgeTimer.Stop();
        _sourceTextNudgeTimer.Start();
        DrawSourceTextFrame();
        return true;
    }

    /// <summary>Writes the arrow presses collected so far. Returns true when there were any.</summary>
    internal bool CommitSourceTextNudge()
    {
        _sourceTextNudgeTimer?.Stop();
        Vector moved = _sourceTextNudge;
        _sourceTextNudge = default;
        if (moved == default) return false;
        MoveSourceText(moved);
        return true;
    }

    /// <summary>True while framed text is being moved and the page has not been rewritten yet.</summary>
    internal bool IsMovingSourceText => _sourceTextDrag is not null || _sourceTextNudge != default;

    /// <summary>Esc: puts text that is being moved back, or drops the frame around it.</summary>
    internal bool CancelSourceText()
    {
        if (!HasSourceText) return false;
        if (!IsMovingSourceText) { ClearSelection(); return true; }
        _sourceTextNudgeTimer?.Stop();
        _sourceTextNudge = default;
        EndSourceTextDrag();
        DrawSourceTextFrame();
        return true;
    }

    /// <summary>A press anywhere writes waiting arrow presses first. One on the pages is used up by that, because
    /// the rewrite replaces the page it landed on.</summary>
    internal bool CommitSourceTextNudgeForPress(object source) =>
        CommitSourceTextNudge() && source is DependencyObject pressed && IsDescendantOf(pressed, PagePreviewPanel);

    private void MoveSourceText(Vector moved)
    {
        if (!HasSourceText || _sourceText is not { } text || SourceTextRect(text) is not { } frame
            || !TryPageGeometry(text.Page, out double pw, out double ph, out double cw, out double ch, out int rotation)) return;
        // The frame is back on the text until the page is rewritten, and stays there when it is not.
        DrawSourceTextFrame();
        if (!SourceTextMove.StaysOnPage(frame, moved, cw, ch)) { SetStatus(Loc("Str_St_TextMoveOffPage")); return; }
        if (SourceTextMove.IsCovered(text.Pick.Region, CoversOnPage(text.Page, pw, ph, cw, ch, rotation)))
        {
            SetStatus(Loc("Str_St_TextMoveCovered"));
            return;
        }
        var (x, y) = SourceTextMove.PageOffset(moved, pw, ph, cw, ch, rotation);
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            SaveTempAndReload(keepAnnotations: true, preserveZoom: true, finalizeSavedFile: path => PdfEngineIntegration.MoveText(path, text.Page, text.Pick, x, y));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            ReportResult(string.Format(Loc("Str_St_TextMoveFailed"), error.Message));
            return;
        }
        finally { Mouse.OverrideCursor = null; }
        ReportResult(Loc("Str_St_TextMoved"));

        if (_doc is not { } document) return;
        var landed = new SourceTextSelection(document, text.Page, text.Pick.Shifted(x, y), text.Line.Shifted(x, y));
        KeepSourceText(landed);
        // The page finishes loading after this returns, and that clears whatever is selected.
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => KeepSourceText(landed));
    }

    // Frames moved text in its new place, unless something else was picked meanwhile or it landed on other text,
    // which a second move would take along.
    private void KeepSourceText(SourceTextSelection landed)
    {
        if (_sourceText is not null || _selectedAnnotation is not null || _selectedSet.Count > 0 || _txtSelActive
            || _isSelecting || _currentTool != EditTool.Select || !ReferenceEquals(landed.Owner, _doc)
            || SelectionPageRuns(landed.Page) is not { } runs
            || SourceTextMove.TextIn(runs, landed.Pick.Region) != landed.Pick.Text) return;
        _sourceText = landed;
        _sourceTextArrows = true;
        DrawSourceTextFrame();
    }

    private IEnumerable<PdfContentBounds> CoversOnPage(int page, double pw, double ph, double cw, double ch, int rotation)
    {
        foreach (RedactionMark mark in _redactMarks.Where(mark => mark.PageIndex == page))
            yield return new PdfContentBounds(mark.Left, mark.Bottom, mark.Right, mark.Top);
        if (!_annotations.TryGetValue(page, out var annotations)) yield break;
        foreach (CoverAnnotation cover in annotations.OfType<CoverAnnotation>())
        {
            var area = RedactionGeometry.CanvasToPage(cover.Bounds, pw, ph, cw, ch, rotation);
            yield return new PdfContentBounds(area.Left, area.Bottom, area.Right, area.Top);
        }
    }

    private void RemoveSourceTextFrame()
    {
        foreach (Rectangle part in _sourceTextFrame) (part.Parent as Canvas)?.Children.Remove(part);
        _sourceTextFrame.Clear();
    }

    private void DrawSourceTextFrame()
    {
        if (_sourceText is { } text && VisibleCanvasForPage(text.Page) is { } canvas) ApplySourceTextFrame(text.Page, canvas);
    }

    /// <summary>Paints the frame, and while the text is being moved a dashed outline where it will land. Called at
    /// the end of every annotation re-render too, which clears the canvas.</summary>
    private void ApplySourceTextFrame(int page, Canvas canvas)
    {
        if (_sourceText is not { } text || text.Page != page) return;
        RemoveSourceTextFrame();
        if (!HasSourceText || SourceTextRect(text) is not { } frame) return;
        double scale = canvas.LayoutTransform is ScaleTransform zoom && zoom.ScaleX > 0.0001 ? 1 / zoom.ScaleX : 1;
        Vector moved = _sourceTextDrag?.Moved ?? _sourceTextNudge;
        Add(frame, dashed: false);
        if (moved != default) Add(Rect.Offset(frame, moved), dashed: true);

        void Add(Rect at, bool dashed)
        {
            at.Inflate(3 * scale, 3 * scale);
            var part = new Rectangle
            {
                Width = at.Width, Height = at.Height, StrokeThickness = 2 * scale, IsHitTestVisible = false,
                Opacity = !dashed && moved != default ? 0.4 : 1
            };
            if (dashed) part.StrokeDashArray = [4, 3];
            part.SetResourceReference(Shape.StrokeProperty, "SelectionAccent");
            Canvas.SetLeft(part, at.X);
            Canvas.SetTop(part, at.Y);
            _sourceTextFrame.Add(part);
            canvas.Children.Add(part);
        }
    }
}
