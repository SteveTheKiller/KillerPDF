using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The app's name at the top of the side panel opens About, as in KillerNotes.</summary>
    public sealed class AboutTests
    {
        [Fact]
        public Task TheWordmarkInThePanelOpensAbout() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("About.pdf", Fixtures.Sized(1), "key-about").Picked);
            phone.App.Viewer!.ShowPanel(true);
            await phone.Done();
            phone.Tap(phone.App.Kit.W.Name("TT_About"));
            await phone.Done();
            Assert.IsType<AboutPage>(phone.App.Front);
            phone.Picture("about");
        });

        [Fact]
        public Task TheWordmarkOnTheOpeningScreenOpensAbout() => Phone.Run(async phone =>
        {
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_About"));
            await phone.Done();
            Assert.IsType<AboutPage>(phone.App.Front);
        });

        // Google Play takes no app without its privacy policy inside it.
        [Theory]
        [InlineData("EnUS", "Privacy policy")]
        [InlineData("De", "Datenschutzerklärung")]
        [InlineData("HeIL", "מדיניות פרטיות")]
        public Task AboutLinksToThePrivacyPolicy(string language, string words) => Phone.Run(phone =>
        {
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_About"));
            phone.Settle();
            phone.Picture("about-privacy-" + language);
            phone.Tap(words);
            Assert.Equal("killerpdf.net/privacy", Assert.Single(phone.Host.Browsed));
        }, language: language);

        // The .apk from GitHub shows its checksum. The copy from Google Play has none to compare it with.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task TheChecksumIsShownOnlyWhereThereIsOneToCompareItWith(bool github) => Phone.Run(async phone =>
        {
            string file = Path.Combine(phone.Host.CacheFolder, "installed.apk");
            await File.WriteAllTextAsync(file, "abc");
            phone.Host.Installed = github ? file : null;
            phone.Host.SignedBy = ("Steve the Killer", new string('A', 64));
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_About"));
            await phone.Done();
            for (int i = 0; github && i < 100 && !phone.Shows("BA7816BF"); i++) { await Task.Delay(20); phone.Settle(); }
            phone.Picture("about-" + (github ? "github" : "play"));

            Assert.Equal(github, phone.Shows("APK SHA256"));
            Assert.Equal(github, phone.Shows("BA7816BF8F01CFEA414140DE5DAE2223"));
            var last = phone.App.GetVisualDescendants().OfType<TextBlock>().Last(t => t.Text?.StartsWith(github ? "BA7816BF" : "AAAA", StringComparison.Ordinal) == true);
            var card = last.GetVisualAncestors().OfType<Border>().First();
            // As much room under the last line as above the first one.
            Assert.Equal(card.Padding.Bottom, card.Bounds.Height - card.BorderThickness.Bottom - last.TranslatePoint(new(0, last.Bounds.Height), card)!.Value.Y, 0);
        });

        public static TheoryData<string> Themes => [.. Palette.Themes];

        [Theory, MemberData(nameof(Themes))]
        public Task AboutOpensInEveryTheme(string theme) => Phone.Run(phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_About"));
            phone.Settle();
            Assert.IsType<AboutPage>(phone.App.Front);
            phone.Picture("about-" + theme);
        });
    }
}
