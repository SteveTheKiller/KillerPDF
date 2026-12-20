namespace KillerPDF.Services
{
    /// <summary>What has to happen after each theme change and at startup, kept out of the shared ThemeManager.</summary>
    internal static class ThemeFollowUp
    {
        internal static void Initialize()
        {
            ThemeManager.ThemeChanged += Run;
            Run();
        }

        private static void Run()
        {
            if (System.Windows.Application.Current is not { } app) return;
            // The scroll shadows are as strong as the fade they sit on, so a theme without fades (98SE) has none.
            app.Resources["EdgeShadowOpacity"] = app.TryFindResource("EdgeFadeOpacity") is double fade ? fade : 1.0;
            // Text laid out under a theme without the accent outline gets it when the new theme wants one.
            KillerFamily.Theming.AccentShadow.Refresh();
        }
    }
}
