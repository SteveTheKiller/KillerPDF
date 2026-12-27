// Updating on Linux. Services/UpdateService.cs finds the newer release, as on Windows; how this copy gets it depends on how
// it was installed. An AppImage downloads the new one, checks it against the release's SHA256SUMS.txt, whose signature has to be
// the Killer Tools package key's, and swaps itself, as the Windows exe does. A .deb or .rpm is the package manager's, so the app gives the command that upgrades it. A copy unpacked
// from the .tar.gz opens the release page.
using System.Diagnostics;
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Services
{
    internal enum LinuxInstall { Tarball, AppImage, Deb, Rpm }

    internal static class LinuxUpdate
    {
        private const string Repo = LinuxUpdateRules.Repo;

        /// <summary>The release asset an AppImage copy updates to, such as "KillerApp-x86_64.AppImage". Null when the app
        /// ships no AppImage: an AppImage copy then opens the release page like a tarball.</summary>
        internal static string? AppImageAsset { get; set; }

        /// <summary>A program's output, or null when it is missing or fails. Tests stand in for the package manager.</summary>
        internal static Func<string, string[], string?> Ask { get; set; } = Run;

        /// <summary>Tests stand in for the files that say a repo is set up.</summary>
        internal static Func<string, bool> Exists { get; set; } = File.Exists;

        /// <summary>The AppImage file this copy runs from, or null. Its starter leaves the path in APPIMAGE, and this program
        /// has to be inside the folder it mounted (APPDIR), or the variable came from somewhere else.</summary>
        internal static Func<string?> AppImage { get; set; } = () => LinuxUpdateRules.RunningAppImage(
            Environment.GetEnvironmentVariable("APPIMAGE"), Environment.GetEnvironmentVariable("APPDIR"), Environment.ProcessPath);

        /// <summary>Starts the swap. Tests keep what would start.</summary>
        internal static Func<ProcessStartInfo, bool> Start { get; set; } = info => Process.Start(info) != null;

        /// <summary>How this copy was installed, and its package's name for a .deb or .rpm.</summary>
        internal static (LinuxInstall Kind, string? Package) Detect()
        {
            if (AppImage() != null) return (LinuxInstall.AppImage, null);
            string exe = Environment.ProcessPath ?? "";
            // "killerapp: /opt/KillerApp/KillerApp" when a package owns the file.
            if (LinuxUpdateRules.DebPackage(Ask("dpkg-query", ["-S", LinuxUpdateRules.DpkgPath(exe)])) is { } deb) return (LinuxInstall.Deb, deb);
            if (LinuxUpdateRules.RpmPackage(Ask("rpm", ["-qf", "--qf", "%{NAME}", exe])) is { } rpm) return (LinuxInstall.Rpm, rpm);
            return (LinuxInstall.Tarball, null);
        }

        /// <summary><see cref="Detect"/> away from the window, which keeps drawing and answering while the package manager
        /// takes its time, as it does under a modal dialog.</summary>
        internal static (LinuxInstall Kind, string? Package) DetectAside()
        {
            var asking = Task.Run(Detect);
            if (!asking.IsCompleted)
            {
                using var done = new CancellationTokenSource();
                asking.ContinueWith(_ => done.Cancel(), TaskScheduler.Default);
                Avalonia.Threading.Dispatcher.UIThread.MainLoop(done.Token);
            }
            return asking.Result;
        }

        /// <summary>The one line that upgrades <paramref name="package"/>. Where the Killer Tools repo isn't set up yet (the
        /// package came from GitHub), the line sets it up first, so the updates after this one come with the system's.</summary>
        internal static string Command(LinuxInstall kind, string package)
        {
            if (kind == LinuxInstall.Deb)
                return LinuxUpdateRules.AptCommand(Exists("/etc/apt/sources.list.d/killertools.sources"), package);
            if (Exists("/usr/bin/zypper"))
                return LinuxUpdateRules.ZypperCommand(Exists("/etc/zypp/repos.d/killertools.repo"), package);
            return (Exists("/etc/yum.repos.d/killertools.repo") ? "" : $"sudo curl -fsSL -o /etc/yum.repos.d/killertools.repo {Repo}/killertools.repo && ")
                + $"sudo dnf upgrade --refresh {package}";
        }

        /// <summary>Downloads the AppImage for <paramref name="tag"/> beside the running one, checks it against the release's
        /// SHA256SUMS.txt, whose signature has to be the Killer Tools package key's (<see cref="ReleaseSignature"/>), and only
        /// then makes it runnable. Beside it, so the swap is a rename on the same disk. Throws when it can't: a folder it
        /// can't write to, a failed download, or a signature or checksum that is missing or wrong
        /// (<see cref="UpdateVerificationException"/>).</summary>
        internal static async Task<string> DownloadAsync(string tag)
        {
            if (AppImageAsset is not { } asset || AppImage() is not { } image) throw new InvalidOperationException("This copy is not an AppImage.");
            ClearLeftovers(image);
            using var http = Handler();
            string release = $"https://github.com/{AppInfo.GitHubRepo}/releases/download/{tag}/";
            byte[] list = await Fetch(http, new Uri(release + "SHA256SUMS.txt"));
            byte[] signature = await Fetch(http, new Uri(release + "SHA256SUMS.txt.sig"));
            if (!ReleaseSignature.Verify(list, signature)) throw new UpdateVerificationException("checksum list signature not valid");
            string sums = System.Text.Encoding.UTF8.GetString(list);
            Version running = typeof(LinuxUpdate).Assembly.GetName().Version ?? new Version(0, 0);
            if (!LinuxUpdateRules.SignedReleaseIsNewer(sums, tag, running)) throw new UpdateVerificationException("checksum list is not for a newer release");
            if (UpdateService.ChecksumFor(sums, asset) is not { Length: > 0 } expected) throw new UpdateVerificationException("checksum entry not found");
            string path = Path.Combine(Path.GetDirectoryName(image)!, $".{Path.GetFileName(image)}.update-{Guid.NewGuid():N}");
            string actual = await UpdateService.DownloadToFileAsync(http, new Uri(release + asset), path, UpdateService.MaximumDownloadBytes, UpdateService.DownloadDeadline);
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                UpdateService.DiscardDownload(path);
                throw new UpdateVerificationException("checksum mismatch");
            }
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            return path;
        }

        /// <summary>Starts a helper that waits for this process to end, puts <paramref name="download"/> in the AppImage's place
        /// and opens it. It waits, because the app opens once: started while this one runs, it would hand over to it and end.
        /// When the swap fails it reopens the old copy and leaves a note (<see cref="TakeFailedSwap"/>).</summary>
        /// <param name="version">The download's version, for the note.</param>
        internal static void StartSwap(string download, string? version = null)
        {
            string image = AppImage() ?? throw new InvalidOperationException("This copy is not an AppImage.");
            var info = new ProcessStartInfo("sh") { UseShellExecute = false };
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add(LinuxUpdateRules.SwapScript);
            info.ArgumentList.Add("killer-update");
            info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            info.ArgumentList.Add(download);
            info.ArgumentList.Add(image);
            info.ArgumentList.Add(LinuxUpdateRules.FailedSwapNote(image));
            info.ArgumentList.Add((version ?? "").TrimStart('v', 'V'));
            if (!Start(info)) throw new InvalidOperationException("The update helper didn't start.");
        }

        /// <summary>True once after a swap failed, and takes the note away: this copy then updates through the release page,
        /// so the user hears the update didn't land and isn't sent round the same failing swap.</summary>
        internal static bool TakeFailedSwap() => TakeFailedSwap(out _);

        /// <summary>Set by an app that told the user of the failed swap itself as it opened, which took the note away: Update
        /// still goes to the release page for the rest of this run.</summary>
        internal static bool FailedSwapTold { get; set; }

        /// <summary>The same, for an app that says so itself when it opens again.</summary>
        /// <param name="version">The version that didn't get in, or null when the note doesn't say.</param>
        internal static bool TakeFailedSwap(out string? version)
        {
            version = null;
            if (AppImage() is not { } image) return false;
            string note = LinuxUpdateRules.FailedSwapNote(image);
            if (!File.Exists(note)) return false;
            try { version = LinuxUpdateRules.FailedSwapVersion(File.ReadAllText(note)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            try { File.Delete(note); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return true;
        }

        /// <summary>Takes away downloads an earlier update left beside the AppImage, which hide with a leading dot.</summary>
        private static void ClearLeftovers(string image)
        {
            try
            {
                string folder = Path.GetDirectoryName(image)!;
                foreach (string name in LinuxUpdateRules.LeftoverDownloads(image, Directory.EnumerateFiles(folder, ".*").Select(Path.GetFileName)!))
                    UpdateService.DiscardDownload(Path.Combine(folder, name));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        private static async Task<byte[]> Fetch(HttpClient http, Uri url)
        {
            using var output = new MemoryStream();
            await HttpDownload.CopyToAsync(http, url, output, UpdateService.DownloadDeadline, 1024 * 1024).ConfigureAwait(false);
            return output.ToArray();
        }

        private static HttpClient Handler()
        {
            var http = UpdateService.Handler is { } handler ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(90);
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppInfo.DisplayName}-UpdateCheck");
            return http;
        }

        private static string? Run(string program, string[] args)
        {
            try
            {
                var info = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                foreach (string arg in args) info.ArgumentList.Add(arg);
                using var process = Process.Start(info);
                if (process == null) return null;
                // Read as it comes, so the five seconds hold even when the program never closes its output.
                var output = process.StandardOutput.ReadToEndAsync();
                _ = process.StandardError.ReadToEndAsync();   // a full error pipe would stall it too
                if (!process.WaitForExit(5000))
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return null;
                }
                return process.ExitCode == 0 && output.Wait(1000) ? output.Result : null;
            }
            catch { return null; }
        }
    }

    internal static partial class UpdateService
    {
        // The About card's calls (IAboutUpdateOperations), which on Linux go to the AppImage. Every other install takes
        // another way before it gets here (AboutController.OtherWay).
        internal static Task<string> DownloadAsync(string tag) => LinuxUpdate.DownloadAsync(tag);
        internal static void StartSwap(string newExe, string? newVersion = null) => LinuxUpdate.StartSwap(newExe, newVersion);
    }
}

namespace KillerPDF.Features.About
{
    internal sealed partial class AboutController
    {
        private bool _asking;

        /// <summary>Takes the update a way other than the download and swap, when this copy can't swap itself: the
        /// package manager's command for a .deb or .rpm, the release page for a tarball. True when it did.</summary>
        /// <param name="startup">The startup prompt: it says "Not now" and carries the box that turns the check off.</param>
        private bool OtherWay(string tag, bool startup)
        {
            // The window keeps answering while the package manager is asked, so the button can be pressed again, or the
            // window closed to the tray, before there is anything to show.
            if (_asking) return true;
            _asking = true;
            LinuxInstall kind; string? package;
            try { (kind, package) = LinuxUpdate.DetectAside(); }
            finally { _asking = false; }
            if (!_host.Window.IsVisible) return true;
            if (startup && _host.Window.OwnedWindows.Count > 0) return true;   // a dialog was opened meanwhile
            // After a swap that failed, an AppImage updates through the release page, as a tarball does.
            if (kind == LinuxInstall.AppImage && LinuxUpdate.AppImageAsset != null && !LinuxUpdate.FailedSwapTold && !LinuxUpdate.TakeFailedSwap()) return false;
            string heading = string.Format(_host.Loc("Str_About_StartupUpdateHeading"), AppInfo.DisplayName, tag);
            string? command = kind is LinuxInstall.Deb or LinuxInstall.Rpm ? LinuxUpdate.Command(kind, package!) : null;
            var dlg = new ConfirmDialog(heading,
                command != null ? _host.Loc("Str_About_UpdateCommand") + "\n\n" + command : _host.Loc("Str_About_UpdatePage"),
                _host.Loc(command != null ? "Str_About_CopyCommand" : "Str_About_OpenPage"),
                _host.Loc(startup ? "Str_About_NotNow" : "Str_Btn_Cancel"),
                startup ? _host.Loc("Str_About_AlwaysCheckOnStartup") : null, StartupCheckEnabled) { Owner = _host.Window };
            dlg.ShowDialog();
            if (startup) SetStartupCheck(dlg.Check1Checked);
            if (!dlg.Confirmed) return true;
            if (command != null && Avalonia.Controls.TopLevel.GetTopLevel(_host.Window)?.Clipboard is { } board)
                _ = Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(board, command);
            else WebLink.Open(UpdateService.ReleaseUrl(tag.TrimStart('v')));
            return true;
        }
    }
}
