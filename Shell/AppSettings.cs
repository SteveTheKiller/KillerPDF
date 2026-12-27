using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using KillerPDF.Features.About;

// APP-OWNED: the App Settings window (Controls/AppSettingsDialog.cs), opened by Ctrl+, or the gear under Theme on
// the rail. It holds every app-wide choice the About card used to carry: Check for updates on startup, Show
// changelog after updates, Restore last session, Close to system tray, Show Shortcuts in Menus, Confirm before
// opening links, Don't remember recently opened files, Ask about open tabs when closing, Warn before a page becomes
// a picture, the tool a PDF opens with, the name on new comments, and Clear all Data.
namespace KillerPDF.Shell
{
    public partial class MainWindow
    {
        /// <summary>The open window, null while it is closed. One at a time.</summary>
        private AppSettingsDialog? _appSettings;

        // The kit's Shell/About.cs and Shell/WhatsNew.cs, the link prompt (PdfViewer.Links.cs), session restore and
        // the startup sync still read and write these by their old About card names. They are detached controls
        // that only hold the value, and their own handlers save it. The window's controls bind to them, so a change
        // made anywhere else shows in App Settings and a click in App Settings goes through the same handler as
        // before, without either kit file changing.
        private readonly CheckBox AboutStartupUpdateCheck = new();
        private readonly CheckBox AboutWhatsNewCheck = new();
        private readonly CheckBox AboutCloseToTray = new();
        private readonly CheckBox LinkConfirmCheck = new();
        private readonly CheckBox NoRecentCheck = new();
        private readonly ComboBox RestoreSessionCombo = NewRestoreSessionCombo();
        // The two prompts a "don't ask again" box turns off for good (Steve 2026-11-28): the quit prompt's Remember
        // my choice (RememberChoiceLocked, WindowChrome.cs) and the rasterize warning's Don't warn me again
        // (RotateWarnAck, Rotate.cs). Ticked means the prompt shows, so both read as the inverse of their setting.
        private readonly CheckBox AskOpenTabsCheck = new();
        private readonly CheckBox RasterWarnCheck = new();
        internal const string AskOpenTabsOffSetting = "RememberChoiceLocked";
        internal const string RasterWarnOffSetting = "RotateWarnAck";

        private static ComboBox NewRestoreSessionCombo()
        {
            var combo = new ComboBox();
            foreach (string tag in new[] { "always", "ask", "never" })
                combo.Items.Add(new ComboBoxItem { Tag = tag });
            return combo;
        }

        /// <summary>
        /// Hooks the detached values' own handlers. Runs before the startup sync sets them, as the XAML attributes
        /// did, so that sync goes through the same change guards.
        /// </summary>
        private void InitAppSettingsValues()
        {
            LinkConfirmCheck.Checked += LinkConfirmCheck_Toggled;     // SettingsPanel.cs
            LinkConfirmCheck.Unchecked += LinkConfirmCheck_Toggled;
            NoRecentCheck.Checked += NoRecentCheck_Toggled;
            NoRecentCheck.Unchecked += NoRecentCheck_Toggled;
            RestoreSessionCombo.SelectionChanged += RestoreSessionCombo_SelectionChanged;   // SessionRestore.cs
        }

        /// <summary>
        /// Reads every value App Settings shows from the settings: the startup update check, the What's New card,
        /// Close to tray, #146's don't-remember-recent-files box, the link prompt box (default off) and #502's
        /// Always / Ask / Never. At startup, after Clear all Data and each time App Settings opens, so a cold Ctrl+,
        /// or a change made in another window never shows a stale value.
        /// </summary>
        private void SyncAppSettingsValues()
        {
            AboutStartupUpdateCheck.IsChecked = AboutController.StartupCheckEnabled;
            AboutCloseToTray.IsChecked = AboutController.CloseToTrayEnabled;
            SyncWhatsNewChecks();
            NoRecentCheck.IsChecked = App.GetSetting(App.NoRecentFilesSetting) == "1";
            LinkConfirmCheck.IsChecked = App.GetSetting(ConfirmLinksSetting) == "1";
            AskOpenTabsCheck.IsChecked = App.GetSetting(AskOpenTabsOffSetting) != "1";
            RasterWarnCheck.IsChecked = App.GetSetting(RasterWarnOffSetting) != "1";
            SyncRestoreSessionChoice();
            Controls.Anim.Enabled = Controls.AnimationSwitch.On;   // Clear all Data brings them back
            if (_appSettings != null)
            {
                _appSettings.Animations.IsChecked = Controls.Anim.Enabled;
                SyncForgetSites(_appSettings);
                _appSettings.ShowStartTool(ToolPdfsOpenWith);
                _appSettings.ShowCommentName(App.GetSetting(Services.CommentName.ModeSetting),
                    App.GetSetting(Services.CommentName.OwnSetting), Environment.UserName);
            }
        }

