namespace KillerPDF.Services;

/// <summary>The name written on new comments and replies (#573): the account's, one of your own, or none.</summary>
internal static class CommentName
{
    /// <summary>Which of the three it is. Missing means the account's name.</summary>
    internal const string ModeSetting = "CommentNameMode";

    /// <summary>The name of your own, kept while another choice is on.</summary>
    internal const string OwnSetting = "CommentName";

    internal const string Account = "account", Own = "own", None = "none";

    /// <summary>The name to write, or null for no author at all. A name of your own that is empty is none, never the
    /// account's, which it is there to keep out.</summary>
    internal static string? Resolve(string? mode, string? own, string? account)
    {
        string? name = mode switch { None => null, Own => own, _ => account };
        return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }
}
