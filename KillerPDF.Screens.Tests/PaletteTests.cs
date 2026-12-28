using System.Text.RegularExpressions;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The phone starts with the same accent as the Windows app (Services/AppTheme.cs).</summary>
    public sealed class PaletteTests
    {
        [Theory]
        [InlineData("Dark", "Green")]
        [InlineData("Light", "Green")]
        [InlineData("Black", "Green")]
        [InlineData("98SE", "Blue")]
        [InlineData("TrashPolka", "Red")]
        public void FirstAccentMatchesTheWindowsApp(string theme, string accent) =>
            Assert.Equal(accent, Palette.FirstAccent(theme));

        [Fact]
        public void TheThemesComeInTheOrderOfTheWindowsApp()
        {
            string picker = File.ReadAllText(Path.Combine(WordsTests.Repository(), "Controls", "ThemePicker.cs"));
            string list = Regex.Match(picker, @"Theme\[\] Themes =\s*\[(.*?)\];", RegexOptions.Singleline).Groups[1].Value;
            Assert.Equal(Regex.Matches(list, @"Theme\.(\w+)").Select(m => m.Groups[1].Value == "SE98" ? "98SE" : m.Groups[1].Value), Palette.Themes);
        }

        /// <summary>On Light the accent's words are dark, so what is filled takes the ink and not the accent.</summary>
        [Fact]
        public void WordsOnAFilledButtonCanBeReadWithEveryLightAccent() =>
            Assert.All(Palette.Accents, accent =>
            {
                var palette = new Palette("Light", accent);
                Assert.True(palette.HasInk);
                Assert.True(Palette.Contrast(palette.FillColor, palette.Color("OnPrimaryBrush")) >= 4.5, accent);
            });

        /// <summary>A color a screen asks for that a theme lacks stops that screen from opening.</summary>
        [Fact]
        public void EveryThemeHasEveryColorTheScreensAskFor()
        {
            var names = Directory.GetFiles(Path.Combine(WordsTests.Repository(), "Screens"), "*.cs")
                .Where(file => Path.GetFileName(file) != "Palette.cs")
                .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"""(\w+Brush)""|(?:\bP\[|\bFlat\(|\bColor\()""(\w+)"""))
                .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Distinct().Order().ToList();
            Assert.Contains("TextFieldBrush", names);
            var missing = from theme in Palette.Themes
                          from accent in Palette.HasAccents(theme) ? Palette.Accents : [Palette.FirstAccent(theme)]
                          let palette = new Palette(theme, accent)
                          from name in names
                          where !palette.Has(name) && (theme == "98SE" || !name.StartsWith("Bevel", StringComparison.Ordinal))   // Windows 98's raised button is only there
                          select $"{theme} {accent}: {name}";
            Assert.Empty(missing);
        }
    }
}
