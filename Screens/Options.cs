using System.Globalization;
using System.Text.Json;

namespace KillerPDF.Screens
{
    /// <summary>The phone app's settings, in one small file in the host's data folder. The names are the
    /// Windows app's where it has the same setting.</summary>
    internal static class Settings
    {
        private static readonly Lock Gate = new();
        private static Dictionary<string, string>? _values;
        private static string? _file;

        /// <summary>Where the settings are kept. Set once before the first screen is built.</summary>
        internal static void Use(string folder)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(folder);
                _file = Path.Combine(folder, "settings.json");
                _values = null;
            }
        }

        internal static string? Get(string name)
        {
            lock (Gate) return Values().GetValueOrDefault(name);
        }

        internal static void Set(string name, string value)
        {
            lock (Gate)
            {
                var values = Values();
                if (values.TryGetValue(name, out var was) && was == value) return;
                values[name] = value;
                if (_file == null) return;
                // A new file next to the old one, then swapped, so a crash never leaves half of it.
                string next = _file + ".new";
                File.WriteAllText(next, JsonSerializer.Serialize(values, SettingsJson.Default.DictionaryStringString));
                File.Move(next, _file, overwrite: true);
            }
        }

        /// <summary>Forgets every setting, as Clear all Data does on Windows.</summary>
        internal static void Clear()
        {
            lock (Gate)
            {
                _values = [];
                if (_file != null && File.Exists(_file)) File.Delete(_file);
            }
        }

        private static Dictionary<string, string> Values()
        {
            if (_values != null) return _values;
            try
            {
                if (_file != null && File.Exists(_file))
                    return _values = JsonSerializer.Deserialize(File.ReadAllText(_file), SettingsJson.Default.DictionaryStringString) ?? [];
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            return _values = [];
        }
    }

    [System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
    internal sealed partial class SettingsJson : System.Text.Json.Serialization.JsonSerializerContext;

    /// <summary>The settings as switches and numbers.</summary>
    internal static class Options
    {
        internal static bool Is(string name, bool otherwise = false) => Settings.Get(name) is { Length: > 0 } value ? value == "1" : otherwise;
        internal static void Set(string name, bool on) => Settings.Set(name, on ? "1" : "0");

        internal static int Number(string name, int otherwise) =>
            int.TryParse(Settings.Get(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : otherwise;

        internal static void Set(string name, int value) => Settings.Set(name, value.ToString(CultureInfo.InvariantCulture));
    }
}
