using Microsoft.Win32;

namespace KillerPDF.Services;

/// <summary>
/// KillerPDF can be installed for one account and for everyone at once. Both copies use the settings in the account's key,
/// so uninstalling a copy leaves those to the one that stays.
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
}
