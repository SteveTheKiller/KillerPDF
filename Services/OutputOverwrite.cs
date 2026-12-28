using System.IO;
using System.Windows;
using KillerPDF.Controls;

namespace KillerPDF.Services
{
    /// <summary>
    /// The final-command check for dialogs that write a new file (Sign, Protect): ask before an
    /// existing file is replaced, and refuse when the file changes between that answer and the write.
    /// </summary>
    internal static class OutputOverwrite
    {
        /// <summary>False when the user declined to replace an existing file.</summary>
        internal static bool Confirm(Window owner, string path, out FileRevision? approved)
        {
            approved = FileRevision.Capture(path);
            if (approved is null && !File.Exists(path)) return true;
            return KillerDialog.Show(owner,
                string.Format(Loc("Str_Dlg_OverwriteMsg"), Path.GetFileName(path)), Loc("Str_Dlg_AppTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, defaultResult: MessageBoxResult.No)
                == MessageBoxResult.Yes;
        }

        /// <summary>
        /// True when the destination is still what the user approved. When a file appeared or
        /// changed there meanwhile, the user is asked again about the file now in place.
        /// </summary>
        internal static bool StillAsApproved(Window owner, string path, ref FileRevision? approved) =>
            FileRevision.IsStill(approved, path) || Confirm(owner, path, out approved);

        /// <summary>
        /// Runs the work that writes <paramref name="path"/> and replaces only the file the user approved. One that
        /// changed while the work ran is asked about again, and with a yes the work runs once more. False when the
        /// answer was no, with the file untouched.
        /// </summary>
        internal static bool Publish(Window owner, string path, FileRevision? approved, Action write)
        {
            while (true)
            {
                try
                {
                    GuardedSave.Over(path, approved, () => { write(); return true; }, out _);
                    return true;
                }
                catch (FileChangedException)
                {
                    System.Windows.Input.Cursor? busy = System.Windows.Input.Mouse.OverrideCursor;
                    System.Windows.Input.Mouse.OverrideCursor = null;
                    if (!Confirm(owner, path, out approved)) return false;
                    System.Windows.Input.Mouse.OverrideCursor = busy;
                }
            }
        }

        private static string Loc(string key) => Application.Current.TryFindResource(key) as string ?? key;
    }
}
