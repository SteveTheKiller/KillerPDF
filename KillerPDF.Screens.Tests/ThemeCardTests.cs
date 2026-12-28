using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The theme card is as wide as its names and accents need, with no empty middle.</summary>
    public sealed class ThemeCardTests
    {
        // The width of a Pixel 8a with its text a step smaller, and of the test phone.
        [Theory]
        [InlineData("Dark", "EnUS", 485, 1078), InlineData("Dark", "EnUS", 360, 720), InlineData("98SE", "EnUS", 485, 1078)]
        [InlineData("Blood", "EnUS", 485, 1078), InlineData("TrashPolka", "EnUS", 485, 1078)]
        [InlineData("Light", "HeIL", 485, 1078), InlineData("Dark", "De", 360, 720), InlineData("Dark", "EnUS", 720, 360)]
        public Task TheCardIsAsWideAsItsContents(string theme, string language, double width, double height) => Phone.Run(phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            Dialogs.Theme(phone.App);
            phone.Settle();
            phone.Picture($"theme-card-{theme}-{language}-{width}");
            var w = phone.App.Kit.W;
            var card = Place(phone, phone.App.GetVisualDescendants().OfType<Dialog>().Single().Children[1]);
            Assert.Equal(width / 2, card.Center.X, 1.0);

            var names = Palette.Themes.Select(t => w["Theme_" + t]).ToHashSet();
            var texts = phone.App.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text != null && names.Contains(t.Text)).ToList();
            Assert.Equal(names.Count, texts.Count);
            Assert.All(texts, t => Assert.Single(t.TextLayout.TextLines));

            // What the widest name leaves free of the rows: the padding of a row and no more.
            double widest = texts.Max(t => t.TextLayout.Width);
            double free = texts.Max(t => t.Bounds.Width) - widest;
            string grain = w["Theme_FilmGrain"];
            var words = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == grain);
            double beside = words.Bounds.Width - words.TextLayout.Width;
            // A little room after the names, inside the row, so that they do not stand against the accents.
            Assert.All(texts, t => Assert.Equal(28, t.FindAncestorOfType<Tap>()!.Padding.Right));
            Assert.True(Math.Min(free, beside) < 2, $"the card is {card.Width} wide, with {free} empty beside the names and {beside} beside the switch");
        }, width, height, language);

        [Fact]
        public Task TheFilmGrainStaysAsItWasLeftAfterARestart() => Phone.Run(phone =>
        {
            foreach (bool on in new[] { false, true })
            {
                Dialogs.Theme(phone.App);
                phone.Settle();
                phone.Tap(phone.App.Kit.W["Theme_FilmGrain"]);
                Grain.IsOn = !on;   // what the last run of the app knew is gone, and only the settings are left
                var again = new Window { Width = 360, Height = 720, Content = new AppView(phone.Host) };
                try
                {
                    again.Show();
                    phone.Settle();
                    Assert.Equal(on, Grain.IsOn);
                }
                finally { again.Close(); }
            }
        });

        private static Rect Place(Phone phone, Control control) => phone.Bounds(control);
    }
}
