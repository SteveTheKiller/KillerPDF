namespace KillerPdf.Engine.Documents;

// Issue #545: LibreOffice, Word and browsers draw Hebrew and Arabic left to right, one glyph after another, so the page
// text came out backwards ("םולש" for "שלום") and Find, Find and Redact and text export missed it. These helpers put
// right-to-left text back in reading order: the letters of a right-to-left word, and a row of right-to-left words on
// one line. Numbers and Latin letters inside them keep their own left-to-right order. Text a PDF already stores in
// reading order is drawn right to left, and is left alone.
internal static class PdfReadingOrder
{
    internal static bool IsRightToLeft(char c) =>
        (c >= '֐' && c <= 'ࣿ') || (c >= 'יִ' && c <= '﷿') || (c >= 'ﹰ' && c <= '﻿');

    private static bool IsLeftToRight(char c) => char.IsDigit(c) || (char.IsLetter(c) && !IsRightToLeft(c));

    /// <summary>Whether right-to-left letters outnumber left-to-right ones.</summary>
    internal static bool IsRightToLeft(string text)
    {
        int rtl = 0, ltr = 0;
        foreach (char c in text)
        {
            if (IsRightToLeft(c)) rtl++;
            else if (char.IsLetter(c)) ltr++;
        }
        return rtl > ltr;
    }

    private static bool HasLeftToRightLetter(string text) => text.Any(c => char.IsLetter(c) && !IsRightToLeft(c));

    /// <summary>A word's letters in reading order, or the same letters when they already are.</summary>
    internal static IReadOnlyList<PdfExtractedLetter> Letters(IReadOnlyList<PdfExtractedLetter> letters)
    {
        if (letters.Count < 2 || !DrawnLeftToRight(letters[0], letters[^1])
            || !IsRightToLeft(string.Concat(letters.Select(letter => letter.Value)))) return letters;
        return Reorder(letters, letter => letter.Value.Any(IsLeftToRight));
    }

    /// <summary>Words with each row of right-to-left words on a line turned to reading order.</summary>
    internal static List<PdfExtractedWord> Words(List<PdfExtractedWord> words)
    {
        var result = new List<PdfExtractedWord>(words.Count);
        int index = 0;
        while (index < words.Count)
        {
            int end = index;
            while (end + 1 < words.Count && Joins(words[end], words[end + 1])) end++;
            AddRow(words, index, end, result);
            index = end + 1;
        }
        return result;

        static bool Joins(PdfExtractedWord previous, PdfExtractedWord next)
        {
            if (HasLeftToRightLetter(previous.Text) || HasLeftToRightLetter(next.Text)) return false;
            if (next.BoundingBox.Left <= previous.BoundingBox.Left) return false;
            double overlap = Math.Min(previous.BoundingBox.Top, next.BoundingBox.Top)
                - Math.Max(previous.BoundingBox.Bottom, next.BoundingBox.Bottom);
            return overlap > 0.5 * Math.Min(previous.BoundingBox.Height, next.BoundingBox.Height);
        }
    }

    // A row of words with no Latin letters, drawn left to right on one line. When it holds a right-to-left word the whole
    // row turns around, numbers too: "שקל 100" is drawn as "100 לקש" even inside an English sentence.
    private static void AddRow(List<PdfExtractedWord> words, int start, int end, List<PdfExtractedWord> result)
    {
        bool turn = Enumerable.Range(start, end - start + 1).Any(i => IsRightToLeft(words[i].Text));
        for (int i = start; i <= end; i++) result.Add(words[turn ? end - (i - start) : i]);
    }

    /// <summary>A line's text in reading order, when its letters were drawn left to right.</summary>
    internal static string Line(string text, IReadOnlyList<PdfExtractedTextRun> runs)
    {
        if (runs.Count == 0 || !text.Any(IsRightToLeft)) return text;
        if (!DrawnLeftToRight(runs[0].Letters[0], runs[^1].Letters[^1])) return text;
        string[] tokens = text.Split(' ');
        for (int i = 0; i < tokens.Length; i++)
            if (tokens[i].Length > 1 && IsRightToLeft(tokens[i]))
                tokens[i] = new string(Reorder(tokens[i].ToCharArray(), IsLeftToRight).ToArray());
        var ordered = new List<string>(tokens.Length);
        int index = 0;
        while (index < tokens.Length)
        {
            int end = index;
            if (!HasLeftToRightLetter(tokens[index]))
                while (end + 1 < tokens.Length && !HasLeftToRightLetter(tokens[end + 1])) end++;
            bool turn = Enumerable.Range(index, end - index + 1).Any(i => IsRightToLeft(tokens[i]));
            for (int i = index; i <= end; i++) ordered.Add(tokens[turn ? end - (i - index) : i]);
            index = end + 1;
        }
        return string.Join(' ', ordered);
    }

    private static bool DrawnLeftToRight(PdfExtractedLetter first, PdfExtractedLetter last) =>
        first.WritingDirection == PdfWritingDirection.LeftToRight && last.StartBaseLine.X > first.StartBaseLine.X;

    // Reverses a visual sequence into reading order, keeping each stretch of numbers and Latin letters in its own order.
    private static List<T> Reorder<T>(IReadOnlyList<T> items, Func<T, bool> leftToRight)
    {
        var result = new List<T>(items.Count);
        int index = items.Count - 1;
        while (index >= 0)
        {
            if (!leftToRight(items[index]))
            {
                result.Add(items[index--]);
                continue;
            }
            int end = index;
            while (index >= 0 && leftToRight(items[index])) index--;
            for (int i = index + 1; i <= end; i++) result.Add(items[i]);
        }
        return result;
    }
}
