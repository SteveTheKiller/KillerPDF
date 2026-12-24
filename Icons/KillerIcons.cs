using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Services
{
    /// <summary>
    /// The pictures the Killer Tools show for files, folders and drives, and the switch in the theme menu between them and the
    /// system's own icons, on by default. The file picker asks here through ShellIcons, and so does an app that shows files
    /// itself. A type without a picture keeps the system's icon either way (IconNames.cs).
    /// </summary>
    internal static class KillerIcons
    {
        private const string SettingKey = "KillerIcons";

        /// <summary>The text that says what stands in for these icons while they are off.</summary>
#if NET48 || WINDOWS
        internal const string TipKey = "Str_Theme_KillerIconsWindows";
#else
        internal const string TipKey = "Str_Theme_KillerIconsLinux";
#endif

        private const int Unread = 0, On = 1, Off = 2;
        private static volatile int _state;

        /// <summary>Runs after the switch was turned, so an app can draw the icons again that are on the screen.</summary>
        internal static event Action? Changed;

        /// <summary>Whether the Killer icons are shown. Read from the settings once, because every row asks.</summary>
        internal static bool Enabled
        {
            get
            {
                if (_state == Unread) _state = Saved();
                return _state == On;
            }
        }

        private static int Saved() => ThemeManager.GetSetting(SettingKey) == "0" ? Off : On;

        /// <summary>Turns them on or off and saves the choice.</summary>
        internal static void Set(bool enabled)
        {
            if (enabled == Enabled) return;
            _state = enabled ? On : Off;
            ThemeManager.SetSetting(SettingKey, enabled ? "1" : "0");
            Changed?.Invoke();
        }

        /// <summary>Reads the saved choice again, for an app with more than one process, and says whether it changed.</summary>
        internal static bool Refresh()
        {
            bool before = Enabled;
            _state = Saved();
            return Enabled != before;
        }

        /// <summary>The file a picture comes from. An app that has them in several colors names the one for the color picked.</summary>
        internal static Func<string, string> FileOf { get; set; } = name => name;

        /// <summary>The Killer icon of a file or folder, or null when it has none or they are turned off.</summary>
        /// <param name="size">The size it is shown at, before scaling. Only the pixel pack for 98SE has a drawing for each.</param>
        internal static ImageSource? For(string path, bool isFolder, int size)
            => Named(isFolder ? IconNames.OfFolder(path) : IconNames.OfFile(path), size);

        /// <summary>The Killer icon by that name, or null when there is none or they are turned off.</summary>
        internal static ImageSource? Named(string? name, int size) => Enabled ? Picture(name, size) : null;

        /// <summary>A picture by its name, as the theme draws it. One that the theme doesn't have falls back to a plainer one,
        /// and null means that it has neither.</summary>
        internal static ImageSource? Picture(string? name, int size)
            => name == null ? null
             : (ThemeManager.Current == Theme.SE98 ? Controls.PixelArt.Picture(name, size) : Loaded(FileOf(name)))
               ?? Picture(IconNames.Plainer(name), size);

        private static readonly Dictionary<string, ImageSource?> Pictures = new(StringComparer.Ordinal);

        private static ImageSource? Loaded(string file)
        {
            lock (Pictures)
            {
                if (!Pictures.TryGetValue(file, out var picture)) Pictures[file] = picture = Load(file);
                return picture;
            }
        }

        private static BitmapImage? Load(string file)
        {
            System.IO.Stream? stream;
            try { stream = Application.GetResourceStream(new Uri($"/Resources/icons/{file}.png", UriKind.Relative))?.Stream; }
            catch (System.IO.IOException) { return null; }          // the app has no picture by that name
            if (stream == null) return null;
            using (stream)
            {
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.StreamSource = stream;
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.EndInit();
                picture.Freeze();          // frozen, so a list's background thread can ask for one
                return picture;
            }
        }
    }
}
