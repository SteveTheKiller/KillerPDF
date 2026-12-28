using System.IO;
using System.Text;

namespace KillerPDF.Services;

/// <summary>Finds out whether another program put a new version at an open document's path. It looks at the file now and
/// then, because network folders don't always report changes, and reads the file only when its size or date moved. One
/// look at a time.</summary>
internal sealed class ChangedFileLook
{
    private static readonly TimeSpan Settled = TimeSpan.FromSeconds(2), GivenUp = TimeSpan.FromSeconds(30);
    private (long Length, DateTime Written)? _last;
    private ((long Length, DateTime Written) Stamp, string? Read)? _judged;
    private FileRevision? _newer;

    /// <summary>The version on the disk when it isn't the one that was <paramref name="read"/>, or null. A file that is
    /// gone, locked or still being written isn't a version yet.</summary>
    internal FileRevision? Look(string path, FileRevision read, DateTime utcNow)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return Nothing();
            var stamp = (file.Length, file.LastWriteTimeUtc);
            if (stamp == (read.Length, read.LastWriteUtc)) return Nothing();
            TimeSpan age = utcNow - stamp.LastWriteTimeUtc;
            bool settled = stamp == _last || age > Settled;
            _last = stamp;
            if (_judged == (stamp, read.Sha256) || !settled || (age < GivenUp && !LooksComplete(path))) return _newer;
            if (FileRevision.Capture(path) is not { Sha256: not null } current) return _newer;
            _judged = (stamp, read.Sha256);
            return _newer = current.Sha256 == read.Sha256 ? null : current;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return _newer;
        }
    }

    private FileRevision? Nothing()
    {
        (_last, _judged, _newer) = (null, null, null);
        return null;
    }

    // The end of a PDF is written last.
    private static bool LooksComplete(string path)
    {
        if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return true;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        file.Seek(-Math.Min(4096, file.Length), SeekOrigin.End);
        byte[] end = new byte[4096];
        int count = file.ReadAtLeast(end, end.Length, throwOnEndOfStream: false);
        return Encoding.Latin1.GetString(end, 0, count).Contains("%%EOF", StringComparison.Ordinal);
    }
}
