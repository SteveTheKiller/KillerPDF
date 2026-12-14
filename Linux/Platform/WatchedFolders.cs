// Automatic folders are Services/WatchedFolderService.cs. Here is how that service opens a folder or a file on Linux, where it asks
// the kernel what a path really is in place of the Windows handle calls.
using System.Runtime.InteropServices;

namespace KillerPDF.Services;

/// <summary>A path with every link in it followed. People here often keep a folder on another disk behind a link, so the service is
/// given the place itself, and still refuses a link that turns up in it later.</summary>
internal static class RealFolder
{
    internal static string Of(string path) => Follow(Path.GetFullPath(path), 40);

    private static string Follow(string path, int links)
    {
        if (Path.GetDirectoryName(path) is not { } parent) return path;
        string here = Path.Combine(Follow(parent, links), Path.GetFileName(path));
        if (new FileInfo(here).LinkTarget is not { } target) return here;
        if (links == 0) throw new IOException($"Too many links in '{path}'.");
        return Follow(Path.GetFullPath(target, Path.GetDirectoryName(here)!), links - 1);
    }
}

public sealed partial class WatchedFolderService
{
    /// <summary>The file, only when it is a plain one and the opened file is still the one at that path.</summary>
    private static FileStream OpenInput(string path, FileShare share)
    {
        path = Path.GetFullPath(path);
        Entry named = Look(path);
        if (named.IsLink) throw new InvalidOperationException("ReparsePath");
        if (!named.IsFile) throw new IOException($"'{path}' is not a plain file.");   // a pipe would be waited on for good
        var input = new FileStream(path, FileMode.Open, FileAccess.Read, share);
        try
        {
            if (File.ResolveLinkTarget("/proc/self/fd/" + input.SafeFileHandle.DangerousGetHandle(), returnFinalTarget: false)?.FullName != path)
                throw new InvalidOperationException("ReparsePath");
            return input;
        }
        catch { input.Dispose(); throw; }
    }

    /// <summary>Which folder a path is. Linux has no way to stop a folder being moved while it is in use, as holding a handle does on
    /// Windows, so this is checked before every file and never relied on for longer.</summary>
    private sealed class DirectoryLease : IDisposable
    {
        public (ulong Device, ulong File) Identity { get; private init; }
        public static DirectoryLease Acquire(string directory)
        {
            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            RejectReparseAncestors(path);
            Entry folder = Look(path);
            if (folder.IsLink) throw new InvalidOperationException("ReparsePath");
            if (!folder.IsFolder) throw new DirectoryNotFoundException($"'{path}' is not a folder.");
            return new() { Identity = (folder.Device, folder.Number) };
        }
        public void Dispose() { }
    }

    private readonly record struct Entry(int Kind, ulong Device, ulong Number)
    {
        internal bool IsLink => Kind == 0xA000;
        internal bool IsFile => Kind == 0x8000;
        internal bool IsFolder => Kind == 0x4000;
    }

    /// <summary>What a path names, without following a link at its end. statx has one layout on every processor, which stat does not.</summary>
    private static Entry Look(string path)
    {
        const int FromHere = -100, NoFollow = 0x100;
        const uint TypeAndNumber = 0x1 | 0x100;
        byte[] about = new byte[256];
        if (statx(FromHere, path, NoFollow, TypeAndNumber, about) != 0)
            throw Marshal.GetLastPInvokeError() switch
            {
                2 => new FileNotFoundException($"Could not find file '{path}'.", path),
                20 => new DirectoryNotFoundException($"Could not find a part of the path '{path}'."),
                13 => new UnauthorizedAccessException($"Access to the path '{path}' is denied."),
                int error => new IOException($"Could not open '{path}' ({Marshal.GetPInvokeErrorMessage(error)})."),
            };
        uint major = BitConverter.ToUInt32(about, 136), minor = BitConverter.ToUInt32(about, 140);
        return new(BitConverter.ToUInt16(about, 28) & 0xF000, (ulong)major << 32 | minor, BitConverter.ToUInt64(about, 32));
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int statx(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint wanted, byte[] about);
}
