// The parts of updating on Linux that are only text: reading the package manager's answer about which package owns the app,
// and the shell helper that swaps an AppImage. Kept apart from LinuxUpdate.cs so they can be checked without a window.
using System.IO;   // apps link this file into Windows test projects, which have no implicit System.IO
using System.Linq;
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

        internal const string Repo = "https://packages.killertools.net";

        /// <summary>The one line that upgrades a .deb, which sets the Killer Tools repo up first where it isn't yet. It uses
        /// wget, because a stock Ubuntu desktop has no curl, and names the folder instead of the file: with -O a failed
        /// download leaves an empty file, and the next update would take that for a repo already set up. -N writes over a
        /// file that is there. The .sources file, which says the repo is set up, comes last.</summary>
        internal static string AptCommand(bool repoKnown, string package) =>
            (repoKnown ? ""
                : $"sudo wget -nv -NP /usr/share/keyrings {Repo}/killertools.gpg && "
                + $"sudo wget -nv -NP /etc/apt/sources.list.d {Repo}/killertools.sources && ")
            + $"sudo apt update && sudo apt install --only-upgrade {package}";

        /// <summary>The one line that upgrades the .rpm on openSUSE. The repo is added with -f, because zypper leaves one
        /// added without it out of its own refreshes, and the versions after this one would never show.</summary>
        internal static string ZypperCommand(bool repoKnown, string package) =>
            (repoKnown ? "" : $"sudo zypper addrepo -f {Repo}/killertools.repo && ") + $"sudo zypper refresh && sudo zypper update {package}";

        /// <summary>The swap, for <c>sh -c</c> with $1 the app's process id, $2 the checked download, $3 the AppImage and
        /// $4 the file that says the swap failed, and in it $5, the download's version. It waits for the app to end, then puts
        /// the download in the AppImage's place and opens it. When it can't, it takes the download away, leaves the note, and
        /// opens the AppImage that is still there, which then sends the user to the release page (LinuxUpdate.TakeFailedSwap).
        /// The note is written with printf, not the : built-in: a failed redirect on a special built-in ends dash before the
        /// old copy reopens.</summary>
        internal const string SwapScript =
            "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; "
            + "if mv -f \"$2\" \"$3\"; then exec \"$3\"; fi; "
            + "rm -f \"$2\"; { printf '%s' \"$5\" > \"$4\"; } 2>/dev/null; exec \"$3\"";

        /// <summary>The note a failed swap leaves beside <paramref name="image"/>.</summary>
        internal static string FailedSwapNote(string image) =>
            Path.Combine(Path.GetDirectoryName(image)!, $".{Path.GetFileName(image)}.swap-failed");

        /// <summary>The version a failed swap's note names, or null for a note that names none, as those of older copies.</summary>
        internal static string? FailedSwapVersion(string note) => Version.TryParse(note.Trim(), out Version? version) ? version.ToString() : null;

        /// <summary>Downloads an earlier update left beside <paramref name="image"/>: ".KillerApp.AppImage.update-" and a
        /// 32-digit hex id, the names LinuxUpdate.DownloadAsync gives them.</summary>
        internal static IEnumerable<string> LeftoverDownloads(string image, IEnumerable<string> namesBeside)
        {
            string prefix = $".{Path.GetFileName(image)}.update-";
            return namesBeside.Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.Length == prefix.Length + 32
                && name[prefix.Length..].All(Uri.IsHexDigit));
        }

        /// <summary>Whether the signed checksum list names the offered release and that release is newer than this copy. The
        /// release writes one "Version  2.0.1" line into SHA256SUMS.txt before signing it, so an older signed list and its
        /// older download, served under a newer tag, can't take this copy back to a version with known faults.</summary>
        internal static bool SignedReleaseIsNewer(string sums, string tag, Version running)
        {
            var named = sums.Split('\n').Select(line => line.Trim())
                .Where(line => line.StartsWith("Version ", StringComparison.Ordinal))
                .Select(line => line["Version ".Length..].Trim()).ToList();
            if (named.Count != 1 || !Version.TryParse(named[0], out Version? signed)) return false;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out Version? offered) || Normal(offered) != Normal(signed)) return false;
            return Normal(signed) > Normal(running);
        }

        /// <summary>The AppImage file this copy runs from, or null: <paramref name="image"/> (APPIMAGE) has to be a rooted, existing
        /// file and <paramref name="program"/> has to be inside <paramref name="mount"/> (APPDIR). An AppImage passes both
        /// variables to every program it starts, so either alone may have come from somewhere else.</summary>
        internal static string? RunningAppImage(string? image, string? mount, string? program) =>
            image is { Length: > 0 } && Path.IsPathRooted(image) && File.Exists(image) && mount is { Length: > 0 }
            && program is { } && program.StartsWith(mount.TrimEnd('/') + "/", StringComparison.Ordinal) ? image : null;

        /// <summary><paramref name="path"/> as a dpkg-query -S pattern that matches only itself.</summary>
        internal static string DpkgPath(string path)
        {
            var escaped = new System.Text.StringBuilder(path.Length);
            foreach (char c in path)
            {
                if (c is '\\' or '*' or '?' or '[' or ']') escaped.Append('\\');
                escaped.Append(c);
            }
            return escaped.ToString();
        }

        // 2.0.1 and 2.0.1.0 are one version.
        private static Version Normal(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
    }
}
