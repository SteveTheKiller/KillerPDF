using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;

namespace KillerPDF;

/// <summary>
/// App Settings (Ctrl+, or the gear under Theme on the rail): every app-wide choice the About card used to carry,
/// in an ordinary dialog. The window only lays the settings out. Shell/AppSettings.cs binds each box to the value it
/// shows and acts on every click. It is a plain window spaced like Insert Pages and Macros (Steve 2026-11-28): the
/// settings sit 8 px in from the window's sides and bottom edge and 6 px under the title, under their
/// headings with no boxes around them, Behavior on the left and Startup on the right, 4 px apart. Each option is a
/// ThemeCheck row, the theme flyout's on/off row, so it lights up under the pointer like every other option row.
/// Behavior also brings back the two prompts a "don't ask again" box can turn off for good: the quit prompt's
/// question about open tabs and the warning that a page will become a picture.
/// </summary>
internal sealed class AppSettingsDialog : Window
{
    internal CheckBox StartupUpdateCheck { get; }
    internal CheckBox WhatsNew { get; }
    internal ComboBox RestoreSession { get; }
    internal CheckBox CloseToTray { get; }
    internal CheckBox ShowShortcuts { get; }
    internal CheckBox LinkConfirm { get; }
    internal CheckBox NoRecent { get; }
    internal CheckBox AskOpenTabs { get; }
    internal CheckBox RasterWarn { get; }
    internal Hyperlink ClearData { get; }

    internal AppSettingsDialog(Window owner)
    {
        Title = "KillerPDF - " + L("Str_Settings_Title");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        UseLayoutRounding = true;
        DialogFrame.Configure(this, owner);

        StartupUpdateCheck = Check("Str_StartupUpdateCheck", "AppSettingsStartupUpdateCheck");
        WhatsNew = Check("Str_WhatsNew_ShowAfterUpdates", "AppSettingsWhatsNew");
        CloseToTray = Check("Str_About_CloseToTray", "AppSettingsCloseToTray");
        CloseToTray.ToolTip = L("Str_About_CloseToTrayHint");
        ShowShortcuts = Check("Str_About_ShowShortcutsInMenus", "AppSettingsShowShortcuts");
        ShowShortcuts.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
            new Binding(nameof(KillerFamily.Layout.ShortcutHints.Enabled))
            {
                Source = KillerFamily.Layout.ShortcutHints.Current,
                Mode = BindingMode.TwoWay
            });
        LinkConfirm = Check("Str_LinkConfirmSetting", "AppSettingsLinkConfirm");
        NoRecent = Check("Str_NoRecentSetting", "AppSettingsNoRecent");
        AskOpenTabs = Check("Str_Settings_AskOpenTabs", "AppSettingsAskOpenTabs");
        RasterWarn = Check("Str_Settings_RasterWarn", "AppSettingsRasterWarn");

