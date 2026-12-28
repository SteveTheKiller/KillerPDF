using System.IO;

namespace KillerPDF.Services;

/// <summary>Names the files a document is worked on in. They can hold an unlocked copy of it, and on Linux every account reads
/// the shared temp folder, so they are in a folder that only the user can open.</summary>
internal static class WorkingCopies
{
    /// <summary>The app points this at its session folder, which the next start empties after a crash. A host without one keeps
    /// the private folder below.</summary>
    internal static Func<string, string> Create { get; set; } = InPrivateFolder;

    private static readonly Lazy<string> Folder = new(() =>
    {
        // The system picks a new name and closes the folder to other accounts as it makes it.
        string folder = Directory.CreateTempSubdirectory("KillerPDF-").FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        };
        return folder;
    });

    /// <summary>A new folder for the pages of one scan, open to the user alone. The pages of a scan that broke off stay in it,
    /// so it isn't in the session folder.</summary>
    internal static string NewScanFolder() => Directory.CreateTempSubdirectory("KillerPDF-scan-").FullName;

    internal static string InPrivateFolder(string tag) => Path.Combine(Folder.Value, $"killerpdf_{tag}_{Guid.NewGuid():N}.pdf");
}
