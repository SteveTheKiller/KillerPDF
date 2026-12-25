using System.IO;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Formats.Epub;

namespace KillerPDF.Services;

internal static partial class PdfEngineIntegration
{
    internal static Func<EpubFontFaceRequest, EpubFontFaceResult?> EpubFontFaceResolver(string defaultFamily) => request =>
    {
        string name = request.Family is { } family ? EpubFamilyName(family) : defaultFamily;
        try
        {
            var selected = InstalledFontCatalog.EpubFaceBytes(name, request.Weight, request.Style);
            if (selected is null) return null;
            var font = TrueTypeFont.Load(selected.Value.Bytes);
            if (font.HasCffOutlines && !font.EmbeddingAllowed) return null;   // it would fail the whole conversion
            EpubFontStyle? actualStyle = font.DeclaredStyle switch
            {
                TrueTypeFontStyle.Normal => EpubFontStyle.Normal,
                TrueTypeFontStyle.Italic => EpubFontStyle.Italic,
                _ => null
            };
            if (actualStyle is null || actualStyle != request.Style) return null;
            return new(font, selected.Value.Weight,
                selected.Value.Weight == request.Weight ? EpubFontMatch.Exact : EpubFontMatch.Nearest)
                { ActualStyle = actualStyle.Value };
        }
        catch (Exception error) when (error is FormatException or NotSupportedException
            or ArgumentException or InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    };

    /// <summary>Names the installed families for what a chapter's own fonts lack, such as Chinese letters or emoji. The reader and
    /// the conversion to PDF both use it, so a book looks the same in both.</summary>
    internal static Func<string, string, IReadOnlyList<EpubFontFamily>> EpubTextFamilies(string defaultFamily) => (text, language) =>
        [.. FontCoverage.FamiliesToAdd(defaultFamily, text, language, GoesIntoAPdf).Select(family => new EpubFontFamily(family))];

    // A font that forbids embedding would fail the whole conversion, and one whose outlines can't be read draws nothing.
    private static bool GoesIntoAPdf(string family) => EpubUsable.GetOrAdd(family, name =>
        InstalledFontCatalog.BookFaceBytes(name) is { } bytes && TryLoad(bytes) is { EmbeddingAllowed: true } font
            && (!font.HasCffOutlines || PdfCffGlyphReader.TryRead(bytes) is not null));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> EpubUsable = new(StringComparer.OrdinalIgnoreCase);

    private static TrueTypeFont? TryLoad(byte[] bytes)
    {
        try { return TrueTypeFont.Load(bytes); }
        catch (Exception error) when (error is FormatException or NotSupportedException
            or ArgumentException or InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static TrueTypeFont? ResolveEpubFontFamily(EpubFontFamily family)
    {
        string name = EpubFamilyName(family);
        return InstalledFontCatalog.RegularFaceBytes(name) is { } bytes ? TryLoad(bytes) : null;
    }

    private static string EpubFamilyName(EpubFontFamily family) => family.IsGeneric ? family.Name.ToLowerInvariant() switch
        {
            "serif" => "Times New Roman",
            "sans-serif" => "Arial",
            "monospace" => "Courier New",
            "cursive" => "Comic Sans MS",
            "fantasy" => "Impact",
            _ => family.Name
        } : family.Name;
}
