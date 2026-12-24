using System.Text;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;

namespace KillerPdf.Engine.Fonts;

/// <summary>A decoded source character, preserving its code for font-width lookup.</summary>
public readonly record struct PdfDecodedCharacter(uint Code, int ByteLength, string Text);

/// <summary>Reads explicit ToUnicode mappings without relying on a platform font library.</summary>
/// <remarks>Missing mappings are reported, not guessed.</remarks>
public sealed class PdfToUnicodeMap
{
    private static readonly Encoding Utf16 = new UnicodeEncoding(true, false, true);
    private readonly Dictionary<(uint Code, int Length), string> _characters = [];
    private readonly List<(uint Low, uint High, int Length)> _spaces = [];
    private PdfToUnicodeMap() { }

    internal static PdfToUnicodeMap Create(IReadOnlyDictionary<uint, string> characters, int byteLength)
    {
        var map = new PdfToUnicodeMap();
        map._spaces.Add((0, byteLength == 4 ? uint.MaxValue : (1u << (byteLength * 8)) - 1, byteLength));
        foreach (var pair in characters) map._characters.Add((pair.Key, byteLength), pair.Value);
        return map;
    }

    internal string? Lookup(uint code, int length) => _characters.GetValueOrDefault((code, length));

    internal IEnumerable<PdfDecodedCharacter> Mappings => _characters.Select(pair =>
        new PdfDecodedCharacter(pair.Key.Code, pair.Key.Length, pair.Value));

    internal static PdfToUnicodeMap CreateCodeSpaces(IEnumerable<(uint Low, uint High, int Length)> spaces)
    {
        var map = new PdfToUnicodeMap();
        map._spaces.AddRange(spaces);
        if (map._spaces.Count == 0) throw new FormatException("Font encoding has no character code space.");
        map.ValidateSpaces();
        return map;
    }

    /// <summary>Parses decoded CMap bytes with a bound on expanded mappings.</summary>
    public static PdfToUnicodeMap Parse(ReadOnlyMemory<byte> source, int maximumMappings = 65536)
        => ParseCore(source, maximumMappings, false);

    /// <summary>Parses a bounded CMap with recovery for malformed destinations and mapping metadata.</summary>
    public static PdfToUnicodeMap ParseWithCompatibilityRecovery(
        ReadOnlyMemory<byte> source, int maximumMappings = 65536)
        => ParseCore(source, maximumMappings, false, compatibilityRecovery: true);

