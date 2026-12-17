namespace KillerPDF.Screens
{
    /// <summary>How each document's pages were last laid out, kept by the key the system gave for opening it
    /// again, and the way chosen last on this phone for a document seen for the first time. The grid is a
    /// way to find a page, not to read, so the way it was read is kept.</summary>
    internal static class Views
    {
        private const string Key = "Views", LastKey = "LastView";
        private const int Most = 100;

        private readonly record struct Way(PageView View, bool Book, bool TwoThumbs)
        {
            internal string Text => $"{View}\t{(Book ? 1 : 0)}\t{(TwoThumbs ? 1 : 0)}";

            internal static Way? Parse(string[] parts, int at) =>
                parts.Length >= at + 3 && Enum.TryParse<PageView>(parts[at], out var view) && view != PageView.Grid
                    ? new Way(view, parts[at + 1] == "1", parts[at + 2] == "1") : null;
        }

        private static IEnumerable<string[]> Lines() =>
            (Settings.Get(Key) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t'));

        /// <summary>Sets a document that was just opened up the way it was read before.</summary>
        internal static void Apply(Reading reading)
        {
            string? bookmark = reading.Source.Bookmark;
            var way = (bookmark == null ? null : Lines().Where(p => p[0] == bookmark).Select(p => Way.Parse(p, 1)).FirstOrDefault())
                ?? Way.Parse((Settings.Get(LastKey) ?? "").Split('\t'), 0);
            if (way is not { } kept) return;
            (reading.View, reading.ReadIn, reading.Book, reading.TwoThumbs) = (kept.View, kept.View, kept.Book, kept.TwoThumbs);
        }

        /// <summary>Keeps how the document is laid out now. Nothing is kept by document while the settings
        /// say not to remember documents.</summary>
        internal static void Keep(Reading reading)
        {
            var way = new Way(reading.View == PageView.Grid ? reading.ReadIn : reading.View, reading.Book, reading.TwoThumbs);
            Settings.Set(LastKey, way.Text);
            if (reading.Source.Bookmark is not { } bookmark || bookmark.Contains('\n') || bookmark.Contains('\t') || Options.Is(SettingsPage.NoRecent)) return;
            Settings.Set(Key, string.Join('\n', new[] { bookmark + "\t" + way.Text }
                .Concat(Lines().Where(p => p[0] != bookmark).Select(p => string.Join('\t', p))).Take(Most)));
        }

        internal static void Clear() => Settings.Set(Key, "");
    }
}
