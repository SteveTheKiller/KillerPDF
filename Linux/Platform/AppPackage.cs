// How this copy was delivered and launched. An AppImage runs from a folder that exists only while it is open, so anything that
// means "the KillerPDF file" has to ask for the AppImage, whose path its starter leaves in APPIMAGE.
using System.IO;   // the WPF test project, which links this file, has no implicit System.IO
using System.Security.Cryptography;
using KillerPDF.Services;

namespace KillerPDF;

internal static class AppPackage
{
    /// <summary>The AppImage this copy runs from, or null when it runs from a folder. The updater asks the same rule
    /// (Kit/LinuxUpdateRules.cs), so the two can't disagree about which file this copy is.</summary>
    internal static string? AppImage => LinuxUpdateRules.RunningAppImage(
        Environment.GetEnvironmentVariable("APPIMAGE"), Environment.GetEnvironmentVariable("APPDIR"), Environment.ProcessPath);

    /// <summary>The program another program starts to open KillerPDF: the AppImage itself when this runs from one, as its
    /// inside moves on every start.</summary>
    internal static string Program => AppImage ?? Environment.ProcessPath ?? "killerpdf";

    /// <summary>The AppImage or KillerPDF file a KillerPDF-Data folder sits beside, which makes this copy portable, or null.</summary>
    internal static string? PortableLauncher => Portable.Value;
    private static readonly Lazy<string?> Portable = new(() => PortableData.Launcher(AppImage, Environment.ProcessPath ?? "", Directory.Exists));

    /// <summary>The portable copy's data folder, or null when this copy keeps its settings in the account.</summary>
    internal static string? PortableFolder => PortableLauncher is { } launcher ? Path.Combine(Path.GetDirectoryName(launcher)!, PortableData.Folder) : null;

    /// <summary>The hash About shows: of the file people download, so it can be held against the published one.</summary>
    internal static string Sha256()
    {
        if (AppImage is not { } image) return CodeSignature.ExeSha256();
        try
        {
            using var file = File.OpenRead(image);
            return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "(unavailable)"; }
    }

    /// <summary>File managers hand over files as file:// addresses. Anything else comes back as it was.</summary>
    internal static string LocalPath(string argument)
    {
        if (!argument.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || File.Exists(argument)) return argument;
        // The page in file.pdf#page=3 is read after this, and a # that belongs to the name comes written as %23.
        return Uri.TryCreate(argument, UriKind.Absolute, out var address) && address.IsFile && address.Host is "" or "localhost"
            ? address.LocalPath + address.Fragment : argument;
    }
}
