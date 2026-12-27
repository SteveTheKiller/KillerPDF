#nullable enable
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
#if NET48 || WINDOWS
using LinkPeer = System.Windows.Automation.Peers.AutomationPeer;
using LinkPeerKind = System.Windows.Automation.Peers.AutomationControlType;
#else
using LinkPeer = Avalonia.Automation.Peers.AutomationPeer;
using LinkPeerKind = Avalonia.Automation.Peers.AutomationControlType;
#endif

namespace KillerFamily.Controls
{
    /// <summary>
    /// The footer's text links: the version label, the portable link and the copyright. Each one is its
    /// own target (About, the install dialog, thekiller.net), so each one shows the same two states while
    /// it is pointed at and pressed: the theme's main text color at full opacity under the pointer, with no underline,
    /// and the family's DangerRed while the button is down. No shadow, glow or lift, as on every button.
    ///
    /// Set <c>kfc:FooterLink.IsLink="True"</c> on a TextBlock for the states alone. For a link that
    /// should act like a button, wire <see cref="ClickEvent"/> in code with <see cref="AddClickHandler"/>:
    /// it fires on release, only when the press started on the link and ends on it, and on Enter or
    /// Space while the link has keyboard focus. Never write <c>kfc:FooterLink.Click="Handler"</c> in
    /// XAML: the markup compiler drops an attached event on a static class without an error, so the
    /// link looks alive and does nothing. Setting <see cref="NavigateUriProperty"/> opens that address
    /// on click, and that one is safe in XAML because it is a property.
    ///
    /// A link is a keyboard tab stop. Preview events carry the states, so an element's own mouse
    /// handlers still run unchanged.
    /// COPY THIS FILE INTO THE APP unchanged; it is byte-identical in every app.
    /// </summary>
    public static class FooterLink
    {
        /// <summary>Opacity under the pointer.</summary>
        public const double HoverOpacity = 1.0;

        /// <summary>The resource a link under the pointer takes its color from: the theme's main text, which
        /// stands out from the footer's dimmer gray. A theme without it keeps the footer color at full opacity.</summary>
        public const string HoverBrushKey = "TextBrush";

        /// <summary>Opacity while the mouse button is held on the link, which turns red then.</summary>
        public const double PressedOpacity = 1.0;

        /// <summary>The resource a pressed link takes its color from, and the color when no theme has it.</summary>
        public const string PressedBrushKey = "DangerRed";
        private static readonly Brush PressedFallback =
            (Brush)new SolidColorBrush(Color.FromRgb(0xE0, 0x44, 0x44)).GetAsFrozen();

        public static readonly DependencyProperty IsLinkProperty = DependencyProperty.RegisterAttached(
            "IsLink", typeof(bool), typeof(FooterLink), new PropertyMetadata(false, OnIsLinkChanged));

        public static bool GetIsLink(DependencyObject element) => element.GetValue(IsLinkProperty) is true;
        public static void SetIsLink(DependencyObject element, bool value) => element.SetValue(IsLinkProperty, value);

        public static readonly DependencyProperty NavigateUriProperty = DependencyProperty.RegisterAttached(
            "NavigateUri", typeof(string), typeof(FooterLink), new PropertyMetadata(null, OnNavigateUriChanged));

        public static string? GetNavigateUri(DependencyObject element) => (string?)element.GetValue(NavigateUriProperty);
        public static void SetNavigateUri(DependencyObject element, string? value) => element.SetValue(NavigateUriProperty, value);

        /// <summary>Raised on release when the press started and ended on the link.</summary>
        public static readonly RoutedEvent ClickEvent = EventManager.RegisterRoutedEvent(
            "Click", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(FooterLink));

        public static void AddClickHandler(DependencyObject element, RoutedEventHandler handler)
        {
            if (element is UIElement ui)
            {
                SetIsLink(ui, true);
                ui.AddHandler(ClickEvent, handler);
            }
        }

        public static void RemoveClickHandler(DependencyObject element, RoutedEventHandler handler)
        {
            if (element is UIElement ui) ui.RemoveHandler(ClickEvent, handler);
        }

        // The element's own resting opacity, read the first time the pointer arrives, so the link goes
        // back to whatever the app set (0.75 in every footer) rather than to a value fixed here.
        private static readonly DependencyProperty RestOpacityProperty = DependencyProperty.RegisterAttached(
            "RestOpacity", typeof(double), typeof(FooterLink), new PropertyMetadata(double.NaN));

        /// <summary>That opacity, or null until the pointer has arrived once.</summary>
        private static double? Rest(DependencyObject el) => el.GetValue(RestOpacityProperty) is double rest && !double.IsNaN(rest) ? rest : null;

        /// <summary>How strong the link is while nothing touches it.</summary>
        public static double GetRest(FrameworkElement el) => Rest(el) ?? el.Opacity;

        /// <summary>Changes that, also for a link the mouse was over before. Once it was, its Opacity alone doesn't last.</summary>
        public static void SetRest(FrameworkElement el, double strength)
        {
            if (Rest(el) is null) { el.Opacity = strength; return; }
            el.SetValue(RestOpacityProperty, strength);
            Show(el);
        }

        private static readonly DependencyProperty PressedProperty =DependencyProperty.RegisterAttached(
            "Pressed", typeof(bool), typeof(FooterLink), new PropertyMetadata(false));

        private static readonly DependencyProperty RedIsLocalProperty = DependencyProperty.RegisterAttached(
            "RedIsLocal", typeof(bool), typeof(FooterLink), new PropertyMetadata(false));

