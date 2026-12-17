// What App Settings and the About card ask of the platform. No Linux release exists to update to, no exe here carries a
// Windows signature, so those parts answer "nothing" instead of pretending.
namespace KillerPDF.Services
{
    internal sealed class UpdateVerificationException(string message) : Exception(message);
    /// <summary>Partial so an app can add the members its own About extras read.</summary>
    internal static partial class UpdateService
    {
        internal static string ReleasesUrl => $"https://github.com/{AppInfo.GitHubRepo}/releases/latest";
        internal static string ReleaseUrl(string version) => $"https://github.com/{AppInfo.GitHubRepo}/releases/tag/v{version}";
        internal static Task<string?> CheckAsync(Version? current) => Task.FromResult<string?>(null);
        internal static Task<string> DownloadAsync(string tag) => Task.FromException<string>(new PlatformNotSupportedException());
        internal static void DiscardDownload(string? path) { }
        internal static void StartSwap(string newExe, string? newVersion = null) => throw new PlatformNotSupportedException();
    }
    internal static class CodeSignature
    {
        internal static (bool valid, string subject, string thumb) GetSignerInfo() => (false, "(not signed)", "(none)");
        internal static string ExeSha256()
        {
            try
            {
                // A native build is one file; a managed build's code is in the .dll beside its starter.
                string path = Environment.ProcessPath!, code = Path.ChangeExtension(path, null) + ".dll";
                using var file = File.OpenRead(File.Exists(code) ? code : path);
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)).ToLowerInvariant();
            }
            catch { return "(unavailable)"; }
        }
    }
}
namespace KillerFamily.Deployment
{
    /// <summary>Start at login: one entry in the user's autostart folder, which every desktop reads, with the app's own name on it.</summary>
    internal static class StartupRegistration
    {
        internal const string MinimizedArgument = "--minimized";
        private static string Entry(string appName) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "autostart", appName.ToLowerInvariant() + ".desktop");
        /// <summary>False as well when the desktop's own startup settings switched the entry off.</summary>
        internal static bool IsEnabled(string appName)
        {
            try { return !File.ReadLines(Entry(appName)).Any(line => line.Trim() is "Hidden=true" or "X-GNOME-Autostart-enabled=false"); }
            catch { return false; }
        }
        internal static bool Set(string appName, bool enabled, string arguments = MinimizedArgument)
        {
            try
            {
                string entry = Entry(appName);
                if (!enabled) { File.Delete(entry); return true; }
                // Inside the quotes of an Exec line these four are escaped, and the file format takes each backslash twice; % starts a field.
                string exe = string.Concat(Environment.ProcessPath!.Select(c => c switch { '\\' => @"\\\\", '"' or '`' or '$' => @"\\" + c, '%' => "%%", _ => c.ToString() }));
                Directory.CreateDirectory(Path.GetDirectoryName(entry)!);
                File.WriteAllText(entry, $"[Desktop Entry]\nType=Application\nName={appName}\nExec=\"{exe}\" {arguments}\nIcon={appName.ToLowerInvariant()}\nTerminal=false\n");
                return true;
            }
            catch { return false; }
        }
    }
}
