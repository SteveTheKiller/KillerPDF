namespace KillerPDF.Services;

// The title bar's Toolbar card, shown while the toolbar is hidden: which commands it lists and in what order.
// Free of WPF and of MainWindow so the order can be checked without standing up a window.
internal static class ToolbarCard
{
    private const string Separator = "-";

    /// <summary>The ids the card lists: the bar's left side, then its right side, then the More menu, in the saved
    /// layout's order, each once and without separators.</summary>
    internal static IReadOnlyList<string> Ids(IEnumerable<string> left, IEnumerable<string> right, IEnumerable<string> more)
        => [.. left.Concat(right).Concat(more).Where(id => id != Separator).Distinct()];

    /// <summary>A tile takes a font glyph. The bar draws Compare, Transform and the form field tool itself, so their
    /// tiles take the glyph the page card's Compare and Transform tiles use, and the edit pencil.</summary>
    internal static string TileGlyph(string id, string glyph) => id switch
    {
        "compare" => "\uE7C4",
        "transform" => "\uE7C2",
        "formfield" => "\uE70F",
        _ => glyph,
    };
}
