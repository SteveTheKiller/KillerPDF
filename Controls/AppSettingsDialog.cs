using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;

namespace KillerPDF;

/// <summary>
/// App Settings (Ctrl+, or the gear under Theme on the rail): every app-wide choice the About card used to carry,
/// in an ordinary dialog. The window only lays the settings out. Shell/AppSettings.cs binds each box to the value it
/// shows and acts on every click. Spacing follows the family dialog rule: the boxes sit 8 px in from the window's
/// sides, headings go above their boxes, boxes side by side are 4 px apart and their content is inset 8 px all round.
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

        // #502: what a plain launch does with the last session's tabs. Tags are the setting's own values.
        RestoreSession = new ComboBox { FontSize = 11, MinWidth = 84, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        if (owner.TryFindResource("DarkComboBox") is Style comboStyle) RestoreSession.Style = comboStyle;
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "always", Content = L("Str_RestoreSession_Always") });
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "ask", Content = L("Str_RestoreSession_Ask") });
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "never", Content = L("Str_RestoreSession_Never") });
        System.Windows.Automation.AutomationProperties.SetName(RestoreSession, L("Str_RestoreSession"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(RestoreSession, "AppSettingsRestoreSession");
        var restoreRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(RestoreSession, Dock.Right);
        restoreRow.Children.Add(RestoreSession);
        var restoreLabel = new TextBlock { Text = L("Str_RestoreSession"), FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        restoreLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        restoreLabel.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
        restoreRow.Children.Add(restoreLabel);

        // 8 px from the window's sides to the boxes and the buttons, as Insert Pages.
        var body = new StackPanel { Margin = new Thickness(8, 6, 8, 16) };

        // Startup and Behavior side by side. Headings share the first row and the boxes the second, so the two
        // boxes are always the same height. Tab runs down the left box, then down the right.
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        columns.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Place(columns, Heading("Str_Settings_Startup"), 0, 0);
        Place(columns, DialogParts.Well(Box(StartupUpdateCheck, WhatsNew, restoreRow)), 1, 0);
        Place(columns, Heading("Str_Settings_Behavior"), 0, 2);
        Place(columns, DialogParts.Well(Box(CloseToTray, ShowShortcuts, LinkConfirm, NoRecent)), 1, 2);
        body.Children.Add(columns);

        // Clear all Data, the window's one destructive action, sits in the footer's left corner away from Close,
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
        body.Children.Add(DialogParts.Footer([close], clearDataText));

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
        Loaded += (_, _) => StartupUpdateCheck.Focus();
    }

    private static CheckBox Check(string labelKey, string automationId)
    {
        CheckBox box = UiKit.CheckBox(L(labelKey));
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

    // 8 all round inside the box, 6 between rows.
    private static StackPanel Box(params FrameworkElement[] rows)
    {
        var box = new StackPanel { Margin = new Thickness(8) };
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0 && rows[i].Margin == default) rows[i].Margin = new Thickness(0, 6, 0, 0);
            box.Children.Add(rows[i]);
        }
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