    private static readonly System.Text.RegularExpressions.Regex GluedKeyword = new(
        @"(?<![/\w])(def|endcodespacerange|endbfchar|endbfrange)(?=\d)"
        + @"|(?<=[^\s/])(?=(?:begincodespacerange|beginbfchar|beginbfrange|endcodespacerange|endbfchar|endbfrange|endcmap)(?![A-Za-z]))",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // Some writers leave out the space between words, as in "def1 begincodespacerange" or
    // "endbfcharendcmap" (issue 572). Recovery puts a space back after such a word and before one.
    private static ReadOnlyMemory<byte> SeparateKeywords(ReadOnlyMemory<byte> source)
    {
        // Nearly every table has its words apart, and the expression is slow over a large one, so it runs
        // only when a keyword touches the byte before it or a count after it.
        if (!HasGluedKeyword(source.Span)) return source;
        string text = System.Text.Encoding.Latin1.GetString(source.Span);
        string separated = GluedKeyword.Replace(text, match => match.Groups[1].Success ? match.Value + " " : " ");
        return ReferenceEquals(separated, text) || separated == text ? source : System.Text.Encoding.Latin1.GetBytes(separated);
    }

    // Each keyword the expression above separates, with whether it is checked for a byte glued before it
    // and for a count glued after it.
    private static readonly (byte[] Word, bool Before, bool CountAfter)[] Keywords =
    [
        (System.Text.Encoding.ASCII.GetBytes("def"), false, true),
        (System.Text.Encoding.ASCII.GetBytes("begincodespacerange"), true, false),
        (System.Text.Encoding.ASCII.GetBytes("beginbfchar"), true, false),
        (System.Text.Encoding.ASCII.GetBytes("beginbfrange"), true, false),
        (System.Text.Encoding.ASCII.GetBytes("endcodespacerange"), true, true),
        (System.Text.Encoding.ASCII.GetBytes("endbfchar"), true, true),
        (System.Text.Encoding.ASCII.GetBytes("endbfrange"), true, true),
        (System.Text.Encoding.ASCII.GetBytes("endcmap"), true, false),
    ];

    private static bool HasGluedKeyword(ReadOnlySpan<byte> source)
    {
        foreach (var (keyword, spaceBefore, countAfter) in Keywords)
        {
            for (int start = 0; ;)
            {
                int found = source[start..].IndexOf(keyword);
                if (found < 0) break;
                int at = start + found, end = at + keyword.Length;
                byte before = at > 0 ? source[at - 1] : (byte)' ';
                if (spaceBefore && !IsWhite(before) && before != (byte)'/') return true;
                if (countAfter && end < source.Length && char.IsAsciiDigit((char)source[end])
                    && before != (byte)'/' && !char.IsAsciiLetterOrDigit((char)before) && before != (byte)'_')
                    return true;
                start = at + 1;
            }
        }
        return false;
    }

    private static bool IsWhite(byte value) => value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or 0;

    internal static PdfToUnicodeMap ParseSimpleFont(ReadOnlyMemory<byte> source)
        => ParseFont(source, true);

    internal static PdfToUnicodeMap ParseFont(ReadOnlyMemory<byte> source, bool simpleFont,
        bool compatibilityRecovery = false, PdfToUnicodeMap? inherited = null, bool identityFont = false)
        => ParseCore(PdfCMapMetadata.WithoutDictionaries(source, compatibilityRecovery), 65536, simpleFont,
            compatibilityRecovery, inherited, identityFont);

    /// <summary>The operands of one block that holds every mapping a map may have, at three for each range. Aspose.Words writes
    /// a whole table as one block (issue 583).</summary>
    internal static int BlockOperands(int maximumMappings) => (int)Math.Clamp(maximumMappings * 3L, 4096, int.MaxValue);

    private static PdfToUnicodeMap ParseCore(ReadOnlyMemory<byte> source, int maximumMappings,
        bool simpleFont, bool compatibilityRecovery = false, PdfToUnicodeMap? inherited = null,
        bool identityFont = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumMappings);
        if (compatibilityRecovery) source = SeparateKeywords(source);
        var map = new PdfToUnicodeMap();
        if (inherited is not null)
        {
            map._characters.EnsureCapacity(inherited._characters.Count);
            foreach (var pair in inherited._characters) map._characters.Add(pair.Key, pair.Value);
            map._spaces.AddRange(inherited._spaces);
        }
        var localMappings = new HashSet<(uint Code, int Length)>();
        string? block = null;
        int count = 0;
        foreach (var instruction in PdfContentStreamReader.Read(source, maximumOperands: BlockOperands(maximumMappings)))
        {
            string op = instruction.Operator;
            var operands = instruction.Operands;
            if (op == "usecmap")
            {
                if (inherited is null)
                {
                    // A map can name its parent only inside the program. A predefined parent is
                    // merged under any mappings already read; recovery ignores an unknown one.
                    PdfToUnicodeMap? parent = operands is [PdfName parentName]
                        ? PdfPredefinedCMaps.FindUnicodeMap(parentName.ValueAsLatin1()) : null;
                    if (parent is null)
                    {
                        if (compatibilityRecovery && operands is [PdfName]) continue;
                        throw new NotSupportedException("Named inherited ToUnicode maps are not supported.");
                    }
                    foreach (var pair in parent._characters) map._characters.TryAdd(pair.Key, pair.Value);
                    foreach (var space in parent._spaces)
                        if (!map._spaces.Contains(space)) map._spaces.Add(space);
                    continue;
                }
                if (operands.Count != 1 || operands[0] is not PdfName)
                    throw new FormatException("Invalid inherited ToUnicode map reference.");
                continue;
            }
            if (op is "begincodespacerange" or "beginbfchar" or "beginbfrange")
            {
                if (block is not null || operands.Count != 1 || operands[0] is not PdfInteger number ||
                    number.Value < 0 || number.Value > maximumMappings)
                    throw new FormatException("Invalid ToUnicode block count.");
                block = op;
                count = (int)number.Value;
                continue;
            }
            if (block is null)
            {
                if (op is "endcodespacerange" or "endbfchar" or "endbfrange")
                    throw new FormatException("ToUnicode block end has no matching start.");
                continue;
            }
            if (op != "end" + block[5..]) throw new FormatException("Unterminated ToUnicode block.");
            int stride = block == "beginbfrange" ? 3 : 2;
            if ((long)count * stride != operands.Count
                && (!compatibilityRecovery || operands.Count % stride != 0
                    || operands.Count / stride > maximumMappings))
                throw new FormatException("ToUnicode block count does not match its entries.");
            for (int i = 0; i < operands.Count; i += stride)
            {
                var low = Code(operands[i]);
                if (block == "beginbfchar")
                {
                    map.Add(low, Unicode(Bytes(operands[i + 1]), compatibilityRecovery),
                        maximumMappings, compatibilityRecovery, localMappings);
                    continue;
                }
                var high = Code(operands[i + 1]);
                if (low.Length != high.Length || high.Code < low.Code)
                {
                    if (compatibilityRecovery && block == "beginbfrange") continue;
                    throw new FormatException("Invalid ToUnicode source range.");
                }
                if (block == "begincodespacerange")
                {
                    if (map._spaces.Count >= 256) throw new FormatException("Too many ToUnicode code spaces.");
                    var space = (low.Code, high.Code, low.Length);
                    if (!map._spaces.Contains(space)) map._spaces.Add(space);
                    continue;
                }
                ulong length = (ulong)high.Code - low.Code + 1;
                if (length > (ulong)maximumMappings) throw new FormatException("ToUnicode range exceeds the mapping limit.");
                if (operands[i + 2] is PdfArray destinations)
                {
                    if ((ulong)destinations.Count != length && !compatibilityRecovery)
                        throw new FormatException("ToUnicode destination array has the wrong length.");
                    int destinationCount = (int)Math.Min((ulong)destinations.Count, length);
                    for (int j = 0; j < destinationCount; j++)
                        map.Add((low.Code + (uint)j, low.Length),
                            Unicode(Bytes(destinations[j]), compatibilityRecovery), maximumMappings,
                            compatibilityRecovery, localMappings);
                }
                else
                {
                    byte[] destination = Bytes(operands[i + 2]);
                    for (ulong j = 0; j < length; j++)
                    {
                        map.Add((low.Code + (uint)j, low.Length),
                            Unicode(destination, compatibilityRecovery), maximumMappings,
                            compatibilityRecovery, localMappings);
                        if (j + 1 < length) Increment(destination);
                    }
                }
            }
            block = null;
        }
        if (block is not null) throw new FormatException("Unterminated ToUnicode block.");
        if (simpleFont)
        {
            // Simple-font strings contain one-byte codes even when a producer declares a two-byte CMap code space.
            var normalized = map._characters.Where(p => p.Key.Code <= 255).ToArray();
            map._characters.Clear();
            foreach (var pair in normalized) map._characters[(pair.Key.Code, 1)] = pair.Value;
            map._spaces.Clear();
            map._spaces.Add((0, 255, 1));
        }
        else if (compatibilityRecovery && identityFont && (map._characters.Count > 0
                ? map._characters.Keys.All(key => key.Length == 2)
                : map._spaces.Count > 0 && map._spaces.All(space => space.Length == 1)))
        {
            // Identity-H and Identity-V codes are two bytes. Two-byte mappings, or an empty map
            // that only declares a one-byte code space, cannot change that.
            map._spaces.Clear();
            map._spaces.Add((0, 65535, 2));
        }
        else if (map._spaces.Count == 0 && compatibilityRecovery
            && map._characters.Count > 0)
        {
            foreach (IGrouping<int, KeyValuePair<(uint Code, int Length), string>> group
                in map._characters.GroupBy(pair => pair.Key.Length))
                map._spaces.Add((group.Min(pair => pair.Key.Code),
                    group.Max(pair => pair.Key.Code), group.Key));
        }
        if (map._spaces.Count == 0) throw new FormatException("ToUnicode map has no code space.");
        map.ValidateSpaces();
        if (compatibilityRecovery) map.IncludeMappedCodeSpaces();
        foreach (var key in map._characters.Keys)
            if (!map._spaces.Any(s => s.Length == key.Length && key.Code >= s.Low && key.Code <= s.High))
                throw new FormatException("ToUnicode mapping lies outside its code space.");
        return map;
    }

