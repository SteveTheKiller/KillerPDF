using System;

namespace KillerLauncher
{
    /// <summary>Which entries an installed folder may hold beyond its payload manifest.</summary>
    internal static class InstallFolderPolicy
    {
        private static readonly string[] ProbePrefixes = { ".upd_write_", ".kp_write_" };
        private const string ProbeSuffix = ".tmp";
        private const int GuidDigits = 32;

        /// <summary>
        /// True for the write test the running app makes in its own folder just before it starts the
        /// update installer: a top-level ".upd_write_" or ".kp_write_" file named by a 32-digit Guid.
        /// The app opens it delete-on-close, but a virus scanner that has the new file open keeps it
        /// listed for a while, so the installer that reads the folder next can still see it.
        /// </summary>
        internal static bool IsUpdateWriteProbe(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath) || relativePath.IndexOfAny(new[] { '/', '\\' }) >= 0) return false;
            foreach (string prefix in ProbePrefixes)
            {
                if (relativePath.Length != prefix.Length + GuidDigits + ProbeSuffix.Length) continue;
                if (!relativePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (!relativePath.EndsWith(ProbeSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                for (int i = prefix.Length; i < prefix.Length + GuidDigits; i++)
                    if (!Uri.IsHexDigit(relativePath[i])) return false;
                return true;
            }
            return false;
        }
    }
}
