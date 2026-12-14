namespace KillerPDF.Shell
{
    /// <summary>
    /// APP-OWNED: what the kit's language switch (Shell/Language.cs) needs from KillerPDF. The
    /// toolbar rebuild after a language change is the kit's (ToolbarStyle.cs), and the shortcuts
    /// card reopens in the view it was showing.
    /// KillerPDF's remaining code-built text is rebuilt in RelocalizeAppUi (SettingsPanel.cs).
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>True while the shortcuts card shows the keyboard view (KeyboardMapOverlay.cs).</summary>
        private bool _ksMapView => App.GetSetting(KsViewSetting) == "keyboard";

        /// <summary>A language picked in another window renews this one's code-built text too. The window it
        /// was picked in does that itself, with its menu open.</summary>
        private void FollowLanguageOfOtherWindows()
        {
            void Follow() { if (!LangMenu.IsOpen) RelocalizeDynamicUi(); }
            Services.LocaleManager.LocaleChanged += Follow;
            Closed += (_, _) => Services.LocaleManager.LocaleChanged -= Follow;
        }
    }
}
