// WPF's BeginAnimation on a timer. Null stops a running animation and leaves the value where it is.
using System.Runtime.CompilerServices;
using System.Windows.Media.Animation;
using Avalonia.Threading;

namespace KillerFamily.Compat;

internal static class Animator
{
    private static readonly ConditionalWeakTable<object, Dictionary<object, DispatcherTimer>> Running = new();

    internal static void Run(object target, object key, AnimationTimeline? slide, double now, Action<double> set)
    {
        var running = Running.GetOrCreateValue(target);
        if (running.Remove(key, out var old)) old.Stop();
        if (slide == null) return;
        double from = slide.Start ?? now;
        if (slide.Start is { } start) set(start);
        bool started = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        running[key] = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Normal, (s, _) =>
        {
            double t = (clock.Elapsed - slide.Delay) / slide.Span;
            if (t < 0) return;
            if (!started) { started = true; slide.Started(); }
            t = Math.Min(1, t);
            set(from + (slide.End - from) * slide.Ease(t));
            if (t < 1) return;
            if (slide.RepeatBehavior.IsForever)
            {
                clock.Restart();
                set(from);
                return;
            }
            ((DispatcherTimer)s!).Stop();
            slide.Finish();
        });
        running[key].Start();
    }
}

public static class AnimationExtensions
{
    public static void BeginAnimation(this Avalonia.Controls.Control element, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(element, property, slide, element.GetValue(property) is double now ? now : 0, at => element.SetValue(property, at));
    public static void BeginAnimation(this Transform transform, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(transform, property, slide, transform.GetValue(property) is double now ? now : 0, at => transform.SetValue(property, at));
    public static void BeginAnimation(this ColumnDefinition column, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(column, property, slide, column.ActualWidth, at => column.Width = new GridLength(Math.Max(0, at)));
    public static void BeginAnimation(this RowDefinition row, AvaloniaProperty property, AnimationTimeline? slide) =>
        Animator.Run(row, property, slide, row.ActualHeight, at => row.Height = new GridLength(Math.Max(0, at)));
}