        // The name new comments and replies are saved with, or null for none (#573).
        private static string? NameOnComments() => Services.CommentName.Resolve(
            App.GetSetting(Services.CommentName.ModeSetting), App.GetSetting(Services.CommentName.OwnSetting), Environment.UserName);

        // Forget trusted sites works only while a site is trusted, and its tooltip names the sites it forgets.
        private static void SyncForgetSites(AppSettingsDialog dlg)
        {
            IReadOnlyList<string> hosts = Services.BrowserHostTrust.Trusted(App.GetSetting(Services.BrowserHostTrust.Setting));
            dlg.ForgetSites.IsEnabled = hosts.Count > 0;
            dlg.ForgetSites.ToolTip = hosts.Count > 0
                ? string.Format(Loc("Str_Settings_ForgetSitesHint"), string.Join(", ", hosts))
                : null;
        }

        private void SettingsButton_Click(object? sender, RoutedEventArgs e) => ShowAppSettings();

        internal void ShowAppSettings()
        {
            if (_appSettings != null) { _appSettings.Activate(); return; }
            if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);

            var dlg = new AppSettingsDialog(this);
            Bind(dlg.StartupUpdateCheck, AboutStartupUpdateCheck);
            Bind(dlg.WhatsNew, AboutWhatsNewCheck);
            Bind(dlg.CloseToTray, AboutCloseToTray);
            Bind(dlg.LinkConfirm, LinkConfirmCheck);
            Bind(dlg.NoRecent, NoRecentCheck);
            Bind(dlg.AskOpenTabs, AskOpenTabsCheck);
            Bind(dlg.RasterWarn, RasterWarnCheck);
            dlg.RestoreSession.SetBinding(Selector.SelectedIndexProperty,
                new Binding(nameof(ComboBox.SelectedIndex)) { Source = RestoreSessionCombo, Mode = BindingMode.TwoWay });
            dlg.StartupUpdateCheck.Click += AboutStartupUpdateCheck_Click;   // Shell/About.cs
            dlg.WhatsNew.Click += AboutWhatsNewCheck_Click;                 // Shell/WhatsNew.cs
            dlg.CloseToTray.Click += AboutCloseToTray_Click;                // Shell/About.Extras.cs
            dlg.ClearData.Click += AboutClearData_Click;                    // Shell/About.Extras.cs
            // Clicks only: the sync above sets the boxes without writing anything back.
            dlg.AskOpenTabs.Click += (_, _) => App.SetSetting(AskOpenTabsOffSetting, dlg.AskOpenTabs.IsChecked == true ? "0" : "1");
            dlg.RasterWarn.Click += (_, _) => App.SetSetting(RasterWarnOffSetting, dlg.RasterWarn.IsChecked == true ? "0" : "1");
            dlg.Animations.Click += (_, _) => Controls.AnimationSwitch.On = dlg.Animations.IsChecked == true;
            dlg.StartToolChanged += tool => App.SetSetting(Services.StartTool.Setting, tool);
            dlg.CommentNameChanged += App.SetSetting;
            dlg.ForgetSites.Click += (_, _) =>
            {
                App.RemoveSetting(Services.BrowserHostTrust.Setting);
                SyncForgetSites(dlg);
            };

            _appSettings = dlg;
            try
            {
                // Read fresh: another window, the link prompt or Clear all Data can change a value while this is shut.
                SyncAppSettingsValues();
                dlg.ShowDialog();
            }
            finally { _appSettings = null; }
        }

        private static void Bind(CheckBox shown, CheckBox value)
            => shown.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CheckBox.IsChecked)) { Source = value, Mode = BindingMode.TwoWay });
    }
}
