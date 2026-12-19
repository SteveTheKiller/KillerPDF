using System.IO;
using Engine = KillerPdf.Engine.Documents;
using PdfDocument = KillerPDF.Services.PdfContentDocument;

namespace KillerPDF.Services
{
    /// <summary>One selectable character on a page, in reading order. Coordinates are PDF space
    /// (points, bottom-left origin), matching SearchService and ExtractTextFromRegion.</summary>
    internal readonly struct RunChar(string value, double left, double right, int word, int line,
        int? markedContentId = null, double bottom = double.NaN, double top = double.NaN,
        int sourceStart = -1, int sourceLength = 0, KillerPdf.Engine.Authoring.PdfPoint? penEnd = null)
    {
        public readonly string Value = value;   // engine letters can be multi-char (ligatures)
        public readonly int SourceStart = sourceStart;
        public readonly int SourceLength = sourceLength;
        public readonly double Left = left;
        public readonly double Right = right;
        public readonly double Bottom = bottom;
        public readonly double Top = top;
        public readonly int Word = word;       // ordinal of the word this char belongs to (for word counts / spacing)
        public readonly int Line = line;       // ordinal of the line this char belongs to
        public readonly int? MarkedContentId = markedContentId;   // its tagged-content MCID, for structure reading order
        public readonly KillerPdf.Engine.Authoring.PdfPoint? PenEnd = penEnd;   // where it ends on its baseline, past the ink
    }

    /// <summary>A visual line of text: a contiguous slice of the page's flattened char list plus its
    /// vertical band. Caret positions run 0..N over the flattened chars; a line's End caret is the
    /// next line's Start, so a selection ending at End stops cleanly at the line break.</summary>
    internal sealed class RunLine
    {
        public int Start;               // caret index of the line's first char
        public int Count;
        public double Top;              // PDF space: Top > Bottom
        public double Bottom;
        public double Left;
        public double Right;
        public bool RightToLeft;        // runs leftward across the page: right-to-left text, or left-to-right text upside down
        public KillerPdf.Engine.Documents.PdfWritingDirection WritingDirection;
        public bool Vertical => WritingDirection is KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop
            or KillerPdf.Engine.Documents.PdfWritingDirection.TopToBottom;
        public int End => Start + Count;
    }

    /// <summary>Reading-order text geometry for one page.</summary>
    internal sealed class PageTextRuns
    {
        public double PdfWidth;
        public double PdfHeight;
        public string? NativeSourceText;
        public List<RunChar> Chars = [];
        public List<RunLine> Lines = [];
    }

    /// <summary>
    /// Builds and caches per-page reading-order character runs for flowing text selection (#127).
    /// Word geometry comes from the engine's GetWords - the same source SearchService and the region
    /// text extractor use - so selection quads land exactly where search highlights do. Words are
    /// grouped into lines by vertical overlap and ordered top-to-bottom, then in each line's
    /// detected reading direction.
    /// Known shared limitation: like the search highlights, boxes ignore in-memory page rotation.
    /// Column note: line grouping is by vertical band, so side-by-side columns join into one line;
    /// good enough for v1, revisit with a segmenter if multi-column PDFs bite.
    /// </summary>
    internal sealed class TextRunService
    {
        // Keyed by (path, last-write ticks, page): a resave or temp-reload changes the key, so stale
        // geometry can never serve a newer file. Nulls are cached too - a file engine cannot open
        // should not be re-parsed on every click.
        // A page read under a tab's key is kept apart from one read with none, so a caller without
        // the key never gets the text the key decrypted.
        private readonly Dictionary<(string Path, long Ticks, int Page, bool Keyed), PageTextRuns?> _cache = [];

        // Like the PDF overload, a page whose text cannot be read (a damaged DjVu text layer) has no runs; the Select
        // tool asks on every mouse move, so throwing would raise the crash dialog each time. Cancellation and a
        // retired revision still throw, as their callers expect.
        // A native page is read once per revision: the pages a captured revision already has never change, and each
        // read re-parses the page. A revision that is closed or a caller that is cancelled still throws, as before.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PdfCapturedReadRevision,
            Dictionary<int, PageTextRuns?>> _nativeCache = new();

