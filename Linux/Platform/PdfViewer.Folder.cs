namespace KillerPDF.Controls;

public partial class PdfViewer
{
    /// <summary>Shows the file's folder in the desktop's own file manager.</summary>
    private void OpenContainingFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.GetDirectoryName(Path.GetFullPath(path)) is not { } folder || !Directory.Exists(folder)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { folder } })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception error) { SetStatus(error.Message); }   // no xdg-open on this system
    }
}
