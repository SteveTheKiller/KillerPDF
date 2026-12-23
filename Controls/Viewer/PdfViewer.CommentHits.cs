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

        private long _commentHitsChecked;   // when the file was last compared with the comments read from it
        private bool _commentHitsLoading;

        private Canvas? _commentTipCanvas;
        private PdfCommentInfo? _commentTipHit;
        private string? _commentTipText;
        private bool _commentTipOpen;
        private bool _commentTipHooked;
        private System.Windows.Threading.DispatcherTimer? _commentTipDelay;
#if !LINUX
        private ToolTip? _commentTip;
#endif

        /// <summary>
        /// A comment's tooltip follows the pointer (#573): resting on a commented highlight or a note shows what it says,
        /// as a link shows where it goes. The page is one element, so the tip is opened here once the pointer has rested
        /// on a comment for the usual pause, and closed when it reaches another comment, leaves it, presses a button or
        /// a key, scrolls, or the window goes to the back. Nothing is looked up while a button is down or the page is
        /// being panned, so drags stay light, and the file's comments are read on a worker, never on a mouse move.
        /// </summary>
        private void ShowCommentTip(Canvas canvas, MouseEventArgs e)
        {
            HookCommentTip();
            PdfCommentInfo? hit = null;
            bool up = !_isPanning && e.LeftButton == MouseButtonState.Released
#if !LINUX
                && e.MiddleButton == MouseButtonState.Released && e.RightButton == MouseButtonState.Released
#endif
                ;
            if (up && CommentPage(canvas) is int page)
            {
                // A file that cannot be read puts no tip up, and never breaks the pointer's other work.
                try { hit = CommentUnderPointer(page, e.GetPosition(canvas)); }
                catch (Exception error) when (error is not OutOfMemoryException) { hit = null; }
            }
            if (hit is not null && ReferenceEquals(canvas, _commentTipCanvas) && ReferenceEquals(hit, _commentTipHit))
            {
                // Still on the same comment: the tip waits until the pointer rests.
                if (!_commentTipOpen && _commentTipText is not null) { _commentTipDelay!.Stop(); _commentTipDelay.Start(); }
                return;
            }
            HideCommentTip();
            if (hit is null || _commentHits is not { } cached) return;
            _commentTipCanvas = canvas;
            _commentTipHit = hit;
            _commentTipText = CommentHover.Text(cached.Threads, hit);
            if (_commentTipText is null) return;
            if (_commentTipDelay is null)
            {
                _commentTipDelay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _commentTipDelay.Tick += (_, _) => { _commentTipDelay.Stop(); OpenCommentTip(); };
            }
            _commentTipDelay.Start();
        }

        /// <summary>The page a canvas shows, for finding its comments, or null for a canvas that shows none.</summary>
        private int? CommentPage(Canvas canvas) =>
            canvas.Tag is int tagged ? tagged : ReferenceEquals(canvas, _annotationCanvas) ? Math.Max(0, AnnotationCanvasPage) : null;

        /// <summary>The page the shared annotation canvas stands for: the first in the grid, otherwise the current one.</summary>
        private int AnnotationCanvasPage => _viewMode == ViewMode.Grid ? 0 : _currentPage;

        // Everything that moves the page or takes the pointer's attention puts the tip away.
        private void HookCommentTip()
        {
            if (_commentTipHooked) return;
            _commentTipHooked = true;
            this.PreviewMouseWheel += (_, _) => HideCommentTip();
            this.PreviewKeyDown += (_, _) => HideCommentTip();
            this.IsVisibleChanged += (_, _) => HideCommentTip();
            if (Application.Current is not { } app) return;
            app.Deactivated += CommentTipAway;
            this.Unloaded += (_, _) => { HideCommentTip(); app.Deactivated -= CommentTipAway; _commentTipHooked = false; };
        }

        private void CommentTipAway(object? sender, EventArgs e) => HideCommentTip();

        private void OpenCommentTip()
        {
            if (_commentTipCanvas is not { } canvas || _commentTipText is not { } text) return;
            // The page under the tip may have been rebuilt or hidden since the pointer came to rest.
#if LINUX
            if (!canvas.IsEffectivelyVisible || !canvas.IsPointerOver) { HideCommentTip(); return; }
#else
            if (!canvas.IsVisible || !canvas.IsMouseOver) { HideCommentTip(); return; }
#endif
            _commentTipOpen = true;
            // The words go in as a run, so the family tooltip shows them as written: a comment that ends in something
            // like "(Ctrl+S)" is not taken for a shortcut hint and moved or dropped.
            var words = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
            DialogFrame.Runs(words).Add(new System.Windows.Documents.Run(text));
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
            _commentTipHit = null;
            _commentTipText = null;
            _commentTipOpen = false;
        }

        /// <summary>
        /// The comment under the pointer, from the comments already read. The file is compared with them at most once a
        /// second, and a new or changed file is read on a worker: until it is, the pointer finds nothing.
        /// </summary>
        private PdfCommentInfo? CommentUnderPointer(int pageIndex, Point point)
        {
            if (_currentFile is not { } path || NativeDocumentRef is not null) return null;
            if (_commentHits is not { } cached || cached.Path != path)
            {
                LoadCommentHits(path);
                return null;
            }
            if (Environment.TickCount64 - _commentHitsChecked > 1000)
            {
                _commentHitsChecked = Environment.TickCount64;
                var file = new FileInfo(path);
                if (!file.Exists || file.LastWriteTimeUtc != cached.Written || file.Length != cached.Length)
                {
                    LoadCommentHits(path);
                    return null;
                }
            }
            return cached.Comments.Count == 0 ? null : CommentIn(pageIndex, point, OnPage(cached.Comments, pageIndex));
        }

        private async void LoadCommentHits(string path)
        {
            if (_commentHitsLoading) return;
            _commentHitsLoading = true;
            try
            {
                var protection = _protection;
                var read = await Task.Run(() => ReadCommentHits(path, protection));
                if (read is not null && _currentFile == path)
                {
                    _commentHits = read;
                    _commentHitsChecked = Environment.TickCount64;
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException) { System.Diagnostics.Trace.WriteLine(error.Message); }
            finally { _commentHitsLoading = false; }
        }

        /// <summary>The topmost review comment from the file under a canvas point, or null.</summary>
        internal PdfCommentInfo? CommentAtExt(int pageIndex, Point point)
        {
            // EPUB and DjVu books carry no PDF comments.
            if (_currentFile is null || NativeDocumentRef is not null) return null;
            return CommentIn(pageIndex, point, PageComments(pageIndex));
        }

        private PdfCommentInfo? CommentIn(int pageIndex, Point point, IEnumerable<PdfCommentInfo> comments)
        {
            if (!TryCanvasFrame(pageIndex, out var frame)) return null;
            var page = EnsureEngineDocumentSession().Pages[pageIndex];
            const double pad = 2;
            foreach (PdfCommentInfo comment in comments.Reverse())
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
                if (ReadCommentHits(path, _protection) is not { } read) return [];
                cached = read;
                _commentHits = cached;
                _commentHitsChecked = Environment.TickCount64;
            }
            return OnPage(cached.Comments, pageIndex);
        }

        private static IEnumerable<PdfCommentInfo> OnPage(IReadOnlyList<PdfCommentInfo> comments, int pageIndex) =>
            comments.Where(comment => comment.PageIndex == pageIndex && comment.Subtype is not ("Popup" or "Link" or "Widget"));

        // Reads every comment the file carries, with the file's time and length taken first, so a save during the read
        // is seen as a change next time. Safe on a worker: it touches nothing of the viewer's.
        private static (string Path, DateTime Written, long Length, IReadOnlyList<PdfCommentInfo> Comments, IReadOnlyList<PdfCommentThread> Threads)?
            ReadCommentHits(string path, Services.OpenedProtection protection)
        {
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            DateTime written = file.LastWriteTimeUtc;
            long length = file.Length;
            var all = new List<PdfCommentInfo>();
            IReadOnlyList<PdfCommentThread> threads = [];
            void Walk(PdfCommentThread thread)
            {
                all.Add(thread.Comment);
                foreach (PdfCommentThread reply in thread.Replies) Walk(reply);
            }
            try
            {
                threads = PdfEngineIntegration.ReadCommentThreads(path, protection);
                foreach (PdfCommentThread thread in threads) Walk(thread);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // A file whose comments cannot be read still gets the page card.
                all.Clear();
                threads = [];
            }
            return (path, written, length, all, threads);
        }
    }
}
