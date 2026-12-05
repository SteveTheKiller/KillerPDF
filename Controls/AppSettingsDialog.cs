using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace KillerPDF;

/// <summary>
/// App Settings (Ctrl+, or the gear under Theme on the rail): every app-wide choice the About card used to carry,
/// in an ordinary dialog. The window only lays the settings out. Shell/AppSettings.cs binds each box to the value it
/// shows and acts on every click. It is a plain window spaced like Insert Pages and Macros (Steve 2026-11-28): the
/// settings sit 8 px in from the window's sides and bottom edge and 6 px under the title, under their
/// headings with no boxes around them, in two balanced columns 4 px apart: Behavior on the left, Startup and Privacy
/// on the right, and one button row under both. Each option is a ThemeCheck row, the theme flyout's on/off row, so it
/// lights up under the pointer like every other option row. Behavior also brings back the two prompts a "don't ask
/// again" box can turn off for good: the quit prompt's question about open tabs and the warning that a page will
/// become a picture. Forget trusted sites brings back the question before a browser PDF downloads from a site the
/// user chose to always open; it and Clear all Data, a red button, sit at the left of Close's row.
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
    internal Button ForgetSites { get; }
    internal Button ClearData { get; }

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

        // Two balanced columns, 4 px apart: Behavior's five rows on the left, Startup's three and Privacy's one on the
        // right, then one button row under both. Tab runs down the left column, then the right, then the buttons.
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        TextBlock privacy = Heading("Str_Settings_Privacy");
        privacy.Margin = new Thickness(0, 8, 0, 5);
        Place(columns, Column(Heading("Str_Settings_Behavior"), Rows(CloseToTray, ShowShortcuts, LinkConfirm, AskOpenTabs, RasterWarn)), 0, 0);
        Place(columns, Column(Heading("Str_Settings_Startup"), Rows(StartupUpdateCheck, WhatsNew, restoreRow), privacy, Rows(NoRecent)), 0, 2);
        body.Children.Add(columns);

        // Forget trusted sites sits with Clear all Data, the other button that wipes saved data. Shell/AppSettings.cs
        // enables it only while a site is trusted.
        ForgetSites = UiKit.Make(L("Str_Settings_ForgetSites"), accent: false);
        System.Windows.Automation.AutomationProperties.SetAutomationId(ForgetSites, "AppSettingsForgetSites");

        // Clear all Data, the window's one destructive action, is a button outlined in the danger red at the left of
        // Close's row, away from Close. It still asks before it deletes anything. Close is the default button.
        ClearData = UiKit.Make(L("Str_ClearAllData"), accent: false);
        System.Windows.Automation.AutomationProperties.SetAutomationId(ClearData, "AppSettingsClearData");
        UiKit.Danger(ClearData);

        var close = UiKit.Make(L("Str_DocumentTools_Close"), accent: true);
        close.IsCancel = true;
        close.Click += (_, _) => Close();

        // One button row under both columns: Forget trusted sites and Clear all Data at the left, 4 px apart, and
        // Close at the right.
        var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(ForgetSites, Dock.Left);
        footer.Children.Add(ForgetSites);
        ClearData.Margin = new Thickness(4, 0, 0, 0);
        DockPanel.SetDock(ClearData, Dock.Left);
        footer.Children.Add(ClearData);
        DockPanel.SetDock(close, Dock.Right);
        footer.Children.Add(close);
        body.Children.Add(footer);

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
        Loaded += (_, _) => CloseToTray.Focus();
    }

    private static CheckBox Check(string labelKey, string automationId)
    {
        // The theme flyout's ThemeCheck row: the hover fill and grain reach 4 px past the box on the left. Rows sit
        // flush, their own 4 px padding spacing them, and the label keeps the text color when ticked: the mark
        // carries the accent, as the boxes here always did.
        var box = new CheckBox { Content = new TextBlock { Text = L(labelKey), TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(4, 0, 0, 0) };
        box.SetResourceReference(StyleProperty, "ThemeCheck");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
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

    // A heading and its rows, stacked.
    private static StackPanel Column(params FrameworkElement[] parts) => Rows(parts);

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
