// The fonts text can be set in. The PDF engine carries the Liberation faces, so a document's text always has a real font
// here, whatever the distribution installed, and the page on screen and the saved file take it from the same bytes.
using System.IO;
using Avalonia.Media.Fonts;

namespace KillerPDF.Services
{
    internal static partial class InstalledFontCatalog
    {
        internal const string Sans = "Liberation Sans", Serif = "Liberation Serif", Mono = "Liberation Mono";
        internal static readonly string[] BuiltIn = [Sans, Serif, Mono];

        // Faces documents ask for by their Windows name, and what is drawn instead when they are not installed. Carlito and
        // Caladea keep the widths of the two they replace.
        private static readonly Dictionary<string, string[]> StandIns = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Segoe UI"] = [Sans], ["Arial"] = [Sans], ["Helvetica"] = [Sans], ["Tahoma"] = [Sans], ["Verdana"] = [Sans], ["Trebuchet MS"] = [Sans], ["Microsoft Sans Serif"] = [Sans],
            ["Calibri"] = ["Carlito", Sans], ["Cambria"] = ["Caladea", Serif],
            ["Times New Roman"] = [Serif], ["Times"] = [Serif], ["Georgia"] = [Serif], ["Garamond"] = [Serif], ["Book Antiqua"] = [Serif], ["Palatino Linotype"] = [Serif],
            ["Courier New"] = [Mono], ["Courier"] = [Mono], ["Consolas"] = [Mono], ["Lucida Console"] = [Mono],
        };

        /// <summary>The family text asked to be in this one is really drawn in, on screen and in a saved file.</summary>
        internal static string ShownAs(string? family)
        {
            EnsureIndexed();
            if (string.IsNullOrWhiteSpace(family)) return Sans;
            if (Families.ContainsKey(family) || BuiltIn.Contains(family, StringComparer.OrdinalIgnoreCase)) return family;
            return StandIns.TryGetValue(family, out string[]? names) ? names.First(name => Families.ContainsKey(name) || BuiltIn.Contains(name)) : Sans;
        }

        /// <summary>The face for a family that is not installed, or null when it is not one with a stand-in.</summary>
        private static byte[]? StandIn(string family, bool bold, bool italic)
        {
            if (BuiltIn.FirstOrDefault(name => name.Equals(family, StringComparison.OrdinalIgnoreCase)) is { } own)
            {
                using var face = OpenBuiltIn(own, bold, italic);
                var bytes = new byte[face.Length];
                face.ReadExactly(bytes);
                return bytes;
            }
            return StandIns.ContainsKey(family) ? FaceBytes(ShownAs(family), bold, italic) : null;
        }

        internal static Stream OpenBuiltIn(string family, bool bold, bool italic) =>
            typeof(KillerPdf.Engine.Fonts.TrueTypeFont).Assembly.GetManifestResourceStream("KillerPdf.Engine.Fonts." + family.Replace(" ", "") + (bold, italic) switch
            { (true, true) => "-BoldItalic.ttf", (true, false) => "-Bold.ttf", (false, true) => "-Italic.ttf", _ => "-Regular.ttf" })!;

        /// <summary>Every family on this computer, for text in a script none of the usual ones covers.</summary>
        internal static IEnumerable<string> Everything { get { EnsureIndexed(); return Families.Keys.Order(StringComparer.OrdinalIgnoreCase); } }

        private static void AddFontFolders(Action<string> add)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".local/share");
            // The last two are the computer's own fonts as a Flatpak sees them.
            string[] usual = [Path.Combine(data, "fonts"), Path.Combine(home, ".fonts"), "/usr/local/share/fonts", "/usr/share/fonts", "/run/host/user-fonts", "/run/host/fonts"];
            foreach (string folder in usual) add(folder);
            // A folder added in fontconfig's own settings, such as a <dir> in ~/.config/fontconfig/fonts.conf, as Windows
            // finds a font installed anywhere. The usual folders are scanned whole already.
            foreach (string folder in FontFolders.FromFcList(FcList()))
                if (!usual.Any(scanned => folder == scanned || folder.StartsWith(scanned + "/", StringComparison.Ordinal))) add(folder);
        }

        private static string FcList()
        {
            var start = new System.Diagnostics.ProcessStartInfo("fc-list") { RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { "--format", "%{file}\n" } };
            try
            {
                using var fc = System.Diagnostics.Process.Start(start);
                if (fc is null) return "";
                var listed = fc.StandardOutput.ReadToEndAsync();
                if (!fc.WaitForExit(5000)) { try { fc.Kill(); } catch (InvalidOperationException) { } return ""; }
                return listed.Result;
            }
            catch (System.ComponentModel.Win32Exception) { return ""; }   // no fontconfig tools: the usual folders only
        }
    }
}
namespace KillerPDF
{
    /// <summary>The engine's faces as Avalonia sees them. Each family is read when text first asks for it.</summary>
    internal sealed class BuiltInFonts : FontCollectionBase
    {
        private readonly HashSet<string> _read = [];
        public override Uri Key { get; } = new("fonts:Liberation");
        internal static FontFamily Family(string name) => new("fonts:Liberation#" + name);
        public override bool TryGetGlyphTypeface(string family, FontStyle style, FontWeight weight, FontStretch stretch, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GlyphTypeface? face)
        {
            lock (_read)
                if (Services.InstalledFontCatalog.BuiltIn.Contains(family) && _read.Add(family))
                    foreach (var (bold, italic) in new[] { (false, false), (true, false), (false, true), (true, true) })
                        TryAddGlyphTypeface(Services.InstalledFontCatalog.OpenBuiltIn(family, bold, italic), out _);
            return base.TryGetGlyphTypeface(family, style, weight, stretch, out face);
        }
    }
}
