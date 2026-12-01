using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace KillerPDF.Services
{
    /// <summary>The sync folder of each signed-in OneDrive account (personal and work), the
    /// entries Explorer shows in its navigation pane.</summary>
    internal static class OneDriveFolders
    {
        private const string AccountsKey = @"Software\Microsoft\OneDrive\Accounts";
        private const string NamespaceKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace";

        internal static bool SameFolder(string a, string b) =>
            Path.TrimEndingDirectorySeparator(a).Equals(Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

        /// <summary>Empty when OneDrive is not installed or signed in. Folder existence is the caller's check.</summary>
        internal static List<string> Find()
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

        /// <summary>The "file,index" icon Explorer's navigation pane draws for a OneDrive folder,
        /// or null when the path is not one.</summary>
        internal static (string File, int Index)? ExplorerIcon(string path)
        {
            if (!Find().Exists(f => SameFolder(f, path))) return null;
            try
            {
                using var entries = Registry.CurrentUser.OpenSubKey(NamespaceKey);
                if (entries == null) return null;
                foreach (string id in entries.GetSubKeyNames())
                {
                    string clsid = Path.Combine("Software", "Classes", "CLSID", id);
                    using var target = Registry.CurrentUser.OpenSubKey(Path.Combine(clsid, "Instance", "InitPropertyBag"));
                    if (target?.GetValue("TargetFolderPath") is not string folder || !SameFolder(folder, path))
                        continue;
                    using var icon = Registry.CurrentUser.OpenSubKey(Path.Combine(clsid, "DefaultIcon"));
                    if (icon?.GetValue("") is not string location) return null;
                    int comma = location.LastIndexOf(',');
                    if (comma < 0 || !int.TryParse(location.AsSpan(comma + 1), out int index)) return null;
                    return (location[..comma].Trim('"'), index);
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return null;
        }
    }
}
