namespace KillerPDF.Features
{
    /// <summary>A number with its noun in the right form, for the command line's English: "1 page", "2 pages".</summary>
    internal static class CountText
    {
        internal static string Of(long count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
    }
}
