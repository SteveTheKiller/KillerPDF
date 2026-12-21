// Save as KillerPDF on pictures in the file manager. Its desktop entry passes the whole selection to one launch (%F), so
// nothing gathers launches the way Windows' per-file Explorer verb needs (Services/ImagesToPdfCommand.Run.cs).
namespace KillerPDF.Services;

internal static partial class ImagesToPdfCommand
{
    /// <summary>Saves the pictures as one PDF beside the first and returns the process exit code.</summary>
    internal static int Run(IReadOnlyList<string> files)
    {
        if (files.Count == 0)
        {
            DesktopNotice.Fail(FailureMessage(files, NoImageText, null));
            return 2;
        }
        try
        {
            Convert(files);
            return 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DesktopNotice.Fail(FailureMessage(ImagesToPdfPlan.Order(files), ReasonText(ex), null));
            return 1;
        }
    }
}

/// <summary>Tells about a failure of a launch the file manager started, which has no terminal to print to: a desktop
/// notification where the desktop has notify-send, and the error stream as well.</summary>
internal static class DesktopNotice
{
    internal static void Fail(string message)
    {
        Console.Error.WriteLine(message);
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo("notify-send") { UseShellExecute = false };
            foreach (string arg in new[] { "--app-name=KillerPDF", "--icon=net.killerpdf.KillerPDF", "--urgency=critical", "KillerPDF", message })
                info.ArgumentList.Add(arg);
            using var shown = System.Diagnostics.Process.Start(info);
            shown?.WaitForExit(3000);
        }
        catch (System.ComponentModel.Win32Exception) { /* no notify-send: the error stream is all there is */ }
    }
}
