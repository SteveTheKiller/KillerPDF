using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

// ============================================================
// SHARED FADE / SLIDE
//
// One place for the timing and easing every surface animates with, so the main window, the
// dialogs, the overlays and the rail flyouts all appear the same way. An app that hand-rolls a
// DoubleAnimation per call site ends up with four durations and three easings, which reads as
// four different products.
//
// THIS IS THE CANONICAL COPY (consolidated 2026-08-08). Every app carries a byte-identical
// copy of this file - only the namespace line differs - so a diff against this file IS the
// drift check. It replaced five copies that had each grown a different subset: the kit shipped
// no fade-out at all, so KillerNotes invented FadeOutAndClose and KillerPDF invented
// FadeOut(element, done) independently, while KillerScan, KillerShell and Killendar closed
// every dialog with no fade. When something here needs to change, change it HERE first, then
// re-copy into every app.
//
// COPY THIS FILE INTO THE APP and change the namespace - it is a plain static helper with no
// dependencies. Usage:
//
//     Loaded += (_, _) => Anim.FadeIn(RootBorder);      // a dialog, on its root Border
//     Anim.SlideInX(flyout, -12);                       // a rail flyout, gliding out of the rail
//
// The dialog's root Border must start at Opacity="0" in XAML, or the first frame paints solid
// before the animation takes over and the fade is a flicker rather than a fade.
//
// Two fade-outs, for two shapes of close:
//   - FadeOutAndClose(window, ref flag): call from an OnClosing override; it cancels that close,
//     fades the whole window, then closes for real. The default for a Window. A DialogResult the
//     window was closed with survives: WPF resets it to null whenever a close is canceled, so the
//     close after the fade gives it again.
//   - FadeOut(element, done): fades a named element and runs a callback. For a dialog that does
//     more than close once it's gone, such as the file picker (FileDialog.OnClosing).
// ============================================================
namespace KillerPDF.Controls
{
    internal static class Anim
    {
        // How long each kind of motion takes, in milliseconds. These are KillerPDF's, and every app moves at them: use the
        // name through Length(), never a number of your own. A new kind of motion gets its name here first.

        /// <summary>Fading in or out: dialogs, menus, cards, overlays, Find and notices.</summary>
        public const int FadeMs = 150;

        /// <summary>A sidebar, toolbar or panel folding away and coming back, with everything beside it moving along (FoldEase).</summary>
        public const int FoldMs = 280;

        /// <summary>A part sliding in over or beside the page: the hidden rail, a split pane (SlideEase).</summary>
        public const int SlideMs = 160;

        /// <summary>One theme or accent fading into the next.</summary>
        public const int ThemeMs = 180;

        /// <summary>A card's tiles moving to new places, and the accent colors coming out beside the themes.</summary>
        public const int TileMs = 170;

        /// <summary>Tabs or rail icons making room for the one that is dragged, and that one settling where it is dropped.</summary>
        public const int RoomMs = 140, SettleMs = 120;

        /// <summary>A search box growing out of its button.</summary>
        public const int GrowMs = 140;

        /// <summary>A card's drawer coming out. It goes back in FadeMs.</summary>
        public const int DrawerMs = 180;

        /// <summary>A color dot growing under the mouse.</summary>
        public const int HoverMs = 100;

        /// <summary>A key on the keyboard map rising under the mouse, and going back down.</summary>
        public const int LiftMs = 90, LowerMs = 130;

        /// <summary>A long name that was scrolling going back to its start.</summary>
        public const int ReturnMs = 250;

        /// <summary>Starts and ends slowly, for a part that folds away and comes back.</summary>
        public static EasingFunctionBase FoldEase => new CubicEase { EasingMode = EasingMode.EaseInOut };

        /// <summary>Starts at once and ends slowly, for everything else that moves.</summary>
        public static EasingFunctionBase SlideEase => new CubicEase { EasingMode = EasingMode.EaseOut };

        private static bool _enabled = true;