        public PageTextRuns? GetPage(PdfCapturedReadRevision revision, int pageIdx,
            CancellationToken cancellationToken = default)
        {
            var pages = _nativeCache.GetValue(revision, _ => []);
            lock (pages)
            {
                if (pages.TryGetValue(pageIdx, out var hit) && !revision.IsClosed)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return hit;
                }
            }
            PageTextRuns? runs;
            try { runs = ReadNativePage(revision, pageIdx, cancellationToken); }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or FormatException)
            {
                runs = null;
            }
            lock (pages)
            {
                if (pages.Count > 512) pages.Clear();
                pages[pageIdx] = runs;
            }
            return runs;
        }

        private static PageTextRuns ReadNativePage(PdfCapturedReadRevision revision, int pageIdx,
            CancellationToken cancellationToken)
        {
            using var lease = revision.Rent(cancellationToken);
            var page = lease.ReadNativeTextPage(pageIdx);
            var geometry = revision.GetPageGeometry(pageIdx);
            var runs = new PageTextRuns
                { PdfWidth = geometry.Width, PdfHeight = geometry.Height, NativeSourceText = page.Text };
            int offset = 0, word = 0;
            foreach (var region in page.Regions.OrderBy(region => region.Start))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (region.Start > offset)
                    runs.Chars.Add(new RunChar(page.Text[offset..region.Start], double.NaN, double.NaN, word - 1, 0,
                        sourceStart: offset, sourceLength: region.Start - offset));
                var bounds = region.Bounds;
                runs.Chars.Add(new RunChar(page.Text.Substring(region.Start, region.Length),
                    bounds.Left, bounds.Right, word++, 0, bottom: bounds.Bottom, top: bounds.Top,
                    sourceStart: region.Start, sourceLength: region.Length));
                offset = Math.Max(offset, region.Start + region.Length);
            }
            if (offset < page.Text.Length)
                runs.Chars.Add(new RunChar(page.Text[offset..], double.NaN, double.NaN, word - 1, 0,
                    sourceStart: offset, sourceLength: page.Text.Length - offset));
            return runs;
        }

        public PageTextRuns? GetPage(string path, OpenedProtection? protection, int pageIdx)
        {
            if (string.IsNullOrEmpty(path) || pageIdx < 0) return null;
            long ticks;
            try { ticks = File.GetLastWriteTimeUtc(path).Ticks; }
            catch { return null; }

            var key = (path, ticks, pageIdx, protection is not null);
            if (_cache.TryGetValue(key, out var hit)) return hit;
            if (_cache.Count > 512) _cache.Clear();   // simple cap; entries are tiny but unbounded is unbounded

            PageTextRuns? runs = null;
            try
            {
                using var doc = PdfDocument.Open(path, protection);
                if (pageIdx < doc.NumberOfPages)
                {
                    var page = doc.GetPage(pageIdx + 1);   // The app facade is 1-based
                    runs = Build(page, [.. page.GetWords()]);
                }
            }
            catch { /* encrypted/broken: selection just is not offered on this page */ }

            _cache[key] = runs;
            return runs;
        }

        // #185 helper: see the call site comment. Bands arrive top-to-bottom; the result is the
        // same tuple shape, reordered so the flattened char order reads one column at a time.
        private static List<(List<KillerPdf.Engine.Documents.PdfExtractedWord> Words, double Top, double Bottom)>
            OrderColumnAware(List<(List<KillerPdf.Engine.Documents.PdfExtractedWord> Words, double Top, double Bottom)> bands,
                bool upsideDown)
        {
            if (bands.Count < 2) return bands;

            double textL = double.MaxValue, textR = double.MinValue;
            foreach (var (ws, _, _) in bands)
                foreach (var w in ws)
                {
                    var box = ReadingBox(w, upsideDown);
                    if (box.Left < textL) textL = box.Left;
                    if (box.Right > textR) textR = box.Right;
                }
            double wideW = (textR - textL) * 0.62;   // spans most of the text width = not a column line

            var reordered = new List<(List<KillerPdf.Engine.Documents.PdfExtractedWord>, double, double)>();
            var pending = new List<(List<KillerPdf.Engine.Documents.PdfExtractedWord> Words, double Top, double Bottom, double L, double R)>();

            void Flush()
            {
                if (pending.Count == 0) return;
                // Cluster segments into columns by X-interval overlap (>= half the narrower range).
                var cols = new List<(double L, double R, List<int> Idx)>();
                var byLeft = Enumerable.Range(0, pending.Count).OrderBy(i => pending[i].L).ToList();
                foreach (int i in byLeft)
                {
                    var (Words, Top, Bottom, L, R) = pending[i];
                    int hit = -1;
                    for (int c = 0; c < cols.Count && hit < 0; c++)
                    {
                        double ov = Math.Min(cols[c].R, R) - Math.Max(cols[c].L, L);
                        double minW = Math.Min(cols[c].R - cols[c].L, R - L);
                        if (minW > 0 && ov >= minW * 0.5) hit = c;
                    }
                    if (hit < 0) cols.Add((L, R, [i]));
                    else
                    {
                        var c0 = cols[hit];
                        c0.Idx.Add(i);
                        cols[hit] = (Math.Min(c0.L, L), Math.Max(c0.R, R), c0.Idx);
                    }
                }
                foreach (var (L, R, Idx) in cols.OrderBy(c => c.L))
                    foreach (int i in Idx.OrderByDescending(i => pending[i].Top))
                        reordered.Add((pending[i].Words, pending[i].Top, pending[i].Bottom));
                pending.Clear();
            }

            foreach (var (ws, _, _) in bands)
            {
                var sorted = ws.OrderBy(w => ReadingBox(w, upsideDown).Left).ToList();
                // Split threshold: well past a word space (~0.25em) but below a column gutter.
                double tw = 0; int tn = 0;
                foreach (var w in sorted) { tw += w.BoundingBox.Width; tn += Math.Max(1, w.Text.Length); }
                double gapT = Math.Max(10, (tn > 0 ? tw / tn : 5) * 3);

                var segs = new List<List<KillerPdf.Engine.Documents.PdfExtractedWord>> { new() { sorted[0] } };
                for (int i = 1; i < sorted.Count; i++)
                {
                    if (ReadingBox(sorted[i], upsideDown).Left - ReadingBox(sorted[i - 1], upsideDown).Right > gapT)
                        segs.Add([]);
                    segs[^1].Add(sorted[i]);
                }
                foreach (var sws in segs)
                {
                    double sT = double.MinValue, sB = double.MaxValue, sL = double.MaxValue, sR = double.MinValue;
                    foreach (var w in sws)
                    {
                        var box = ReadingBox(w, upsideDown);
                        if (box.Top > sT) sT = box.Top;
                        if (box.Bottom < sB) sB = box.Bottom;
                        if (box.Left < sL) sL = box.Left;
                        if (box.Right > sR) sR = box.Right;
                    }
                    if (sR - sL >= wideW) { Flush(); reordered.Add((sws, sT, sB)); }
                    else pending.Add((sws, sT, sB, sL, sR));
                }
            }
            Flush();
            return reordered;
        }

        // Splits vertical lines into top-to-bottom sections wherever their Y spans do not touch,
        // keeping the given order inside each section.
        private static List<List<List<KillerPdf.Engine.Documents.PdfExtractedWord>>> VerticalSections(
            List<List<KillerPdf.Engine.Documents.PdfExtractedWord>> lines)
        {
            var sections = new List<(List<List<KillerPdf.Engine.Documents.PdfExtractedWord>> Lines, double Top, double Bottom)>();
            foreach (var line in lines)
            {
                double top = line.Max(w => w.BoundingBox.Top), bottom = line.Min(w => w.BoundingBox.Bottom);
                var members = new List<List<KillerPdf.Engine.Documents.PdfExtractedWord>>();
                for (int i = sections.Count - 1; i >= 0; i--)
                {
                    if (sections[i].Top < bottom || sections[i].Bottom > top) continue;
                    members.InsertRange(0, sections[i].Lines);
                    top = Math.Max(top, sections[i].Top);
                    bottom = Math.Min(bottom, sections[i].Bottom);
                    sections.RemoveAt(i);
                }
                members.Add(line);
                sections.Add((members, top, bottom));
            }
            return [.. sections.OrderByDescending(section => section.Top).Select(section => section.Lines)];
        }

        /// <summary>Rectangle-word and rectangle-rectangle tests made by panel detection on this thread. Tests read it
        /// to bound the work; it has no other use.</summary>
        [ThreadStatic] internal static long PanelWork;

        // Panel detection tests each framing rectangle against the words near it. A page whose rectangle count times
        // word count passes this budget (dense grids, gradients drawn as strips) is read as one panel, so the first
        // hover on it never waits for the pass.
        internal const long PanelWorkBudget = 5_000_000;

        /// <summary>Word-to-cell list inserts made building the word grid on this thread. Tests read it to bound the
        /// work; it has no other use.</summary>
        [ThreadStatic] internal static long GridInsertions;

        // Words bucketed by position once, so a rectangle is tested only against the words in the buckets it covers.
        private sealed class WordGrid
        {
            private readonly Engine.PdfContentBounds[] _bounds;
            private readonly int _size;
            private readonly double _minX, _minY, _cellWidth, _cellHeight;
            private readonly List<int>?[] _cells;
            private readonly int[] _stamp;
            private int _query;

            /// <summary>True when the words would need more cell inserts than the budget allows (words with huge
            /// boxes stacked on one region each land in most cells); no cells are built and Near must not be used.</summary>
            public bool OverBudget { get; }

            /// <summary>Cells and bucket entries the queries have walked so far.</summary>
            public long QueryWork { get; private set; }

            public WordGrid(IReadOnlyList<Engine.PdfExtractedWord> words, long insertBudget)
            {
                _bounds = new Engine.PdfContentBounds[words.Count];
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                for (int index = 0; index < words.Count; index++)
                {
                    var box = _bounds[index] = words[index].BoundingBox;
                    if (!IsFinite(box)) continue;
                    minX = Math.Min(minX, box.Left); maxX = Math.Max(maxX, box.Right);
                    minY = Math.Min(minY, box.Bottom); maxY = Math.Max(maxY, box.Top);
                }
                if (minX > maxX) { minX = minY = 0; maxX = maxY = 1; }
                _size = Math.Clamp((int)Math.Sqrt(words.Count), 1, 256);
                _minX = minX;
                _minY = minY;
                _cellWidth = Math.Max((maxX - minX) / _size, 1e-9);
                _cellHeight = Math.Max((maxY - minY) / _size, 1e-9);
                long inserts = 0;
                for (int index = 0; index < words.Count && inserts <= insertBudget; index++)
                {
                    if (!IsFinite(_bounds[index])) continue;
                    var (x0, x1, y0, y1) = Span(_bounds[index]);
                    inserts += (long)(x1 - x0 + 1) * (y1 - y0 + 1);
                }
                if (inserts > insertBudget) { OverBudget = true; _cells = []; _stamp = []; return; }
                _cells = new List<int>?[_size * _size];
                _stamp = new int[words.Count];
                for (int index = 0; index < words.Count; index++)
                {
                    if (!IsFinite(_bounds[index])) continue;
                    var (x0, x1, y0, y1) = Span(_bounds[index]);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        { (_cells[y * _size + x] ??= []).Add(index); GridInsertions++; }
                }
            }

            private static bool IsFinite(Engine.PdfContentBounds box) =>
                double.IsFinite(box.Left) && double.IsFinite(box.Right)
                && double.IsFinite(box.Bottom) && double.IsFinite(box.Top);

            private int Cell(double value, double origin, double size)
            {
                double at = Math.Floor((value - origin) / size);
                return double.IsNaN(at) ? 0 : (int)Math.Clamp(at, 0, _size - 1);
            }

            private (int X0, int X1, int Y0, int Y1) Span(Engine.PdfContentBounds box) =>
                (Cell(box.Left, _minX, _cellWidth), Cell(box.Right, _minX, _cellWidth),
                    Cell(box.Bottom, _minY, _cellHeight), Cell(box.Top, _minY, _cellHeight));

            /// <summary>The words whose buckets the rectangle covers, each once, in word order.</summary>
            public List<int> Near(Engine.PdfContentBounds rectangle)
            {
                var found = new List<int>();
                int query = ++_query;
                var (x0, x1, y0, y1) = Span(rectangle);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        QueryWork++;
                        if (_cells[y * _size + x] is { } cell)
                        {
                            QueryWork += cell.Count;
                            foreach (int index in cell)
                                if (_stamp[index] != query) { _stamp[index] = query; found.Add(index); }
                        }
                    }
                found.Sort();
                return found;
            }

            public Engine.PdfContentBounds this[int index] => _bounds[index];
        }

        private static Dictionary<Engine.PdfExtractedWord, int> PanelMembership(
            Engine.PdfPageContent page, IReadOnlyList<Engine.PdfExtractedWord> words)
        {
            static bool Contains(Engine.PdfContentBounds outer, Engine.PdfContentBounds inner) =>
                inner.Left >= outer.Left && inner.Right <= outer.Right
                && inner.Bottom >= outer.Bottom && inner.Top <= outer.Top;
            var candidates = new List<(Engine.PdfContentBounds Bounds, string Operator)>();
            foreach (var path in page.Paths)
            {
                if (path.IsClippingPath || path.PaintOperator is not ("S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*")
                    || path.Segments.Count != 1 || path.Segments[0].Operator != "re"
                    || path.Segments[0].Points.Count != 4) continue;
                var bounds = path.BoundingBox;
                if (!double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height)
                    || bounds.Width <= 0 || bounds.Height <= 0) continue;
                var points = path.Segments[0].Points;
                if (Enumerable.Range(0, 4).Any(index =>
                    Math.Abs(points[index].X - points[(index + 1) % 4].X) > .000001
                    && Math.Abs(points[index].Y - points[(index + 1) % 4].Y) > .000001)) continue;
                candidates.Add((bounds, path.PaintOperator));
            }
            var membership = new int[words.Count];
            Array.Fill(membership, -1);
            if (candidates.Count > 0 && (long)candidates.Count * words.Count <= PanelWorkBudget)
                AssignPanels(words, candidates, membership);
            var result = new Dictionary<Engine.PdfExtractedWord, int>(words.Count);
            for (int index = 0; index < words.Count; index++) result.Add(words[index], membership[index]);
            return result;

            static void AssignPanels(IReadOnlyList<Engine.PdfExtractedWord> words,
                List<(Engine.PdfContentBounds Bounds, string Operator)> candidates, int[] membership)
            {
                var grid = new WordGrid(words, PanelWorkBudget);
                if (grid.OverBudget) return;
                var frames = new List<Engine.PdfContentBounds>();
                var held = new Dictionary<Engine.PdfContentBounds, List<int>>();
                foreach (var (bounds, paint) in candidates)
                {
                    long before = grid.QueryWork;
                    var near = grid.Near(bounds);
                    PanelWork += grid.QueryWork - before;
                    if (grid.QueryWork > PanelWorkBudget) return;
                    var inside = new List<int>();
                    bool straddles = false;
                    foreach (int index in near)
                    {
                        var box = grid[index];
                        if (Contains(bounds, box)) inside.Add(index);
                        else if (box.Left < bounds.Right && box.Right > bounds.Left
                            && box.Bottom < bounds.Top && box.Top > bounds.Bottom) { straddles = true; break; }
                    }
                    if (straddles || inside.Count == 0) continue;
                    if (paint is "f" or "F" or "f*")
                    {
                        var first = words[inside[0]];
                        bool vertical = IsVertical(first.Letters[0].WritingDirection);
                        double baseline = vertical ? first.Letters[0].StartBaseLine.X : first.Letters[0].StartBaseLine.Y;
                        bool multipleLines = inside.Skip(1).Select(index => words[index]).Any(word =>
                            word.Letters[0].WritingDirection == first.Letters[0].WritingDirection
                            && Math.Abs((vertical ? word.Letters[0].StartBaseLine.X : word.Letters[0].StartBaseLine.Y) - baseline)
                                > Math.Max(vertical ? first.BoundingBox.Width : first.BoundingBox.Height,
                                    vertical ? word.BoundingBox.Width : word.BoundingBox.Height) * .5);
                        if (!multipleLines) continue;
                    }
                    frames.Add(bounds);
                    held.TryAdd(bounds, inside);
                }
                frames = frames.Distinct().OrderBy(frame => frame.Width * frame.Height).ToList();
                // Framed panels that cross each other are ambiguous and dropped. Sweeping the frames by left edge
                // tests only the pairs that share a horizontal span.
                var ambiguous = new HashSet<Engine.PdfContentBounds>();
                if ((long)frames.Count * frames.Count > 4 * PanelWorkBudget) return;
                var byLeft = frames.OrderBy(frame => frame.Left).ToArray();
                for (int first = 0; first < byLeft.Length; first++)
                    for (int second = first + 1; second < byLeft.Length && byLeft[second].Left < byLeft[first].Right; second++)
                    {
                        PanelWork++;
                        var a = byLeft[first];
                        var b = byLeft[second];
                        if (a.Left < b.Right && a.Right > b.Left && a.Bottom < b.Top && a.Top > b.Bottom
                            && !Contains(a, b) && !Contains(b, a))
                        {
                            ambiguous.Add(a);
                            ambiguous.Add(b);
                        }
                    }
                frames.RemoveAll(ambiguous.Contains);
                // The first frame, smallest first, that holds a word is its panel.
                for (int frame = 0; frame < frames.Count; frame++)
                    foreach (int index in held[frames[frame]])
                        if (membership[index] < 0) membership[index] = frame;
            }
        }

        // Upside-down text runs right to left across the page and its lines climb it. A page with a quarter turn of
        // its own stores labels that stand on end on screen this way (#560).
        private static bool IsUpsideDown(KillerPdf.Engine.Documents.PdfExtractedWord word)
            => word.Letters[0].BaselineDirection.X < -0.5 && !IsVertical(word.Letters[0].WritingDirection);

        // A word's box as its reader sees it: an upside-down word is turned half way round the origin.
        private static KillerPdf.Engine.Documents.PdfContentBounds ReadingBox(
            KillerPdf.Engine.Documents.PdfExtractedWord word, bool upsideDown)
            => upsideDown ? new(-word.BoundingBox.Right, -word.BoundingBox.Top, -word.BoundingBox.Left, -word.BoundingBox.Bottom)
                : word.BoundingBox;

        // Groups words that run across the page into lines, in reading order.
        private static List<(List<KillerPdf.Engine.Documents.PdfExtractedWord> Words, double Top, double Bottom)> LevelLines(
            IEnumerable<KillerPdf.Engine.Documents.PdfExtractedWord> words,
            Dictionary<KillerPdf.Engine.Documents.PdfExtractedWord, int> panels, bool upsideDown)
        {
            // Group words into lines: a word joins a line when its vertical band overlaps the line's
            // band by at least half the smaller height. Bands grow as members join.
            var lineWords = new List<(List<KillerPdf.Engine.Documents.PdfExtractedWord> Words, double Top, double Bottom)>();
            foreach (var w in words)
            {
                var bb = ReadingBox(w, upsideDown);
                double wTop = bb.Top, wBottom = bb.Bottom;
                int found = -1;
                for (int i = 0; i < lineWords.Count; i++)
                {
                    if (panels[lineWords[i].Words[0]] != panels[w]) continue;
                    var (_, lTop, lBottom) = lineWords[i];
                    double overlap = Math.Min(lTop, wTop) - Math.Max(lBottom, wBottom);
                    double minH = Math.Min(lTop - lBottom, wTop - wBottom);
                    if (minH > 0 && overlap >= minH * 0.5) { found = i; break; }
                }
                if (found < 0)
                    lineWords.Add((new List<KillerPdf.Engine.Documents.PdfExtractedWord> { w }, wTop, wBottom));
                else
                {
                    var (Words, Top, Bottom) = lineWords[found];
                    Words.Add(w);
                    lineWords[found] = (Words, Math.Max(Top, wTop), Math.Min(Bottom, wBottom));
                }
            }

            // Reading order: lines top-to-bottom (PDF Y grows upward, so larger Top first).
            // Each line chooses its own horizontal direction so mixed-language pages work too.
            lineWords.Sort((a, b) => b.Top.CompareTo(a.Top));

            // ---- #185: column-aware reading order ----------------------------------------------
            // A Y band spans the whole page, so on a two-column layout every "line" mixed both
            // columns and a drag down one column swept its neighbor. Split each band into segments
            // at column-gutter-sized gaps, cluster narrow segments into columns by X overlap, and
            // emit whole columns left-to-right (top-to-bottom inside each). Wide segments - titles
            // and footers spanning the text width - close the open column section, so a
            // title / two columns / footer page keeps a sane order. A single-column page yields
            // one cluster and comes out in exactly the old order.
            lineWords = OrderColumnAware(lineWords, upsideDown);
            return upsideDown ? [.. lineWords.Select(line => (line.Words, -line.Bottom, -line.Top))] : lineWords;
        }

        private static PageTextRuns Build(KillerPdf.Engine.Documents.PdfPageContent page,
            List<KillerPdf.Engine.Documents.PdfExtractedWord> words)
        {
            var result = new PageTextRuns { PdfWidth = page.Width, PdfHeight = page.Height };
            if (words.Count == 0) return result;
            var panels = PanelMembership(page, words);

            var verticalWords = words.Where(w => IsVertical(w.Letters[0].WritingDirection)).ToList();
            // Drawn spaces on turned lines, which keep apart words that a narrow space puts close.
            var turnedSpaces = verticalWords.Count == 0 ? []
                : page.Letters.Where(l => string.IsNullOrWhiteSpace(l.Value) && IsVertical(l.WritingDirection)).ToList();
            var upsideDownWords = words.Where(IsUpsideDown).ToList();
            var lineWords = LevelLines(words.Except(verticalWords).Except(upsideDownWords), panels, upsideDown: false);

            // Vertical baselines share an X band, not a Y band. Keep their directions separate
            // so crossing or oppositely rotated text cannot become one selectable line.
            var verticalLines = new List<List<KillerPdf.Engine.Documents.PdfExtractedWord>>();
            foreach (var word in verticalWords)
            {
                var bounds = word.BoundingBox;
                var group = verticalLines.FirstOrDefault(line =>
                {
                    if (panels[line[0]] != panels[word]) return false;
                    if (line[0].Letters[0].WritingDirection != word.Letters[0].WritingDirection) return false;
                    double left = line.Min(w => w.BoundingBox.Left);
                    double right = line.Max(w => w.BoundingBox.Right);
                    double overlap = Math.Min(right, bounds.Right) - Math.Max(left, bounds.Left);
                    double thickness = Math.Min(right - left, bounds.Width);
                    // A long gap along the baseline means a separate run in the same column.
                    double gap = Math.Max(bounds.Bottom - line.Max(w => w.BoundingBox.Top),
                        line.Min(w => w.BoundingBox.Bottom) - bounds.Top);
                    if (overlap >= thickness * 0.5 && gap <= thickness * 6) return true;
                    // An underscore's ink sits beside the baseline, outside the letters' band.
                    // A glyph on the same turned baseline still belongs to the line (#560).
                    double em = Math.Max(1, word.Letters[0].PointSize);
                    return gap <= em * 3 && line.Any(w =>
                        Math.Abs(w.Letters[0].StartBaseLine.X - word.Letters[0].StartBaseLine.X) <= em * 0.35);
                });
                if (group is null) verticalLines.Add([word]);
                else group.Add(word);
            }
            // Order parallel lines across their baseline, not by their ink length along it.
            // A counterclockwise paragraph progresses rightward; clockwise text progresses leftward.
            var orderedVertical = verticalLines.OrderByDescending(g => g.Max(w => w.BoundingBox.Top))
                .ThenBy(g => g.Min(w => w.BoundingBox.Left)).ToList();
            foreach (var direction in orderedVertical.Select(g => g[0].Letters[0].WritingDirection).Distinct().ToArray())
            {
                var parallel = orderedVertical.Where(g => g[0].Letters[0].WritingDirection == direction)
                    .OrderBy(g => direction == KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop
                        ? g.Min(w => w.BoundingBox.Left) : -g.Max(w => w.BoundingBox.Right)).ToArray();
                int next = 0;
                for (int i = 0; i < orderedVertical.Count; i++)
                    if (orderedVertical[i][0].Letters[0].WritingDirection == direction)
                        orderedVertical[i] = parallel[next++];
            }
            // Each vertical section reads after every line not wholly below it, so a footer keeps
            // its place. A section stays whole, so its columns never interleave with other lines.
            // The upside-down lines are one such section, since their own order climbs the page.
            var sections = VerticalSections(orderedVertical);
            if (upsideDownWords.Count > 0)
                sections.Insert(0, [.. LevelLines(upsideDownWords, panels, upsideDown: true).Select(line => line.Words)]);
            foreach (var section in sections)
            {
                double sectionBottom = section.Min(group => group.Min(w => w.BoundingBox.Bottom));
                int insertAt = lineWords.FindLastIndex(line => line.Top > sectionBottom) + 1;
                // Top only rises again at a column break, so a rise means the slot is inside a
                // later column. Finish that column first rather than splitting it.
                double[] tops = [.. lineWords.Take(insertAt)
                    .Where(line => !IsVertical(line.Words[0].Letters[0].WritingDirection) && !IsUpsideDown(line.Words[0]))
                    .Select(line => line.Top)];
                bool inLaterColumn = Enumerable.Range(1, Math.Max(0, tops.Length - 1))
                    .Any(i => tops[i] > tops[i - 1]);
                // A line far left of the column is a footer or title, so the column ended. The
                // allowance is wide enough for a first-line indent or a hanging list item.
                while (inLaterColumn && insertAt < lineWords.Count
                    && lineWords[insertAt].Words.Min(w => w.BoundingBox.Left)
                        >= lineWords[insertAt - 1].Words.Min(w => w.BoundingBox.Left) - 36
                    && lineWords[insertAt].Words.Min(w => w.BoundingBox.Left)
                        < lineWords[insertAt - 1].Words.Max(w => w.BoundingBox.Right)
                    && lineWords[insertAt - 1].Words.Min(w => w.BoundingBox.Left)
                        < lineWords[insertAt].Words.Max(w => w.BoundingBox.Right))
                    insertAt++;
                lineWords.InsertRange(insertAt, section.Select(group =>
                    (group, group.Max(w => w.BoundingBox.Top), group.Min(w => w.BoundingBox.Bottom))));
            }

            int wordOrdinal = 0;
            for (int li = 0; li < lineWords.Count; li++)
            {
                var (ws, top, bottom) = lineWords[li];
                bool rtl = IsRightToLeftText(ws.Select(w => w.Text));
                // Upside down, left-to-right text runs leftward across the page and right-to-left text runs rightward.
                bool leftward = rtl != IsUpsideDown(ws[0]);
                var lineDirection = ws[0].Letters[0].WritingDirection;
                ws.Sort(IsVertical(lineDirection)
                    ? lineDirection == KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop
                        ? (a, b) => a.BoundingBox.Bottom.CompareTo(b.BoundingBox.Bottom)
                        : (a, b) => b.BoundingBox.Top.CompareTo(a.BoundingBox.Top)
                    : leftward
                    ? (a, b) => b.BoundingBox.Right.CompareTo(a.BoundingBox.Right)
                    : (a, b) => a.BoundingBox.Left.CompareTo(b.BoundingBox.Left));

                var line = new RunLine
                {
                    Start = result.Chars.Count,
                    Top = top,
                    Bottom = bottom,
                    RightToLeft = leftward,
                    WritingDirection = lineDirection,
                };
                KillerPdf.Engine.Documents.PdfExtractedWord? previousWord = null;
                foreach (var w in ws)
                {
                    if (previousWord is not null && !ContinuesTurnedWord(previousWord, w, lineDirection, turnedSpaces))
                        wordOrdinal++;
                    previousWord = w;
                    var letters = w.Letters.ToList();
                    // Rotated and vertical text advances along Y. Sorting its ink bounds by X
                    // permutes characters according to glyph shape instead of reading order.
                    var direction = letters[0].WritingDirection;
                    if (direction == KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop)
                        letters.Sort((a, b) => a.StartBaseLine.Y.CompareTo(b.StartBaseLine.Y));
                    else if (direction == KillerPdf.Engine.Documents.PdfWritingDirection.TopToBottom)
                        letters.Sort((a, b) => b.StartBaseLine.Y.CompareTo(a.StartBaseLine.Y));
                    else
                        letters.Sort(leftward
                            ? (a, b) => b.BoundingBox.Right.CompareTo(a.BoundingBox.Right)
                            : (a, b) => a.BoundingBox.Left.CompareTo(b.BoundingBox.Left));
                    foreach (var letter in letters)
                    {
                        var g = letter.BoundingBox;
                        result.Chars.Add(new RunChar(letter.Value, g.Left, g.Right, wordOrdinal, li,
                            letter.MarkedContentId, g.Bottom, g.Top, penEnd: letter.EndBaseLine));
                    }
                }
                if (previousWord is not null) wordOrdinal++;
                line.Count = result.Chars.Count - line.Start;
                if (line.Count == 0) continue;
                line.Left = result.Chars.Skip(line.Start).Take(line.Count).Min(c => c.Left);
                line.Right = result.Chars.Skip(line.Start).Take(line.Count).Max(c => c.Right);
                result.Lines.Add(line);
            }
            return result;
        }

        /// <summary>The text of some of a page's words in reading order when any of them is turned or upside down,
        /// or null when they are all level.</summary>
        internal static string? TurnedRegionText(KillerPdf.Engine.Documents.PdfPageContent page,
            List<KillerPdf.Engine.Documents.PdfExtractedWord> words)
        {
            if (!words.Any(word => IsVertical(word.Letters[0].WritingDirection) || IsUpsideDown(word))) return null;
            var runs = Build(page, words);
            return TextForRange(runs, 0, runs.Chars.Count, out _);
        }

        // Schematic labels place each turned glyph on its own, often drawn out of order, so
        // the engine hands back one word per glyph. Glyphs whose cells touch along the
        // baseline read as one word, with no space between them (#560). A drawn space between
        // them keeps them apart, however narrow it is.
        private static bool ContinuesTurnedWord(KillerPdf.Engine.Documents.PdfExtractedWord previous,
            KillerPdf.Engine.Documents.PdfExtractedWord next, KillerPdf.Engine.Documents.PdfWritingDirection direction,
            IReadOnlyList<KillerPdf.Engine.Documents.PdfExtractedLetter> spaces)
        {
            if (!IsVertical(direction)) return false;
            if (spaces.Count > 0)
            {
                // Along the line, between the two words' baselines, and on the same baseline.
                double from = previous.Letters.Min(l => Math.Min(l.StartBaseLine.Y, l.EndBaseLine.Y));
                double to = previous.Letters.Max(l => Math.Max(l.StartBaseLine.Y, l.EndBaseLine.Y));
                double nextFrom = next.Letters.Min(l => Math.Min(l.StartBaseLine.Y, l.EndBaseLine.Y));
                double nextTo = next.Letters.Max(l => Math.Max(l.StartBaseLine.Y, l.EndBaseLine.Y));
                (double low, double high) = to <= nextFrom ? (to, nextFrom)
                    : nextTo <= from ? (nextTo, from) : (double.NaN, double.NaN);
                double baseline = previous.Letters[^1].EndBaseLine.X;
                double across = Math.Max(1, previous.Letters[^1].PointSize) * 0.35;
                foreach (var space in spaces)
                {
                    double middle = (space.StartBaseLine.Y + space.EndBaseLine.Y) / 2;
                    if (middle >= low - 0.01 && middle <= high + 0.01
                        && Math.Abs(space.StartBaseLine.X - baseline) <= across)
                        return false;
                }
            }
            bool up = direction == KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop;
            double previousEnd = up
                ? previous.Letters.Max(l => Math.Max(l.BoundingBox.Top, l.EndBaseLine.Y))
                : previous.Letters.Min(l => Math.Min(l.BoundingBox.Bottom, l.EndBaseLine.Y));
            double nextStart = up
                ? next.Letters.Min(l => Math.Min(l.BoundingBox.Bottom, l.StartBaseLine.Y))
                : next.Letters.Max(l => Math.Max(l.BoundingBox.Top, l.StartBaseLine.Y));
            double gap = up ? nextStart - previousEnd : previousEnd - nextStart;
            double em = Math.Max(1, Math.Min(previous.Letters[^1].PointSize, next.Letters[0].PointSize));
            return gap <= em * 0.22 && gap > -em;
        }

        private static bool IsVertical(KillerPdf.Engine.Documents.PdfWritingDirection direction)
            => direction is KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop
                or KillerPdf.Engine.Documents.PdfWritingDirection.TopToBottom;

        internal static bool IsRightToLeftText(IEnumerable<string> values)
        {
            int rtl = 0, ltr = 0;
            foreach (string value in values)
            {
                foreach (char c in value)
                {
                    if ((c >= '\u0590' && c <= '\u08FF') ||
                        (c >= '\uFB1D' && c <= '\uFDFF') ||
                        (c >= '\uFE70' && c <= '\uFEFF')) rtl++;
                    else if (char.IsLetter(c)) ltr++;
                }
            }
            return rtl > ltr;
        }

        /// <summary>True when the point sits ON text: inside a line's vertical band and within its
        /// horizontal extent (small slop). This is the gate that decides flowing selection vs the
        /// classic marquee - empty page areas must keep the marquee.</summary>
        public static bool IsOverText(PageTextRuns runs, double x, double y)
        {
            if (runs.NativeSourceText is not null)
                return runs.Chars.Any(character => x >= character.Left && x <= character.Right
                    && y >= character.Bottom && y <= character.Top);
            const double slop = 2.0;   // PDF points
            foreach (var line in runs.Lines)
                if (y <= line.Top + slop && y >= line.Bottom - slop &&
                    x >= line.Left - slop && x <= line.Right + slop)
                    return true;
            return false;
        }

        /// <summary>Caret position (0..Chars.Count) nearest a point, browser-style clamping:
        /// above the first line selects from the page start, below the last line to the page end,
        /// between lines snaps to the closer line, beyond a line's ends clamps to its ends.</summary>
        public static int CaretFromPoint(PageTextRuns runs, double x, double y)
        {
            if (runs.NativeSourceText is not null)
            {
                int nearest = -1;
                double distance = double.PositiveInfinity;
                for (int index = 0; index < runs.Chars.Count; index++)
                {
                    var region = runs.Chars[index];
                    if (!double.IsFinite(region.Left) || !double.IsFinite(region.Right)
                        || !double.IsFinite(region.Bottom) || !double.IsFinite(region.Top)) continue;
                    double dx = Math.Max(0, Math.Max(region.Left - x, x - region.Right));
                    double dy = Math.Max(0, Math.Max(region.Bottom - y, y - region.Top));
                    double candidate = dx * dx + dy * dy;
                    if (candidate < distance) { nearest = index; distance = candidate; }
                }
                if (nearest < 0) return 0;
                var atomic = runs.Chars[nearest];
                return x < (atomic.Left + atomic.Right) / 2 ? nearest : nearest + 1;
            }
            if (runs.Lines.Count == 0) return 0;

            RunLine? target = null;
            double bestVertical = double.MaxValue;
            double bestHorizontal = double.MaxValue;
            foreach (var line in runs.Lines)
            {
                double vertical = y > line.Top ? y - line.Top
                    : y < line.Bottom ? line.Bottom - y : 0;
                double horizontal = x < line.Left ? line.Left - x
                    : x > line.Right ? x - line.Right : 0;
                if (line.Vertical) (vertical, horizontal) = (horizontal, vertical);
                if (vertical < bestVertical
                    || (vertical == bestVertical && horizontal < bestHorizontal))
                {
                    bestVertical = vertical;
                    bestHorizontal = horizontal;
                    target = line;
                }
            }
            // Above the first line entirely -> caret 0; below the last -> caret N.
            var first = runs.Lines[0];
            var last = runs.Lines[^1];
            if (target is null) return 0;
            if (target.Vertical)
            {
                bool upward = target.WritingDirection == KillerPdf.Engine.Documents.PdfWritingDirection.BottomToTop;
                for (int i = target.Start; i < target.End; i++)
                {
                    var c = runs.Chars[i];
                    double mid = (c.Bottom + c.Top) / 2;
                    if (upward ? y < mid : y > mid) return i;
                }
                return target.End;
            }
            if (y > first.Top && target == first && x < first.Left) return 0;
            if (y < last.Bottom && target == last && x > last.Right) return runs.Chars.Count;

            if (target.RightToLeft)
            {
                if (x >= target.Right) return target.Start;
                if (x <= target.Left) return target.End;
                for (int i = target.Start; i < target.End; i++)
                {
                    var c = runs.Chars[i];
                    double mid = (c.Left + c.Right) / 2;
                    if (x > mid) return i;
                }
                return target.End;
            }

            if (x <= target.Left) return target.Start;
            if (x >= target.Right) return target.End;
            for (int i = target.Start; i < target.End; i++)
            {
                var c = runs.Chars[i];
                double mid = (c.Left + c.Right) / 2;
                if (x < mid) return i;
            }
            return target.End;
        }

        /// <summary>Returns the caret range of the word under a point, or null when the point is
        /// outside selectable text. Used for conventional double-click word selection.</summary>
        public static (int Start, int End)? WordRangeFromPoint(PageTextRuns runs, double x, double y)
        {
            if (runs.NativeSourceText is not null)
            {
                for (int index = 0; index < runs.Chars.Count; index++)
                {
                    var region = runs.Chars[index];
                    if (x >= region.Left && x <= region.Right && y >= region.Bottom && y <= region.Top)
                        return (index, index + 1);
                }
                return null;
            }
            if (!IsOverText(runs, x, y)) return null;

            int bestIndex = -1;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < runs.Chars.Count; i++)
            {
                RunChar character = runs.Chars[i];
                RunLine line = runs.Lines[character.Line];
                if (y < line.Bottom - 2 || y > line.Top + 2
                    || x < line.Left - 2 || x > line.Right + 2) continue;

                double distance = x < character.Left ? character.Left - x
                    : x > character.Right ? x - character.Right : 0;
                if (line.Vertical)
                {
                    double vertical = y < character.Bottom ? character.Bottom - y
                        : y > character.Top ? y - character.Top : 0;
                    distance = distance * distance + vertical * vertical;
                }
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }
            if (bestIndex < 0) return null;

            int word = runs.Chars[bestIndex].Word;
            int start = bestIndex;
            int end = bestIndex + 1;
            while (start > 0 && runs.Chars[start - 1].Word == word) start--;
            while (end < runs.Chars.Count && runs.Chars[end].Word == word) end++;
            return (start, end);
        }

        /// <summary>Unpadded character bounds, retaining the line band for horizontal and legacy runs.</summary>
        public static KillerPdf.Engine.Documents.PdfContentBounds CharacterBounds(RunChar character, RunLine line)
        {
            bool hasVerticalBounds = line.Vertical && double.IsFinite(character.Bottom)
                && double.IsFinite(character.Top) && character.Bottom <= character.Top;
            return new(character.Left, hasVerticalBounds ? character.Bottom : line.Bottom,
                character.Right, hasVerticalBounds ? character.Top : line.Top);
        }

        /// <summary>Page-space selection bounds shared by painting, highlights and reading ranges.</summary>
        public static List<KillerPdf.Engine.Documents.PdfContentBounds> SelectionBounds(PageTextRuns runs, int start, int end)
        {
            var result = new List<KillerPdf.Engine.Documents.PdfContentBounds>();
            int i = Math.Max(0, start);
            end = Math.Min(end, runs.Chars.Count);
            if (runs.NativeSourceText is not null)
            {
                for (; i < end; i++)
                {
                    var region = runs.Chars[i];
                    if (double.IsFinite(region.Left) && double.IsFinite(region.Right)
                        && double.IsFinite(region.Bottom) && double.IsFinite(region.Top))
                        result.Add(new(region.Left, region.Bottom, region.Right, region.Top));
                }
                return result;
            }
            while (i < end)
            {
                var line = runs.Lines[runs.Chars[i].Line];
                int segEnd = Math.Min(end, line.End);
                var chars = runs.Chars.Skip(i).Take(segEnd - i).ToArray();
                double left = chars.Min(c => c.Left);
                double right = chars.Max(c => c.Right);
                if (line.Vertical)
                {
                    double pad = (line.Right - line.Left) * 0.12;
                    var bounds = chars.Select(c => CharacterBounds(c, line)).ToArray();
                    result.Add(new(left - pad, bounds.Min(c => c.Bottom), right + pad, bounds.Max(c => c.Top)));
                }
                else
                {
                    double pad = (line.Top - line.Bottom) * 0.12;
                    result.Add(new(left, line.Bottom - pad, right, line.Top + pad));
                }
                i = segEnd;
            }
            return result;
        }

        /// <summary>Text for the caret range [start, end): spaces between words, newlines between
        /// lines. Also reports how many distinct words the range touches.</summary>
        public static string TextForRange(PageTextRuns runs, int start, int end, out int wordCount)
        {
            wordCount = 0;
            var sb = new System.Text.StringBuilder();
            int lastWord = -1, lastLine = -1;
            int sourceStart = int.MaxValue, sourceEnd = 0;
            for (int i = Math.Max(0, start); i < Math.Min(end, runs.Chars.Count); i++)
            {
                var c = runs.Chars[i];
                if (runs.NativeSourceText is not null)
                {
                    sourceStart = Math.Min(sourceStart, c.SourceStart);
                    sourceEnd = Math.Max(sourceEnd, c.SourceStart + c.SourceLength);
                }
                else
                {
                    if (lastLine >= 0 && c.Line != lastLine) sb.Append('\n');
                    else if (lastWord >= 0 && c.Word != lastWord) sb.Append(' ');
                    sb.Append(c.Value);
                }
                if (c.Word != lastWord) wordCount++;
                lastWord = c.Word;
                lastLine = c.Line;
            }
            if (runs.NativeSourceText is { } source && sourceStart != int.MaxValue)
            {
                string selected = source[sourceStart..sourceEnd];
                wordCount = 0;
                bool insideWord = false;
                foreach (char character in selected)
                {
                    bool isWord = !char.IsWhiteSpace(character);
                    if (isWord && !insideWord) wordCount++;
                    insideWord = isWord;
                }
                return selected;
            }
            return sb.ToString();
        }
    }
}
