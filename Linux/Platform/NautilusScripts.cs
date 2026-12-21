// App Settings' "Add to GNOME Files right-click menu". GNOME Files takes no menu entries from packages, only scripts in the
// user's own folder, which it lists under Scripts in its right-click menu. Turning the switch on writes Save as KillerPDF
// and Print with KillerPDF there, and turning it off deletes exactly the files it wrote, which a list beside the settings
// remembers. Nothing changes which app opens a file.
namespace KillerPDF;

internal static class NautilusScripts
{
    /// <summary>The first line under the shebang of every script this writes; a file without it is never deleted.</summary>
    internal const string Mark = "# Written by KillerPDF's App Settings; turning the switch off there deletes it.";

    private static string Data => Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data && Path.IsPathRooted(data)
        ? data : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

    internal static string Folder => Path.Combine(Data, "nautilus", "scripts");

    /// <summary>The scripts written, one full path a line.</summary>
    private static string Record => Path.Combine(Services.AppDataPaths.UserRoot, "nautilus-scripts.txt");

    /// <summary>The scripts this wrote that are still there.</summary>
    internal static IReadOnlyList<string> Written()
    {
        try { return File.Exists(Record) ? [.. File.ReadAllLines(Record).Where(Ours)] : []; }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    internal static bool On => Written().Count > 0;

    private static bool Ours(string path)
    {
        try { return Path.IsPathRooted(path) && File.Exists(path) && File.ReadLines(path).Take(2).Contains(Mark); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>The program to start: the AppImage itself when this runs from one, as its inside moves on every start.</summary>
    internal static string Program => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image && File.Exists(image)
        ? image : Environment.ProcessPath ?? "killerpdf";

    /// <summary>A word the shell reads as it is, whatever is in it.</summary>
    internal static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";

    /// <summary>A file name made of a menu label: GNOME Files shows the name, and a slash can't be in one.</summary>
    // Each argument goes round once: taken off the front and put back at the end, with ./ before a leading dash.
    internal const string SafeNames = "for name do case $name in -*) name=./$name ;; esac; set -- \"$@\" \"$name\"; shift; done";

    private static string FileName(string label) => label.Replace('/', '-').Trim();

    /// <summary>Writes both scripts, named in the given words, and returns their paths.</summary>
    internal static IReadOnlyList<string> Add(string saveAsLabel, string printLabel)
    {
        Remove();
        Directory.CreateDirectory(Folder);
        string program = Quote(Program);
        var scripts = new (string Name, string Body)[]
        {
            // GNOME Files passes the chosen files' names as arguments, from inside their folder. A name starting with a
            // dash gets ./ in front, so it is never read as an option.
            (FileName(saveAsLabel), $"{SafeNames}\nexec {program} --images-to-pdf \"$@\""),
            // Printing takes one file a run.
            (FileName(printLabel), $"{SafeNames}\nfor file in \"$@\"; do {program} --print \"$file\" --shell; done"),
        };
        var written = new List<string>();
        foreach (var (name, body) in scripts)
        {
            string path = Path.Combine(Folder, name);
            if (File.Exists(path) && !Ours(path)) continue;   // a script of the user's own by that name stays
            File.WriteAllText(path, "#!/bin/sh\n" + Mark + "\n" + body + "\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            written.Add(path);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Record)!);
        File.WriteAllLines(Record, written);
        return written;
    }

    /// <summary>Deletes the scripts this wrote, and only those.</summary>
    internal static void Remove()
    {
        foreach (string path in Written())
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        try { File.Delete(Record); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>The App Settings box, which writes or deletes the scripts as it is ticked.</summary>
    internal static CheckBox Box(CheckBox model)
    {
        model.IsChecked = On;
        model.IsCheckedChanged += (_, _) =>
        {
            try
            {
                if (model.IsChecked == true) Add(Loc("Str_Shell_SaveAsKillerPdf"), Loc("Str_Shell_PrintWithKillerPdf"));
                else Remove();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine("GNOME Files scripts: " + ex.Message);
            }
            model.IsChecked = On;   // shows what is on disk, so a failed write leaves the box clear
        };
        return model;
    }

    private static string Loc(string key) => Avalonia.Application.Current!.TryGetResource(key, null, out var value) && value is string text ? text : key;
}
