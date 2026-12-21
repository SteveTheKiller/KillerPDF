// The parts of updating on Linux that are only text: reading the package manager's answer about which package owns the app,
// and the shell helper that swaps an AppImage. Kept apart from LinuxUpdate.cs so they can be checked without a window.
using System.Text.RegularExpressions;

namespace KillerPDF.Services
{
    internal static partial class LinuxUpdateRules
    {
        /// <summary>The package <c>dpkg-query -S</c> names as the file's owner, or null. It answers
        /// "killerapp: /opt/KillerApp/KillerApp", with ":amd64" after the name on a multiarch system; a diversion line or a
        /// file several packages share is no single package, and the name goes into a command the user runs.</summary>
        internal static string? DebPackage(string? answer)
        {
            if (answer is null) return null;
            string line = answer.Split('\n')[0];
            int colon = line.IndexOf(": ", StringComparison.Ordinal);
            // The owner line names the file after the colon; an error line says something else there.
            if (colon <= 0 || !line[(colon + 2)..].StartsWith('/')) return null;
            string name = line[..colon];
            int arch = name.IndexOf(':');
            if (arch > 0) name = name[..arch];
            return DebName().IsMatch(name) ? name : null;
        }

        /// <summary>The package <c>rpm -qf --qf %{NAME}</c> names, or null for its "not owned" sentence or anything a
        /// package name can't be.</summary>
        internal static string? RpmPackage(string? answer) =>
            answer?.Trim() is { Length: > 0 } name && RpmName().IsMatch(name) ? name : null;

        // Debian policy: lower case letters, digits, + - . and two characters at least, starting with a letter or digit.
        [GeneratedRegex("^[a-z0-9][a-z0-9+.-]+$")]
        private static partial Regex DebName();

        [GeneratedRegex("^[A-Za-z0-9_+][A-Za-z0-9._+-]*$")]
        private static partial Regex RpmName();

        /// <summary>The swap, for <c>sh -c</c> with $1 the app's process id, $2 the checked download, $3 the AppImage and
        /// $4 the file that says the swap failed. It waits for the app to end, then puts the download in the AppImage's
        /// place and opens it. When it can't, it takes the download away, leaves the note, and opens the AppImage that is
        /// still there, which then sends the user to the release page (LinuxUpdate.TakeFailedSwap). The note is written with
        /// printf, not the : built-in: a failed redirect on a special built-in ends dash before the old copy reopens.</summary>
        internal const string SwapScript =
            "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; "
            + "if mv -f \"$2\" \"$3\"; then exec \"$3\"; fi; "
            + "rm -f \"$2\"; { printf '' > \"$4\"; } 2>/dev/null; exec \"$3\"";

        /// <summary>The note a failed swap leaves beside <paramref name="image"/>.</summary>
        internal static string FailedSwapNote(string image) =>
            Path.Combine(Path.GetDirectoryName(image)!, $".{Path.GetFileName(image)}.swap-failed");

        /// <summary>Downloads an earlier update left beside <paramref name="image"/>: ".KillerApp.AppImage.update-" and a
        /// 32-digit hex id, the names LinuxUpdate.DownloadAsync gives them.</summary>
        internal static IEnumerable<string> LeftoverDownloads(string image, IEnumerable<string> namesBeside)
        {
            string prefix = $".{Path.GetFileName(image)}.update-";
            return namesBeside.Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.Length == prefix.Length + 32
                && name[prefix.Length..].All(Uri.IsHexDigit));
        }
    }
}
