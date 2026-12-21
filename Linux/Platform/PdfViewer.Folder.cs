namespace KillerPDF.Controls;

public partial class PdfViewer
{
    /// <summary>Shows the file's folder in the desktop's own file manager with the file selected, as Explorer does on Windows.
    /// A desktop whose file manager does not answer FileManager1 gets the folder alone.</summary>
    private void OpenContainingFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.GetFullPath(path) is not { } full || Path.GetDirectoryName(full) is not { } folder || !Directory.Exists(folder)) return;
        string? missing = null;
        _ = Task.Run(() =>
        {
            if (File.Exists(full) && Run("gdbus", FolderShow.ShowItemsArguments(full)) == 0) return;
            if (Run("xdg-open", [folder]) is null && missing is { } why) Avalonia.Threading.Dispatcher.UIThread.Post(() => SetStatus(why));
        });

        int? Run(string program, string[] arguments)
        {
            var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            try
            {
                using var process = System.Diagnostics.Process.Start(start);
                if (process is null) return null;
                if (!process.WaitForExit(5000))
                {
                    // A hung bus call is stopped, so it cannot open a second window after the folder's.
                    try { process.Kill(); } catch (InvalidOperationException) { }
                    return -1;
                }
                return process.ExitCode;
            }
            catch (System.ComponentModel.Win32Exception error) { missing = error.Message; return null; }   // the program is not installed
        }
    }
}
