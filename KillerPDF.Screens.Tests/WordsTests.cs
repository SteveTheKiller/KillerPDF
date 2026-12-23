using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The phone's own texts: every language has them all, and a count it shows reads as words.</summary>
    public sealed class WordsTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        internal static string Repository()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Screens", "Strings"))) folder = folder.Parent;
            return Assert.IsType<DirectoryInfo>(folder).FullName;
        }

        private static Dictionary<string, string> Texts(string file) =>
            XDocument.Load(file).Root!.Elements().ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value);

        [Fact]
        public void EveryLanguageHasEveryPhoneText()
        {
            string folder = Path.Combine(Repository(), "Screens", "Strings");
            var english = Texts(Path.Combine(folder, "en-US.xaml"));
            foreach (string file in Directory.GetFiles(folder, "*.xaml"))
            {
                var texts = Texts(file);
                var missing = english.Keys.Where(k => !texts.ContainsKey(k)).ToList();
                Assert.True(missing.Count == 0, $"{Path.GetFileName(file)}: {string.Join(", ", missing)}");
                // A number the text takes is in every language.
                foreach (var (key, text) in english)
                    foreach (Match hole in Regex.Matches(text, @"\{\d\}"))
                        Assert.True(texts[key].Contains(hole.Value), $"{Path.GetFileName(file)} {key} has no {hole.Value}");
            }
        }

        // Google Play sells the app that GitHub gives away, and both say the same about themselves.
        [Fact]
        public void NoPhoneTextSaysThatTheAppIsFree()
        {
            string[] free = ["free", "مجاني", "বিনামূল্যে", "bezplatn", "kostenlos", "gratis", "gratuit", "رایگان", "חינמי", "निःशुल्क", "मुफ़्त",
                "ingyen", "無料", "тегін", "무료", "darmow", "bezpłatn", "бесплатн", "brezplač", "kostnadsfri", "ücretsiz", "безкоштовн", "ایک مفت", "miễn phí", "免费", "免費"];
            var said = Directory.GetFiles(Path.Combine(Repository(), "Screens", "Strings"), "*.xaml")
                .SelectMany(file => Texts(file).Where(t => free.Any(word => t.Value.Contains(word, StringComparison.OrdinalIgnoreCase))).Select(t => Path.GetFileName(file) + " " + t.Key)).ToList();
            Assert.True(said.Count == 0, $"{said.Count}: {string.Join(", ", said)}");
        }

        [Theory]
        [InlineData(1, 1, "1 match on 1 page")]
        [InlineData(3, 1, "3 matches on 1 page")]
        [InlineData(3, 2, "3 matches on 2 pages")]
        public void ASearchSummarySaysOneMatchAndOnePage(int matches, int pages, string expected) =>
            Assert.Equal(expected, new Words("EnUS").Matches(matches, pages));

        [Fact]
        public void ACountThePhoneShowsHasNoBracketedPlural()
        {
            string root = Repository();
            var words = new Words("EnUS");
            var keys = Directory.GetFiles(Path.Combine(root, "Screens"), "*.cs")
                .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\.Of\(""(\w+)""").Select(m => m.Groups[1].Value))
                .Distinct().ToList();
            Assert.NotEmpty(keys);
            var bracketed = keys.Where(k => words[k].Contains("(s)")).ToList();
            Assert.True(bracketed.Count == 0, string.Join(", ", bracketed));
        }
    }
}
