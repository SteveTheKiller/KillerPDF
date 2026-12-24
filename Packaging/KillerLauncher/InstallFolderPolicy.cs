using System;
using System.Collections.Generic;
using System.IO;

namespace KillerLauncher
{
    /// <summary>What an install does with the files in KillerPDF's folder that its payload manifest does not list.</summary>
    internal static class InstallFolderPolicy
    {
        internal const string KeptFolder = "Kept files";
        internal const string OldExecutable = "KillerPDF.exe";
        private const string CommandFile = "KillerPDF.cmd";

        /// <summary>
        /// KillerPDF's file names for a folder without a payload manifest, or null when the folder is not taken. Only
        /// the default folders are: 1.7 was one file with no list, and an uninstall leaves the user's own files there.
        /// </summary>
        internal static ICollection<string>? ListedWithoutManifest(string folder, string executable, params string[] defaultFolders)
        {
            foreach (string own in defaultFolders)
                if (string.Equals(folder, own, StringComparison.OrdinalIgnoreCase))
                    return new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        { OldExecutable, executable, "pdf-file.ico", "epub-file.ico", "djvu-file.ico" };
            return null;
        }

        /// <summary>
        /// The files in <paramref name="folder"/> that are not KillerPDF's, relative to it with "/" separators.
        /// <paramref name="linked"/> is the first link or junction found; it is never followed, and the list is then empty.
        /// </summary>
        internal static IReadOnlyList<string> UnlistedFiles(string folder, ICollection<string> listed, string manifestName,
            out string? linked)
        {
            linked = null;
            var found = new List<string>();
            var pending = new Stack<string>();
            pending.Push(folder);
            while (pending.Count > 0)
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(pending.Pop()))
                {
                    FileAttributes attributes;
                    // The app's write test can go away while the folder is read.
                    try { attributes = File.GetAttributes(entry); }
                    catch (FileNotFoundException) { continue; }
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        linked = entry;
                        return Array.Empty<string>();
                    }
                    if ((attributes & FileAttributes.Directory) != 0) { pending.Push(entry); continue; }
                    string relative = entry.Substring(folder.Length + 1).Replace('\\', '/');
                    if (!listed.Contains(relative) && !IsUpdateWriteProbe(relative)
                        && !string.Equals(relative, manifestName, StringComparison.OrdinalIgnoreCase)) found.Add(relative);
                }
            }
            return found;
        }

        /// <summary>
        /// Copies <paramref name="files"/> from the installed <paramref name="folder"/> into the new version in
        /// <paramref name="staging"/> before the two are swapped, so a copy that fails changes nothing. An all-users
        /// install puts them in a folder of their own: a DLL someone could once drop beside the program must not be
        /// loaded by a protected copy.
        /// </summary>
        internal static void KeepFiles(string folder, string staging, IEnumerable<string> files, string executable, bool machine)
        {
            foreach (string relative in files)
            {
                string source = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
                bool command = string.Equals(relative, CommandFile, StringComparison.OrdinalIgnoreCase);
                // Registration writes this one again.
                if (command && File.ReadAllText(source) == "@\"%~dp0" + executable + "\" %*\r\n@exit /b %ERRORLEVEL%\r\n") continue;
                // The new version brings this one itself.
                if (File.Exists(Path.Combine(staging, relative.Replace('/', Path.DirectorySeparatorChar)))) continue;
                // An old KillerPDF.exe beside the program would count as an installed copy after an uninstall.
                bool apart = (machine || command || string.Equals(relative, OldExecutable, StringComparison.OrdinalIgnoreCase))
                    && !relative.StartsWith(KeptFolder + "/", StringComparison.OrdinalIgnoreCase);
                string target = Path.Combine(apart ? Path.Combine(staging, KeptFolder) : staging,
                    relative.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(target)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target) ?? staging);
                File.Copy(source, target);
            }
        }

        private static readonly string[] ProbePrefixes = { ".upd_write_", ".kp_write_" };
        private const string ProbeSuffix = ".tmp";
        private const int GuidDigits = 32;

        /// <summary>
        /// True for the write test the running app makes in its own folder just before it starts the
        /// update installer: a top-level ".upd_write_" or ".kp_write_" file named by a 32-digit Guid.
        /// The app opens it delete-on-close, but a virus scanner that has the new file open keeps it
        /// listed for a while, so the installer that reads the folder next can still see it.
        /// </summary>
        internal static bool IsUpdateWriteProbe(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath) || relativePath.IndexOfAny(new[] { '/', '\\' }) >= 0) return false;
            foreach (string prefix in ProbePrefixes)
            {
                if (relativePath.Length != prefix.Length + GuidDigits + ProbeSuffix.Length) continue;
                if (!relativePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (!relativePath.EndsWith(ProbeSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                for (int i = prefix.Length; i < prefix.Length + GuidDigits; i++)
                    if (!Uri.IsHexDigit(relativePath[i])) return false;
                return true;
            }
            return false;
        }
    }
}
