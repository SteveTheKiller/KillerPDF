using System;

namespace KillerPDF.Services
{
    /// <summary>Messages that carry a number of pages, in the right grammatical number for the interface language.
    /// The plain key holds the general plural, such as "Rotated {0} pages", "_One" the singular, and "_Few", used
    /// by Czech, Polish, Russian, Slovak and Ukrainian, the form for 2 to 4. Every language file carries every form,
    /// copying the plain text where its grammar has no separate one.</summary>
    internal static class Counted
    {
        public static string Loc(string key, long count)
        {
            string form = FormFor(LocaleManager.LanguageTag, count);
            if (form.Length == 0) return LocaleManager.Loc(key);
            string text = LocaleManager.Loc(key + form);
            return text == key + form ? LocaleManager.Loc(key) : text;
        }

        /// <summary>The CLDR cardinal category of <paramref name="count"/> in the language of <paramref name="tag"/>:
        /// "_One", "_Few", or "" for the general plural.</summary>
        internal static string FormFor(string tag, long count)
        {
            long n = Math.Abs(count), last = n % 10, lastTwo = n % 100;
            bool twoToFour = last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14);
            string language = (tag ?? "").Split('-')[0].ToLowerInvariant();
            return language switch
            {
                "ru" or "uk" => last == 1 && lastTwo != 11 ? "_One" : twoToFour ? "_Few" : "",
                "pl" => n == 1 ? "_One" : twoToFour ? "_Few" : "",
                "cs" or "sk" => n == 1 ? "_One" : n >= 2 && n <= 4 ? "_Few" : "",
                "fr" or "pt" => n <= 1 ? "_One" : "",
                _ => n == 1 ? "_One" : "",
            };
        }
    }
}
