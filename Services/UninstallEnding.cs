using System;

namespace KillerPDF.Services;

/// <summary>The last step of an uninstall.</summary>
internal static class UninstallEnding
{
    /// <summary>
    /// The script that removes the files waits about thirty seconds for this process to exit, so it
    /// starts only once the last message is closed. A silent uninstall has no message.
    /// </summary>
    internal static void Finish(Action? message, Action removeFiles)
    {
        try { message?.Invoke(); }
        finally { removeFiles(); }
    }
}
