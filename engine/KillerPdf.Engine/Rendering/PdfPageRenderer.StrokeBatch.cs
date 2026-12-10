using System.Runtime.ExceptionServices;

namespace KillerPdf.Engine.Rendering;

public sealed partial class PdfPageRenderer
{
    /// <summary>
    /// Outlines and rasterizes a run of plain strokes across the render's worker threads, then
    /// paints their masks one by one in content order. Every stroke keeps its own mask, so each
    /// pixel receives exactly the paints a serial render gives it, in the same order.
    /// </summary>
    private sealed class StrokeBatch(RasterSurface pixels, RasterFrame frame, int parallelism,
        StrokeBatch.Pools pools, CancellationToken cancellationToken) : IDisposable
    {
        // Bound the work and the masks held at once independently of the content: a run flushes
        // after this many strokes or this much estimated mask area, and a stroke larger than the
        // per-stroke limit is painted on its own. A run too short to repay starting the workers
        // is painted on the calling thread, stroke by stroke.
        private const int MaximumStrokes = 4096;
        private const long MaximumPendingPixels = 16L * 1024 * 1024;
        private const long MaximumStrokePixels = 1024L * 1024;
        private const int MinimumParallelStrokes = 32;
        private readonly List<PendingStroke> _pending = [];
        private readonly List<byte[]> _clipCoverage = [];
        private long _pendingPixels;

        /// <summary>
        /// Mask buffers shared by every stroke run of one render. A full run returns thousands of
        /// masks at once, more than the shared pools keep idle, so the render keeps its own until
        /// it ends.
        /// </summary>
        internal sealed class Pools
        {
            private MaskBuffers? _buffers;

            internal MaskBuffers Buffers => _buffers ??= new MaskBuffers(
                new PdfScratchBufferPool<byte>(32 * 1024 * 1024, largerBucketSearch: 2, maximumIdleCount: MaximumStrokes),
                new PdfScratchBufferPool<int>(4 * 1024 * 1024, maximumIdleCount: MaximumStrokes));
        }

        private readonly record struct PendingStroke(IReadOnlyList<List<Point>> Paths, Color Color, double Alpha,
            double LineWidth, RendererLineCap LineCap, RendererLineJoin LineJoin, double MiterLimit,
            RendererBlendMode BlendMode, IReadOnlyList<ClipRegion> Clips, bool AlphaIsShape,
            bool StrokeAdjust, Matrix Transform);

        internal bool HasPending => _pending.Count > 0;

        /// <summary>Operators that neither paint nor read the page, so a pending run can stay pending.</summary>
        internal static bool Keeps(string op) => op is "m" or "l" or "c" or "v" or "y" or "h" or "re"
            or "S" or "s" or "n" or "W" or "W*" or "q" or "Q" or "cm" or "w" or "J" or "j" or "M"
            or "d" or "i" or "ri" or "g" or "rg" or "k" or "G" or "RG" or "K"
            or "cs" or "CS" or "sc" or "scn" or "SC" or "SCN";

        /// <summary>
        /// Paints the pending run before a clip mask that one of its strokes is clipped by goes
        /// back to its pool. Clip masks never change while they are alive.
        /// </summary>
        internal void FlushBeforeClipRelease(CoverageMask? released)
        {
            if (_pending.Count == 0 || released?.Coverage is not { } coverage) return;
            // Shared-array views have the same lifetime as their owning mask.
            foreach (byte[] held in _clipCoverage)
                if (ReferenceEquals(held, coverage))
                {
                    Flush();
                    return;
                }
        }

        /// <summary>
        /// Queues an opaque, normally blended stroke on a plain RGB page. Returns false when the
        /// stroke must be painted now, after a flush. A stroke whose subpaths nothing else holds, such
        /// as a dash pattern's freshly made ones, passes ownsPaths so the batch keeps them uncopied.
        /// </summary>
        internal bool TryAdd(RasterSurface surface, IReadOnlyList<List<Point>> paths, GraphicsState state,
            double lineWidth, bool ownsPaths = false)
        {
            if (parallelism <= 1 || !ReferenceEquals(surface, pixels)) return false;
            Color color = state.PaintStroke;
            if (pixels.PreciseRgb is not null || pixels.Ink is not null || pixels.RgbProfile is not null
                || pixels.HasRgbSpotShadow || pixels.GroupAlpha is not null || pixels.GroupShape is not null
                || !(state.StrokeAlpha >= 1) || state.GraphicsSoftMask is not null || state.Knockout is not null
                || state.StrokePattern is not null || color.SpotName is not null
                || state.BlendMode is not (RendererBlendMode.Normal or RendererBlendMode.Compatible))
                return false;
            if (color.DoesNotPaint) return true;
            if (EstimatedPixels(paths, lineWidth, state) is not long area || area > MaximumStrokePixels)
                return false;
            // Remember the clip buffers the run reads, so their release paints the run first.
            IReadOnlyList<ClipRegion> clips = state.Clips;
            for (int index = 0; index < clips.Count; index++)
                if (clips[index].Mask.Coverage is { } coverage && !_clipCoverage.Contains(coverage))
                    _clipCoverage.Add(coverage);
            // The content loop reuses its subpath lists once the stroke returns.
            var saved = new List<Point>[paths.Count];
            for (int index = 0; index < saved.Length; index++)
                saved[index] = ownsPaths || paths[index] is ZeroLengthDash ? paths[index] : new List<Point>(paths[index]);
            _pending.Add(new PendingStroke(saved, color, state.StrokeAlpha, lineWidth, state.LineCap, state.LineJoin,
                state.MiterLimit, state.BlendMode, clips, state.AlphaIsShape, state.StrokeAdjust,
                state.Transform));
            _pendingPixels += area;
            if (_pending.Count >= MaximumStrokes || _pendingPixels >= MaximumPendingPixels) Flush();
            return true;
        }

        // A generous bound on the stroke mask's area, used only to limit memory held at once.
        private long? EstimatedPixels(IReadOnlyList<List<Point>> paths, double lineWidth, GraphicsState state)
        {
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            foreach (List<Point> path in paths)
                foreach (Point point in path)
                {
                    if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) return null;
                    minX = Math.Min(minX, point.X);
                    maxX = Math.Max(maxX, point.X);
                    minY = Math.Min(minY, point.Y);
                    maxY = Math.Max(maxY, point.Y);
                }
            if (minX > maxX) return 0;
            // An unequal transform stretches the pen up to its longest axis, and a miter join
            // reaches out to the miter limit times the half width.
            Matrix user = state.Transform;
            double pen = Math.Max(lineWidth, state.LineWidth * Math.Max(
                Math.Sqrt(user.A * user.A + user.B * user.B), Math.Sqrt(user.C * user.C + user.D * user.D)));
            double reach = Math.Max(pen * Math.Max(frame.ScaleX, frame.ScaleY), 1)
                * Math.Max(state.MiterLimit, 1.5) + 2;
            double area = ((maxX - minX) * frame.ScaleX + reach * 2) * ((maxY - minY) * frame.ScaleY + reach * 2);
            return double.IsFinite(area) && area < 1e15 ? (long)area : null;
        }

