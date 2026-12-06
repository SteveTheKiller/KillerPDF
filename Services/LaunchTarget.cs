using System.Globalization;

namespace KillerPDF.Services;

/// <summary>
/// #555: the document a launch names and the page to show it at, from <c>file.pdf --page 49</c> or the open
/// parameter other readers take, <c>file.pdf#page=49</c>. Free of WPF so the tests can link it.
/// </summary>
internal readonly record struct LaunchTarget(string Path, int? Page)
{
    internal const string PageSwitch = "--page";

    /// <summary>The one string a forward carries across the pipe and OpenFromExternal reads back.</summary>
    internal string Message => Page is int page
        ? Path + "#page=" + page.ToString(CultureInfo.InvariantCulture)
        : Path;

    /// <summary>
    /// The launch's file and page. As in 1.9.8, the file leads the line: only --page and --lang-file pairs may
    /// come before it. Any other switch first means the launch names no document, so a switch's own values,
    /// such as the render recovery manifest, are never opened.
    /// </summary>
    internal static LaunchTarget? FromArguments(IReadOnlyList<string> arguments, Func<string, bool> exists)
    {
        string? file = null;
        bool otherSwitch = false;
        int? page = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (Same(argument, PageSwitch))
            {
                if (index + 1 < arguments.Count && TryPage(arguments[index + 1], out int value)) page = value;
                index++;
                continue;
            }
            if (Same(argument, "--lang-file")) { index++; continue; }
            if (argument.StartsWith('/') || argument.StartsWith("--", StringComparison.Ordinal))
            {
                otherSwitch = true;
                continue;
            }
            if (file is null && !otherSwitch) file = argument;
        }
        if (file is null) return null;
        LaunchTarget target = FromText(file, exists);
        return target with { Page = page ?? target.Page };
    }

    /// <summary>
    /// A path, or a path with an open-parameter fragment. A file whose own name holds a # opens as it is; the
    /// fragment is only read when the whole text names nothing and the part before it does.
    /// </summary>
    internal static LaunchTarget FromText(string text, Func<string, bool> exists)
    {
        int hash = text.LastIndexOf('#');
        if (hash <= 0 || exists(text)) return new(text, null);
        string path = text[..hash];
        if (!exists(path)) return new(text, null);
        int? page = null;
        foreach (string part in text[(hash + 1)..].Split('&'))
        {
            int equals = part.IndexOf('=');
            if (equals > 0 && Same(part[..equals], "page") && TryPage(part[(equals + 1)..], out int value))
                page = value;
        }
        return new(path, page);
    }

    /// <summary>The zero-based page to show: a page past either end opens at the nearest one.</summary>
    internal static int PageIndex(int page, int pageCount) => Math.Clamp(page - 1, 0, Math.Max(0, pageCount - 1));

    private static bool TryPage(string text, out int page)
        => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out page);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