    /// <summary>Decodes character codes, retaining ligatures and supplementary Unicode characters.</summary>
    public IReadOnlyList<PdfDecodedCharacter> Decode(ReadOnlySpan<byte> source)
        => DecodeCore(source, null, false, false);

    /// <summary>Decodes character codes while replacing invalid or incomplete codes.</summary>
    public IReadOnlyList<PdfDecodedCharacter> DecodeWithCompatibilityRecovery(
        ReadOnlySpan<byte> source)
        => DecodeCore(source, null, true, true);

    internal IReadOnlyList<PdfDecodedCharacter> DecodeWithFallback(ReadOnlySpan<byte> source, Func<uint, string?>? fallback)
        => DecodeCore(source, fallback, true, false);

    internal IReadOnlyList<PdfDecodedCharacter> DecodeWithCompatibilityRecovery(
        ReadOnlySpan<byte> source, Func<uint, string?>? fallback)
        => DecodeCore(source, fallback, true, true);

    private List<PdfDecodedCharacter> DecodeCore(ReadOnlySpan<byte> source,
        Func<uint, string?>? fallback, bool replaceMissing, bool recoverInvalidCodes)
    {
        var result = new List<PdfDecodedCharacter>();
        int offset = 0;
        while (offset < source.Length)
        {
            uint code = 0;
            bool matched = false;
            for (int length = 1; length <= 4 && offset + length <= source.Length; length++)
            {
                code = (code << 8) | source[offset + length - 1];
                bool inCodeSpace = false;
                foreach (var (low, high, spaceLength) in _spaces)
                {
                    if (spaceLength != length || code < low || code > high) continue;
                    inCodeSpace = true;
                    break;
                }
                if (!inCodeSpace) continue;
                if (!_characters.TryGetValue((code, length), out string? text))
                {
                    if (!replaceMissing) throw new NotSupportedException($"No Unicode mapping for character code {code:X}.");
                    text = fallback?.Invoke(code) ?? "\uFFFD";
                }
                result.Add(new PdfDecodedCharacter(code, length, text));
                offset += length;
                matched = true;
                break;
            }
            if (!matched)
            {
                if (!recoverInvalidCodes)
                    throw new FormatException(
                        "Text contains an incomplete or invalid character code.");
                code = source[offset++];
                result.Add(new PdfDecodedCharacter(
                    code, 1, fallback?.Invoke(code) ?? "\uFFFD"));
            }
        }
        return result;
    }

