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
