// What App Settings and the About card ask of the platform. No exe here carries a Windows signature, so that part answers
// "nothing" instead of pretending. Updating is Services/UpdateService.cs's check with Linux's own ways (LinuxUpdate.cs).
namespace KillerPDF.Services
{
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
        /// <summary>The icon the app's packages install, such as net.killerpdf.KillerPDF. Without one the entry names the app in lower case.</summary>
        internal static string? IconName { get; set; }
        // An AppImage runs from a folder that is made for each launch and gone after it, so the entry has to start the AppImage
        // file itself, whose path its starter leaves in APPIMAGE. Both variables pass on to what it starts, so this copy has to be inside APPDIR.
        private static string Program()
        {
            string exe = Environment.ProcessPath!;
            if (Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image && Path.IsPathRooted(image) && File.Exists(image)
                && Environment.GetEnvironmentVariable("APPDIR") is { Length: > 0 } folder
                && exe.StartsWith(Path.TrimEndingDirectorySeparator(folder) + "/", StringComparison.Ordinal))
                return image;
            return exe;
        }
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
                Directory.CreateDirectory(Path.GetDirectoryName(entry)!);
                File.WriteAllText(entry, $"[Desktop Entry]\nType=Application\nName={appName}\n{Exec(arguments)}\nIcon={IconName ?? appName.ToLowerInvariant()}\nTerminal=false\n");
                return true;
            }
            catch { return false; }
        }
        // Inside the quotes of an Exec line these four are escaped, and the file format takes each backslash twice; % starts a field.
        private static string Exec(string arguments) =>
            $"Exec=\"{string.Concat(Program().Select(c => c switch { '\\' => @"\\\\", '"' or '`' or '$' => @"\\" + c, '%' => "%%", _ => c.ToString() }))}\" {arguments}";
        /// <summary>When the app starts at login, points the entry at the copy that is running now, so it follows an AppImage or a
        /// folder that was moved. The entry's other lines stay, and one the desktop switched off is left alone.</summary>
        internal static void Refresh(string appName, string arguments = MinimizedArgument)
        {
            try
            {
                if (!IsEnabled(appName)) return;
                string[] lines = File.ReadAllLines(Entry(appName));
                int at = Array.FindIndex(lines, line => line.StartsWith("Exec=", StringComparison.Ordinal));
                if (at < 0 || lines[at] == Exec(arguments)) return;
                lines[at] = Exec(arguments);
                File.WriteAllLines(Entry(appName), lines);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // the old entry still starts something or nothing
        }
    }
}
