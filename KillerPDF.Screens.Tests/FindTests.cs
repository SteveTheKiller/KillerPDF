using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Find Text and Go to page, drawn for a look, and the one thing each must do.</summary>
    public sealed class FindTests
    {
        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task FindingWordsMarksThemAndGoesThere(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(3), "key-words").Picked);
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W.Name("TT_Search"));
            var find = Assert.IsType<FindPage>(phone.App.Front);
            string search = phone.App.Kit.W.Name("TT_Search");
            phone.App.GetVisualDescendants().OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == search).Text = "page";
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == search));
            await find.Finding;
            phone.Settle();
            string name = $"{theme}-{language ?? "en"}-{width}x{height}";
            phone.Picture($"find-list-{name}");
            Assert.True(phone.App.Reading!.Found.Count >= 3);
            string third = phone.App.Kit.W.Of("PageOf", 3, 3);
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == third)));
            phone.Settle();
            phone.Picture($"find-page-{name}");
            Assert.Equal(2, phone.App.Reading.Page);
            Assert.True(phone.App.Viewer.Slots[2].FoundCount > 0);
        }, width, height, language);

        [Fact]
        public Task GoToPageGoesThere() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(3), "key-words").Picked);
            phone.App.Show(new GoToPage(phone.App));
            phone.Settle();
            phone.Picture("goto");
            phone.Tap(phone.App.Kit.W.Of("PageOf", 3, 3));
            phone.Settle();
            Assert.Equal(2, phone.App.Reading!.Page);
        });
    }
}