        internal void Flush()
        {
            int count = _pending.Count;
            if (count == 0) return;
            (int, int, int, int) bounds = (pixels.Left, pixels.Top, pixels.Right, pixels.Bottom);
            if (count < MinimumParallelStrokes)
            {
                try
                {
                    foreach (PendingStroke stroke in _pending)
                    {
                        CoverageMask mask = Rasterize(stroke, bounds, null);
                        try
                        {
                            PaintCoverage(pixels, frame.Width, mask, stroke.Color, stroke.Alpha, stroke.BlendMode,
                                stroke.Clips, null, null, cancellationToken, stroke.AlphaIsShape);
                        }
                        finally
                        {
                            mask.Return();
                        }
                    }
                }
                finally
                {
                    Clear();
                }
                return;
            }
            var masks = new CoverageMask?[count];
            var failures = new Exception?[count];
            MaskBuffers buffers = pools.Buffers;
            try
            {
                Parallel.For(0, count, new ParallelOptions
                {
                    MaxDegreeOfParallelism = parallelism,
                    CancellationToken = cancellationToken
                }, index =>
                {
                    try
                    {
                        masks[index] = Rasterize(_pending[index], bounds, buffers);
                    }
                    catch (Exception error)
                    {
                        failures[index] = error;
                    }
                });
                // A stroke that failed to rasterize fails after every earlier stroke was painted,
                // as it would in a serial render.
                int painted = Array.FindIndex(failures, failure => failure is not null);
                if (painted < 0) painted = count;
                PaintBands(masks, painted);
                if (painted < count) ExceptionDispatchInfo.Capture(failures[painted]!).Throw();
            }
            finally
            {
                foreach (CoverageMask? mask in masks) mask?.Return();
                Clear();
            }
        }

        private void Clear()
        {
            _pending.Clear();
            _clipCoverage.Clear();
            _pendingPixels = 0;
        }

        private CoverageMask Rasterize(PendingStroke stroke, (int, int, int, int) bounds, MaskBuffers? buffers) =>
            RasterizeStroke(stroke.Paths, stroke.LineWidth, stroke.LineCap, stroke.LineJoin, stroke.MiterLimit,
                frame, rent: true, bounds: bounds, strokeAdjust: stroke.StrokeAdjust,
                userTransform: stroke.Transform, buffers: buffers);

        // Each band of rows replays the run in content order and paints only its own rows, so
        // every pixel receives the same paints in the same order on exactly one thread. Bands
        // are small enough that the rows a worker is painting stay in cache.
        private void PaintBands(CoverageMask?[] masks, int count)
        {
            int rows = pixels.Bottom - pixels.Top;
            if (count == 0 || rows <= 0) return;
            int bands = Math.Min(parallelism * 8, rows);
            int bandRows = (rows + bands - 1) / bands;
            var failures = new Exception?[bands];
            Parallel.For(0, bands, new ParallelOptions { MaxDegreeOfParallelism = parallelism }, band =>
            {
                int bandTop = pixels.Top + band * bandRows, bandBottom = Math.Min(pixels.Bottom, bandTop + bandRows);
                try
                {
                    for (int index = 0; index < count && bandTop < bandBottom; index++)
                    {
                        CoverageMask mask = masks[index]!;
                        if (mask.Bottom <= bandTop || mask.Top >= bandBottom) continue;
                        PendingStroke stroke = _pending[index];
                        PaintCoverage(pixels, frame.Width, mask, stroke.Color, stroke.Alpha, stroke.BlendMode,
                            stroke.Clips, null, null, cancellationToken, stroke.AlphaIsShape, bandTop, bandBottom);
                    }
                }
                catch (Exception error)
                {
                    failures[band] = error;
                }
            });
            cancellationToken.ThrowIfCancellationRequested();
            if (Array.Find(failures, failure => failure is not null) is { } first)
                ExceptionDispatchInfo.Capture(first).Throw();
        }

        public void Dispose()
        {
            if (!cancellationToken.IsCancellationRequested) Flush();
            Clear();
        }
    }
}
