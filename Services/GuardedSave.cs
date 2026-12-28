using System.IO;

namespace KillerPDF.Services;

/// <summary>The file is no longer the one a save was allowed to replace. It was left as it is.</summary>
internal sealed class FileChangedException(string path) : Exception("\"" + Path.GetFileName(path) + "\" changed on disk.")
{
    internal string FilePath { get; } = path;
}

/// <summary>Replaces a file only while it is still the version the save was allowed to replace. Building the new file,
/// asking questions and encrypting take time, so the last look is right before the swap.</summary>
internal static class GuardedSave
{
    /// <summary>Runs <paramref name="publish"/>, which writes <paramref name="path"/> through <see cref="AtomicFileOutput"/>.
    /// Throws <see cref="FileChangedException"/>, with the file untouched, when it is not <paramref name="approved"/> any
    /// more. <paramref name="written"/> is what was put there, read before another program could change it again.</summary>
    internal static T Over<T>(string path, FileRevision? approved, Func<T> publish, out FileRevision? written)
    {
        string guarded = Path.GetFullPath(path);
        AtomicFileOutput.FileOperations files = AtomicFileOutput.CurrentOperations;
        FileRevision? made = null;
        using (AtomicFileOutput.UseFileOperations(new AtomicFileOutput.FileOperations
        {
            Replace = (source, destination, backup) =>
            {
                Look(destination, source);
                files.Replace(source, destination, backup);
            },
            Move = (source, destination) =>
            {
                // The way around a disk that can't swap: the old file is moved aside first, then the new one takes its name.
                if (IsGuarded(source)) Look(source, null);
                else if (IsGuarded(destination)) made = FileRevision.Capture(source);
                files.Move(source, destination);
            },
            Delete = files.Delete,
            FlushToDisk = files.FlushToDisk
        }))
        {
            T result = publish();
            written = made ?? FileRevision.Capture(path);
            return result;
        }

        bool IsGuarded(string file) => string.Equals(Path.GetFullPath(file), guarded, StringComparison.OrdinalIgnoreCase);

        void Look(string destination, string? source)
        {
            if (!IsGuarded(destination)) return;
            if (!FileRevision.IsStill(approved, destination)) throw new FileChangedException(path);
            if (source is not null) made = FileRevision.Capture(source);
        }
    }
}
