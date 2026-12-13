// What App Settings and the About card ask of the platform. No Linux release exists to update to, no exe here carries a
// Windows signature, and there is no registry, so those parts answer "nothing" instead of pretending.
namespace KillerPDF.Services
{
    internal sealed class UpdateVerificationException(string message) : Exception(message);
    internal static class UpdateService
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
    internal static class StartupRegistration { internal static bool IsEnabled(string appName) => false; internal static bool Set(string appName, bool enabled) => false; }
}
