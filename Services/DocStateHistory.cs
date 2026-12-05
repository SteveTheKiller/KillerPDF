namespace KillerPDF.Services
{
    /// <summary>
    /// Where each file was left (fit, zoom, view, page, scroll), so reopening it, even after a restart, lands in the
    /// same place. Kept as one setting value: lines of "path|fit|zoom|view|page|scrollH|scrollV|trueZoom", most
    /// recent first, capped. '|' and newline are both illegal in Windows paths, so they're safe delimiters. The list
    /// names the files, so "Don't remember recently opened files" covers it as well as the recent list.
    /// </summary>
    internal static class DocStateHistory
    {
        internal const string Setting = "DocStates";
        internal const int Max = 40;

        /// <summary>
        /// Returns the setting value with <paramref name="entry"/> first and any older entry for the same path
        /// dropped, or null when nothing should be kept because recent files are off.
        /// </summary>
        internal static string? Remember(string? saved, string path, string entry, bool noRecentFiles)
        {
            if (noRecentFiles) return null;
            var lines = new List<string> { entry };
            if (!string.IsNullOrEmpty(saved))
                foreach (var line in saved.Split('\n'))
                {
                    if (line.Length == 0) continue;
                    int bar = line.IndexOf('|');
                    string lpath = bar > 0 ? line[..bar] : line;
                    if (!string.Equals(lpath, path, StringComparison.OrdinalIgnoreCase))
                        lines.Add(line);
                }
            if (lines.Count > Max) lines = lines.GetRange(0, Max);
            return string.Join("\n", lines);
        }
    }
}