    private void IncludeMappedCodeSpaces()
    {
        var outside = _characters.Keys
            .Where(key => !_spaces.Any(s => s.Length == key.Length
                && key.Code >= s.Low && key.Code <= s.High)).ToList();
        // A code of a length no declared space has, which a declared space already starts, can never
        // be read, like <ffffffff> under a <0000> <FFFF> space (issue 572), so its mapping is dropped.
        foreach (var key in outside.Where(key => _spaces.All(s => s.Length != key.Length)
            && _spaces.Any(s => Overlaps(s, (key.Code, key.Code, key.Length)))).ToList())
        {
            _characters.Remove(key);
            outside.Remove(key);
        }
        var additions = outside
            .GroupBy(key => key.Length)
            .Select(group => (Low: group.Min(key => key.Code),
                High: group.Max(key => key.Code), Length: group.Key)).ToArray();
        if (additions.Length == 0) return;

        var spaces = _spaces.Concat(additions).OrderBy(s => s.Length).ThenBy(s => s.Low).ToArray();
        _spaces.Clear();
        foreach (var space in spaces)
        {
            if (_spaces.Count > 0 && _spaces[^1].Length == space.Length
                && space.Low <= _spaces[^1].High)
            {
                var (Low, High, Length) = _spaces[^1];
                _spaces[^1] = (Low, Math.Max(High, space.High), space.Length);
            }
            else _spaces.Add(space);
        }
        if (_spaces.Count > 256) throw new FormatException("Too many ToUnicode code spaces.");
        ValidateSpaces();
    }

