using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

// APP-OWNED: the App Settings window (Controls/AppSettingsDialog.cs), opened by Ctrl+, or the gear under Theme on
// the rail. It holds every app-wide choice the About card used to carry: Check for updates on startup, Show
// changelog after updates, Restore last session, Close to system tray, Show Shortcuts in Menus, Confirm before
// opening links, Don't remember recently opened files, and Clear all Data.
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
        /// Reads KillerPDF's own values from the settings: #146's don't-remember-recent-files box, the link prompt
        /// box beside it (default off) and #502's Always / Ask / Never. At startup and after Clear all Data.
        /// </summary>
        private void SyncAppSettingsValues()
        {
            NoRecentCheck.IsChecked = App.GetSetting(App.NoRecentFilesSetting) == "1";
            LinkConfirmCheck.IsChecked = App.GetSetting(ConfirmLinksSetting) == "1";
            SyncRestoreSessionChoice();
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowAppSettings();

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
            dlg.RestoreSession.SetBinding(Selector.SelectedIndexProperty,
                new Binding(nameof(ComboBox.SelectedIndex)) { Source = RestoreSessionCombo, Mode = BindingMode.TwoWay });
            dlg.StartupUpdateCheck.Click += AboutStartupUpdateCheck_Click;   // Shell/About.cs
            dlg.WhatsNew.Click += AboutWhatsNewCheck_Click;                 // Shell/WhatsNew.cs
            dlg.CloseToTray.Click += AboutCloseToTray_Click;                // Shell/About.Extras.cs
            dlg.ClearData.Click += AboutClearData_Click;                    // Shell/About.Extras.cs

            _appSettings = dlg;
            try
            {
                // Read fresh: another window, the link prompt or Clear all Data can change a value while this is shut.
                SyncRestoreSessionChoice();
                dlg.ShowDialog();
            }
            finally { _appSettings = null; }
        }

        private static void Bind(CheckBox shown, CheckBox value)
            => shown.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CheckBox.IsChecked)) { Source = value, Mode = BindingMode.TwoWay });
    }
}
