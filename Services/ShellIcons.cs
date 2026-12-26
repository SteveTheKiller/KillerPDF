using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Services
{
    /// <summary>
    /// Shell icons for the file dialog, via SHGetFileInfo - a glyph font cannot distinguish a .pdf
    /// from a .zip, and these are the icons already familiar from Explorer.
    ///
    /// SHGFI_USEFILEATTRIBUTES is the important flag: it resolves the icon from the NAME and a
    /// synthetic attribute set, so nothing is read off disk and a path on a sleeping network share
    /// cannot stall the list. The trade-off is that per-file icons (an .exe's own icon, a .lnk's
    /// target, a custom folder icon) come back generic - correct for a file list, and worth it to
    /// keep scrolling responsive.
    ///
    /// Icons are cached by extension, so ten thousand .txt rows share one HICON conversion. Every
    /// HICON is destroyed after conversion: they are a limited USER handle and leaking them
    /// eventually takes the whole desktop down, not just this app.
    /// </summary>
    internal static class ShellIcons
    {
        private const uint SHGFI_ICON              = 0x000000100;
        private const uint SHGFI_SMALLICON         = 0x000000001;
        private const uint SHGFI_LARGEICON         = 0x000000000;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

        private const uint FILE_ATTRIBUTE_NORMAL    = 0x00000080;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int    iIcon;
            public uint   dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]  public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes,
                                                   ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[] small, uint count);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        // key: extension (lowercase) or the two folder sentinels, per size
        private static readonly Dictionary<string, ImageSource?> _small = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ImageSource?> _large = new(StringComparer.OrdinalIgnoreCase);

        private const string FolderKey = " dir";

        // The Killer icons come first (Icons/KillerIcons.cs) and stay out of the caches here, so the switch counts at once.

        /// <summary>16px icon for a list row. Null if the shell has nothing (caller falls back).</summary>
        internal static ImageSource? Small(string path, bool isFolder) => KillerIcons.For(path, isFolder, 16) ?? Get(path, isFolder, true);

        /// <summary>32px icon for the icon grid.</summary>
        internal static ImageSource? Large(string path, bool isFolder) => KillerIcons.For(path, isFolder, 32) ?? Get(path, isFolder, false);

        private static readonly object CacheGate = new();
        private const int ThumbnailLimit = 256;
        private static readonly Dictionary<string, (ImageSource? Image, LinkedListNode<string> Node)> _thumbs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<string> ThumbnailOrder = new();

        private static readonly HashSet<string> ThumbExts = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".gif", ".bmp", ".dib", ".webp", ".tif", ".tiff", ".ico", ".wdp" };

        /// <summary>True when the file is a raster image we can render a real thumbnail for.</summary>
        internal static bool CanThumbnail(string path) =>
            !string.IsNullOrEmpty(path) && ThumbExts.Contains(Path.GetExtension(path));

        /// <summary>True when opening a file with these attributes downloads it first: OneDrive and other synced
        /// folders list files that are not on this PC.</summary>
        internal static bool IsOnlineOnly(FileAttributes attributes)
        {
            const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000;
            return (attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;
        }

        /// <summary>Whether a thumbnail answer, image or none, is cached for this file as it is now.</summary>
        internal static bool HasThumbnailEntry(string path, int px)
        {
            var file = new FileInfo(path);
            if (!file.Exists) return false;
            string key = path + "|" + px + "|" + file.LastWriteTimeUtc.Ticks + "|" + file.Length;
            lock (CacheGate) return _thumbs.ContainsKey(key);
        }

        /// <summary>
        /// A real thumbnail of an image file, or null when it is not an image / cannot be decoded.
        /// Picking an image from a list of generic type icons is guesswork, which is what this
        /// removes.
        ///
        /// <paramref name="px"/> caps the longer side, and a photo comes back turned the way it was
        /// taken: WPF ignores the tag a camera writes for that.
        ///
        /// Decoding at that size is what makes it affordable: WPF never loads a 40-megapixel
        /// photo into memory to draw it 32px wide. OnLoad caching closes
        /// the file handle immediately - without it the picker keeps every previewed file locked,
        /// and the user cannot rename or delete what they just looked at. Frozen and cached by
        /// path so scrolling a folder decodes each file once.
        /// </summary>
        internal static ImageSource? Thumbnail(string path, int px)
        {
            ImageSource? img = null;
            try
            {
                if (!CanThumbnail(path)) return null;
                var file = new FileInfo(path);
                if (!file.Exists) return null;
                // Not remembered as having none: a download changes neither the time nor the size in the key.
                if (IsOnlineOnly(file.Attributes)) return null;
                string key = path + "|" + px + "|" + file.LastWriteTimeUtc.Ticks + "|" + file.Length;
                lock (CacheGate)
                {
                    if (_thumbs.TryGetValue(key, out var hit))
                    {
                        ThumbnailOrder.Remove(hit.Node);
                        ThumbnailOrder.AddLast(hit.Node);
                        return hit.Image;
                    }
                }
                // A picture that will not decode is remembered as having none, under the same key,
                // so a corrupt file or a missing codec is tried once, not on every redraw.
                try { img = Read(path, px); }
                catch { img = null; }
                lock (CacheGate)
                {
                    if (_thumbs.ContainsKey(key)) return _thumbs[key].Image;
                    _thumbs[key] = (img, ThumbnailOrder.AddLast(key));
                    while (_thumbs.Count > ThumbnailLimit && ThumbnailOrder.First is { } first)
                    {
                        _thumbs.Remove(first.Value);
                        ThumbnailOrder.RemoveFirst();
                    }
                }
            }
            catch { img = null; }   // unreadable, corrupt, or not really an image - fall back to the type icon
            return img;
        }

        /// <summary>A picture for a preview pane, read as <see cref="Thumbnail"/> reads one but not kept: at a
        /// pane's size a folder of them would fill the memory. Null when there is nothing to show.</summary>
        internal static ImageSource? Preview(string path, int px)
        {
            try
            {
                var file = new FileInfo(path);
                return CanThumbnail(path) && file.Exists && !IsOnlineOnly(file.Attributes) ? Read(path, px) : null;
            }
            catch { return null; }
        }

        // Read through a stream this code closes: when a decode FAILS, a UriSource load keeps its own handle
        // until a garbage collection, so the broken file stays locked and cannot be renamed or deleted.
        private static ImageSource Read(string path, int px)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // The header alone, for the stored size and the way up; the pixels are read once, below.
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            int width = frame.PixelWidth, height = frame.PixelHeight, turn = TurnOf(frame);
            stream.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = stream;
            // A picture already smaller than this keeps its size: made larger, it is only soft.
            if (Math.Max(width, height) > px)
            {
                if (width >= height) bmp.DecodePixelWidth = px;
                else bmp.DecodePixelHeight = px;
            }
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            // Not IgnoreImageCache: it looks the picture up by its address, and with a stream, which
            // has none, every decode throws. WPF keeps no copy of a picture read from a stream anyway.
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.EndInit();
            bmp.Freeze();
            if (turn == 0) return bmp;
            var upright = new TransformedBitmap(bmp, new RotateTransform(turn));
            upright.Freeze();
            return upright;
        }

        /// <summary>The clockwise turn a photo's EXIF orientation asks for, in degrees. The mirrored
        /// orientations answer 0: a flipped photo reads better than a sideways one.</summary>
        private static int TurnOf(BitmapFrame frame)
        {
            // A PNG answers the question by throwing.
            try
            {
                return frame.Metadata is BitmapMetadata tags && tags.GetQuery("/app1/ifd/{ushort=274}") is ushort way
                    ? way switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 }
                    : 0;
            }
            catch { return 0; }
        }

        // key: full path - the places rail is a dozen entries, so per-path caching is cheap
        private static readonly Dictionary<string, ImageSource?> _places = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 16px icon for a REAL path - the places rail. Deliberately NOT SHGFI_USEFILEATTRIBUTES:
        /// the rail wants a drive's true icon (USB, network, optical) and a special folder's own,
        /// which only a real-path query returns. That touches the disk, so it stays off the
        /// per-row paths above and is cached by path.
        /// </summary>
        internal static ImageSource? Place(string path)
        {
            var onedrive = OneDriveFolders.ExplorerIcon(path);
            // Without a cloud folder of its own a set leaves OneDrive to Explorer's, because the plain folder's would hide what it is.
            if ((onedrive == null ? KillerIcons.For(path, true, 16) : KillerIcons.Named(IconNames.Cloud, 16)) is { } killer) return killer;
            lock (CacheGate) if (_places.TryGetValue(path, out var hit)) return hit;

            ImageSource? img = null;
            // A OneDrive root takes the icon Explorer's navigation pane uses, which a path query does not return.
            IntPtr handle = IntPtr.Zero;
            if (onedrive is { } cloud)
            {
                var small = new IntPtr[1];
                if (ExtractIconEx(cloud.File, cloud.Index, null, small, 1) > 0) handle = small[0];
            }
            if (handle == IntPtr.Zero)
            {
                var info = new SHFILEINFO();
                if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info),
                                  SHGFI_ICON | SHGFI_SMALLICON) != IntPtr.Zero)
                    handle = info.hIcon;
            }
            if (handle != IntPtr.Zero)
            {
                try
                {
                    img = Imaging.CreateBitmapSourceFromHIcon(
                        handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze();
                }
                catch { img = null; }
                finally { DestroyIcon(handle); }
            }

            lock (CacheGate) _places[path] = img;
            return img;
        }

        private static ImageSource? Get(string path, bool isFolder, bool small)
        {
            string key = isFolder ? FolderKey : ExtOf(path);
            var cache = small ? _small : _large;
            lock (CacheGate) if (cache.TryGetValue(key, out var hit)) return hit;

            var img = Load(isFolder ? "dir" : "x" + key, isFolder, small);
            if (img != null) img.Freeze();          // shared across threads and rows
            lock (CacheGate) cache[key] = img;
            return img;
        }

        /// <summary>
        /// Extension including the dot, lowercased. Extensionless files all share one key - the
        /// shell gives them the same generic icon anyway.
        /// </summary>
        private static string ExtOf(string path)
        {
            var ext = Path.GetExtension(path);
            return string.IsNullOrEmpty(ext) ? " noext" : ext.ToLowerInvariant();
        }

        private static BitmapSource? Load(string fakeName, bool isFolder, bool small)
        {
            var info = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_USEFILEATTRIBUTES | (small ? SHGFI_SMALLICON : SHGFI_LARGEICON);
            uint attrs = isFolder ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;

            IntPtr res = SHGetFileInfo(fakeName, attrs, ref info, (uint)Marshal.SizeOf(info), flags);
            if (res == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;

            try
            {
                return Imaging.CreateBitmapSourceFromHIcon(
                    info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            catch { return null; }
            finally { DestroyIcon(info.hIcon); }
        }
    }
}
