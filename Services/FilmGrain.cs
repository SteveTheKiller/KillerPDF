using System.Windows;

namespace KillerPDF.Services
{
    /// <summary>
    /// The theme menu's Film Grain switch, on by default. Turning it off sets GrainOpacity to 0
    /// in the application resources, which outrank every theme dictionary, so each grain layer
    /// bound to it disappears whatever theme or accent is active. A layer drawn at a fixed
    /// strength (the content pane's own grain) follows FilmGrainVisibility instead. The theme is then
    /// applied again so surfaces that take their grain when the theme changes redraw too, and so a theme
    /// that has it only on its white fields (98SE's FieldGrainOpacity) builds them with it or without.
    /// Alt+Shift+G toggles it in every app (Shell/ThemeFlyout.cs).
    /// </summary>
    internal static class FilmGrain
    {
        private const string SettingKey = "FilmGrain";
        private static int _refreshPending;

        /// <summary>True while the grain texture is shown.</summary>
        internal static bool Enabled { get; private set; } = true;

        /// <summary>Restores the saved choice. Called once at startup, after the theme loads.</summary>
        internal static void Initialize()
        {
            Enabled = ThemeManager.GetSetting(SettingKey) != "0";
            SystemParameters.StaticPropertyChanged -= OnSystemColorsChanged;
            SystemParameters.StaticPropertyChanged += OnSystemColorsChanged;
            // Last of the app's tokens, so its own white fields are there too. The theme on show was built before this.
            ThemeManager.AppDerivedTokens -= GrainFields;
            ThemeManager.AppDerivedTokens += GrainFields;
            Publish();
            if (Visible) RebuildFields();
        }

        private static bool Visible => Enabled && !SystemParameters.HighContrast;

        private static void GrainFields(ResourceDictionary theme, Theme name, Accent accent)
        {
            if (Visible) Controls.GrainTexture.GrainFields(theme);
        }

        /// <summary>Builds the theme again when it is one whose white fields carry the grain.</summary>
        private static void RebuildFields()
        {
            if (Application.Current?.TryFindResource("FieldGrainOpacity") is double strength && strength > 0)
                ThemeManager.LoadDict(ThemeManager.Current);
        }

        private static void OnSystemColorsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (!string.IsNullOrEmpty(args.PropertyName) && args.PropertyName != nameof(SystemParameters.HighContrast)) return;
            var app = Application.Current;
            if (app == null || app.Dispatcher.HasShutdownStarted) return;
            if (System.Threading.Interlocked.Exchange(ref _refreshPending, 1) != 0) return;
            app.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new System.Action(() =>
            {
                System.Threading.Interlocked.Exchange(ref _refreshPending, 0);
                Publish();
                RebuildFields();
            }));
        }

        /// <summary>Shows or hides the grain on every surface and saves the choice.</summary>
        internal static void Set(bool enabled)
        {
            if (enabled == Enabled) return;
            Enabled = enabled;
            ThemeManager.SetSetting(SettingKey, enabled ? "1" : "0");
            Publish();
            // Reload, not Apply: Apply saves, and the theme on screen may be one standing in for the saved theme.
            ThemeManager.Reload();
        }

        private static void Publish()
        {
            var resources = Application.Current?.Resources;
            if (resources == null) return;
            if (Visible) resources.Remove("GrainOpacity");
            else resources["GrainOpacity"] = 0.0;
            resources["FilmGrainVisibility"] = Visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