        /// <summary>False turns every animation into an instant change, because the user turned animations off in the app's
        /// Settings (AnimationSwitch.cs). It is the only thing an animation asks: never the system's own animation setting.</summary>
        public static bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
#if NET48 || WINDOWS
                // Drop-downs and tooltips are faded in by WPF itself, which reads these two (Controls.xaml, PopupFade).
                if (Application.Current is not { } app) return;
                app.Resources["PopupFade"] = app.Resources[SystemParameters.ToolTipPopupAnimationKey] =
                    value ? System.Windows.Controls.Primitives.PopupAnimation.Fade : System.Windows.Controls.Primitives.PopupAnimation.None;
#else
                KillerFamily.Compat.ContextMenu.Fades = value;
#endif
            }
        }

        /// <summary>How fast motion runs: 2 is twice as fast, 0.5 half. An app sets it from its settings.</summary>
        public static double Speed = 1;

        /// <summary>How far things glide, as a share of their full distance. 0 keeps the fades and drops the
        /// glides, for a subtler feel.</summary>
        public static double Travel = 1;

        /// <summary>A motion's length at the current speed, or none at all while motion is off.</summary>
        public static Duration Length(double ms = FadeMs)
            => new(TimeSpan.FromMilliseconds(Enabled && Speed > 0 ? ms / Speed : 0));

        /// <summary>Fades an element's opacity from 0 to 1 over FadeMs with an ease-out curve.</summary>
        public static void FadeIn(UIElement element)
        {
            element.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, Length())
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
        }

        /// <summary>Fade plus a vertical glide from dy px to rest (positive dy = up from below). For a card or a
        /// menu rising out of whatever opened it.</summary>
        public static void SlideInY(UIElement element, double dy)
        {
            FadeIn(element);
            dy *= Travel;
            if (dy == 0 || !Enabled) return;
            var tt = new TranslateTransform(0, dy);
            element.RenderTransform = tt;
            var a = new DoubleAnimation(dy, 0, Length(FadeMs + 30))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            a.Completed += (_, _) => EndSlide(element, tt);
            tt.BeginAnimation(TranslateTransform.YProperty, a);
        }

#if NET48 || WINDOWS
        // WPF only: class handlers and the menu template do not exist on Linux, whose menus carry their own fade.
        private static bool _menusFollowed;

        /// <summary>
        /// Every context menu and card the app opens fades in at the app's motion settings, in the place where it stays.
        /// Call once at startup. The menu template's own fade (Controls.xaml, the MenuRoot storyboard) is what runs for an
        /// app that never calls this.
        /// </summary>
        public static void FollowMenus()
        {
            if (_menusFollowed) return;
            _menusFollowed = true;
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) =>
                {
                    var menu = (System.Windows.Controls.ContextMenu)sender;
                    if (menu.Template?.FindName("MenuRoot", menu) is not UIElement root) return;
                    // After the template's own fade has started on this Loaded, so this one replaces it, and ahead of
                    // the next frame.
                    root.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send, new Action(() => FadeIn(root)));
                }));
        }
