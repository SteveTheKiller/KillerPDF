// WPF's BeginAnimation on a timer. Null stops a running animation and leaves the value where it is, unless the
// animation asked for FillBehavior.Stop: that one gives back the value the property held without it, as in WPF.
using System.Runtime.CompilerServices;
using System.Windows.Media.Animation;
using Avalonia.Threading;

namespace KillerFamily.Compat;

internal static class Animator
{
    private static readonly ConditionalWeakTable<object, Dictionary<object, Slide>> Running = new();

    /// <summary>One running animation, and the property's own value under it. A value the code sets while it runs is the new own value.</summary>
    private sealed class Slide(AnimationTimeline line, Action<double> set, Func<object?> read, Action<object?> put)
    {
        internal DispatcherTimer? Timer;
        private object? _held = read(), _shown;
        private bool _moved;
        private void Keep() { if (_moved && read() is var now && !Equals(now, _shown)) _held = now; }
        internal void Show(double at) { Keep(); set(at); _shown = read(); _moved = true; }
        internal void Stop()
        {
            Timer?.Stop();
            if (line.FillBehavior != FillBehavior.Stop || !_moved) return;
            Keep();
            put(_held);
            _moved = false;
        }
    }

    internal static bool IsRunning(object target) => Running.TryGetValue(target, out var running) && running.Count > 0;

    internal static void Run(object target, object key, AnimationTimeline? line, double now, Action<double> set, Func<object?> read, Action<object?> put)
    {
        var running = Running.GetOrCreateValue(target);
        bool replaced = running.Remove(key, out var old);
        old?.Stop();
        if (line == null) return;
        double from = line.Start ?? now;
        var slide = running[key] = new Slide(line, set, read, put);
        // One without a length (animations switched off) is at its end before the next frame, as in WPF. Finish still comes later.
        if (line.Span <= TimeSpan.Zero && line.Delay <= TimeSpan.Zero && !line.AutoReverse && !line.RepeatBehavior.IsForever) slide.Show(line.End);
        else if (line.Start != null || replaced) slide.Show(from);
        bool started = false;
        var delay = line.Delay;
        double runs = line.AutoReverse ? 2 : 1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        slide.Timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Normal, (_, _) =>
        {
            double t = (clock.Elapsed - delay) / line.Span;
            if (t < 0) return;
            if (!started) { started = true; line.Started(); }
            t = Math.Min(runs, t);
            slide.Show(from + (line.End - from) * line.Ease(t > 1 ? 2 - t : t));
            if (t < runs) return;
            if (line.RepeatBehavior.IsForever)
            {
                clock.Restart();
                delay = TimeSpan.Zero;   // the wait is before the first run only
                slide.Show(from);
                return;
            }
            slide.Stop();
            if (running.TryGetValue(key, out var now) && now == slide) running.Remove(key);
            line.Finish();
        });
        slide.Timer.Start();
    }
}

public static class AnimationExtensions
{
    /// <summary>Whether a column is on its way to another width. Unlike WPF's, this is over once the slide has ended.</summary>
    extension(ColumnDefinition column) { public bool HasAnimatedProperties => Animator.IsRunning(column); }
    public static void BeginAnimation(this Avalonia.Controls.Control element, AvaloniaProperty property, AnimationTimeline? slide) =>
        Run(element, property, slide);
    public static void BeginAnimation(this Transform transform, AvaloniaProperty property, AnimationTimeline? slide) =>
        Run(transform, property, slide);
    private static void Run(AvaloniaObject target, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(target, property, slide, target.GetValue(property) is double now ? now : 0, at => target.SetValue(property, at),
            () => target.GetValue(property), held => target.SetValue(property, held));
    public static void BeginAnimation(this ColumnDefinition column, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(column, property, slide, column.ActualWidth, at => column.Width = new GridLength(Math.Max(0, at)),
            () => column.Width, held => column.Width = (GridLength)held!);
    public static void BeginAnimation(this RowDefinition row, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(row, property, slide, row.ActualHeight, at => row.Height = new GridLength(Math.Max(0, at)),
            () => row.Height, held => row.Height = (GridLength)held!);
}
