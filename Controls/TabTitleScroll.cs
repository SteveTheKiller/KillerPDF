using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A tab title too long for its tab (KillerPDF #528). The title fades out over its last few
    /// pixels instead of ending in an ellipsis, and while the pointer is on the tab it scrolls to its
    /// end so the whole name can be read, then slides back when the pointer leaves.
    /// </summary>
    /// <remarks>
    /// Set <c>HoverSource</c> on the title's clip, a ClipToBounds Border whose child is a horizontal
    /// StackPanel holding the title's TextBlock. The StackPanel lays the title out at its full
    /// length; arranged straight in the clip, WPF cuts the text at the clip's width and the scroll
    /// runs out of letters. HoverSource is the whole tab, so hovering the close button scrolls too.
    /// <code>
    /// &lt;Border ClipToBounds="True" local:TabTitleScroll.HoverSource="{Binding ElementName=tabBd}"&gt;
    ///     &lt;StackPanel Orientation="Horizontal"&gt;&lt;TextBlock Text="{Binding Title}"/&gt;&lt;/StackPanel&gt;
    /// &lt;/Border&gt;
    /// </code>
    /// </remarks>
    public static class TabTitleScroll
    {
        private const double FadeWidth = 18;
        private const double PixelsPerSecond = 40;

        public static readonly DependencyProperty HoverSourceProperty = DependencyProperty.RegisterAttached(
            "HoverSource", typeof(UIElement), typeof(TabTitleScroll), new PropertyMetadata(null, OnHoverSourceChanged));

        public static UIElement? GetHoverSource(DependencyObject element) => (UIElement?)element.GetValue(HoverSourceProperty);
        public static void SetHoverSource(DependencyObject element, UIElement? value) => element.SetValue(HoverSourceProperty, value);

        // The clip a hover source scrolls, kept on the source so its mouse handlers can find it.
        private static readonly DependencyProperty ClipProperty = DependencyProperty.RegisterAttached(
            "Clip", typeof(Border), typeof(TabTitleScroll), new PropertyMetadata(null));

        private static void OnHoverSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Border clip) return;
            if (e.OldValue is UIElement old)
            {
                old.MouseEnter -= OnEnter;
                old.MouseLeave -= OnLeave;
                old.ClearValue(ClipProperty);
            }
            clip.SizeChanged -= OnClipSizeChanged;
            if (e.NewValue is not UIElement source) return;
            source.SetValue(ClipProperty, clip);
            source.MouseEnter += OnEnter;
            source.MouseLeave += OnLeave;
            clip.SizeChanged += OnClipSizeChanged;
        }

        private static TextBlock? TitleIn(Border clip) => clip.Child switch
        {
            TextBlock title => title,
            Panel { Children.Count: > 0 } panel => panel.Children[0] as TextBlock,
            _ => null,
        };

        /// <summary>How much of the title the clip hides. The title is laid out at its full length.</summary>
        private static double Overflow(Border clip, TextBlock title) => Math.Max(0, title.ActualWidth - clip.ActualWidth);

        private static void OnClipSizeChanged(object? sender, SizeChangedEventArgs e)
        {
            if (sender is not Border clip || TitleIn(clip) is not TextBlock title) return;
            // A title that is renamed changes its own length, and the clip stays as wide as it was.
            title.SizeChanged -= OnTitleSizeChanged;
            title.SizeChanged += OnTitleSizeChanged;
            Fit(clip, title);
        }

        private static void OnTitleSizeChanged(object? sender, SizeChangedEventArgs e)
        {
            if (sender is TextBlock title && (title.Parent as Border ?? (title.Parent as Panel)?.Parent as Border) is Border clip) Fit(clip, title);
        }

        private static void Fit(Border clip, TextBlock title)
        {
            FollowText(clip, title);
            UpdateFade(clip, title);
            NameInTooltip(clip, title);
            if (GetHoverSource(clip) is not { IsMouseOver: true }) Reset(title, animate: false);
        }

        // The tooltip put on a hover source here, so that only that one is taken off again.
        private static readonly DependencyProperty NamedHereProperty = DependencyProperty.RegisterAttached(
            "NamedHere", typeof(string), typeof(TabTitleScroll), new PropertyMetadata(null));

        /// <summary>
        /// With animations off a cut-off title doesn't scroll, so its tab says the whole name in a tooltip, unless the tab
        /// has a tooltip of its own.
        /// </summary>
        private static void NameInTooltip(Border clip, TextBlock title)
        {
            if (GetHoverSource(clip) is not FrameworkElement source) return;
            bool ours = source.GetValue(NamedHereProperty) is string named && Equals(source.ToolTip, named);
            if (source.ToolTip is not null && !ours) return;
            string? name = !Anim.Enabled && Overflow(clip, title) > 0 ? title.Text : null;
            if (name is null && !ours) return;
            source.ToolTip = name;
            source.SetValue(NamedHereProperty, name);
        }

        /// <summary>
        /// A cut-off title runs the way its own text reads, whatever the window's direction. In a right-to-left
        /// window the clip holds on to the title's right end, which is where an English title finishes, so its
        /// beginning was the part cut off. One that fits keeps the window's direction and its place in the tab.
        /// </summary>
        private static void FollowText(Border clip, TextBlock title)
        {
            if (Overflow(clip, title) > 0 && (KillerPDF.Services.BidiText.ReadsRightToLeft(title.Text) ?? DigitsStartAtRight(title.Text)) is { } rightToLeft)
                clip.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            else
                clip.ClearValue(FrameworkElement.FlowDirectionProperty);
        }

        /// <summary>
        /// Where a title with digits and no letters begins, such as a scan named 2026-12-19 14-30-22, or null when it has
        /// no digits either. Digits run left to right. Only the Arabic ones (U+0660 to U+0669) set each number after the
        /// last from right to left, and a single dot, comma, colon or slash between two digits keeps them one number.
        /// </summary>
        private static bool? DigitsStartAtRight(string? text)
        {
            string name = text ?? "";
            int first = 0, last = name.Length - 1;
            while (first <= last && !char.IsDigit(name[first])) first++;
            while (last > first && !char.IsDigit(name[last])) last--;
            if (first > last) return null;
            if (name[first] < 0x0660 || name[first] > 0x0669) return false;
            for (int i = first; i < last; i++)
                if (!char.IsDigit(name[i]) && !(".,:/".IndexOf(name[i]) >= 0 && char.IsDigit(name[i + 1]))) return true;
            return false;
        }

        /// <summary>
        /// Fades the title's cut-off end, which is the right edge for a title that reads left to right. While it is
        /// scrolled to its end the other edge fades, so the last letters show in full and the hidden start fades instead.
        /// </summary>
        private static void UpdateFade(Border clip, TextBlock title, bool scrolled = false)
        {
            double width = clip.ActualWidth;
            if (width <= FadeWidth || Overflow(clip, title) <= 0)
            {
                clip.OpacityMask = null;
                return;
            }
            double edge = FadeWidth / width;
            var mask = new LinearGradientBrush { StartPoint = KillerPDF.Services.GradientPoint.At(0, 0), EndPoint = KillerPDF.Services.GradientPoint.At(1, 0) };
            mask.GradientStops.Add(new GradientStop(scrolled ? Colors.Transparent : Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, scrolled ? edge : 1 - edge));
            mask.GradientStops.Add(new GradientStop(scrolled ? Colors.Black : Colors.Transparent, 1));
            mask.Freeze();
            clip.OpacityMask = mask;
        }

        private static void OnEnter(object sender, MouseEventArgs e)
        {
            if (sender is not UIElement source || source.GetValue(ClipProperty) is not Border clip || TitleIn(clip) is not TextBlock title) return;
            NameInTooltip(clip, title);
            double overflow = Overflow(clip, title);
            if (overflow <= 0 || !Anim.Enabled) return;
            // The scroll travels exactly the hidden width, so the name's last letter stops at the
            // clip's right edge. The fade moves to the left edge as the scroll starts.
            var slide = new DoubleAnimation(-overflow, TimeSpan.FromSeconds(overflow / PixelsPerSecond))
            {
                BeginTime = TimeSpan.FromMilliseconds(350),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            slide.CurrentStateInvalidated += (s, _) =>
            {
                if (s is Clock { CurrentState: ClockState.Active } && source.IsMouseOver)
                    UpdateFade(clip, title, scrolled: true);
            };
            Shift(title).BeginAnimation(TranslateTransform.XProperty, slide);
        }

#if NET48 || WINDOWS
        /// <summary>
        /// For a card header line (CardBuilder.LineScroll): a second after the clip is shown, a cut-off line
        /// scrolls to its end, holds there, and slides back, so the whole line is read without hovering.
        /// Hovering still scrolls it as a tab title does, and takes over a run in progress.
        /// </summary>
        public static void PlayWhenShown(Border clip)
        {
            clip.Loaded += (_, _) =>
            {
                var wait = new DispatcherTimer(DispatcherPriority.Background, clip.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
                wait.Tick += (_, _) =>
                {
                    wait.Stop();
                    if (!Anim.Enabled) return;
                    if (!clip.IsVisible || TitleIn(clip) is not TextBlock title || GetHoverSource(clip) is { IsMouseOver: true }) return;
                    double overflow = Overflow(clip, title);
                    if (overflow <= 0) return;
                    var there = TimeSpan.FromSeconds(overflow / PixelsPerSecond);
                    var held = there + TimeSpan.FromSeconds(1.5);
                    var trip = new DoubleAnimationUsingKeyFrames();
                    trip.KeyFrames.Add(new EasingDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(there), new SineEase { EasingMode = EasingMode.EaseInOut }));
                    trip.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(held)));
                    trip.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(held + TimeSpan.FromMilliseconds(Anim.ReturnMs)), new SineEase { EasingMode = EasingMode.EaseOut }));
                    // The fade sits on the left edge only while the line rests at its end, as during a hover.
                    bool atEnd = false;
                    trip.CurrentTimeInvalidated += (s, _) =>
                    {
                        if (s is not Clock { CurrentTime: TimeSpan now }) return;
                        bool end = now >= there && now < held;
                        if (end == atEnd) return;
                        atEnd = end;
                        UpdateFade(clip, title, scrolled: end);
                    };
                    Shift(title).BeginAnimation(TranslateTransform.XProperty, trip);
                };
                wait.Start();
            };
        }
