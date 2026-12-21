// The once-only offer to become the default PDF app, as the Windows installer makes it. xdg-mime reads and writes the
// desktop's choice, so the answer applies in every file manager and browser that follows it.
using System.Diagnostics;

namespace KillerPDF;

internal static class DefaultPdfApp
{
    private const string Asked = "DefaultPdfOffered";

    /// <summary>Asks once, over the window, and points PDFs at KillerPDF's menu entry on Yes.</summary>
    internal static void OfferOnce(Window owner)
    {
        if (!DefaultPdfOffer.ShouldOffer(XdgMime("query", "default", "application/pdf"), App.GetSetting(Asked) == "1", EntryInstalled())) return;
        App.SetSetting(Asked, "1");   // asked once, whatever the answer, as the installer asks once
        string message = owner.TryFindResource("Str_Dlg_SetDefaultPdfMsg") as string ?? "Would you like to set KillerPDF as your default PDF viewer?";
        if (KillerDialog.Show(owner, message, "KillerPDF", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        // xdg-mime writes mimeapps.list there and fails when the folder is missing, as it is for a new account.
        try { Directory.CreateDirectory(ConfigHome()); } catch (Exception denied) when (denied is IOException or UnauthorizedAccessException) { }
        XdgMime("default", DefaultPdfOffer.Entry, "application/pdf");
    }

    private static string ConfigHome() => Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

    /// <summary>The menu entry a package or the tarball's installer put where the desktop looks. A bare AppImage has none.</summary>
    private static bool EntryInstalled()
    {
        string home = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        string dirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } listed ? listed : "/usr/local/share:/usr/share";
        return new[] { home }.Concat(dirs.Split(':', StringSplitOptions.RemoveEmptyEntries))
            .Any(at => File.Exists(Path.Combine(at, "applications", DefaultPdfOffer.Entry)));
    }

    /// <summary>What xdg-mime printed, or null when it is missing or fails.</summary>
    private static string? XdgMime(params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo("xdg-mime") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using Process process = Process.Start(start)!;
            string said = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(10_000)) { process.Kill(); return null; }
            return process.ExitCode == 0 ? said : null;
        }
        catch (Exception missing) when (missing is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }
}