        /// <summary>True while the mouse button is held on the link.</summary>
        public static bool IsPressed(DependencyObject element) => element.GetValue(PressedProperty) is true;

        private static void OnIsLinkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement el) return;
            el.MouseEnter -= OnEnter;
            el.MouseLeave -= OnLeave;
            el.PreviewMouseLeftButtonDown -= OnDown;
            el.PreviewMouseLeftButtonUp -= OnUp;
            el.KeyDown -= OnKey;
            if (e.NewValue is not true) { el.ClearValue(UIElement.FocusableProperty); el.ClearValue(FrameworkElement.CursorProperty); return; }
            el.Cursor = Cursors.Hand;
            el.Focusable = true;
            el.MouseEnter += OnEnter;
            el.MouseLeave += OnLeave;
            el.PreviewMouseLeftButtonDown += OnDown;
            el.PreviewMouseLeftButtonUp += OnUp;
            el.KeyDown += OnKey;
        }

        // Enter or Space on a focused link clicks it, as on a button.
        private static void OnKey(object? sender, KeyEventArgs e)
        {
            if (sender is not FrameworkElement link || e.Key is not (Key.Enter or Key.Space) || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            Click(link);
        }

        private static void OnNavigateUriChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not UIElement el) return;
            el.RemoveHandler(ClickEvent, (RoutedEventHandler)Navigate);
            if (e.NewValue is string { Length: > 0 }) AddClickHandler(el, Navigate);
        }

        private static void OnEnter(object sender, MouseEventArgs e)
        {
            var el = (FrameworkElement)sender;
            if (Rest(el) is null) el.SetValue(RestOpacityProperty, el.Opacity);
            Show(el);
        }

        private static void OnLeave(object sender, MouseEventArgs e)
        {
            var el = (FrameworkElement)sender;
            el.SetValue(PressedProperty, false);
            Show(el);
        }

        private static void OnDown(object sender, MouseButtonEventArgs e)
        {
            var el = (FrameworkElement)sender;
            if (Rest(el) is null) el.SetValue(RestOpacityProperty, el.Opacity);
            el.SetValue(PressedProperty, true);
            Show(el);
        }

        private static void OnUp(object sender, MouseButtonEventArgs e)
        {
            var el = (FrameworkElement)sender;
            bool click = IsPressed(el) && el.IsMouseOver;
            el.SetValue(PressedProperty, false);
            Show(el);
            if (click) el.RaiseEvent(new RoutedEventArgs(ClickEvent, el));
        }

        /// <summary>Applies the resting, hover or pressed look.</summary>
        internal static void Show(FrameworkElement el)
        {
            bool pressed = IsPressed(el);
            bool over = el.IsMouseOver || pressed;
            if (Rest(el) is { } rest) el.Opacity = pressed ? PressedOpacity : over ? HoverOpacity : rest;
            if (el is not TextBlock text) return;
            // SetCurrentValue keeps the app's theme reference under the hover or pressed color, and
            // InvalidateProperty hands it back. A link that only inherits its color takes that color as its
            // own value and clears it again.
            bool inherits = ReferenceEquals(text.ReadLocalValue(TextBlock.ForegroundProperty), DependencyProperty.UnsetValue)
                || text.GetValue(RedIsLocalProperty) is true;
            var color = pressed ? el.TryFindResource(PressedBrushKey) as Brush ?? PressedFallback
                : over ? el.TryFindResource(HoverBrushKey) as Brush
                : null;
            if (color != null && inherits) { text.SetValue(RedIsLocalProperty, true); text.Foreground = color; }
            else if (color != null) text.SetCurrentValue(TextBlock.ForegroundProperty, color);
            else if (inherits) { text.ClearValue(RedIsLocalProperty); text.ClearValue(TextBlock.ForegroundProperty); }
            else text.InvalidateProperty(TextBlock.ForegroundProperty);
        }

        /// <summary>Raises <see cref="ClickEvent"/> as a click would: what Enter, Space and UI Automation's
        /// Invoke do on a link.</summary>
        internal static void Click(UIElement el) => el.RaiseEvent(new RoutedEventArgs(ClickEvent, el));

        // No registered handler or a failed shell launch must not take the window down.
        private static void Navigate(object sender, RoutedEventArgs e)
        {
            if (sender is not DependencyObject d || GetNavigateUri(d) is not { Length: > 0 } uri) return;
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            e.Handled = true;
        }
    }

    /// <summary>
    /// The TextBlock a footer link is written with. It draws exactly as a TextBlock; the difference is
    /// what UI Automation sees: a hyperlink named by its text that Invoke clicks, where a plain
    /// TextBlock reads as text a screen reader can't act on. Set <see cref="FooterLink.IsLink"/> on it
    /// as on any TextBlock.
    /// </summary>
    public class LinkText : TextBlock
    {
        protected override LinkPeer OnCreateAutomationPeer() => new LinkTextPeer(this);

        private sealed class LinkTextPeer : TextBlockAutomationPeer, IInvokeProvider
        {
            public LinkTextPeer(LinkText owner) : base(owner) { }

            protected override LinkPeerKind GetAutomationControlTypeCore()
                => LinkPeerKind.Hyperlink;

            protected override string GetClassNameCore() => nameof(LinkText);

            // A link is a control a screen reader stops on, unlike body text.
            protected override bool IsControlElementCore() => true;

            public override object? GetPattern(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

            void IInvokeProvider.Invoke()
            {
                if (!IsEnabled()) throw new System.Windows.Automation.ElementNotEnabledException();
                FooterLink.Click((UIElement)Owner);
            }
        }
    }
}
