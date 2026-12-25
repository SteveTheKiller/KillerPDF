using System.Globalization;

namespace KillerPdf.Engine.Formats.Epub;

/// <summary>What the layout needs to know about Chinese, Japanese and Korean letters and about emoji.</summary>
internal static class EpubEastAsianText
{
    /// <summary>
    /// True for a letter, sign or emoji that is drawn on its own, from left to right, with no joining. Marks that sit on another
    /// letter and the loose parts of Hangul syllables are not. A code the Unicode tables don't know yet, such as a newer emoji,
    /// is, and shows the box for a missing character.
    /// </summary>
    internal static bool StandsAlone(int scalar) => scalar is
            >= 0x2E80 and <= 0x31FF      // radicals, punctuation, kana, Bopomofo, Hangul letters, strokes
            or >= 0x3200 and <= 0x9FFF   // enclosed and square forms, Chinese characters
            or >= 0xAC00 and <= 0xD7A3   // Hangul syllables
            or >= 0xF900 and <= 0xFAFF   // compatibility characters
            or >= 0xFE10 and <= 0xFE1F or >= 0xFE30 and <= 0xFE6F or >= 0xFF01 and <= 0xFFEE   // vertical, small, wide and narrow forms
            or >= 0x1AFF0 and <= 0x1B2FF   // older kana and Nushu
            or >= 0x1F000 and <= 0x1FBFF   // emoji and other pictures
            or >= 0x20000 and <= 0x3FFFD   // more Chinese characters
        && CharUnicodeInfo.GetUnicodeCategory(scalar) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control);

    /// <summary>
    /// True for a sign that only changes the character before it: the joiner, the variation selectors, the frame of a key, the
    /// skin tones and the letters inside a flag. A single letter has no place for them, so they take no room and draw nothing.
    /// </summary>
    internal static bool IsSilent(int scalar) => scalar is 0x200D or 0x20E3 or >= 0xFE00 and <= 0xFE0F
        or >= 0x1F3FB and <= 0x1F3FF or >= 0xE0020 and <= 0xE007F or >= 0xE0100 and <= 0xE01EF;
}