#else
        /// <summary>The same trip to the end and back, as three timed steps: Avalonia has no key-framed clock to ask.</summary>
        public static void PlayWhenShown(Border clip) => clip.Loaded += async (_, _) =>
        {
            await System.Threading.Tasks.Task.Delay(1000);
            if (!Anim.Enabled) return;
            if (!clip.IsVisible || TitleIn(clip) is not TextBlock title || GetHoverSource(clip) is { IsMouseOver: true }) return;
            double overflow = Overflow(clip, title);
            if (overflow <= 0) return;
            var there = TimeSpan.FromSeconds(overflow / PixelsPerSecond);
            Shift(title).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-overflow, there) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            await System.Threading.Tasks.Task.Delay(there);
            if (GetHoverSource(clip) is { IsMouseOver: true }) return;
            UpdateFade(clip, title, scrolled: true);
            await System.Threading.Tasks.Task.Delay(1500);
            if (GetHoverSource(clip) is { IsMouseOver: true }) return;
            UpdateFade(clip, title);
            Reset(title, animate: true);
        };
#endif

        private static void OnLeave(object sender, MouseEventArgs e)
        {
            if (sender is not UIElement source || source.GetValue(ClipProperty) is not Border clip || TitleIn(clip) is not TextBlock title) return;
            Reset(title, animate: true);
            UpdateFade(clip, title);
        }

        private static void Reset(TextBlock title, bool animate)
        {
            TranslateTransform shift = Shift(title);
            if (!animate || shift.X == 0)
            {
                shift.BeginAnimation(TranslateTransform.XProperty, null);
                shift.X = 0;
                return;
            }
            shift.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, Anim.Length(Anim.ReturnMs)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
        }

        private static TranslateTransform Shift(TextBlock title)
        {
            if (title.RenderTransform is TranslateTransform { IsFrozen: false } shift) return shift;
            var fresh = new TranslateTransform();
            title.RenderTransform = fresh;
            return fresh;
        }
    }
}
