// App Settings is Shell/AppSettings.cs. Its boxes follow a value that outlives the window, and here a box is told both ways by hand.
using KillerFamily.Layout;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    /// <summary>Two boxes that always show the same thing. The one that stays lets go when the window closes.</summary>
    private static void Bind(CheckBox shown, CheckBox value)
    {
        shown.IsChecked = value.IsChecked;
        void Out(object? _, RoutedEventArgs __) => value.IsChecked = shown.IsChecked;
        void In(object? _, RoutedEventArgs __) => shown.IsChecked = value.IsChecked;
        shown.IsCheckedChanged += Out;
        value.IsCheckedChanged += In;
        shown.DetachedFromVisualTree += (_, _) => value.IsCheckedChanged -= In;
    }

    /// <summary>The box that puts shortcuts in menus.</summary>
    internal static void BindShortcutHints(CheckBox shown)
    {
        shown.IsChecked = ShortcutHints.Current.Enabled;
        shown.IsCheckedChanged += (_, _) => ShortcutHints.Current.Enabled = shown.IsChecked == true;
    }
}
