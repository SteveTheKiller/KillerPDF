using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KillerPDF.Screens
{
    /// <summary>The app's texts in one language: the Windows app's own, then those only a phone needs.
    /// What a language leaves out is in English.</summary>
    internal sealed class Words
    {
        /// <summary>The name a language is saved under (the Windows app's Locale), and its file.</summary>
        internal static readonly (string Name, string File)[] Languages =
        [
            ("EnUS", "en-US"), ("Ar", "ar"), ("Bn", "bn"), ("CsCZ", "cs-CZ"), ("De", "de-DE"), ("Es", "es"), ("FaIR", "fa-IR"), ("Fr", "fr-FR"),
            ("HeIL", "he-IL"), ("HiIN", "hi-IN"), ("HuHU", "hu-HU"), ("IdID", "id-ID"), ("ItIT", "it-IT"), ("JaJP", "ja-JP"), ("KkKZ", "kk-KZ"),
            ("KoKR", "ko-KR"), ("NbNO", "nb-NO"), ("PlPL", "pl-PL"), ("PtBR", "pt-BR"), ("RuRU", "ru-RU"), ("SlSI", "sl-SI"), ("SvSE", "sv-SE"),
            ("TrTR", "tr-TR"), ("UkUA", "uk-UA"), ("UrPK", "ur-PK"), ("ViVN", "vi-VN"), ("ZhCN", "zh-CN"), ("ZhTW", "zh-TW"),
        ];

        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
        private readonly Dictionary<string, string> _texts = [];
        private readonly List<string> _missing = [];

        internal Words(string language)
        {
            var (name, file) = Languages.FirstOrDefault(l => l.Name == language, Languages[0]);
            (Language, Tag) = (name, file);
            foreach (string one in file == "en-US" ? [file] : new[] { "en-US", file })
            {
                Read("Strings/" + one + ".xaml");
                Read("PhoneStrings/" + one + ".xaml");
            }
        }

        internal string Language { get; }

        /// <summary>The language as the system knows it, such as de-DE.</summary>
        internal string Tag { get; }

        internal bool IsRightToLeft => Tag is "ar" or "he-IL" or "fa-IR" or "ur-PK";

        internal string this[string key]
        {
            get
            {
                if (Find("Str_" + key) is { } text) return text;
                if (!_missing.Contains(key)) _missing.Add(key);
                return key;
            }
        }

        /// <summary>A text by its whole name, which is how the engine asks for one (UiText).</summary>
        internal string? Find(string name) => _texts.GetValueOrDefault(name);

        /// <summary>What was asked for and no file has.</summary>
        internal IReadOnlyList<string> Missing => _missing;

        internal string Of(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, this[key], values);

        /// <summary>The same for a text with a number in it, in the form the language has for <paramref name="count"/>: "1 page", "2 pages".</summary>
        internal string Counted(string key, long count, params object[] values)
        {
            string form = key + Services.Counted.FormFor(Tag, count);
            return Of(Find("Str_" + form) != null ? form : key, values);
        }

        /// <summary>How many search matches there are and on how many pages: "1 match on 1 page", "3 matches on 2 pages".</summary>
        internal string Matches(long matches, long pages)
        {
            string form = "Search_Summary" + Services.Counted.SummaryForm(Tag, matches, pages);
            return Of(Find("Str_" + form) != null ? form : "Search_Summary", matches, pages);
        }

        /// <summary>A tool's name without the desktop's shortcut and whatever explains the mouse after it:
        /// "Duplicate (Ctrl+D)" is "Duplicate".</summary>
        internal string Name(string key) => Regex.Replace(this[key], @"\s*[(（].*$", "", RegexOptions.Singleline);

        /// <summary>A name that the desktop follows with how to use it: "Box: drag a rectangle" is "Box", and
        /// "More colors..." is "More colors".</summary>
        internal string Short(string key) => Regex.Replace(Name(key), @"\s*[:：].*$", "", RegexOptions.Singleline).TrimEnd('.', '…');

        /// <summary>What a language calls itself.</summary>
        internal static string NameOf(string file)
        {
            string name = CultureInfo.GetCultureInfo(file).NativeName;
            return name.Length == 0 ? file : char.ToUpper(name[0], CultureInfo.GetCultureInfo(file)) + name[1..];
        }

        /// <summary>The language to start in: the phone's own, or English.</summary>
        internal static string For(CultureInfo culture)
        {
            string two = culture.TwoLetterISOLanguageName;
            if (two == "zh")
                return culture.Name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
                    || culture.Name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase) ? "ZhTW" : "ZhCN";
            two = two switch { "iw" => "he", "in" => "id", "no" or "nn" => "nb", _ => two };   // older codes some systems still report
            return Languages.FirstOrDefault(l => l.File.Split('-')[0] == two, Languages[0]).Name;
        }

        private void Read(string file)
        {
            using var stream = typeof(Words).Assembly.GetManifestResourceStream(file);
            if (stream == null) return;
            // A break written as &#10; is meant, as WPF keeps it; a break in the file itself is only wrapping.
            // Parsing would make the two alike, so the meant ones are marked first.
            string text = new StreamReader(stream).ReadToEnd().Replace("&#10;", "&#xE000;").Replace("&#xA;", "&#xE000;");
            foreach (var element in XDocument.Parse(text, LoadOptions.PreserveWhitespace).Root!.Elements())
            {
                if ((string?)element.Attribute(X + "Key") is not { } key || element.Name.LocalName != "String") continue;
                bool whole = (string?)element.Attribute(XNamespace.Xml + "space") == "preserve";
                string value = whole ? element.Value : Regex.Replace(element.Value.Trim(), @"[ \t\r\n]*\r?\n[ \t\r\n]*", " ");
                _texts[key] = value.Replace('', '\n');
            }
        }
    }
}
