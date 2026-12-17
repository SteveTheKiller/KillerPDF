using System.Globalization;

namespace KillerPDF.Screens
{
    /// <summary>What only the system the app runs on can do. What Avalonia offers itself, such as
    /// picking files, the keyboard and the status bar, is not here.</summary>
    internal class Host
    {
        /// <summary>Where the app keeps its settings and what it downloads. It stays between two runs.</summary>
        internal virtual string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerPDF");

        /// <summary>A folder whose files may disappear between two runs.</summary>
        internal virtual string CacheFolder => Path.GetTempPath();

        internal virtual string Version => "";

        /// <summary>The phone's own language and region, whatever the app is set to.</summary>
        internal virtual CultureInfo Region => CultureInfo.CurrentCulture;

        /// <summary>Who signed the app, and the SHA-256 of the certificate. The system has checked the
        /// signature before it installed the app. Null when there is none.</summary>
        internal virtual (string Publisher, string Thumbprint)? Signature => null;

        /// <summary>The file the app was installed from.</summary>
        internal virtual string? AppFile => null;

        /// <summary>The back camera, for scanning pages. Null where there is none.</summary>
        internal virtual ICamera? Camera => null;

        /// <summary>Makes a JPEG of blue, green, red and alpha bytes, width and height. Null where the system
        /// has no encoder; scanned pages then go into the PDF without loss, and larger.</summary>
        internal virtual Func<byte[], int, int, byte[]>? Jpeg => null;

        /// <summary>False where a swipe from the edge would stop going back if the navigation bar were hidden.
        /// Full screen then hides only the status bar, which the host does itself.</summary>
        internal virtual bool CanHideNavigation => true;

        /// <summary>Full screen was switched on or off, or has to be set again.</summary>
        internal virtual void FullScreenSet(bool on) { }

        /// <summary>What the camera takes of the screen while the system's bars are hidden. Only where the
        /// system goes on counting a hidden bar as covered, which Android did before 11. Otherwise null.</summary>
        internal virtual Avalonia.Thickness? FullScreenEdges(double scale) => null;

        /// <summary>The camera in the top edge of the screen, measured from the top left. Null where there is none.</summary>
        internal virtual Avalonia.Rect? CameraHole(double scale) => null;

        /// <summary>TrueType fonts the system has, the plainest first. Text written onto a page is drawn with
        /// the first that has every letter of it, and the font goes into the file with it.</summary>
        internal virtual IReadOnlyList<string> FontFiles => [];

        /// <summary>Asks the system for one of the certificates it keeps for signing, such as Android's
        /// KeyChain. The key stays with the system and signs through it. Null where there is no such store;
        /// the task gives null when nothing was chosen.</summary>
        internal virtual Func<Task<SigningKey?>>? KeyChain => null;

        /// <summary>Hands a PDF to the system's printing, which asks for the printer, pages and copies itself.
        /// The name is the job's name. Null where the system can't print.</summary>
        internal virtual Action<string, byte[]>? Print => null;

        /// <summary>Makes a reader for the words on scanned pages, with the language files in this folder and
        /// the languages joined by +, such as eng+deu. Null where the app has no Tesseract.</summary>
        internal virtual Func<string, string, IPageReader>? Reader => null;

        internal virtual void Log(Exception problem) => System.Diagnostics.Trace.WriteLine(problem);
    }
}
