// The file dialog's own side of Linux: the places beside the pins, named grid parts and edge dragging.
using KillerPDF.Services;
namespace KillerPDF.Controls;

public partial class FileDialog
{
    /// <summary>The folders bookmarked in the desktop's own file manager. Others read GNOME's and KDE's lists too.</summary>
    private static void ReadShortcuts(IProgress<(string Label, string Path)> found)
    {
        string config = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        string data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        foreach (var (file, read) in new (string, Func<string, IEnumerable<(string, string)>>)[]
        {
            (Path.Combine(config, "gtk-3.0", "bookmarks"), GtkBookmarks),
            (Path.Combine(data, "user-places.xbel"), KdePlaces),
        })
            try { if (File.Exists(file)) foreach (var place in read(File.ReadAllText(file))) found.Report(place); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Xml.XmlException) { }
    }

    /// <summary>One "address name" on each line. Addresses on a server are left out.</summary>
    internal static IEnumerable<(string Label, string Path)> GtkBookmarks(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            string[] parts = line.Trim().Split(' ', 2);
            if (LocalFolder(parts[0]) is { } folder) yield return (parts.Length > 1 ? parts[1].Trim() : "", folder);
        }
    }

    /// <summary>KDE's places. It lists the disk itself there too, which this list has among the drives, and marks the ones
    /// hidden from its own sidebar.</summary>
    internal static IEnumerable<(string Label, string Path)> KdePlaces(string text)
    {
        using var reader = System.Xml.XmlReader.Create(new StringReader(text),
            new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
        return [.. from place in System.Xml.Linq.XDocument.Load(reader).Descendants("bookmark")
                   where !place.Descendants("IsHidden").Any(hidden => hidden.Value.Trim() == "true")
                   let folder = LocalFolder((string?)place.Attribute("href"))
                   where folder is not (null or "/")
                   select (((string?)place.Element("title") ?? "").Trim(), folder)];
    }

    private static string? LocalFolder(string? address) =>
        !Uri.TryCreate(address, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc ? null
        : uri.LocalPath.Length > 1 ? uri.LocalPath.TrimEnd('/') : uri.LocalPath;

    /// <summary>The system's own disk and whatever is mounted for people, as Windows lists its drives.</summary>
    /// <param name="localDisk">Str_QA_LocalDisk.</param>
    private static List<(string? Label, string Path)> MountedPlaces(string localDisk)
    {
        try { return [.. MountedPlaces(File.ReadLines("/proc/self/mounts"), VolumeLabels(), Device, localDisk), .. OpenedShares()]; }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return [(LocalDisk(localDisk), "/")];
    }

    /// <summary>The shares that were opened in the desktop's file manager. GVFS has a folder for each. Only the names are read here,
    /// because a share whose server is away answers late.</summary>
    private static List<(string? Label, string Path)> OpenedShares()
    {
        var shares = new List<(string?, string)>();
        if (Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is not { Length: > 0 } own) return shares;
        try
        {
            foreach (string folder in Directory.EnumerateFileSystemEntries(Path.Combine(own, "gvfs")))
                if (ShareName(Path.GetFileName(folder)) is { } name) shares.Add((name, folder));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return shares;
    }

    /// <summary>What a share is called, from GVFS's folder name: "smb-share:server=nas,share=music" is "music (nas)".</summary>
    internal static string? ShareName(string folder)
    {
        string? server = null, share = null;
        foreach (string part in folder[(folder.IndexOf(':') + 1)..].Split(','))
            if (part.Split('=', 2) is [var key, var value])
                if (key is "server" or "host") server = Uri.UnescapeDataString(value);
                else if (key == "share") share = Uri.UnescapeDataString(value);
        return share == null ? server : server == null ? share : share + " (" + BidiText.LeftToRight(server) + ")";
    }

    // The device a mount comes from, past the links an encrypted or LVM disk is mounted through (/dev/mapper/...).
    private static string Device(string source)
    {
        try { return File.ResolveLinkTarget(source, true)?.FullName ?? source; }
        catch (IOException) { return source; }
        catch (UnauthorizedAccessException) { return source; }
    }

    // "Local Disk (C:)" on Windows; the marks keep the slash in place inside a right-to-left name.
    private static string LocalDisk(string localDisk) => localDisk + " (" + BidiText.LeftToRight("/") + ")";

    /// <summary>
    /// The disks among the kernel's mounts, each with its volume name when it has one. The kernel lists its private
    /// mounts too (/proc, /sys, snaps), so only the root, what is under /media, /mnt and /run/media, and network drives are kept. A system
    /// disk with no name is the local disk, as Windows names one; a mounted disk with none goes by its folder.
    /// </summary>
    internal static List<(string? Label, string Path)> MountedPlaces(IEnumerable<string> mounts, IReadOnlyDictionary<string, string> labels,
        Func<string, string> device, string localDisk)
    {
        var places = new List<(string?, string)>();
        // A folder mounted twice is listed once, by the mount on top: the kernel lists mounts oldest first, and the last
        // one on a folder is the one its files come from.
        var listed = new Dictionary<string, int>(StringComparer.Ordinal);
        string? rootLabel = null;
        foreach (string line in mounts)
        {
            string[] parts = line.Split(' ');
            if (parts.Length < 2) continue;
            // The kernel writes a space in a path as \040.
            string at = System.Text.RegularExpressions.Regex.Replace(parts[1], @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
            bool root = at == "/";
            bool network = parts.Length > 2 && parts[2] is "cifs" or "smb3" or "nfs" or "nfs4" or "fuse.sshfs" or "fuse.rclone" or "davfs" or "fuse.davfs";
            if (!root && !network && !at.StartsWith("/media/") && !at.StartsWith("/mnt/") && at != "/mnt" && !at.StartsWith("/run/media/")) continue;
            labels.TryGetValue(parts[0], out string? label);
            if (label == null && parts[0].StartsWith('/')) labels.TryGetValue(device(parts[0]), out label);
            if (root) rootLabel = label;
            else if (listed.TryGetValue(at, out int index)) places[index] = (label, at);
            else { listed[at] = places.Count; places.Add((label, at)); }
        }
        places.Insert(0, (rootLabel ?? LocalDisk(localDisk), "/"));
        return places;
    }

    /// <summary>The disks as the roots of a folder tree or list, named as in the places list.</summary>
    internal static List<FolderNode> MountedRoots(string localDisk) =>
        [.. MountedPlaces(localDisk).Select(p => FolderNode.Disk(p.Path, p.Label ?? Path.GetFileName(p.Path)))];

    /// <summary>Volume names by device, from udev's links in /dev/disk/by-label.</summary>
    private static Dictionary<string, string> VolumeLabels()
    {
        var labels = new Dictionary<string, string>();
        try
        {
            foreach (var link in new DirectoryInfo("/dev/disk/by-label").EnumerateFileSystemInfos())
                // A disk pulled out while this reads leaves a link that can't be followed; the others still count.
                try { if (link.ResolveLinkTarget(true) is { } device) labels[device.FullName] = LabelName(link.Name); }
                catch (IOException) { }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return labels;
    }

    /// <summary>
    /// A volume name as udev writes it in a link's name, with bytes it can't use as \xNN. Those are the name's UTF-8 bytes,
    /// so a run of them is read together: "Caf\xc3\xa9" is "Café".
    /// </summary>
    internal static string LabelName(string link) =>
        System.Text.RegularExpressions.Regex.Replace(link, @"(?:\\x[0-9a-fA-F]{2})+", m =>
            System.Text.Encoding.UTF8.GetString([.. m.Value.Split("\\x", StringSplitOptions.RemoveEmptyEntries).Select(b => Convert.ToByte(b, 16))]));

    // Avalonia gives no field to a named row or column.
    private RowDefinition PlacesRow => ((Avalonia.Controls.Grid)PlacesList.Parent!).RowDefinitions[2];
    private ColumnDefinition ImagePreviewGapColumn => ((Avalonia.Controls.Grid)ImagePreviewHost.Parent!).ColumnDefinitions[3];
    private ColumnDefinition ImagePreviewColumn => ((Avalonia.Controls.Grid)ImagePreviewHost.Parent!).ColumnDefinitions[4];
}
