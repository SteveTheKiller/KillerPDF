using System.Globalization;
using System.Text;

namespace KillerPdf.Engine.Formats.Epub;

/// <summary>
/// Says where a line may end between two characters with no space between them. Chinese, Japanese, Korean and emoji allow it
/// nearly everywhere, apart from the signs that belong to the letter beside them (UAX #14 and the usual Japanese rules).
/// </summary>
internal sealed class EpubLineBreaks(string text)
{
    // Signs that never start a line and that no general category names: marks of repetition and length, small kana, middle dots,
    // dots and dashes, and the closing signs of Latin text.
    private const string NeverFirst = "!%),.:;?]}-/\u00A2\u00B0\u00B7\u2010\u2013\u2014\u2015\u2020\u2021\u2025\u2026\u2030\u2032\u2033\u203C\u2047\u2048\u2049\u2103"
        + "\u3000\u3001\u3002\u3005\u301C\u303B\u3041\u3043\u3045\u3047\u3049\u3063\u3083\u3085\u3087\u308E\u3095\u3096\u309B\u309C\u309D\u309E"
        + "\u30A0\u30A1\u30A3\u30A5\u30A7\u30A9\u30C3\u30E3\u30E5\u30E7\u30EE\u30F5\u30F6\u30FB\u30FC\u30FD\u30FE"
        + "\uFF01\uFF05\uFF0C\uFF0D\uFF0E\uFF0F\uFF1A\uFF1B\uFF1F\uFF5E\uFF61\uFF64\uFF65\uFF9E\uFF9F\uFFE0";
    // Signs of money and number, which stay with what follows.
    private const string NeverLast = "$\u00A3\u00A5\u20AC\u2116\uFF04\uFFE1\uFFE5";
    // Straight quotes don't say which side they are on, and the other signs hold both neighbors.
    private const string HoldsBoth = "\"'\u00A0\u2007\u200D\u2011\u202F\u2060\uFEFF";

    private HashSet<int>? _secondHalves;

    /// <summary>True when a line may end after the character at <paramref name="before"/>, so that the one at
    /// <paramref name="after"/> starts the next. Two characters that are both outside these scripts always give false.</summary>
    internal bool Allowed(int before, int after)
    {
        if (text[before] < 0x2E80 && text[after] < 0x2E80) return false;
        int next = Scalar(after);
        if (EpubEastAsianText.IsSilent(next)) return false;
        // A sign without room of its own belongs to the character it changes.
        while (before > 0 && EpubEastAsianText.IsSilent(Scalar(before)) && Scalar(before) != 0x200D)
            before -= before > 1 && char.IsLowSurrogate(text[before - 1]) ? 2 : 1;
        int previous = Scalar(before);
        if (!EpubEastAsianText.StandsAlone(previous) && !EpubEastAsianText.StandsAlone(next)) return false;
        if (Holds(HoldsBoth, previous) || Holds(HoldsBoth, next) || Holds(NeverLast, previous) || Holds(NeverFirst, next)) return false;
        if (CharUnicodeInfo.GetUnicodeCategory(previous) is UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation) return false;
        if (CharUnicodeInfo.GetUnicodeCategory(next) is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation) return false;
        if (next is >= 0x31F0 and <= 0x31FF or >= 0xFF67 and <= 0xFF70) return false;   // more small kana, and the narrow ones
        return !(FlagLetter(previous) && FlagLetter(next) && SecondHalves().Contains(after));
    }

    private int Scalar(int at) => Rune.TryGetRuneAt(text, at, out var rune) ? rune.Value : text[at];

    private static bool Holds(string signs, int scalar) => scalar <= char.MaxValue && signs.Contains((char)scalar);

    private static bool FlagLetter(int scalar) => scalar is >= 0x1F1E6 and <= 0x1F1FF;

    // Two letters make a flag, so in a row of them a line can end only after every second one.
    private HashSet<int> SecondHalves()
    {
        if (_secondHalves is not null) return _secondHalves;
        _secondHalves = [];
        bool half = false;
        for (int at = 0; at < text.Length; at += char.IsHighSurrogate(text[at]) ? 2 : 1)
        {
            if (!FlagLetter(Scalar(at))) half = false;
            else if (half) { _secondHalves.Add(at); half = false; }
            else half = true;
        }
        return _secondHalves;
    }
}
