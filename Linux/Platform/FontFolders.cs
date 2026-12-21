namespace KillerPDF;

/// <summary>The font folders fontconfig knows. Pure, so the tests link it.</summary>
internal static class FontFolders
{
    /// <summary>The folders of the files fc-list names, each once, in the order first seen. A line that is not an absolute
    /// path, such as a warning, is skipped.</summary>
    internal static string[] FromFcList(string listed) =>
        [.. listed.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith('/') && line.LastIndexOf('/') > 0)
            .Select(line => line[..line.LastIndexOf('/')]).Distinct(StringComparer.Ordinal)];
}
