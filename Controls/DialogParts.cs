using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerPDF;

/// <summary>
/// The pieces KillerPDF's dialogs are built from, so every window reads the same way (the Macros window is the
/// reference). List and editor actions are icons beside what they act on, named in their tooltips. Lists and long
/// text sit in a well that lets the window's texture show through. Dialog confirm buttons (Cancel, Save, Run,
/// Close) stay worded buttons from <see cref="UiKit.Make(object, bool)"/>, on one footer row with any other footer
/// controls on its left. No shadows on buttons.
/// </summary>
internal static class DialogParts
{
    /// <summary>What a drop-down holds as its choice. A list with nothing picked is a mistake in the dialog, so it
    /// says which list that is and nothing is written with a value nobody chose.</summary>
    internal static T Picked<T>(ComboBox list) => list.SelectedItem is T choice ? choice
        : throw new InvalidOperationException("Nothing is picked in " + System.Windows.Automation.AutomationProperties.GetName(list));

    /// <summary>
    /// An icon action: bare until hover (the family's BareButton), named by its tooltip, which the style also gives
    /// screen readers. The automation id is the label key, so tests find it in any language.
    /// </summary>
    internal static Button IconAction(string labelKey, int glyph, RoutedEventHandler click)
    {
        var button = new Button
        {
            Content = Glyph(glyph),
            ToolTip = L(labelKey),
            Padding = new Thickness(7, 5, 7, 5),
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        button.SetResourceReference(FrameworkElement.StyleProperty, "BareButton");
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, labelKey);
        button.Click += click;
        return button;
    }

    /// <summary>An icon with its words beside it, for an action that needs its name in view (it opens another
    /// window, or it is the one thing the dialog is for).</summary>
    internal static Button LabeledAction(string labelKey, int glyph, RoutedEventHandler click)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        TextBlock icon = Glyph(glyph);
        icon.Margin = new Thickness(0, 0, 8, 0);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = L(labelKey), VerticalAlignment = VerticalAlignment.Center });
        var button = new Button
        {
            Content = content,
            ToolTip = L(labelKey),
            Padding = new Thickness(8, 5, 10, 5),
            VerticalAlignment = VerticalAlignment.Center
        };
        button.SetResourceReference(FrameworkElement.StyleProperty, "BareButton");
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, labelKey);
        button.Click += click;
        return button;
    }

    /// <summary>A Segoe MDL2 glyph sized for an icon action. A left or right arrow turns in a right-to-left window.</summary>
    internal static TextBlock Glyph(int codePoint, double size = 14)
    {
        var glyph = new TextBlock
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        KillerPDF.Controls.SideArrow.SetGlyph(glyph, char.ConvertFromUtf32(codePoint));
        return glyph;
    }

    /// <summary>
    /// A heading on the left and action icons on the right, on one line above a list or text. An empty title leaves
    /// only the icons, for a dialog whose title bar already names the list.
    /// </summary>
    internal static DockPanel Header(string title, params Button[] icons)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        // Right-aligned too, so the icons stay on the right when no title takes the rest of the row.
        var strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (Button icon in icons) strip.Children.Add(icon);
        DockPanel.SetDock(strip, Dock.Right);
        row.Children.Add(strip);
        if (title.Length == 0) return row;
        TextBlock label = UiKit.GroupLabel(title);
        label.VerticalAlignment = VerticalAlignment.Bottom;
        label.Margin = new Thickness(0, 0, 8, 4);
        row.Children.Add(label);
        return row;
    }

    /// <summary>
    /// Sets <paramref name="content"/> in a well: the family pane the main window's panes and Customize Shortcuts'
    /// list sit on, in the pane color (which carries Trash Polka's ink) with its edge, rounded corners, film grain
    /// and the pane shadow (Steve 2026-11-26: a half-strength black well read as a flat slab with no grain). A list
    /// or text box inside is made see-through so the pane is what shows. <paramref name="overlay"/>, such as an
    /// empty-list hint, sits on top without taking clicks.
    /// </summary>
    internal static Grid Well(FrameworkElement content, UIElement? overlay = null)
    {
        // WPF's own ListBox template paints a solid system background while the list is disabled, which showed as a
        // white box in Protect Document until Certificate recipients was chosen. A list in a well dims instead.
        if (content is ListBox list) list.Template = SeeThroughList;
        if (content is Control control)
        {
            control.Background = Brushes.Transparent;
            control.BorderThickness = new Thickness(0);
            control.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            if (control.Padding == default) control.Padding = new Thickness(3);
        }
        var layers = new Grid();
        // Grain under the content, as on Customize Shortcuts' pane, so text and selected rows stay crisp.
        var grain = new Border { IsHitTestVisible = false };
        grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
        grain.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
        layers.Children.Add(grain);
        layers.Children.Add(content);
        if (overlay is not null)
        {
            overlay.IsHitTestVisible = false;
            layers.Children.Add(overlay);
        }
        var pane = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = UiKit.RadCard,
            ClipToBounds = true,
            Child = layers
        };
        pane.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
        pane.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
        Grid framed = UiKit.PaneWithShadow(pane);
        // The grain follows the pane's corners, which PaneWithShadow squares on 98SE.
        CornerRadius r = pane.CornerRadius;
        grain.CornerRadius = new CornerRadius(Math.Max(0, r.TopLeft - 1), Math.Max(0, r.TopRight - 1),
            Math.Max(0, r.BottomRight - 1), Math.Max(0, r.BottomLeft - 1));
        return framed;
    }

    private static readonly ControlTemplate SeeThroughList = BuildSeeThroughList();

    private static ControlTemplate BuildSeeThroughList()
    {
        var border = new FrameworkElementFactory(typeof(Border), "Bd");
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
        scroll.SetValue(ScrollViewer.FocusableProperty, false);
        scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        border.AppendChild(scroll);
        var template = new ControlTemplate(typeof(ListBox)) { VisualTree = border };
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "Bd"));
        template.Triggers.Add(disabled);
        template.Seal();
        return template;
    }

    /// <summary>A centered, muted line for an empty well ("No saved macros yet...").</summary>
    internal static TextBlock EmptyHint(string labelKey)
    {
        var hint = new TextBlock
        {
            Text = L(labelKey),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18)
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        return hint;
    }

    /// <summary>
    /// The footer row: <paramref name="left"/> controls (choices, a secondary action) on the left and the worded
    /// confirm buttons on the right, on one line so the dialog wastes no height under its content.
    /// </summary>
    internal static DockPanel Footer(Button[] confirm, params UIElement[] left)
    {
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        StackPanel buttons = UiKit.ButtonRow(confirm);
        buttons.VerticalAlignment = VerticalAlignment.Center;
        buttons.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        var leftSide = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (UIElement element in left)
        {
            if (element is FrameworkElement framework)
            {
                framework.VerticalAlignment = VerticalAlignment.Center;
                if (framework.Margin == default) framework.Margin = new Thickness(0, 0, 18, 0);
            }
            leftSide.Children.Add(element);
        }
        footer.Children.Add(leftSide);
        return footer;
    }

    private static string L(string key) => Application.Current?.TryFindResource(key) as string ?? key;
}
