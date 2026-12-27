using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace KillerPDF.Services
{
    /// <summary>The sync folder of each OneDrive account (personal and work) that Explorer shows in its
    /// navigation pane. An account OneDrive left behind after it was signed out or uninstalled has no pinned
    /// Explorer entry, so it is not listed.</summary>
    internal static class OneDriveFolders
    {
        private const string AccountsKey = @"Software\Microsoft\OneDrive\Accounts";
        private const string NamespaceKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace";

        // net48 has no Path.TrimEndingDirectorySeparator. This keeps a bare root ("C:\") whole, as that call does.
        internal static bool SameFolder(string a, string b) =>
            TrimEndSeparator(a).Equals(TrimEndSeparator(b), StringComparison.OrdinalIgnoreCase);

        private static string TrimEndSeparator(string path) =>
            path.Length > 1 && (path[path.Length - 1] == '\\' || path[path.Length - 1] == '/') && Path.GetPathRoot(path) != path
                ? path.Substring(0, path.Length - 1)
                : path;

        /// <summary>Empty when OneDrive is not installed, signed in and on. Folder existence is the caller's check.</summary>
        internal static List<string> Find() => Shown(AccountFolders(), ExplorerEntries().Select(e => (e.Target, e.Pinned)));

        /// <summary>The account folders that have a pinned Explorer entry, once each, in account order.</summary>
        internal static List<string> Shown(IEnumerable<string> accountFolders, IEnumerable<(string Target, bool Pinned)> explorerEntries)
        {
            var pinned = explorerEntries.Where(e => e.Pinned).Select(e => e.Target).ToList();
            var shown = new List<string>();
            foreach (string folder in accountFolders)
            {
                if (shown.Exists(f => SameFolder(f, folder))) continue;
                if (pinned.Exists(t => SameFolder(t, folder))) shown.Add(folder);
            }
            return shown;
        }

        /// <summary>The "file,index" icon Explorer's navigation pane draws for a OneDrive folder,
        /// or null when the path is not one it shows.</summary>
        internal static (string File, int Index)? ExplorerIcon(string path)
        {
            if (!Find().Exists(f => SameFolder(f, path))) return null;
            foreach (var entry in ExplorerEntries())
            {
                if (!entry.Pinned || !SameFolder(entry.Target, path)) continue;
                string? location = entry.Icon;
                if (location is null) return null;
                int comma = location.LastIndexOf(',');
                if (comma < 0 || !int.TryParse(location.Substring(comma + 1), out int index)) return null;
                return (location.Substring(0, comma).Trim('"'), index);
            }
            return null;
        }

        private static List<string> AccountFolders()
        {
            var folders = new List<string>();
            try
            {
                using var accounts = Registry.CurrentUser.OpenSubKey(AccountsKey);
                if (accounts == null) return folders;
                foreach (string name in accounts.GetSubKeyNames())
                {
                    using var account = accounts.OpenSubKey(name);
                    if (account?.GetValue("UserFolder") is string folder && !string.IsNullOrWhiteSpace(folder))
                        folders.Add(folder);
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return folders;
        }

        // Each folder Explorer adds to its navigation pane from Desktop\NameSpace: where it points, whether it is
        // pinned there (System.IsPinnedToNameSpaceTree = 1) and its DefaultIcon.
        private static List<(string Target, bool Pinned, string? Icon)> ExplorerEntries()
        {
            var entries = new List<(string Target, bool Pinned, string? Icon)>();
            try
            {
                using var names = Registry.CurrentUser.OpenSubKey(NamespaceKey);
                if (names == null) return entries;
                foreach (string id in names.GetSubKeyNames())
                {
                    string clsid = Path.Combine("Software", "Classes", "CLSID", id);
                    using var target = Registry.CurrentUser.OpenSubKey(Path.Combine(clsid, "Instance", "InitPropertyBag"));
                    if (target?.GetValue("TargetFolderPath") is not string folder || string.IsNullOrWhiteSpace(folder))
                        continue;
                    using var key = Registry.CurrentUser.OpenSubKey(clsid);
                    bool pinned = key?.GetValue("System.IsPinnedToNameSpaceTree") is int flag && flag != 0;
                    using var icon = Registry.CurrentUser.OpenSubKey(Path.Combine(clsid, "DefaultIcon"));
                    entries.Add((folder, pinned, icon?.GetValue("") as string));
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return entries;
        }
    }
}
