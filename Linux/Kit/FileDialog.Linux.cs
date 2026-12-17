// The file dialog's own side of Linux: the places beside the pins, named grid parts and edge dragging.
using KillerPDF.Services;
namespace KillerPDF.Controls;

public partial class FileDialog
{
    /// <summary>The folders bookmarked in the desktop's own file manager (GTK keeps them in a plain file, and others read it too).</summary>
    private static List<(string Label, string Path)> ExplorerQuickAccessPlaces()
    {
        var places = new List<(string, string)>();
        try
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "gtk-3.0", "bookmarks");
            if (!File.Exists(file)) return places;
            foreach (string line in File.ReadLines(file))
            {
                string[] parts = line.Split(' ', 2);
                if (Uri.TryCreate(parts[0], UriKind.Absolute, out var uri) && uri.IsFile && Directory.Exists(uri.LocalPath))
                    places.Add((parts.Length > 1 ? parts[1].Trim() : "", uri.LocalPath.Length > 1 ? uri.LocalPath.TrimEnd('/') : uri.LocalPath));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return places;
    }

    /// <summary>The system's own disk and whatever is mounted for people. The kernel lists its private mounts too, so those are left out.</summary>
    private static List<(string? Label, string Path)> MountedPlaces()
    {
        var places = new List<(string?, string)> { ("/", "/") };
        try
        {
            foreach (string line in File.ReadLines("/proc/self/mounts"))
            {
                string[] parts = line.Split(' ');
                if (parts.Length < 2) continue;
                // The kernel writes a space in a path as \040.
                string at = System.Text.RegularExpressions.Regex.Replace(parts[1], @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
                if (at.StartsWith("/media/") || at.StartsWith("/mnt/") || at == "/mnt" || at.StartsWith("/run/media/")) places.Add((null, at));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return places;
    }

    // Avalonia gives no field to a named row or column.
    private RowDefinition PlacesRow => ((Avalonia.Controls.Grid)PlacesList.Parent!).RowDefinitions[2];
    private ColumnDefinition ImagePreviewGapColumn => ((Avalonia.Controls.Grid)ImagePreviewHost.Parent!).ColumnDefinitions[3];
    private ColumnDefinition ImagePreviewColumn => ((Avalonia.Controls.Grid)ImagePreviewHost.Parent!).ColumnDefinitions[4];
}
