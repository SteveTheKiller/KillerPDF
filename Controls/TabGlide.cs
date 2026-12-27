#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace KillerPDF.Controls
{
    /// <summary>
    /// Tabs that move or close glide to their new places instead of jumping there, on Windows and on Linux. When the
    /// strip's list changes, every tab is still drawn where it was; once the strip has laid itself out again, each one
    /// starts from that spot and slides to its new one. Closing a tab, moving one with the keyboard or a menu and a tab
    /// arriving from elsewhere all go through the list, so this one hook covers them. A new tab fades in. Call
    /// TabGlide.Follow(strip) once, on the ItemsControl that holds the tabs. An app that places the strip itself, as in a title
    /// bar, gives it its new place in the same go as the change to the list.
    ///
    /// A tab the user closes fades out first and leaves the list after that, so the others slide over once it is gone. Wrap
    /// the removal in TabGlide.Close(strip, item, remove), after every question and save.
    ///
    /// A tab being dragged within its strip is left alone: the drag moves its neighbors itself. The glide's transform
    /// is a group, never a bare TranslateTransform, so an app's drag code that takes over any TranslateTransform it finds
    /// on a tab replaces this one instead of animating inside it.
    /// </summary>
    internal static class TabGlide
    {
        internal static void Follow(ItemsControl strip)
        {
            Dictionary<object, Point>? before = null;
            (Point Start, Point End) stood = default;
            var added = new HashSet<object>();
#if !NET48 && !WINDOWS
            // Avalonia tells this first and gives the strip's tabs to their items afterwards, so which tab was whose is kept
            // from the layout before. An item that moves gets a new tab, which hasn't been anywhere yet.
            var last = Tabs(strip);
            strip.LayoutUpdated += (_, _) => last = Tabs(strip);
#endif
            ((INotifyCollectionChanged)strip.Items).CollectionChanged += (_, change) =>
            {
                if (change.Action == NotifyCollectionChangedAction.Reset || !Anim.Enabled || !strip.IsVisible || Dragging(strip)) return;
                bool first = before == null;
                if (first) stood = Ends(strip);
#if NET48 || WINDOWS
                before ??= Places(strip, Tabs(strip));
#else
                before ??= Places(strip, last);
#endif
                if (change.Action == NotifyCollectionChangedAction.Add && change.NewItems != null)
                    foreach (object item in change.NewItems)
                    {
                        // The strip has already made a tab for it, which hasn't been anywhere yet.
                        if (first) before.Remove(item);
                        added.Add(item);
                    }
                strip.LayoutUpdated -= Land;
                strip.LayoutUpdated += Land;
            };

            void Land(object? sender, EventArgs e)
            {
                strip.LayoutUpdated -= Land;
                var from = before;
                before = null;
                var fresh = added.ToList();
                added.Clear();
                if (from == null) return;
                var shift = OwnMove(strip, stood);
                foreach (var (item, tab) in Tabs(strip))
                {
                    if (!from.TryGetValue(item, out var was))
                    {
                        if (fresh.Contains(item)) Appear(strip, item, tab);
                        continue;
                    }
                    if (Anim.Travel <= 0) continue;
                    var now = LaidOut(strip, tab);
                    double dx = was.X + shift.X - now.X, dy = was.Y + shift.Y - now.Y;
                    if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5) continue;
                    Slide(tab, dx, dy);
                }
            }
        }

        private static readonly ConditionalWeakTable<ItemsControl, HashSet<object>> Closing = new();

        /// <summary>
        /// Fades the item's tab out, then calls remove, which takes it out of the strip's list. It is called once, whatever
        /// happens to the tab meanwhile, and at once when animations are off or the tab isn't on screen. The list and the open
        /// tab can change during the fade, so remove looks both up again. When the item is still there afterwards, because the
        /// close was called off, its tab comes back. A second close of a tab that is fading does nothing.
        /// </summary>
        internal static void Close(ItemsControl strip, object item, Action remove)
        {
            var closing = Closing.GetValue(strip, _ => new HashSet<object>());
            if (closing.Contains(item)) return;
            if (!Anim.Enabled || !strip.IsVisible || TabOf(strip, item) is not { IsVisible: true } tab) { remove(); return; }

            closing.Add(item);
            bool clickable = tab.IsHitTestVisible;
            tab.IsHitTestVisible = false;
            var length = Anim.Length();
            tab.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, length)
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            // A clock of its own: the fade's Completed may never come when another animation takes the fade's place.
            var end = new DispatcherTimer(DispatcherPriority.Normal) { Interval = length.TimeSpan };
            end.Tick += (_, _) =>
            {
                end.Stop();
                closing.Remove(item);
                try { remove(); }
                finally
                {
                    // Also for a tab that is gone, as a list can use it again for another item.
                    tab.BeginAnimation(UIElement.OpacityProperty, null);
                    tab.ClearValue(UIElement.OpacityProperty);   // Linux keeps the fade's last value, and a tab closed as it opened is still unseen
                    tab.IsHitTestVisible = clickable;
                }
            };
            end.Start();
        }

        private static UIElement? TabOf(ItemsControl strip, object item)
