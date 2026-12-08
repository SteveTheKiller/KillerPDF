using System.Windows;
using System.Windows.Controls;

namespace KillerPDF.Services
{
    internal static partial class LayoutDirection
    {
        private static bool _installed;

        /// <summary>The direction of the language in use (LocaleManager.Current).</summary>
        internal static FlowDirection Current => For(LocaleManager.CultureFor(LocaleManager.Current));

        /// <summary>
        /// Call once at startup. Every window takes the language's direction as it loads. Menus and
        /// tooltips are top-level windows of their own that do not inherit it from the element they
        /// open on, so each takes it as it opens. A language switch turns the windows already open.
        /// </summary>
        internal static void Install()
        {
            if (_installed) return;
            _installed = true;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) => Apply(sender as FrameworkElement)));
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler((sender, _) => Apply(sender as FrameworkElement)));
            EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent,
                new RoutedEventHandler((sender, _) => Apply(sender as FrameworkElement)));
            LocaleManager.LocaleChanged += ApplyToOpenWindows;
        }

        private static void Apply(FrameworkElement? element)
        {
            if (element is null) return;
            var direction = Current;
            if (element.FlowDirection != direction) element.FlowDirection = direction;
        }

        private static void ApplyToOpenWindows()
        {
            if (Application.Current is not { } app) return;
            foreach (Window window in app.Windows) Apply(window);
        }
    }
}