    private static bool Overlaps((uint Low, uint High, int Length) a, (uint Low, uint High, int Length) b)
    {
        int length = Math.Min(a.Length, b.Length);
        uint al = a.Low >> (8 * (a.Length - length)), ah = a.High >> (8 * (a.Length - length));
        uint bl = b.Low >> (8 * (b.Length - length)), bh = b.High >> (8 * (b.Length - length));
        return al <= bh && bl <= ah;
    }

    private void ValidateSpaces()
    {
        for (int i = 0; i < _spaces.Count; i++)
        for (int j = i + 1; j < _spaces.Count; j++)
        {
            if (Overlaps(_spaces[i], _spaces[j])) throw new FormatException("Overlapping or ambiguous ToUnicode code spaces.");
        }
    }

    private void Add((uint Code, int Length) code, string text, int maximum,
        bool compatibilityRecovery, HashSet<(uint Code, int Length)>? localMappings = null)
    {
        if (localMappings is not null && !localMappings.Add(code))
        {
            if (compatibilityRecovery) return;
            throw new FormatException("Duplicate ToUnicode source mapping.");
        }
        if (!_characters.ContainsKey(code) && _characters.Count >= maximum)
            throw new FormatException("ToUnicode mapping limit exceeded.");
        _characters[code] = text;
    }

    private static (uint Code, int Length) Code(PdfObject value)
    {
        byte[] bytes = Bytes(value);
        if (bytes.Length is < 1 or > 4) throw new FormatException("Character codes must contain one to four bytes.");
        uint code = 0;
        foreach (byte b in bytes) code = (code << 8) | b;
        return (code, bytes.Length);
    }

    private static byte[] Bytes(PdfObject value) => value is PdfString text && text.Form == PdfStringForm.Hexadecimal
        ? text.Bytes.ToArray() : throw new FormatException("Expected a CMap hexadecimal string.");

    private static string Unicode(byte[] bytes, bool compatibilityRecovery)
    {
        if (bytes is [0xFF, 0xFD]) return "\uFFFD";
        if (bytes.Length == 0)
        {
            if (compatibilityRecovery) return "\uFFFD";
            throw new FormatException("Expected nonempty UTF-16BE text.");
        }
        if (bytes.Length % 2 != 0)
        {
            if (compatibilityRecovery) return Encoding.BigEndianUnicode.GetString(bytes);
            throw new FormatException("Expected nonempty UTF-16BE text.");
        }
        try { return Utf16.GetString(bytes); }
        catch (DecoderFallbackException e)
        {
            if (compatibilityRecovery)
                return Encoding.BigEndianUnicode.GetString(bytes);
            throw new FormatException("Invalid UTF-16BE mapping.", e);
        }
    }

    private static void Increment(byte[] bytes)
    {
        for (int i = bytes.Length - 1; i >= 0; i--)
            if (++bytes[i] != 0) return;
        throw new FormatException("ToUnicode destination range overflow.");
    }
}