        // #502: what a plain launch does with the last session's tabs. Tags are the setting's own values.
        RestoreSession = new ComboBox { FontSize = 11, MinWidth = 84, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        if (owner.TryFindResource("DarkComboBox") is Style comboStyle) RestoreSession.Style = comboStyle;
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "always", Content = L("Str_RestoreSession_Always") });
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "ask", Content = L("Str_RestoreSession_Ask") });
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "never", Content = L("Str_RestoreSession_Never") });
        System.Windows.Automation.AutomationProperties.SetName(RestoreSession, L("Str_RestoreSession"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(RestoreSession, "AppSettingsRestoreSession");
        // The label starts where the boxes and the heading start.
        var restoreRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 0) };
        DockPanel.SetDock(RestoreSession, Dock.Right);
        restoreRow.Children.Add(RestoreSession);
        var restoreLabel = new TextBlock { Text = L("Str_RestoreSession"), FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        restoreLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        restoreLabel.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
        restoreRow.Children.Add(restoreLabel);

        // 8 px from the window's sides to the settings and the buttons, as Insert Pages and Macros.
        var body = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };

        // Behavior and Startup side by side, 4 px apart. Tab runs down the left column, then the right.
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        columns.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Place(columns, Heading("Str_Settings_Behavior"), 0, 0);
        Place(columns, Rows(CloseToTray, ShowShortcuts, LinkConfirm, NoRecent, AskOpenTabs, RasterWarn), 1, 0);
        Place(columns, Heading("Str_Settings_Startup"), 0, 2);
        body.Children.Add(columns);

        // Clear all Data, the window's one destructive action, sits at the left of Close's row, away from it,
        // dim until the pointer is on it.
        ClearData = new Hyperlink(new Run(L("Str_ClearAllData"))) { TextDecorations = null, Cursor = Cursors.Hand };
        var linkStyle = new Style(typeof(Hyperlink));
        linkStyle.Setters.Add(new Setter(TextElement.ForegroundProperty, new DynamicResourceExtension("TextFooter")));
        var hover = new Trigger { Property = ContentElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(TextElement.ForegroundProperty, new DynamicResourceExtension("DangerRed")));
        linkStyle.Triggers.Add(hover);
        ClearData.Style = linkStyle;
        var clearDataText = new TextBlock(ClearData) { FontSize = 11 };
        clearDataText.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
        System.Windows.Automation.AutomationProperties.SetAutomationId(clearDataText, "AppSettingsClearData");

        var close = UiKit.Make(L("Str_DocumentTools_Close"), accent: false);
        close.IsCancel = true;
        close.Click += (_, _) => Close();

        // No footer row: Startup is one row shorter than Behavior, so Clear all Data and Close sit under it, docked to
        // the column's foot. The column is a DockPanel, so if the two ever outgrow Behavior the row grows to fit them
        // instead of drawing them over Restore last session.
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(close, Dock.Right);
        footer.Children.Add(close);
        clearDataText.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(clearDataText);
        // Rows first, then the buttons, so Tab reaches the Startup settings before Close.
        var startup = new DockPanel { LastChildFill = false };
        StackPanel startupRows = Rows(StartupUpdateCheck, WhatsNew, restoreRow);
        DockPanel.SetDock(startupRows, Dock.Top);
        startup.Children.Add(startupRows);
        DockPanel.SetDock(footer, Dock.Bottom);
        startup.Children.Add(footer);
        Place(columns, startup, 1, 2);

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
        Loaded += (_, _) => CloseToTray.Focus();
    }

    // ThemeCheck draws its hover fill from 8 px left of the box's layout edge to 2 px short of its right edge, and the
    // row is only as tall as the box. The family ring, drawn around the layout bounds, started on the box and ran
    // past the fill, so the dots and the fill never lined up. This ring traces the fill's own edge instead.
    private static readonly Style RowFocusStyle = BuildRowFocusStyle();

    private static Style BuildRowFocusStyle()
    {
        var ring = new FrameworkElementFactory(typeof(KillerFamily.Accessibility.FocusRing));
        ring.SetValue(MarginProperty, new Thickness(-8, 0, 2, 0));
        ring.SetValue(KillerFamily.Accessibility.FocusRing.InsetProperty, 0.0);
        var style = new Style(typeof(Control));
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = ring }));
        style.Seal();
        return style;
    }

    private static CheckBox Check(string labelKey, string automationId)
    {
        // The theme flyout's ThemeCheck row: the hover fill and grain reach 4 px past the box on the left. Rows sit
        // flush, their own 4 px padding spacing them, and the label keeps the text color when ticked: the mark
        // carries the accent, as the boxes here always did.
        var box = new CheckBox { Content = new TextBlock { Text = L(labelKey), TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(4, 0, 0, 0) };
        box.SetResourceReference(StyleProperty, "ThemeCheck");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.FocusVisualStyle = RowFocusStyle;
        System.Windows.Automation.AutomationProperties.SetName(box, L(labelKey));
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, automationId);
        return box;
    }

    private static TextBlock Heading(string key)
    {
        TextBlock heading = UiKit.GroupLabel(L(key));
        heading.Margin = new Thickness(0, 0, 0, 5);
        return heading;
    }

    // One column of settings. The rows carry their own spacing.
    private static StackPanel Rows(params FrameworkElement[] rows)
    {
        var box = new StackPanel();
        foreach (FrameworkElement row in rows) box.Children.Add(row);
        return box;
    }

    private static void Place(Grid grid, UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static string L(string key) => Application.Current?.TryFindResource(key) as string ?? key;
}
