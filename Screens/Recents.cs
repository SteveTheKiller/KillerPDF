namespace KillerPDF.Screens
{
    /// <summary>The documents opened last, newest first, each with the key the system gave for opening it
    /// again. Kept in the settings, one document to a line.</summary>
    internal static class Recents
    {
        private const string Key = "Recent";
        private const int Most = 15;

        internal static IReadOnlyList<(string Name, string Bookmark)> All =>
            [.. (Settings.Get(Key) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t'))
                .Where(parts => parts.Length == 2)
                .Select(parts => (parts[0], parts[1]))];

        // Nothing is remembered while the setting says not to (desktop NoRecent).
        internal static void Add(string name, string bookmark)
        {
            if (Options.Is(SettingsPage.NoRecent)) return;
            Save([(Clean(name), bookmark), .. All.Where(r => r.Bookmark != bookmark)]);
        }

        internal static void Clear() => Settings.Set(Key, "");

        internal static void Remove(string bookmark) => Save([.. All.Where(r => r.Bookmark != bookmark)]);

        private static void Save(IEnumerable<(string Name, string Bookmark)> all) =>
            Settings.Set(Key, string.Join('\n', all.Take(Most).Where(r => !r.Bookmark.Contains('\n') && !r.Bookmark.Contains('\t')).Select(r => r.Name + "\t" + r.Bookmark)));

        // A name comes from another app.
        private static string Clean(string name) => name.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
    }
}
