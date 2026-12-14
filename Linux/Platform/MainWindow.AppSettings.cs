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

    /// <summary>The same for two lists with the same rows.</summary>
    private static void Bind(ComboBox shown, ComboBox value)
    {
        shown.SelectedIndex = value.SelectedIndex;
        void Out(object? _, SelectionChangedEventArgs __) => value.SelectedIndex = shown.SelectedIndex;
        void In(object? _, SelectionChangedEventArgs __) => shown.SelectedIndex = value.SelectedIndex;
        shown.SelectionChanged += Out;
        value.SelectionChanged += In;
        shown.DetachedFromVisualTree += (_, _) => value.SelectionChanged -= In;
    }

    /// <summary>The box that puts shortcuts in menus.</summary>
    internal static void BindShortcutHints(CheckBox shown)
    {
        shown.IsChecked = ShortcutHints.Current.Enabled;
        shown.IsCheckedChanged += (_, _) => ShortcutHints.Current.Enabled = shown.IsChecked == true;
    }
}
