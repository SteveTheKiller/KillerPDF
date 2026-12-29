using System.IO;
using System.Text;
using KillerPdf.Engine.Fonts;

namespace KillerPDF.Services
{
    // ============================================================
    // Font resolution for the SAVE path (#168).
    //
    // The editor is a WPF TextBox, which falls back per character across the
    // whole system font set, so anything typed LOOKS right. The engine save path
    // embeds exactly one selected face and emits .notdef (a box)
    // for every codepoint that face lacks - so CJK, Indic and other non-Latin
    // text was displayed correctly and then saved as boxes.
    //
    // The stock resolver enumerates "*.ttf" ONLY, and on Windows nearly every
    // CJK family ships as a TrueType Collection (.ttc): Yu Gothic, MS Gothic,
    // Meiryo, BIZ UD, Microsoft YaHei, JhengHei, SimSun, MingLiU. They appear
    // in our font picker (that is populated from WPF, which reads .ttc fine),
    // so a user could pick one, see it render, and still get boxes on save.
    //
    // Collection faces are extracted into standalone sfnt bytes before embedding.
    //
    // NOTE ON FILE SIZE: embedded fonts are SUBSET (PdfTrueTypeFont /PdfCIDFont
    // call CreateFontSubSet), so a few Japanese characters cost tens of KB in
    // the output, not megabytes. A font with PostScript outlines (CFF) goes in
    // whole, so typed text, stamps and Office files are never set in one: the
    // catalog keeps those faces in a list of their own, for books.
    // ============================================================
    internal static partial class InstalledFontCatalog
    {
        // faceKey -> the physical face. Keys only need to be unique inside this catalog.
        private static readonly Dictionary<string, FaceFile> Faces = new(StringComparer.OrdinalIgnoreCase);
        // family (lower) -> style -> faceKey
        private static readonly Dictionary<string, Dictionary<FaceStyle, string>> Families = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Lock Gate = new();
        private static bool _indexed;
        // Faces in registration order, so the persisted index replays the same first-wins choices.
        private static readonly List<(string Family, FaceStyle Style, string Path, int FaceIndex)> Order = [];
        // The faces with PostScript outlines, which only books are set in. Noto Sans CJK is one, on many Linux computers the
        // only font with Chinese.
        private static readonly List<(string Family, FaceStyle Style, string Path, int FaceIndex)> PostScript = [];
        private const string IndexFormat = "killerpdf-font-index-4";

        private readonly record struct FaceFile(string Path, int FaceIndex);
        private enum FaceStyle { Regular, Bold, Italic, BoldItalic }

        // ── Index ─────────────────────────────────────────────────────────────────────────────

        /// <summary>Builds or loads the catalog ahead of the first lookup so no render waits on it.</summary>
        internal static void Warm() => EnsureIndexed();

        /// <summary>Every family on this computer, for text in a script none of the usual ones covers. Asking them all reads
        /// every font file, so this comes last.</summary>
        internal static IEnumerable<string> Everything { get { EnsureIndexed(); return Families.Keys.Order(StringComparer.OrdinalIgnoreCase); } }

        /// <summary>The families with PostScript outlines, whose letters are only drawn as shapes, and books are set in.</summary>
        internal static IEnumerable<string> PostScriptFamilies
        {
            get { EnsureIndexed(); return PostScript.Select(face => face.Family).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase); }
        }

        private static void EnsureIndexed()
        {
            lock (Gate)
            {
                if (_indexed) return;
                _indexed = true;   // set first: a failed scan must not retry on every glyph
                List<string> dirs = FontDirectories();
                string signature = Signature(dirs);
                if (TryLoadIndex(signature)) return;
                foreach (var dir in dirs)
                {
                    // .ttf first, then .ttc, then .otf - AddFace keeps the first face registered
                    // for a (family, style), so this order is the preference order. A .ttc or an
                    // .otf can hold either kind of outlines.
                    foreach (var pattern in new[] { "*.ttf", "*.ttc", "*.otf" })
                    {
                        string[] files;
                        try { files = Directory.GetFiles(dir, pattern, SearchOption.AllDirectories); }
                        catch { continue; }
                        foreach (var file in files) IndexFile(file);
                    }
                }
                SaveIndex(signature);
            }
        }

        // ── Persisted index ───────────────────────────────────────────────────────────────────
        // Scanning every installed font with the description reader costs hundreds of milliseconds
        // and used to land on the render thread of the first page that needed a non-standard
        // face. The catalog is saved next to the settings, keyed by a fingerprint of the font
        // folders; any added, removed or changed font file changes the fingerprint and triggers a
        // fresh scan.

        private static string IndexPath => Path.Combine(AppDataPaths.UserRoot, "font-index.txt");

