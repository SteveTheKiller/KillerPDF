namespace KillerPDF.Services
{
    // ============================================================
    // Glyph coverage + the fallback chain (#168).
    //
    // The editor is WPF, which falls back per character across every installed
    // font, so anything typed looks right on screen. The save path embeds ONE
    // face and emits .notdef (a box) for anything that face lacks. So before
    // drawing, ask which family can actually carry this text.
    //
    // Coverage is read from the font's own 'cmap' table rather than from a
    // helper library: the bytes are already in hand (InstalledFontCatalog hands
    // back a standalone face, collections included), and parsing the table is
    // deterministic across font-library versions.
    //
    // SCOPE: this picks the best single family for a whole run of text, which
    // is what real documents need - a Japanese face covers Latin too, so a line
    // mixing English and Japanese still lands on one font. Text no ONE can carry
    // (say Japanese and Bengali in the same box) still falls back to the user's
    // font for the uncovered part; that case is what the commit-time warning is
    // for. True per-character run splitting would mean re-implementing
    // XTextFormatter's line breaking, which is not worth it for that tail.
    // ============================================================
    internal static class FontCoverage
    {
        // Per-script preference, first match wins. Sans-first throughout, mirroring what Windows
        // itself falls back to, so a saved file looks like the editor did. Every entry is a family
        // that ships with Windows; missing ones are skipped harmlessly at lookup time.
        // The CJK chains then name the faces Linux systems carry, so text there lands on its own language's face and not on
        // whichever installed font comes first by name. Phones have the last one of each too.
        private static readonly string[] ChainJapanese  = ["Yu Gothic UI", "Yu Gothic", "Meiryo", "MS Gothic", "Yu Mincho",
            "Noto Sans CJK JP", "Source Han Sans JP", "IPAexGothic", "IPAGothic", "TakaoGothic", "VL Gothic", "Droid Sans Fallback", "Noto Serif CJK JP"];
        private static readonly string[] ChainSimplified = ["Microsoft YaHei", "DengXian", "SimSun", "SimSun-ExtB",
            "Noto Sans CJK SC", "Source Han Sans SC", "WenQuanYi Zen Hei", "WenQuanYi Micro Hei", "Droid Sans Fallback", "Noto Serif CJK SC"];
        private static readonly string[] ChainTraditional = ["Microsoft JhengHei", "MingLiU", "PMingLiU", "MingLiU-ExtB",
            "Noto Sans CJK TC", "Source Han Sans TC", "AR PL UMing TW", "WenQuanYi Zen Hei", "Droid Sans Fallback", "Noto Serif CJK TC"];
        private static readonly string[] ChainKorean    = ["Malgun Gothic", "Gulim",
            "Noto Sans CJK KR", "Source Han Sans K", "NanumGothic", "UnDotum", "Droid Sans Fallback", "Noto Serif CJK KR"];
        private static readonly string[] ChainIndic     = ["Nirmala UI", "Noto Sans Devanagari", "Noto Sans Bengali", "Noto Sans Gurmukhi",
            "Noto Sans Gujarati", "Noto Sans Oriya", "Noto Sans Tamil", "Noto Sans Telugu", "Noto Sans Kannada", "Noto Sans Malayalam",
            "Noto Sans Sinhala", "Lohit Devanagari", "Lohit Bengali", "Lohit Tamil"];
        // Thai, Lao and Khmer: Leelawadee UI has all three.
        private static readonly string[] ChainThai      = ["Leelawadee UI", "Tahoma", "DokChampa", "DaunPenh",
            "Noto Sans Thai", "Noto Sans Lao", "Noto Sans Khmer", "Loma", "Phetsarath OT", "Khmer OS"];
        private static readonly string[] ChainArabic    = ["Segoe UI", "Tahoma", "Traditional Arabic",
            "Noto Sans Arabic", "Noto Naskh Arabic", "Noto Sans Hebrew", "DejaVu Sans"];
        // The families after the emoji font each bring a script or two of their own.
        private static readonly string[] ChainDefault   = ["Segoe UI", "Arial", "Tahoma", "Segoe UI Symbol", "Segoe UI Emoji",
            "Ebrima", "Gadugi", "Myanmar Text", "Microsoft Himalaya", "Mongolian Baiti", "Microsoft Yi Baiti", "Microsoft Tai Le",
            "Microsoft New Tai Lue", "Microsoft PhagsPa", "Javanese Text", "MV Boli", "Segoe UI Historic", "Cambria Math",
            "DejaVu Sans", "Noto Sans Symbols2", "Noto Sans Symbols", "Noto Sans Math"];
        // Linux' usual Noto Color Emoji has pictures only, which can't be drawn as text; these two have outlines.
        private static readonly string[] ChainEmoji     = ["Segoe UI Emoji", "Noto Emoji", "Symbola"];

        /// <summary>The family to draw <paramref name="text"/> with: the user's choice when it
        /// covers everything, otherwise the first family in the script's chain that does. Falls
        /// back to the user's choice when nothing covers it, so behavior never gets worse than
        /// before - the caller warns in that case. Empty text is covered by any installed family,
        /// so a preferred family that is not installed still gets a real one.</summary>
        internal static string PickFamily(string preferred, string? text)
        {
            text ??= "";
            if (Covers(preferred, text)) return preferred;

            foreach (var family in FamiliesFor(text))
            {
                if (string.Equals(family, preferred, StringComparison.OrdinalIgnoreCase)) continue;
                if (Covers(family, text)) return family;
            }
            return preferred;
        }

        /// <summary>The families to try for <paramref name="text"/>, best first. Chinese characters and the punctuation and
        /// wide letters of East Asia don't say which language they are in. When the text itself has nothing that does,
        /// <paramref name="context"/>, the sentence or paragraph it stands in, decides.</summary>
        internal static IEnumerable<string> FamiliesFor(string text, string? context = null)
        {
            foreach (var family in ChainFor(text, context)) yield return family;
        }

        /// <summary>The installed families that together have what <paramref name="preferred"/> lacks of a book's chapter, in the
        /// order they are needed. Chinese characters look different in each language, so the book's language decides, then the
        /// text. A family that <paramref name="usable"/> turns down is passed over.</summary>
        internal static IReadOnlyList<string> FamiliesToAdd(string preferred, string text, string? language, Func<string, bool> usable)
        {
            var added = new List<string>();
            var seen = new HashSet<int>();
            List<string>? eastAsian = null;
            foreach (int cp in CodePoints(text))
            {
                if (cp < 0x80 || cp is >= 0xD800 and <= 0xDFFF || !seen.Add(cp)) continue;
                string letter = char.ConvertFromUtf32(cp);
                if (CoversInABook(preferred, letter) || added.Any(family => CoversInABook(family, letter))) continue;
                // One font for all emoji, because the few that Segoe UI Symbol has too look different there.
                IEnumerable<string> families = cp is >= 0x1F000 and <= 0x1FAFF ? ChainEmoji.Concat(ChainDefault)
                    : EastAsian(cp) ? eastAsian ??= [.. EastAsianChains(ChainNamed(language) ?? LanguageOf(text)).Distinct()]
                    : ChainFor(letter, null);
                if (families.FirstOrDefault(family => CoversInABook(family, letter) && usable(family)) is { } found) added.Add(found);
            }
            return added;
        }

        // The chain for a language code as a book gives it, such as "ja", "zh-TW" or "zh-Hant".
        private static string[]? ChainNamed(string? language)
        {
            string[] parts = (language ?? "").Trim().ToLowerInvariant().Split('-', '_');
            return parts[0] switch
            {
                "ja" => ChainJapanese,
                "ko" => ChainKorean,
                "zh" => parts.Intersect(["hant", "tw", "hk", "mo"]).Any() ? ChainTraditional : ChainSimplified,
                _ => null
            };
        }

        /// <summary>True when no installed family in the text's chain can render all of it, so the
        /// save will contain boxes however it is drawn. Drives the commit-time warning.</summary>
        internal static bool WillLoseGlyphs(string preferred, string? text)
            => !string.IsNullOrEmpty(text) && !Covers(PickFamily(preferred, text), text!);

        /// <summary>The characters that survive nothing - what the warning shows the user.</summary>
        internal static string UncoveredChars(string family, string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var cov = CoverageFor(family);
            if (cov is null) return "";
            var bad = new List<char>();
            foreach (int cp in CodePoints(text!))
            {
                if (cov.Covers(cp) || IsIgnorable(cp)) continue;
                string s = char.ConvertFromUtf32(cp);
                foreach (char c in s) if (!bad.Contains(c)) bad.Add(c);
                if (bad.Count >= 12) break;   // a sample is enough; the box could be a whole page
            }
            return new string([.. bad]);
        }

        // ── Chain selection ───────────────────────────────────────────────────────────────────

        // Picked from the first character that needs help, not the first character overall: a line
        // starting "Re: " and continuing in Japanese is Japanese text, not Latin text.
        private static IEnumerable<string> ChainFor(string text, string? context)
        {
            foreach (int cp in CodePoints(text))
            {
                if (cp < 0x0370) continue;   // Latin / punctuation: no chain needed to decide
                if (EastAsian(cp)) return EastAsianChains(text, context);
                if (cp is >= 0x0E00 and <= 0x0EFF or >= 0x1780 and <= 0x17FF or >= 0x19E0 and <= 0x19FF)
                    return ChainThai.Concat(ChainDefault);                        // Thai, Lao and Khmer
                if (cp is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFC)
                    return ChainArabic.Concat(ChainDefault);                      // Hebrew + Arabic
                if (cp is >= 0x0900 and <= 0x0DFF) return ChainIndic.Concat(ChainDefault);   // Devanagari..Sinhala
            }
            return ChainDefault;
        }

        // The letters of the four languages, and the punctuation, circled and wide forms they share.
        internal static bool EastAsian(int cp) =>
            cp is >= 0x1100 and <= 0x11FF or >= 0x2E80 and <= 0x9FFF or >= 0xA960 and <= 0xA97F or >= 0xAC00 and <= 0xD7FF
                or >= 0xF900 and <= 0xFAFF or >= 0xFE30 and <= 0xFE4F or >= 0xFF00 and <= 0xFFEF or >= 0x1B000 and <= 0x1B16F
                or >= 0x20000 and <= 0x323AF;

        // The language's own families first, then the other three's, which have what it misses.
        private static IEnumerable<string> EastAsianChains(string text, string? context) => EastAsianChains(LanguageOf(text) ?? LanguageOf(context));

        private static IEnumerable<string> EastAsianChains(string[]? first)
        {
            return (first ?? ChainSimplified).Concat(ChainJapanese).Concat(ChainSimplified).Concat(ChainTraditional).Concat(ChainKorean).Concat(ChainDefault);
        }

        // Kana is only Japanese, Hangul only Korean, and Bopomofo only Traditional Chinese. Chinese characters on their own
        // could be any of them, and are taken for Simplified Chinese.
        private static string[]? LanguageOf(string? text)
        {
            foreach (int cp in CodePoints(text ?? ""))
            {
                if (cp is >= 0x3041 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9F && cp is not 0x30FB) return ChainJapanese;
                if (cp is >= 0xAC00 and <= 0xD7FF or >= 0x1100 and <= 0x11FF or >= 0x3131 and <= 0x318E or >= 0xFFA1 and <= 0xFFDC) return ChainKorean;
                if (cp is >= 0x3105 and <= 0x312F) return ChainTraditional;
            }
            return null;
        }

        // ── Coverage ──────────────────────────────────────────────────────────────────────────

        private static readonly Dictionary<string, CmapCoverage?> Cache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, CmapCoverage?> BookCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Lock Gate = new();

        internal static bool Covers(string family, string text) => Covers(CoverageFor(family), text);

        // A book can be set in a font with PostScript outlines too.
        private static bool CoversInABook(string family, string text) => Covers(CoverageFor(family, BookCache, InstalledFontCatalog.BookFaceBytes), text);

        private static bool Covers(CmapCoverage? cov, string text)
        {
            if (cov is null) return false;   // not installed / unreadable: cannot promise anything
            foreach (int cp in CodePoints(text))
                if (!cov.Covers(cp) && !IsIgnorable(cp)) return false;
            return true;
        }

        // Whitespace and control characters never render a box, so they must not veto a font.
        private static bool IsIgnorable(int cp) =>
            cp is 0x09 or 0x0A or 0x0D or 0x20 or 0xA0 or 0x200B or 0x200C or 0x200D or 0xFEFF;

        private static CmapCoverage? CoverageFor(string family) => CoverageFor(family, Cache, InstalledFontCatalog.RegularFaceBytes);

        private static CmapCoverage? CoverageFor(string family, Dictionary<string, CmapCoverage?> cache, Func<string, byte[]?> face)
        {
            lock (Gate)
            {
                if (cache.TryGetValue(family, out var hit)) return hit;
                CmapCoverage? cov = null;
                try
                {
                    var bytes = face(family);
                    if (bytes is not null) cov = CmapCoverage.Parse(bytes);
                }
                catch { cov = null; }
                cache[family] = cov;
                return cov;
            }
        }

        private static IEnumerable<int> CodePoints(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    yield return char.ConvertToUtf32(s[i], s[i + 1]);
                    i++;
                }
                else yield return s[i];
            }
        }
    }
}
