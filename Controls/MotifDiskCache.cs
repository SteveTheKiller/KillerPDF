using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A disk cache for built motif pictures: exact pixel arrays saved as lossless PNGs under
    /// %LocalAppData%\&lt;app&gt;\Motif\&lt;version&gt;\&lt;key&gt;.&lt;layer&gt;.png. The app folder is the kit's
    /// <see cref="DialogChrome.AppName"/>; with no name set the cache stays off.
    ///
    /// The bytes are stored verbatim: a four-byte layer goes in as Bgra32 and a one-byte layer as Gray8, so a
    /// premultiplied picture is never converted and decodes back bit for bit. Every write goes to a unique temp file in
    /// the same folder and is then renamed, so a reader never sees half a file and two app instances writing the same
    /// key just race to an identical result. A file that is missing, will not decode, or has the wrong size is a miss,
    /// and the caller renders instead. The first write in a process clears other versions' layers.
    /// </summary>
    internal static class MotifDiskCache
    {
        private static string? _root;
        private static bool _rootSet;

        /// <summary>The folder that holds the version folders, or null when the cache is off. Tests point it at a temp
        /// folder (or null) before any motif paints.</summary>
        internal static string? Root
        {
            get
            {
                if (_rootSet) return _root;
                string app = DialogChrome.AppName;
                return string.IsNullOrWhiteSpace(app) ? null
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), app, "Motif");
            }
            set { _root = value; _rootSet = true; }
        }

        private static string? Folder(string version) => Root is { } root ? Path.Combine(root, version) : null;

        internal static bool Exists(string version, string key, string layer)
            => Folder(version) is { } folder && File.Exists(Path.Combine(folder, $"{key}.{layer}.png"));

        /// <summary>Reads one layer into a new array of width*height*bytesPerPixel, or null on any miss. A file that opens
        /// but is not that picture is deleted, because <see cref="Write"/> never replaces a file that is there and the
        /// layer would be rendered again on every run. A file that will not open is left alone.</summary>
        internal static byte[]? TryRead(string version, string key, string layer, int width, int height, int bytesPerPixel)
        {
            string? damaged = null;
            try
            {
                if (Folder(version) is not { } folder) return null;
                string path = Path.Combine(folder, $"{key}.{layer}.png");
                if (!File.Exists(path)) return null;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                damaged = path;   // until it proves to be the picture asked for
                var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];
                var expected = bytesPerPixel == 4 ? PixelFormats.Bgra32 : PixelFormats.Gray8;
                if (frame.PixelWidth != width || frame.PixelHeight != height || frame.Format != expected) return null;
                var pixels = new byte[width * height * bytesPerPixel];
                frame.CopyPixels(pixels, width * bytesPerPixel, 0);
                damaged = null;
                return pixels;
            }
            // A failed read or too little memory says nothing about the file itself.
            catch (Exception ex) when (ex is IOException or OutOfMemoryException) { damaged = null; return null; }
            catch (Exception) { return null; }
            finally
            {
                if (damaged is not null) try { File.Delete(damaged); } catch (Exception) { }
            }
        }

        /// <summary>Saves one layer; failures are ignored (the next run renders again).</summary>
        internal static void Write(string version, string key, string layer, byte[] pixels, int width, int height, int bytesPerPixel)
        {
            string? temp = null;
            try
            {
                if (Folder(version) is not { } folder) return;
                Directory.CreateDirectory(folder);
                PruneOtherVersions(version);
                string path = Path.Combine(folder, $"{key}.{layer}.png");
                temp = Path.Combine(folder, $"{key}.{layer}.{Guid.NewGuid():N}.tmp");
                var format = bytesPerPixel == 4 ? PixelFormats.Bgra32 : PixelFormats.Gray8;
                var source = BitmapSource.Create(width, height, 96, 96, format, null, pixels, width * bytesPerPixel);
                var encoder = new PngBitmapEncoder { Interlace = PngInterlaceOption.Off };
                encoder.Frames.Add(BitmapFrame.Create(source));
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    encoder.Save(file);
                    file.Flush(flushToDisk: true);
                }
                // Another instance may have landed the same key first: its file holds the same pixels, so keep it.
                try { File.Move(temp, path); temp = null; }
                catch (IOException) when (File.Exists(path)) { }
            }
            catch (Exception) { }
            finally
            {
                if (temp is not null) try { File.Delete(temp); } catch (Exception) { }
            }
        }

        private static string? _prunedFor;

        /// <summary>Once per version per process, empties other versions' folders of the cache's own files and removes them when
        /// nothing else is left. Nothing is pruned unless the root folder is named Motif, and only names the cache writes are
        /// deleted: <c>&lt;key&gt;.&lt;layer&gt;.png</c> and <c>&lt;key&gt;.&lt;layer&gt;.&lt;32 hex&gt;.tmp</c>. A root pointed at
        /// the wrong folder (a --build-motif-cache argument, say) loses nothing, and a folder holding anything else stays.</summary>
        private static void PruneOtherVersions(string version)
        {
            if (version == _prunedFor || Root is not { } root) return;
            _prunedFor = version;
            if (!string.Equals(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "Motif",
                    StringComparison.OrdinalIgnoreCase)) return;
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                if (string.Equals(Path.GetFileName(dir), version, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir))
                        if (IsCacheFile(Path.GetFileName(file))) File.Delete(file);
                    if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
                }
                catch (Exception) { }
            }
        }

        /// <summary>True for a name <see cref="Write"/> produces: a layer PNG or one of its temp files.</summary>
        private static bool IsCacheFile(string name)
        {
            if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                return name.Substring(0, name.Length - 4).IndexOf('.') > 0;
            if (!name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return false;
            string stem = name.Substring(0, name.Length - 4);
            int dot = stem.LastIndexOf('.');
            return dot > 0 && stem.Length - dot - 1 == 32 && stem.Substring(dot + 1).All(Uri.IsHexDigit)
                && stem.Substring(0, dot).IndexOf('.') > 0;
        }
    }
}
