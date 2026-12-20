using System;

namespace KillerPDF.Services
{
    // The grammar alone, which the phone app shares.
    internal static partial class Counted
    {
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

        /// <summary>The form of a "{0} matches on {1} pages" message: "_OneMatch" for a single match, which is on a
        /// single page, otherwise the form the page count takes.</summary>
        internal static string SummaryForm(string tag, long matches, long pages) => matches == 1 ? "_OneMatch" : FormFor(tag, pages);
    }
}
