namespace KillerPDF.Services;

// The title bar's Toolbar card, shown while the toolbar is hidden: which commands it lists and in what order.
// Free of WPF and of MainWindow so the order can be checked without standing up a window.
internal static class ToolbarCard
{
    private const string Separator = "-";

    // Spelled as a code point, since the bare character is invisible in an editor or a diff.
    private const char SoftHyphen = (char)0xAD;

    /// <summary>The ids the card lists: the bar's left side, then its right side, then the More menu, in the saved
    /// layout's order, each once and without separators.</summary>
    internal static IReadOnlyList<string> Ids(IEnumerable<string> left, IEnumerable<string> right, IEnumerable<string> more)
        => [.. left.Concat(right).Concat(more).Where(id => id != Separator).Distinct()];

    /// <summary>A tile takes a font glyph. The bar draws Compare, Transform, the form field tool and the Hand tool
    /// itself, so their tiles take the glyph the page card's Compare and Transform tiles use, the edit pencil, and
    /// the icon font's hand with a sideways arrow (Swipe), since the font has no open hand.</summary>
    internal static string TileGlyph(string id, string glyph) => id switch
    {
        "pan" => "\uE927",
        "compare" => "\uE89A",
        "transform" => "\uE7C2",
        "formfield" => "\uE70F",
        "rotateleft" => "\uE7AD",   // the tile flips it, as the menus do
        "upsidedown" => "\uE895",   // the tile draws its own in the glyph's place, as the menus do
        "fullscreen" => "\uE740",   // so does this one
        _ => glyph,
    };

    /// <summary>WPF's own hyphenation knows English only, so each language lists its caption words too long for
    /// the card's tiles in Str_Toolbar_ToolsBreaks, with "|" where the word may break ("zusammen|führen"). Maps each
    /// plain word to the word with a soft hyphen there. A list of "-" means the language needs none.</summary>
    internal static Dictionary<string, string> Breaks(string list)
    {
        var breaks = new Dictionary<string, string>(StringComparer.Ordinal);
        if (list.Trim() == "-") return breaks;
        foreach (string word in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            breaks.TryAdd(word.Replace("|", ""), word.Replace('|', SoftHyphen));
        return breaks;
    }

    /// <summary>The caption with each listed word given its soft hyphen, which shows only when the line breaks
    /// there.</summary>
    internal static string WithBreaks(string caption, Dictionary<string, string> breaks)
        => breaks.Count == 0 ? caption : string.Join(" ", caption.Split(' ').Select(word => WithBreak(word, breaks)));

    // A caption word can end in a period or an ellipsis ("Трансформ."), which stays after the marked word.
    private static string WithBreak(string word, Dictionary<string, string> breaks)
    {
        string plain = word.TrimEnd('.', '…', ',', ':');
        return breaks.TryGetValue(plain, out string? marked) ? marked + word[plain.Length..] : word;
    }
}
