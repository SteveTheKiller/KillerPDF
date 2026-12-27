using System;
using System.IO;
using Microsoft.Win32;

namespace KillerPDF.Services;

/// <summary>
/// KillerPDF can be installed for one account and for everyone at once. Both copies use the settings in the account's key and
/// its one entry for starting with Windows, so uninstalling a copy leaves those to the one that stays.
/// </summary>
internal static class OtherCopy
{
    private static readonly string[] Markers = ["Installed", "InstallPath", "Version"];

    /// <summary>Takes a copy's own marks out of the app's key. The last copy takes the whole key.</summary>
    internal static void RemoveSettings(RegistryKey hive, string path, bool stays)
    {
        if (!stays)
        {
            hive.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            return;
        }
        using RegistryKey? key = hive.OpenSubKey(path, writable: true);
        foreach (string marker in Markers) key?.DeleteValue(marker, throwOnMissingValue: false);
    }

    /// <summary>An entry that starts the removed copy starts the one that stays from now on, or goes when there is none.
    /// One that starts another copy, a portable one too, is left alone.</summary>
    internal static void LeaveStartup(RegistryKey? run, string name, string removed, string? stays)
    {
        // Written by StartupRegistration.Command, so the program is in quotes.
        if (run?.GetValue(name) is not string command || !command.StartsWith('"')) return;
        int end = command.IndexOf('"', 1);
        if (end < 0 || !string.Equals(command[1..end], removed, StringComparison.OrdinalIgnoreCase)) return;
        if (stays is null) run.DeleteValue(name, throwOnMissingValue: false);
        else run.SetValue(name, "\"" + stays + command[end..], RegistryValueKind.String);
    }
}
