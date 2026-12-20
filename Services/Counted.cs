using System;

namespace KillerPDF.Services
{
    /// <summary>Messages that carry a number of pages, in the right grammatical number for the interface language.
    /// The plain key holds the general plural, such as "Rotated {0} pages", "_One" the singular, and "_Few", used
    /// by Czech, Polish, Russian, Slovak and Ukrainian, the form for 2 to 4. Every language file carries every form,
    /// copying the plain text where its grammar has no separate one.</summary>
    internal static partial class Counted
    {
        public static string Loc(string key, long count)
        {
            string form = FormFor(LocaleManager.LanguageTag, count);
            if (form.Length == 0) return LocaleManager.Loc(key);
            string text = LocaleManager.Loc(key + form);
            return text == key + form ? LocaleManager.Loc(key) : text;
        }
    }
}
