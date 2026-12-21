using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    // Review comments the PDF carries (a note's icon, a highlight saved by another app) are part of the rendered page,
    // not the markup list, so a right-click finds them by their rectangles. The comments are read once per saved
    // version of the file and kept until the file changes.
    public partial class PdfViewer
    {
        private (string Path, DateTime Written, long Length, IReadOnlyList<PdfCommentInfo> Comments, IReadOnlyList<PdfCommentThread> Threads)? _commentHits;

        private Canvas? _commentTipCanvas;
        private string? _commentTipText;
        private System.Windows.Threading.DispatcherTimer? _commentTipDelay;
#if !LINUX
        private ToolTip? _commentTip;
#endif

        /// <summary>
        /// A comment's tooltip follows the pointer (#573): resting on a commented highlight or a note shows what it says,
        /// as a link shows where it goes. The page is one element, so the tip is opened here after the usual pause and
        /// closed when the pointer reaches another comment, leaves it or presses a button. Nothing is looked up while a
        /// button is down, so drags stay light.
        /// </summary>
        private void ShowCommentTip(Canvas canvas, MouseEventArgs e)
        {
            int page = canvas.Tag is int tagged ? tagged : ReferenceEquals(canvas, _annotationCanvas) ? Math.Max(0, _currentPage) : -1;
            string? text = page >= 0 && e.LeftButton == MouseButtonState.Released
                ? CommentHoverTextExt(page, e.GetPosition(canvas)) : null;
            if (ReferenceEquals(canvas, _commentTipCanvas) && text == _commentTipText) return;
            HideCommentTip();
            if (text is null) return;
            _commentTipCanvas = canvas;
            _commentTipText = text;
            if (_commentTipDelay is null)
            {
                _commentTipDelay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _commentTipDelay.Tick += (_, _) => { _commentTipDelay.Stop(); OpenCommentTip(); };
            }
            _commentTipDelay.Start();
        }

        private void OpenCommentTip()
        {
            if (_commentTipCanvas is not { } canvas || _commentTipText is not { } text) return;
            // The words go in as a run, so the family tooltip shows them as written: a comment that ends in something
            // like "(Ctrl+S)" is not taken for a shortcut hint and moved or dropped.
            var words = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
            words.Inlines.Add(new System.Windows.Documents.Run(text));
#if LINUX
            Avalonia.Controls.ToolTip.SetTip(canvas, words);
            Avalonia.Controls.ToolTip.SetIsOpen(canvas, true);
#else
            _commentTip = new ToolTip { Content = words, PlacementTarget = canvas, Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };
            _commentTip.IsOpen = true;
#endif
        }

        /// <summary>Puts a comment's tooltip away, open or still waiting to open.</summary>
        internal void HideCommentTip()
        {
            _commentTipDelay?.Stop();
#if LINUX
            if (_commentTipCanvas is { } canvas)
            {
                Avalonia.Controls.ToolTip.SetIsOpen(canvas, false);
                Avalonia.Controls.ToolTip.SetTip(canvas, null);
            }
#else
            if (_commentTip is { } tip) tip.IsOpen = false;
            _commentTip = null;
#endif
            _commentTipCanvas = null;
            _commentTipText = null;
        }

        /// <summary>What the comment under a canvas point says, for its tooltip (#573), or null.</summary>
        internal string? CommentHoverTextExt(int pageIndex, Point point) =>
            CommentAtExt(pageIndex, point) is { } hit && _commentHits is { } cached ? CommentHover.Text(cached.Threads, hit) : null;

        /// <summary>The topmost review comment from the file under a canvas point, or null.</summary>
        internal PdfCommentInfo? CommentAtExt(int pageIndex, Point point)
        {
            // EPUB and DjVu books carry no PDF comments.
            if (_currentFile is null || NativeDocumentRef is not null || !TryCanvasFrame(pageIndex, out var frame)) return null;
            var page = EnsureEngineDocumentSession().Pages[pageIndex];
            const double pad = 2;
            foreach (PdfCommentInfo comment in PageComments(pageIndex).Reverse())
            {
                if (comment.Bounds is not { } b) continue;
                // The annotation rectangle is in the page's own space; the canvas starts at the crop box corner.
                Rect area = RedactionGeometry.PageToCanvas(b.Left - page.Left, b.Bottom - page.Bottom, b.Right - page.Left,
                    b.Top - page.Bottom, frame.PdfWidth, frame.PdfHeight, frame.RenderWidth, frame.RenderHeight, frame.Rotation);
                area.Inflate(pad, pad);
                if (area.Contains(point)) return comment;
            }
            return null;
        }

        /// <summary>The selected text as lines in each page's own points, for a comment on it (#573).</summary>
        internal IReadOnlyList<CommentTarget> SelectedTextForCommentExt()
        {
            var targets = new List<CommentTarget>();
            if (!_txtSelHasRange || _doc is null) return targets;
            var color = new KillerPdf.Engine.Authoring.PdfRgbColor(
                _highlightColor.R / 255d, _highlightColor.G / 255d, _highlightColor.B / 255d);
            var (start, end) = OrderedSelection();
            for (int index = start.Page; index <= end.Page; index++)
            {
                if (!TryPageGeometry(index, out double pw, out double ph, out double cw, out double ch, out int rotation)) continue;
                var page = EnsureEngineDocumentSession().Pages[index];
                var lines = new List<PdfContentBounds>();
                foreach (Rect line in SelectionLineRectsForPage(index))
                {
                    var (left, bottom, right, top) = RedactionGeometry.CanvasToPage(line, pw, ph, cw, ch, rotation);
                    if (right - left > 0.5 && top - bottom > 0.5)
                        lines.Add(new PdfContentBounds(left + page.Left, bottom + page.Bottom, right + page.Left, top + page.Bottom));
                }
                if (lines.Count > 0) targets.Add(new CommentTarget(index, lines, color, Math.Max(0.1, _highlightColor.A / 255d)));
            }
            return targets;
        }

        // A popup is the note's open window, not something drawn on the page, so it is never a hit. A link or a form
        // field with a tooltip text has its own menu.
        private IEnumerable<PdfCommentInfo> PageComments(int pageIndex)
        {
            string path = _currentFile!;
            var file = new FileInfo(path);
            if (!file.Exists) return [];
            if (_commentHits is not { } cached || cached.Path != path
                || cached.Written != file.LastWriteTimeUtc || cached.Length != file.Length)
            {
                var all = new List<PdfCommentInfo>();
                IReadOnlyList<PdfCommentThread> threads = [];
                void Walk(PdfCommentThread thread)
                {
                    all.Add(thread.Comment);
                    foreach (PdfCommentThread reply in thread.Replies) Walk(reply);
                }
                try
                {
                    threads = PdfEngineIntegration.ReadCommentThreads(path, _protection);
                    foreach (PdfCommentThread thread in threads) Walk(thread);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // A file whose comments cannot be read still gets the page card.
                    all.Clear();
                    threads = [];
                }
                cached = (path, file.LastWriteTimeUtc, file.Length, all, threads);
                _commentHits = cached;
            }
            return cached.Comments.Where(comment => comment.PageIndex == pageIndex
                && comment.Subtype is not ("Popup" or "Link" or "Widget"));
        }
    }
}
