using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KillerPDF.Services
{
    /// <summary>
    /// Which Killer icon a file, a folder or a drive has, by its name alone, so a row never touches the disk for it. The names
    /// are the pictures in Resources\icons, and the same in the pixel pack for 98SE (PixelArt.cs). A set needn't have all of
    /// them: what it lacks shows a plainer picture or the system's icon, and the picture counts as soon as it is there.
    /// </summary>
    internal static class IconNames
    {
        internal const string Folder = "folder_icon", Cloud = "cloud_folder_icon", Text = "text_document_icon";
        internal const string Drive = "drive_icon", UsbDrive = "usb_drive_icon", NetworkDrive = "network_drive_icon", OpticalDrive = "optical_drive_icon";

        /// <summary>What stands in for a picture that a set doesn't have, or null when only the system's icon will do.</summary>
        internal static string? Plainer(string name) => name switch
        {
            UsbDrive or NetworkDrive or OpticalDrive => Drive,
            "log_document_icon" => Text,
            _ => null,
        };

        private static readonly (string Kind, string Types)[] Kinds =
        [
            ("text", ".txt .text .err .out .trace .nfo .diz"),
            ("log", ".log"),
            ("markdown", ".md .markdown"),
            ("markup", ".xml .xaml"),
            ("data", ".json"),
            ("settings", ".ini .conf .cfg .inf .properties .env .yml .yaml .reg"),
            ("table", ".csv .tsv"),
            ("script", ".ps1 .psm1 .psd1 .bat .cmd"),
            ("html", ".htm .html"),
            ("pdf", ".pdf"),
            ("book", ".epub"),
            ("scan", ".djvu .djv"),
            ("note", ".knote"),
            ("database", ".kndb"),
            ("calendar", ".kcal .ics"),
            ("kbench", ".kbench"),
            ("kshot", ".kshot"),
            ("ksloc", ".ksloc"),
            ("form_data", ".fdf .xfdf"),
            ("office", ".doc .docx .odt"),
            ("rich_text", ".rtf"),
            ("picture", ".png .jpg .jpeg .gif .bmp .tif .tiff .webp .heic .svg"),
            ("sound", ".mp3 .wav .flac .ogg .opus .m4a .aac .wma .aif .aiff .mid .midi"),
            ("video", ".mp4 .m4v .mkv .webm .mov .avi .wmv .mpg .mpeg"),
            ("archive", ".zip .7z .rar .tar .gz .tgz .bz2 .xz .cab"),
            ("program", ".exe"),
            ("mail", ".eml"),
            ("certificate", ".cer .crt"),
            ("certificate_key", ".pfx .p12"),
            ("color_profile", ".icc .icm"),
            ("event_log", ".evtx"),
        ];

        private static readonly Dictionary<string, string> ByType = Kinds
            .SelectMany(kind => kind.Types.Split(' ').Select(type => (Type: type, Icon: kind.Kind + "_document_icon")))
            .ToDictionary(one => one.Type, one => one.Icon, StringComparer.OrdinalIgnoreCase);

        /// <summary>The pictures of files, one for each kind.</summary>
        internal static IEnumerable<string> Files => Kinds.Select(kind => kind.Kind + "_document_icon");

        /// <summary>Limits the pictures of files to the types this says yes to, such as only those that a Killer app opens. Without
        /// it every type there is a picture for has it, whatever program opens it.</summary>
        internal static Func<string, bool>? Only { get; set; }

        /// <summary>The picture of a file, or null for a type without one, which keeps the system's.</summary>
        internal static string? OfFile(string path)
        {
            // By hand, because on .NET Framework Path.GetExtension throws for a name with a character Windows doesn't allow.
            int dot = path.LastIndexOf('.');
            if (dot < 0 || path.IndexOfAny(['\\', '/'], dot) >= 0) return null;
            string type = path.Substring(dot);
            return ByType.TryGetValue(type, out string? icon) && Only?.Invoke(type) != false ? icon : null;
        }

        private static readonly Lazy<Dictionary<string, string?>> Special = new(FindSpecial);

#if NET48 || WINDOWS
        /// <summary>The picture of a folder: its own for the ones the system has a name for, a drive's, or the plain one. Null for
        /// one that the system draws in its own way and that has no picture here.</summary>
        internal static string? OfFolder(string path)
        {
            string plain = path.TrimEnd('\\', '/');
            // Windows answers the kind of a drive without asking the drive. DriveInfo throws for anything but a letter.
            if (plain.Length == 2 && plain[1] == ':' && char.ToUpperInvariant(plain[0]) is >= 'A' and <= 'Z')
                return new DriveInfo(plain).DriveType switch { DriveType.Removable => UsbDrive, DriveType.Network => NetworkDrive, DriveType.CDRom => OpticalDrive, _ => Drive };
            return Special.Value.TryGetValue(plain, out string? icon) ? icon : Folder;
        }

        private static Dictionary<string, string?> FindSpecial()
        {
            var found = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            void Add(string path, string icon) { if (path.Length > 0) found[path.TrimEnd('\\', '/')] = icon; }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Add(home, "home_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "desktop_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "documents_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "pictures_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "music_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "videos_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.Favorites), "favorites_folder_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "program_files_icon");
            Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "windows_folder_icon");
            // Downloads has no name of its own there.
            if (home.Length > 0) Add(Path.Combine(home, "Downloads"), "downloads_folder_icon");
            return found;
        }
#else
        /// <summary>The picture of a folder: its own for the ones the desktop has a name for, or the plain one. Null for one that
        /// the desktop draws in its own way and that has no picture here. A disk is a folder like any other by its path, except
        /// for the root, so whoever knows better asks for <see cref="Drive"/> or <see cref="UsbDrive"/>.</summary>
        internal static string? OfFolder(string path)
            => path == "/" ? Drive : Special.Value.TryGetValue(path.TrimEnd('/'), out string? icon) ? icon : Folder;

        private static Dictionary<string, string?> FindSpecial()
            => ShellIcons.Specials.ToDictionary(folder => folder.Key, folder => folder.Value switch
            {
                "user-home" => "home_folder_icon",
                "user-desktop" => "desktop_folder_icon",
                "folder-documents" => "documents_folder_icon",
                "folder-download" => "downloads_folder_icon",
                "folder-music" => "music_folder_icon",
                "folder-pictures" => "pictures_folder_icon",
                "folder-videos" => "videos_folder_icon",
                "folder-templates" => "templates_folder_icon",
                "folder-publicshare" => "public_folder_icon",
                _ => null,
            }, StringComparer.Ordinal);
#endif
    }
}
