using System.IO;
using System.Runtime.InteropServices;

namespace KillerPDF.Features;

/// <summary>How file paths compare: Windows file names ignore case, Linux ones do not, so there Report.pdf and
/// report.pdf are two files and one may be written beside the other.</summary>
internal static partial class PathCase
{
    internal static readonly StringComparison Comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    internal static readonly StringComparer Comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static bool Same(string left, string right) => string.Equals(left, right, Comparison);

    /// <summary>True when both paths name one file, however they are spelled: the long-path prefix, a short 8.3 name, a
    /// link or a second hard link on Windows, which the file system itself answers; a symbolic link elsewhere.</summary>
    internal static bool SameFile(string left, string right)
    {
        if (Same(left, right)) return true;
        if (!File.Exists(left) || !File.Exists(right)) return false;
        try
        {
            if (OperatingSystem.IsWindows()) return Identity(left) is { } a && Identity(right) is { } b && a == b;
            return Same(Final(left), Final(right));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The path with every link in it followed, folders included, as realpath gives it: a folder link anywhere
    /// in the path can name the same file as a plain path.</summary>
    private static string Final(string path, int depth = 0)
    {
        if (depth > 40) throw new IOException("Too many links: " + path);
        string full = Path.GetFullPath(path);
        string current = Path.GetPathRoot(full)!;
        foreach (string part in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            string next = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            current = info.LinkTarget is { } target ? Final(Path.GetFullPath(target, current), depth + 1) : next;
        }
        return current;
    }

    private static (uint Volume, ulong Index)? Identity(string path)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return GetFileInformationByHandle(handle, out var info) ? (info.VolumeSerialNumber, ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow) : null;
    }

    // BY_HANDLE_FILE_INFORMATION: each FILETIME is two DWORDs with 4-byte alignment, so they are uint pairs here.
    // A long would be 8-byte aligned and shift every later field by 4 bytes.
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint FileAttributes;
        public uint CreationLow, CreationHigh, LastAccessLow, LastAccessHigh, LastWriteLow, LastWriteHigh;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, out FileInformation information);
}
