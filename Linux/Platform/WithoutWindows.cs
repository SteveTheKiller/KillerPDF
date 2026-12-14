// Shared text that starts with a sentence about a part of Windows, with that sentence left out.
namespace KillerPDF;

internal static class WithoutWindows
{
    /// <summary>The text from its second sentence on, or all of it when it has one sentence.</summary>
    internal static string AfterFirstSentence(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            // Chinese and Japanese put no space after their full stop. A Latin one inside a name has none either, so it needs one.
            bool ends = text[i] is '。' or '।' or '۔' || (text[i] == '.' && i + 1 < text.Length && text[i + 1] == ' ');
            if (ends && text[(i + 1)..].TrimStart() is { Length: > 0 } rest) return rest;
        }
        return text;
    }

    /// <summary>The scan dialog's hint without its middle sentence, about the Windows driver's own window.</summary>
    internal static string AroundTheMiddle(string text)
    {
        string rest = AfterFirstSentence(text), last = AfterFirstSentence(rest);
        return rest == text || last == rest ? text : text[..^rest.Length] + last;
    }
}
