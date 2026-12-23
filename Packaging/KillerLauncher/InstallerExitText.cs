using System.ComponentModel;
using KillerFamily.Deployment;

namespace KillerLauncher
{
    /// <summary>What the wizard says about a setup that ended without installing. An all-users install runs in a second,
    /// elevated setup, and its exit code is all that comes back.</summary>
    internal static class InstallerExitText
    {
        internal static string For(int code)
        {
            switch (code)
            {
                case InstallerExitCodes.Busy: return LauncherStrings.Get("StillRunning");
                case InstallerExitCodes.MissingRuntime: return LauncherStrings.Get("InstallRuntime");
                case InstallerExitCodes.SecurityRejected: return LauncherStrings.Get("SignatureInvalid");
                case InstallerExitCodes.Failure: return LauncherStrings.Get("CannotContinue");
                // Windows has these in the user's language: access denied, disk full, canceled.
                case InstallerExitCodes.AccessDenied:
                case InstallerExitCodes.DiskFull:
                case InstallerExitCodes.Cancelled: return new Win32Exception(code).Message;
                default: return LauncherStrings.Format("SetupReturned", code);
            }
        }
    }
}
