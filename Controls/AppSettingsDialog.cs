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
    internal CheckBox Animations { get; }
    internal ComboBox StartTool { get; }
    internal ComboBox CommentMode { get; }
    internal TextBox CommentName { get; }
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
        Animations = Check("Str_Settings_Animations", "AppSettingsAnimations");

        // #502: what a plain launch does with the last session's tabs. Tags are the setting's own values.
        RestoreSession = new ComboBox { FontSize = 11, MinWidth = 84, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        if (owner.TryFindResource("DarkComboBox") is Style comboStyle) RestoreSession.Style = comboStyle;
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "always", Content = L("Str_RestoreSession_Always") });
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "ask", Content = L("Str_RestoreSession_Ask") });
        RestoreSession.Items.Add(new ComboBoxItem { Tag = "never", Content = L("Str_RestoreSession_Never") });
        System.Windows.Automation.AutomationProperties.SetName(RestoreSession, L("Str_RestoreSession"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(RestoreSession, "AppSettingsRestoreSession");
        DockPanel restoreRow = Labeled("Str_RestoreSession", RestoreSession);
        restoreRow.Margin = new Thickness(0, 2, 0, 0);

        // #574: the tool a PDF opens with. Tags are the setting's own values.
        StartTool = new ComboBox { FontSize = 11, MinWidth = 84, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        StartTool.SetResourceReference(StyleProperty, "DarkComboBox");
        StartTool.Items.Add(new ComboBoxItem { Tag = Services.StartTool.Select, Content = L("Str_Lbl_Select") });
        StartTool.Items.Add(new ComboBoxItem { Tag = Services.StartTool.Hand, Content = L("Str_Lbl_Hand") });
        StartTool.SelectionChanged += (_, _) => StartToolChosen();
        System.Windows.Automation.AutomationProperties.SetName(StartTool, L("Str_Settings_StartTool"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(StartTool, "AppSettingsStartTool");
        DockPanel startToolRow = Labeled("Str_Settings_StartTool", StartTool);
        startToolRow.Margin = new Thickness(0, 2, 0, 0);

        // 8 px from the window's sides to the settings and the buttons, as Insert Pages and Macros.
        var body = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };

        // Two columns, 4 px apart: Behavior's seven rows on the left, Startup's three and Privacy's one on the
        // right, then one button row under both. Tab runs down the left column, then the right, then the buttons.
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        TextBlock privacy = Heading("Str_Settings_Privacy");
        privacy.Margin = new Thickness(0, 8, 0, 5);
        Place(columns, Column(Heading("Str_Settings_Behavior"), Rows(CloseToTray, ShowShortcuts, LinkConfirm, AskOpenTabs, RasterWarn, Animations, startToolRow)), 0, 0);
        Place(columns, Column(Heading("Str_Settings_Startup"), Rows(StartupUpdateCheck, WhatsNew, restoreRow), privacy, Rows(NoRecent)), 0, 2);
        body.Children.Add(columns);

        // The name on new comments, in the same two columns: which name on the left, the name itself on the right. The
        // name box is always there, so choosing never moves the buttons.
        TextBlock comments = Heading("Str_DocumentTools_Comments");
        comments.Margin = new Thickness(0, 8, 0, 5);
        body.Children.Add(comments);
        CommentMode = new ComboBox { FontSize = 11, MinWidth = 84, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        CommentMode.SetResourceReference(StyleProperty, "DarkComboBox");
        CommentMode.Items.Add(new ComboBoxItem { Tag = Services.CommentName.Account, Content = L("Str_Settings_CommentName_Account") });
        CommentMode.Items.Add(new ComboBoxItem { Tag = Services.CommentName.Own, Content = L("Str_Settings_CommentName_Own") });
        CommentMode.Items.Add(new ComboBoxItem { Tag = Services.CommentName.None, Content = L("Str_Comments_NoAuthor") });
        CommentMode.SelectionChanged += (_, _) => CommentModeChosen();
        System.Windows.Automation.AutomationProperties.SetName(CommentMode, L("Str_Settings_CommentName"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(CommentMode, "AppSettingsCommentMode");
        DockPanel modeRow = Labeled("Str_Settings_CommentName", CommentMode);
        CommentName = UiKit.Field();
        CommentName.Height = 22;
        CommentName.Padding = new Thickness(6, 0, 6, 0);
        CommentName.MaxLength = 128;
        CommentName.VerticalAlignment = VerticalAlignment.Center;
        CommentName.VerticalContentAlignment = VerticalAlignment.Center;
        CommentName.IsEnabledChanged += (_, _) => CommentName.Opacity = CommentName.IsEnabled ? 1 : 0.5;
        CommentName.TextChanged += (_, _) => CommentNameTyped();
        System.Windows.Automation.AutomationProperties.SetName(CommentName, L("Str_Settings_CommentName_Own"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(CommentName, "AppSettingsCommentName");
        var names = new Grid();
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Place(names, modeRow, 0, 0);
        Place(names, CommentName, 0, 2);
        body.Children.Add(names);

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

    private EditTool _startTool;

    /// <summary>The person chose the tool PDFs open with; the setting's new value.</summary>
    internal event Action<string>? StartToolChanged;

    /// <summary>Shows the tool PDFs open with. It raises nothing, so opening the window saves nothing.</summary>
    internal void ShowStartTool(EditTool tool)
    {
        _startTool = tool;
        StartTool.SelectedIndex = tool == EditTool.Pan ? 1 : 0;
    }

    private void StartToolChosen()
    {
        if (StartTool.SelectedItem is not ComboBoxItem { Tag: string name } || Services.StartTool.Parse(name) == _startTool) return;
        _startTool = Services.StartTool.Parse(name);
        StartToolChanged?.Invoke(name);
    }

    // What the name row shows: the choice, the name of your own, and the account's.
    private string _commentMode = Services.CommentName.Account, _ownName = "", _accountName = "";

    /// <summary>A setting the person changed in the name row, and its new value.</summary>
    internal event Action<string, string>? CommentNameChanged;

    /// <summary>Shows the saved name on new comments. It raises nothing, so opening the window saves nothing.</summary>
    internal void ShowCommentName(string? mode, string? own, string account)
    {
        _commentMode = mode is Services.CommentName.Own or Services.CommentName.None ? mode : Services.CommentName.Account;
        (_ownName, _accountName) = (own ?? "", account);
        CommentMode.SelectedIndex = _commentMode switch { Services.CommentName.Own => 1, Services.CommentName.None => 2, _ => 0 };
        ShowName();
    }

    // The box shows the name that will be written, and takes typing only for a name of your own.
    private void ShowName()
    {
        CommentName.IsEnabled = _commentMode == Services.CommentName.Own;
        CommentName.Text = Services.CommentName.Resolve(_commentMode, _ownName, _accountName) ?? "";
    }

    private void CommentModeChosen()
    {
        if (CommentMode.SelectedItem is not ComboBoxItem { Tag: string mode } || mode == _commentMode) return;
        _commentMode = mode;
        ShowName();
        CommentNameChanged?.Invoke(Services.CommentName.ModeSetting, mode);
        if (CommentName.IsEnabled) CommentName.Focus();
    }

    // Saved as it is typed: Escape and the title bar's X close the window without the box losing the keyboard first.
    private void CommentNameTyped()
    {
        string typed = (CommentName.Text ?? "").Trim();
        if (_commentMode != Services.CommentName.Own || typed == _ownName.Trim()) return;
        _ownName = typed;
        CommentNameChanged?.Invoke(Services.CommentName.OwnSetting, typed);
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

    // A list at the right and its label, which starts where the boxes and the heading start.
    private static DockPanel Labeled(string labelKey, ComboBox list)
    {
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(list, Dock.Right);
        row.Children.Add(list);
        var label = new TextBlock { Text = L(labelKey), FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        label.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
        row.Children.Add(label);
        return row;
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
