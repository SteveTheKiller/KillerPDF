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
            if (System.Windows.Application.Current is null) return;
            // Text laid out under a theme without the accent outline gets it when the new theme wants one.
            KillerFamily.Theming.AccentShadow.Refresh();
        }
    }
}