#endif

        /// <summary>Fades an element out to 0 and calls <paramref name="done"/> when it lands.
        /// EaseIn mirrors FadeIn's EaseOut, so the surface accelerates away as smoothly as it
        /// arrived. Windows use this to fade before actually closing; without it a dialog that
        /// fades in vanishes instantly, which reads as a glitch.</summary>
        public static void FadeOut(UIElement element, Action done)
        {
            var a = new DoubleAnimation(element.Opacity, 0, Length())
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            };
            // With animations off the fade has no length, and one that starts right after another may never raise Completed.
            // The callback comes after this call either way: a caller may be in the middle of closing.
            if (Enabled) a.Completed += (_, _) => done?.Invoke();
            element.BeginAnimation(UIElement.OpacityProperty, a);
            if (!Enabled) element.Dispatcher.BeginInvoke(new Action(() => done?.Invoke()));
        }

        /// <summary>
        /// Fades a window out and then closes it for real. Call from an OnClosing override, or
        /// wire it to a close button; it returns true if it took over the close, in which case
        /// the caller must cancel this one and do nothing else.
        ///
        /// Driven per composition frame rather than with a DoubleAnimation, so the fade ends in the close
        /// itself and can't leave a window that is invisible and still open.
        /// </summary>
        public static bool FadeOutAndClose(Window window, ref bool alreadyFaded)
        {
            // Closed again while it's fading: a Cancel button does that by itself, right after its own click.
            // That close waits for the fade too, or Cancel would cut it short and OK wouldn't.
            if (_leaving.ContainsKey(window)) return true;
            if (alreadyFaded || !window.IsLoaded || window.Opacity <= 0.01 || !Enabled) return false;
            double length = Length().TimeSpan.TotalMilliseconds;
            alreadyFaded = true;
            _leaving[window] = window.DialogResult;

            // Release FadeIn's animation FIRST. It is a DoubleAnimation with the default
            // FillBehavior.HoldEnd, so it keeps holding Opacity after it finishes - and a held
            // animation outranks a local value, which means every per-frame write below would be
            // silently discarded and the window would sit at full opacity until the timer closed it.
            window.BeginAnimation(UIElement.OpacityProperty, null);
            window.Opacity = 1;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            double from = window.Opacity;
            void Tick(object? sender, EventArgs e)
            {
                double t = clock.Elapsed.TotalMilliseconds / length;
                if (t >= 1)
                {
                    CompositionTarget.Rendering -= Tick;
                    window.Opacity = 0;
                    // Off the render callback before closing: tearing the window down inside a
                    // Rendering handler reenters composition.
                    //
                    // Hand foreground back to the owner BEFORE the teardown. This close is
                    // deferred to a dispatcher callback with no input message behind it, and
                    // Win32 is free to ignore the activation it would otherwise do for us when
                    // an owned window is destroyed. With an owner chain (main window -> modeless
                    // pad -> modal dialog) nothing reclaimed foreground on the way back out and
                    // the MAIN window sank behind other applications. Activating first means the
                    // window being destroyed is not the foreground one, so there is nothing to
                    // hand off. For a modal child the owner is Win32-disabled (ShowDialog
                    // disables the thread's windows without touching WPF's IsEnabled, so it
                    // cannot be tested for here) and Activate is a harmless no-op; WPF's own
                    // dialog teardown re-enables and reactivates that case.
                    window.Dispatcher.BeginInvoke(new Action(() => FinishFadeClose(window)));
                    return;
                }
                window.Opacity = from * (1 - t * t);   // quadratic ease-in, mirrors FadeIn
            }
            CompositionTarget.Rendering += Tick;
            return true;
        }

        // The windows that are fading out right now, each with the answer it was closed with. WPF forgets a
        // DialogResult when the close it started is held, so the close after the fade gives it again.
        [ThreadStatic] private static System.Collections.Generic.Dictionary<Window, bool?>? _leavingHere;
        private static System.Collections.Generic.Dictionary<Window, bool?> _leaving => _leavingHere ??= new();

        /// <summary>The close that follows the fade. A close the window's own OnClosing cancels
        /// (an unsaved-changes prompt answered Cancel) leaves the window open, so it comes back at
        /// full opacity instead of sitting there invisible.</summary>
        internal static void FinishFadeClose(Window window)
        {
            bool? answer = _leaving.TryGetValue(window, out var given) ? given : null;
            _leaving.Remove(window);
            Window? owner = window.Owner;
            if (owner != null && owner.IsVisible) owner.Activate();
            bool closed = false;
            EventHandler onClosed = (_, _) => closed = true;
            window.Closed += onClosed;
            try { if (answer != null && window.IsVisible) window.DialogResult = answer; else window.Close(); }
            finally { window.Closed -= onClosed; }
            if (!closed) window.Opacity = 1;
        }

        /// <summary>Clears the glide's transform when it lands, unless a newer glide has already
        /// replaced it on the same element.</summary>
        internal static void EndSlide(UIElement element, Transform mine)
        {
            if (ReferenceEquals(element.RenderTransform, mine)) element.RenderTransform = null;
        }

        /// <summary>Fade plus a horizontal glide from dx px to rest (negative dx = in from
        /// the left). Used by the rail flyouts so they read as sliding out of the rail.</summary>
        public static void SlideInX(UIElement element, double dx)
        {
            FadeIn(element);
            dx *= Travel;
            if (dx == 0 || !Enabled) return;
            var tt = new TranslateTransform(dx, 0);
            element.RenderTransform = tt;
            var a = new DoubleAnimation(dx, 0, Length())
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            // Clear the transform when it lands: a RenderTransform left in place on a laid-out
            // element is a permanent extra composition layer for no benefit.
            a.Completed += (_, _) => EndSlide(element, tt);
            tt.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }
}
