using System.Globalization;
using System.Text;

namespace KillerPdf.Engine.Fonts;

/// <summary>A piece of one line in visual order. Right-to-left text stays in logical order, so the
/// caller places its text elements from the right and draws each one's <see cref="PdfBidiText.Mirrored"/>
/// glyph while keeping the typed character for copy and search.</summary>
public readonly record struct PdfBidiRun(string Text, bool RightToLeft);

/// <summary>
/// The Unicode bidirectional algorithm for a left-to-right paragraph without explicit embeddings,
/// which covers Hebrew mixed with numbers and Latin. Directions are resolved over the whole paragraph
/// and each wrapped line is reordered on its own, as UAX #9 and WPF do. Arabic needs shaping the
/// engine does not do, so it keeps reading as left-to-right text here. Text the engine draws on a
/// page (form field and annotation appearances) goes through <see cref="VisualOrder"/> first; the
/// desktop app places its own text boxes from <see cref="VisualRuns(string, int, int)"/>.
/// </summary>
public static class PdfBidiText
{
    private enum Kind { L, R, AL, EN, AN, ES, ET, CS, NSM, WS, S, ON }

    /// <summary>The embedding level of every UTF-16 unit of a paragraph that reads in the given direction. Text on
    /// an even level runs from left to right, text on an odd one from right to left. Unlike in
    /// <see cref="VisualRuns(string)"/>, Arabic and every other right-to-left script counts as such, so this is for a
    /// caller that joins the letters itself. Two brackets that belong together take one direction. Embedding marks have no
    /// rules of their own.</summary>
    /// <param name="paragraph">The whole paragraph, before it is broken into lines.</param>
    /// <param name="rightToLeft">The paragraph's own direction.</param>
    /// <param name="marked">True for the units whose spaces and signs the document marks as right to left, as a Word
    /// run with <c>w:rtl</c> does.</param>
    public static int[] Levels(string paragraph, bool rightToLeft, Func<int, bool>? marked = null)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        return ResolveLevels(paragraph, out _, rightToLeft, arabic: true, marked);
    }

    /// <summary>The indexes of one line's pieces in the order they are drawn from left to right, from the level of each
    /// piece (UAX #9 L2).</summary>
    public static int[] DrawnOrder(IReadOnlyList<int> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        int count = levels.Count;
        int[] order = [.. Enumerable.Range(0, count)];
        // From the highest level down to 1, reverse every stretch at that level or above.
        for (int level = count == 0 ? 0 : levels.Max(); level >= 1; level--)
            for (int i = 0; i < count; i++)
            {
                if (levels[order[i]] < level) continue;
                int end = i;
                while (end < count && levels[order[end]] >= level) end++;
                Array.Reverse(order, i, end - i);
                i = end - 1;
            }
        return order;
    }

    /// <summary>The runs of a line that is a whole paragraph, in visual order.</summary>
    public static IReadOnlyList<PdfBidiRun> VisualRuns(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return VisualRuns(line, 0, line.Length);
    }

    /// <summary>The runs of the wrapped line that starts at <paramref name="start"/> in its hard
    /// paragraph, in visual order.</summary>
    public static IReadOnlyList<PdfBidiRun> VisualRuns(string paragraph, int start, int length)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        string line = paragraph.Substring(start, length);
        List<(int Start, string Text)> elements = Elements(line);
        if (elements.Count == 0) return [];
        // A line with no right-to-left character is laid out at the paragraph level unchanged.
        if (!elements.Any(element => Classify(element.Text) == Kind.R)) return [new PdfBidiRun(line, false)];

        int[] levels = ResolveLevels(paragraph, out Kind[] original);
        int count = elements.Count;
        var lineLevels = new int[count];
        var lineKinds = new Kind[count];
        for (int i = 0; i < count; i++)
        {
            lineLevels[i] = levels[start + elements[i].Start];
            lineKinds[i] = original[start + elements[i].Start];
        }
        // L1: tabs, and spaces before a tab or at the line end, return to the paragraph level.
        bool reset = true;
        for (int i = count - 1; i >= 0; i--)
        {
            if (lineKinds[i] == Kind.S) { lineLevels[i] = 0; reset = true; }
            else if (reset && lineKinds[i] == Kind.WS) lineLevels[i] = 0;
            else reset = false;
        }

        int[] order = DrawnOrder(lineLevels);

        var runs = new List<PdfBidiRun>();
        for (int i = 0; i < count;)
        {
            int level = lineLevels[order[i]];
            bool rightToLeft = level % 2 == 1;
            int step = rightToLeft ? -1 : 1;
            int end = i + 1;
            while (end < count && lineLevels[order[end]] == level && order[end] == order[end - 1] + step) end++;
            int first = rightToLeft ? order[end - 1] : order[i];
            var text = new StringBuilder();
            for (int index = first; index < first + end - i; index++) text.Append(elements[index].Text);
            runs.Add(new PdfBidiRun(text.ToString(), rightToLeft));
            i = end;
        }
        return runs;
    }

    /// <summary>The glyph a right-to-left run draws for an element: its Bidi_Mirroring_Glyph pair
    /// when it has one (UAX #9 L4), otherwise the element itself.</summary>
    public static string Mirrored(string element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Length == 1 && MirrorPairs.TryGetValue(element[0], out char mirror) ? mirror.ToString() : element;
    }

    /// <summary>One line's text elements in the order they are seen from left to right: what each one
    /// draws, and what was typed for it. A letter keeps its marks, and a bracket inside right-to-left
    /// text draws its mirror image but copies as the bracket that was typed.</summary>
    internal static IReadOnlyList<(string Drawn, string Typed)> VisualOrder(string line)
    {
        var result = new List<(string, string)>();
        foreach (PdfBidiRun run in VisualRuns(line))
        {
            var elements = Elements(run.Text).Select(element => element.Text).ToList();
            if (run.RightToLeft) elements.Reverse();
            foreach (string element in elements)
                result.Add((run.RightToLeft ? Mirrored(element) : element, element));
        }
        return result;
    }

    /// <summary>True when the text has a right-to-left letter, so drawing it needs <see cref="VisualOrder"/>.</summary>
    internal static bool HasRightToLeft(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
            if (Classify(rune) == Kind.R) return true;
        return false;
    }

    // Embedding levels per UTF-16 index for a paragraph, from rules W1 to I2.
    private static int[] ResolveLevels(string paragraph, out Kind[] originalByChar,
        bool rightToLeft = false, bool arabic = false, Func<int, bool>? marked = null)
    {
        List<(int Start, string Text)> elements = Elements(paragraph);
        int count = elements.Count;
        Kind own = rightToLeft ? Kind.R : Kind.L;
        var original = elements.Select(element => Classify(element.Text, arabic)).ToArray();
        var kinds = (Kind[])original.Clone();

        // W1: a mark with no base takes the kind of what it follows.
        for (int i = 0; i < count; i++)
            if (kinds[i] == Kind.NSM) kinds[i] = i == 0 ? own : kinds[i - 1];
        // W2 and W3: a European number after an Arabic letter counts as an Arabic one, and the letter is right-to-left text.
        bool afterArabic = false;
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] is Kind.L or Kind.R or Kind.AL) afterArabic = kinds[i] == Kind.AL;
            else if (kinds[i] == Kind.EN && afterArabic) kinds[i] = Kind.AN;
            if (kinds[i] == Kind.AL) kinds[i] = Kind.R;
        }
        // W4: one separator between two numbers of a kind joins them.
        for (int i = 1; i + 1 < count; i++)
        {
            if (kinds[i - 1] == Kind.EN && kinds[i + 1] == Kind.EN && kinds[i] is Kind.ES or Kind.CS)
                kinds[i] = Kind.EN;
            else if (kinds[i - 1] == Kind.AN && kinds[i + 1] == Kind.AN && kinds[i] == Kind.CS)
                kinds[i] = Kind.AN;
        }
        // W5: currency and percent signs touching a European number join it.
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] != Kind.ET) continue;
            int end = i;
            while (end < count && kinds[end] == Kind.ET) end++;
            if ((i > 0 && kinds[i - 1] == Kind.EN) || (end < count && kinds[end] == Kind.EN))
                for (int j = i; j < end; j++) kinds[j] = Kind.EN;
            i = end - 1;
        }
        // W6: the separators and terminators left over are neutral.
        for (int i = 0; i < count; i++)
            if (kinds[i] is Kind.ES or Kind.ET or Kind.CS) kinds[i] = Kind.ON;
        // W7: a European number after left-to-right text is left-to-right text.
        Kind strong = own;
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] is Kind.L or Kind.R) strong = kinds[i];
            else if (kinds[i] == Kind.EN && strong == Kind.L) kinds[i] = Kind.L;
            else if (kinds[i] is Kind.WS or Kind.S or Kind.ON && marked?.Invoke(elements[i].Start) == true) kinds[i] = Kind.R;
        }
        if (arabic) PairBrackets(elements, kinds, own);
        // N1 and N2: neutrals between text of one direction take it (numbers count as right-to-left),
        // and the rest follow the paragraph.
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] is not (Kind.WS or Kind.S or Kind.ON)) continue;
            int end = i;
            while (end < count && kinds[end] is Kind.WS or Kind.S or Kind.ON) end++;
            Kind before = i == 0 ? own : Direction(kinds[i - 1]);
            Kind after = end == count ? own : Direction(kinds[end]);
            for (int j = i; j < end; j++) kinds[j] = before == after ? before : own;
            i = end - 1;
        }

        // I1 and I2: right-to-left text is on level 1, numbers are on level 2, and left-to-right text is on level 0, or on
        // level 2 inside a right-to-left paragraph.
        var levels = new int[paragraph.Length];
        originalByChar = new Kind[paragraph.Length];
        for (int i = 0; i < count; i++)
        {
            int level = kinds[i] switch { Kind.R => 1, Kind.EN or Kind.AN => 2, _ => rightToLeft ? 2 : 0 };
            for (int c = elements[i].Start; c < elements[i].Start + elements[i].Text.Length; c++)
            {
                levels[c] = level;
                originalByChar[c] = original[i];
            }
        }
        return levels;
    }

    // N0: two brackets that belong together take one direction, the paragraph's when the text between them has any of it.
    // With only the other direction between them, they take it if the text before them has it too.
    private static void PairBrackets(List<(int Start, string Text)> elements, Kind[] kinds, Kind own)
    {
        const int DeepestNesting = 63;   // BD16 gives up beyond it
        var open = new List<int>();
        var pairs = new List<(int Open, int Close)>();
        for (int i = 0; i < kinds.Length; i++)
        {
            if (kinds[i] != Kind.ON || elements[i].Text.Length != 1) continue;
            char bracket = elements[i].Text[0];
            UnicodeCategory category = char.GetUnicodeCategory(bracket);
            if (category == UnicodeCategory.OpenPunctuation && MirrorPairs.ContainsKey(bracket))
            {
                if (open.Count == DeepestNesting) break;
                open.Add(i);
            }
            else if (category == UnicodeCategory.ClosePunctuation && MirrorPairs.TryGetValue(bracket, out char opening))
            {
                int match = open.FindLastIndex(index => elements[index].Text[0] == opening);
                if (match < 0) continue;
                pairs.Add((open[match], i));
                open.RemoveRange(match, open.Count - match);
            }
        }
        pairs.Sort();
        foreach ((int first, int last) in pairs)
        {
            Kind? direction = null;
            for (int i = first + 1; i < last && direction != own; i++)
                if (Direction(kinds[i]) is Kind.L or Kind.R) direction = Direction(kinds[i]);
            if (direction is not Kind inside) continue;
            if (inside != own)
            {
                int before = first - 1;
                while (before >= 0 && Direction(kinds[before]) is not (Kind.L or Kind.R)) before--;
                if (before < 0 || Direction(kinds[before]) != inside) inside = own;
            }
            kinds[first] = kinds[last] = inside;
        }
    }

    private static List<(int Start, string Text)> Elements(string text)
    {
        var elements = new List<(int, string)>();
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext()) elements.Add((enumerator.ElementIndex, enumerator.GetTextElement()));
        return elements;
    }

    private static Kind Direction(Kind kind) => kind is Kind.EN or Kind.AN ? Kind.R : kind;

    // A text element takes the class of its first scalar; a lone surrogate reads as U+FFFD.
    private static Kind Classify(string element, bool arabic = false)
    {
        Rune.DecodeFromUtf16(element, out Rune rune, out _);
        return arabic && ArabicKind(rune) is Kind kind ? kind : Classify(rune);
    }

    // The classes of Arabic, Syriac, Thaana and the other right-to-left scripts, from the Unicode DerivedBidiClass data.
    // Null leaves the character to the general rules, which know Hebrew, digits and marks.
    private static Kind? ArabicKind(Rune rune)
    {
        int value = rune.Value;
        if (value is >= 0x0600 and <= 0x0605 or 0x06DD or 0x0890 or 0x0891 or 0x08E2 or >= 0x10D30 and <= 0x10D39
            or >= 0x10E60 and <= 0x10E7E) return Kind.AN;
        if (value is 0x0609 or 0x060A or 0x066A) return Kind.ET;
        if (value == 0x060C) return Kind.CS;
        if (value is 0x0606 or 0x0607 or 0x060E or 0x060F or 0x06DE or 0x06E9 or >= 0xFD3E and <= 0xFD4F or 0xFDCF
            or >= 0xFDFD and <= 0xFDFF) return Kind.ON;
        if (value is >= 0x0660 and <= 0x0669 or 0x066B or 0x066C or >= 0x06F0 and <= 0x06F9
            || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark) return null;
        if (value is >= 0x0600 and <= 0x07BF or >= 0x0860 and <= 0x08FF or >= 0xFB50 and <= 0xFDFC or >= 0xFE70 and <= 0xFEFE
            or >= 0x10D00 and <= 0x10D3F or >= 0x10F30 and <= 0x10F6F or >= 0x1EC70 and <= 0x1ECBF or >= 0x1ED00 and <= 0x1ED4F
            or >= 0x1EE00 and <= 0x1EEFF) return Kind.AL;
        return value is >= 0x07C0 and <= 0x085F or >= 0x10800 and <= 0x10FFF or >= 0x1E800 and <= 0x1EFFF ? Kind.R : null;
    }

    private static Kind Classify(Rune rune)
    {
        int value = rune.Value;
        if (value == 0xFB29) return Kind.ES;
        if (value is >= 0x0590 and <= 0x05FF or >= 0xFB1D and <= 0xFB4F or 0x200F) return Kind.R;
        if (value is >= '0' and <= '9' or 0xB2 or 0xB3 or 0xB9 or 0x2070 or >= 0x2074 and <= 0x2079
            or >= 0x2080 and <= 0x2089 or >= 0x2488 and <= 0x249B or >= 0x06F0 and <= 0x06F9
            or >= 0xFF10 and <= 0xFF19 or >= 0x1F100 and <= 0x1F10A) return Kind.EN;
        if (value is >= 0x0660 and <= 0x0669 or 0x066B or 0x066C) return Kind.AN;
        if (value is '+' or '-' or 0x207A or 0x207B or 0x208A or 0x208B or 0x2212 or 0xFE62 or 0xFE63
            or 0xFF0B or 0xFF0D) return Kind.ES;
        if (value is '#' or '$' or '%' or >= 0xA2 and <= 0xA5 or 0xB0 or 0xB1 or 0x058F or 0x0E3F or 0x17DB
            or >= 0x2030 and <= 0x2034 or >= 0x20A0 and <= 0x20CF or 0x212E or 0x2213 or 0xFE5F or 0xFE69
            or 0xFE6A or 0xFF03 or 0xFF04 or 0xFF05 or 0xFFE0 or 0xFFE1 or 0xFFE5 or 0xFFE6) return Kind.ET;
        if (value is ',' or '.' or '/' or ':' or 0xA0 or 0x202F or 0x2044 or 0xFE50 or 0xFE52 or 0xFE55
            or 0xFF0C or 0xFF0E or 0xFF0F or 0xFF1A) return Kind.CS;
        if (value == '\t') return Kind.S;
        if (value is ' ' or 0x1680 or >= 0x2000 and <= 0x200A or 0x2028 or 0x205F or 0x3000) return Kind.WS;
        if (value == 0x200E) return Kind.L;
        // Most spacing modifier letters are neutral; only the letter-like ones are left-to-right.
        if (value is >= 0x02B9 and <= 0x02FF)
            return value is <= 0x02BA or >= 0x02C2 and <= 0x02CF or >= 0x02D2 and <= 0x02DF
                or >= 0x02E5 and <= 0x02ED or >= 0x02EF ? Kind.ON : Kind.L;
        return Rune.GetUnicodeCategory(rune) switch
        {
            UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format => Kind.NSM,
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber
                or UnicodeCategory.PrivateUse => Kind.L,
            // Fractions, circled and other number signs are neutral (the European ones are above).
            _ => value is >= 0x1F1E6 and <= 0x1F1FF ? Kind.L : Kind.ON
        };
    }

    // L4: Bidi_Mirroring_Glyph pairs from the Unicode BidiMirroring data for the characters text
    // boxes meet: brackets, quotation marks, comparison and set signs, and their full-width forms.
    private static readonly Dictionary<char, char> MirrorPairs = BuildMirrorPairs(
        "()", "<>", "[]", "{}", "«»", "‹›", "⁅⁆", "⁽⁾", "₍₎",
        "∈∋", "∉∌", "∊∍", "∼∽", "≃⋍", "≒≓",
        "≔≕", "≤≥", "≦≧", "≨≩", "≪≫", "≮≯",
        "≰≱", "≲≳", "≴≵", "≶≷", "≸≹", "≺≻",
        "≼≽", "≾≿", "⊀⊁", "⊂⊃", "⊄⊅", "⊆⊇",
        "⊈⊉", "⊊⊋", "⊏⊐", "⊑⊒", "⊢⊣", "⊰⊱",
        "⊲⊳", "⊴⊵", "⊶⊷", "⋉⋊", "⋋⋌", "⋐⋑",
        "⋖⋗", "⋘⋙", "⋚⋛", "⋜⋝", "⋞⋟", "⋠⋡",
        "⋢⋣", "⋤⋥", "⋦⋧", "⋨⋩", "⋪⋫", "⋬⋭",
        "⋰⋱", "⌈⌉", "⌊⌋", "〈〉", "❨❩", "❪❫",
        "❬❭", "❮❯", "❰❱", "❲❳", "❴❵", "⟃⟄",
        "⟅⟆", "⟦⟧", "⟨⟩", "⟪⟫", "⟬⟭", "⟮⟯",
        "⦃⦄", "⦅⦆", "⦇⦈", "⦉⦊", "⦋⦌", "⦍⦐",
        "⦏⦎", "⦑⦒", "⦓⦔", "⦕⦖", "⦗⦘", "⧼⧽",
        "⸂⸃", "⸄⸅", "⸉⸊", "⸌⸍", "⸜⸝", "⸠⸡",
        "⸢⸣", "⸤⸥", "⸦⸧", "⸨⸩", "〈〉", "《》",
        "「」", "『』", "【】", "〔〕", "〖〗", "〘〙",
        "〚〛", "﹙﹚", "﹛﹜", "﹝﹞", "﹤﹥", "（）",
        "＜＞", "［］", "｛｝", "｟｠", "｢｣");

    private static Dictionary<char, char> BuildMirrorPairs(params string[] pairs)
    {
        var map = new Dictionary<char, char>();
        foreach (string pair in pairs)
        {
            map[pair[0]] = pair[1];
            map[pair[1]] = pair[0];
        }
        return map;
    }
}
