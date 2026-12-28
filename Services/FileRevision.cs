using System;
using System.IO;
using System.Security.Cryptography;

namespace KillerPDF.Services
{
    /// <summary>
    /// Identifies the bytes of the file a document was loaded from or last saved to, so a
    /// save can tell when something else (another tab, another pane, another program) replaced it.
    /// </summary>
    internal readonly record struct FileRevision(long Length, DateTime LastWriteUtc, string? Sha256 = null)
    {
        internal static FileRevision? Capture(string? path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            FileRevision? metadata = null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return null;
                metadata = new FileRevision(info.Length, info.LastWriteTimeUtc);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                string hash = Convert.ToHexString(SHA256.HashData(stream));
                return new FileRevision(stream.Length, File.GetLastWriteTimeUtc(path), hash);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException)
            {
                return metadata;
            }
        }

        /// <summary>
        /// True when saving to <paramref name="path"/> would replace a version this document never
        /// saw. A missing destination is not a conflict; an unknown baseline over an existing file is.
        /// The content decides: a backup or a virus scanner can give the same file a new date.
        /// </summary>
        internal static bool ConflictsWith(FileRevision? baseline, string path)
        {
            FileRevision? current = Capture(path);
            return current is not null ? !SameContent(baseline, current.Value) : File.Exists(path);
        }

        /// <summary>
        /// True when <paramref name="path"/> is still the version the user agreed to replace. A file another
        /// program holds open can't be read, so there its size and date have to do.
        /// </summary>
        internal static bool IsStill(FileRevision? approved, string path)
        {
            FileRevision? current = Capture(path);
            if (current is null) return !File.Exists(path);
            return SameContent(approved, current.Value) || (current.Value.Sha256 is null && current == approved);
        }

        /// <summary>
        /// True when <paramref name="path"/> holds another version than the one read. A file that is gone, or that
        /// another program is still writing, can't say what it holds, so it doesn't count as another version yet.
        /// </summary>
        internal static bool IsAnotherVersion(FileRevision? read, string path) =>
            read is not null && Capture(path) is { Sha256: not null } current
            && (read.Value.Sha256 is not null ? !SameContent(read, current)
                : (read.Value.Length, read.Value.LastWriteUtc) != (current.Length, current.LastWriteUtc));

        private static bool SameContent(FileRevision? baseline, FileRevision current) =>
            current.Sha256 is not null && current.Sha256 == baseline?.Sha256;
    }
}