#if NET48 || WINDOWS
            => strip.ItemContainerGenerator.ContainerFromItem(item) as UIElement;
#else
            => strip.ContainerFromItem(item);
#endif

        private static bool Dragging(ItemsControl strip)
#if NET48 || WINDOWS
            => strip.IsMouseCaptureWithin;
#else
            => Mouse.Captured is Avalonia.Visual held && Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(strip, held);
#endif

        private static List<(object Item, UIElement Tab)> Tabs(ItemsControl strip)
        {
            var tabs = new List<(object, UIElement)>();
            foreach (var item in strip.Items)
                if (item != null && TabOf(strip, item) is { } tab) tabs.Add((item, tab));
            return tabs;
        }

        // A new tab fades in where it is. The fade lets go of the opacity when it ends, as closing and dragging set it too.
        // The next frame lays out the tab's page as well, which can take as long as the whole fade, so the tab waits unseen
        // until that frame is done.
        private static void Appear(ItemsControl strip, object item, UIElement tab)
        {
            tab.Opacity = 0;
            CompositionTarget.Rendering += Wait;
            void Wait(object? sender, EventArgs e)
            {
                CompositionTarget.Rendering -= Wait;
                tab.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Start));
            }
            void Start()
            {
                if (Closing.TryGetValue(strip, out var closing) && closing.Contains(item)) return;
                tab.ClearValue(UIElement.OpacityProperty);
                tab.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Anim.Length())
                { FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        // Where each tab is drawn now, part-way through a glide or a drag's shift included: that is where it starts from.
        private static Dictionary<object, Point> Places(ItemsControl strip, List<(object Item, UIElement Tab)> tabs)
        {
            var places = new Dictionary<object, Point>();
            foreach (var (item, tab) in tabs)
                if (tab.IsVisible) places[item] = tab.TranslatePoint(new Point(), strip);
            return places;
        }

        // Where the strip starts and ends in the window.
        private static (Point Start, Point End) Ends(ItemsControl strip)
        {
            var ground = Ground(strip);
            return (strip.TranslatePoint(new Point(), ground), strip.TranslatePoint(new Point(strip.RenderSize.Width, strip.RenderSize.Height), ground));
        }

        // How far back the strip started before this change, in its own units. Tabs in a title bar end at its right, so there a
        // tab that comes or goes moves the strip's start and hardly its end (an arrow there can come or go too), and the tabs
        // have to start from where they were in the window. A strip whose end moves along was moved by something else, such as a
        // pane that opened beside it, and its tabs slide only within it.
        private static Point OwnMove(ItemsControl strip, (Point Start, Point End) stood)
        {
            var (start, end) = Ends(strip);
            if (Far(start, stood.Start) < 0.5 || Far(end, stood.End) > Far(start, stood.Start) / 2) return new Point();
            return Ground(strip).TranslatePoint(stood.Start, strip);
        }

        private static double Far(Point a, Point b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

        private static UIElement Ground(ItemsControl strip)
#if NET48 || WINDOWS
            => PresentationSource.FromVisual(strip)?.RootVisual as UIElement ?? strip;
#else
            => Avalonia.Controls.TopLevel.GetTopLevel(strip) ?? (UIElement)strip;
#endif

        // Where the tab is laid out, without whatever transform is still on it. A finished glide or drag sets the
        // transform back to null (Anim.EndSlide), so null means nothing is moving it.
        private static Point LaidOut(ItemsControl strip, UIElement tab)
        {
            var at = tab.TranslatePoint(new Point(), strip);
            var moved = tab.RenderTransform?.Value ?? Matrix.Identity;
#if NET48 || WINDOWS
            return new Point(at.X - moved.OffsetX, at.Y - moved.OffsetY);
#else
            return new Point(at.X - moved.M31, at.Y - moved.M32);
#endif
        }

        private static void Slide(UIElement tab, double dx, double dy)
        {
            var move = new TranslateTransform(dx, dy);
            var glide = new TransformGroup { Children = { move } };
            tab.RenderTransform = glide;
            var length = Anim.Length(Anim.RoomMs);
            var x = new DoubleAnimation(dx, 0, length) { EasingFunction = Anim.SlideEase };
            x.Completed += (_, _) => Anim.EndSlide(tab, glide);
            move.BeginAnimation(TranslateTransform.XProperty, x);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, length) { EasingFunction = Anim.SlideEase });
        }
    }
}