        private static string Signature(List<string> dirs)
        {
            var sb = new StringBuilder(IndexFormat);
            foreach (string dir in dirs)
            {
                long count = 0, bytes = 0, newest = 0;
                try
                {
                    foreach (var info in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
                    {
                        count++;
                        bytes += info.Length;
                        long ticks = info.LastWriteTimeUtc.Ticks;
                        if (ticks > newest) newest = ticks;
                    }
                }
                catch { count = -1; }
                sb.Append('|').Append(dir).Append(':').Append(count).Append(':').Append(bytes).Append(':').Append(newest);
            }
            return sb.ToString();
        }

        private static bool TryLoadIndex(string signature)
        {
            try
            {
                string path = IndexPath;
                if (!File.Exists(path)) return false;
                string[] lines = File.ReadAllLines(path);
                if (lines.Length == 0 || lines[0] != signature) return false;
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] parts = lines[i].Split('\t');
                    if (parts.Length != 5 || !Enum.TryParse(parts[1], out FaceStyle style)
                        || !int.TryParse(parts[2], out int faceIndex) || !File.Exists(parts[3]) || !bool.TryParse(parts[4], out bool postScript))
                        throw new InvalidDataException("Stale font index.");
                    AddFace(parts[0], style, parts[3], faceIndex, postScript);
                }
                return true;
            }
            catch
            {
                Faces.Clear();
                Families.Clear();
                Order.Clear();
                PostScript.Clear();
                return false;
            }
        }

        private static void SaveIndex(string signature)
        {
            try
            {
                if (Order.Concat(PostScript).Any(face => face.Family.Contains('\t') || face.Family.Contains('\n') || face.Family.Contains('\r')))
                    return;
                Directory.CreateDirectory(Path.GetDirectoryName(IndexPath)!);
                var lines = new List<string>(Order.Count + PostScript.Count + 1) { signature };
                foreach (var faces in new[] { Order, PostScript })
                    foreach (var (family, style, path, faceIndex) in faces)
                        lines.Add(family + "\t" + style + "\t" + faceIndex + "\t" + path + "\t" + (faces == PostScript));
                File.WriteAllLines(IndexPath, lines);
            }
            catch { /* best effort: the next launch simply scans again */ }
        }

        private static List<string> FontDirectories()
        {
            var dirs = new List<string>();
            void Add(string p) { try { if (Directory.Exists(p)) dirs.Add(p); } catch { } }
            Add(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\Fonts"));
            // Per-user installs (fonts installed without admin rights) live here.
            Add(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Microsoft\Windows\Fonts"));
            if (OperatingSystem.IsAndroid()) Add("/system/fonts");
            return dirs;
        }

        private static void IndexFile(string path)
        {
            try
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                foreach (var face in InstalledFontMetadata.Read(input)) AddFace(face, path);
            }
            catch { /* unreadable or exotic font file - skip it, never fail the scan */ }
        }

        private static void AddFace(InstalledFontFace face, string path)
        {
            string family = face.Family;
            if (string.IsNullOrWhiteSpace(family)) return;

            var style = (face.Bold, face.Italic) switch
            {
                (true, true) => FaceStyle.BoldItalic,
                (true, false) => FaceStyle.Bold,
                (false, true) => FaceStyle.Italic,
                _ => FaceStyle.Regular,
            };

            AddFace(family, style, path, face.FaceIndex, face.PostScript);
        }

        private static void AddFace(string family, FaceStyle style, string path, int faceIndex, bool postScript)
        {
            if (postScript) { PostScript.Add((family, style, path, faceIndex)); return; }
            string faceKey = family + "#" + style + "#" + faceIndex + "#" + Path.GetFileName(path);
            if (!Faces.ContainsKey(faceKey)) Faces[faceKey] = new FaceFile(path, faceIndex);

            if (!Families.TryGetValue(family, out var byStyle))
                Families[family] = byStyle = [];
            if (!byStyle.ContainsKey(style))
            {
                byStyle[style] = faceKey;   // first wins = pattern order
            }
            Order.Add((family, style, path, faceIndex));
        }

        /// <summary>The regular face of a family as standalone font bytes, or null when the family
        /// is not installed. Used by FontCoverage to read the 'cmap' - the collection split has
        /// already happened here, so callers never have to know a face came out of a .ttc.</summary>
        internal static byte[]? RegularFaceBytes(string family)
            => FaceBytes(family, false, false);

        /// <summary>Returns the closest installed face for a family as standalone font bytes.</summary>
        internal static byte[]? FaceBytes(string family, bool bold, bool italic) => FaceBytes(family, bold, italic, out _, out _);

        /// <summary>A face as standalone font bytes, and the file it is in when it is an installed one.</summary>
        internal readonly record struct FaceSource(byte[] Bytes, string? Path, int Index);

        /// <summary>The closest installed face for a family, with where it came from.</summary>
        internal static FaceSource? FindFace(string family, bool bold, bool italic) =>
            FaceBytes(family, bold, italic, out string? path, out int index) is byte[] bytes ? new FaceSource(bytes, path, index) : null;

        private static byte[]? FaceBytes(string family, bool bold, bool italic, out string? path, out int index)
        {
            (path, index) = (null, 0);
            EnsureIndexed();
            if (string.IsNullOrWhiteSpace(family)) return null;
            if (!Families.TryGetValue(family, out var byStyle)) return null;
            var wanted = (bold, italic) switch
            {
                (true, true) => FaceStyle.BoldItalic,
                (true, false) => FaceStyle.Bold,
                (false, true) => FaceStyle.Italic,
                _ => FaceStyle.Regular,
            };
            if (!byStyle.TryGetValue(wanted, out var key)
                && !byStyle.TryGetValue(FaceStyle.Regular, out key))
            {
                key = byStyle.Values.FirstOrDefault();
                if (key is null) return null;
            }
            if (!Faces.TryGetValue(key, out var face)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(face.Path);
                (path, index) = (face.Path, face.FaceIndex);
                return TrueTypeCollection.FaceCount(bytes) > 0 ? TrueTypeCollection.Face(bytes, face.FaceIndex) : bytes;
            }
            catch { return null; }
        }
    }
}
