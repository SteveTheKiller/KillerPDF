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
