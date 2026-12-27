using KillerPDF.Services;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The Animations box in Settings, on by default. It is the app's own choice: the system's animation setting is for the
    /// system's windows and isn't asked. Every animation follows it through Anim (Controls/Anim.cs).
    /// </summary>
    internal static class AnimationSwitch
    {
        private const string SettingKey = "Animations";

        /// <summary>Reads the saved choice. Call it once at startup, after ThemeManager.GetSetting is set and before the first window.</summary>
        internal static void Start()
        {
            Anim.Enabled = On;
#if NET48 || WINDOWS
            Anim.FollowMenus(rise: 0);   // menus fade in place, and open at once with animations off
#endif
        }

        /// <summary>The saved choice. Setting it saves it and applies it at once.</summary>
        internal static bool On
        {
            get => ThemeManager.GetSetting(SettingKey) != "0";
            set
            {
                ThemeManager.SetSetting(SettingKey, value ? "1" : "0");
                Anim.Enabled = value;
            }
        }
    }
}
