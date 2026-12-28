using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>A question that deletes something: a wide red button with its word at the end of the card, and Cancel at the start.</summary>
    public sealed class DeleteQuestionTests
    {
        // The reds of the desktop's DangerButton (Controls/MarkerStroke.cs). 98SE's button is gray there, with red words.
        [Theory]
        [InlineData("Dark", "#D93A3A", "#FFFFFF")]
        [InlineData("Light", "#A81C1C", "#FFFFFF")]
        [InlineData("98SE", "#C0C0C0", "#A81C1C")]
        [InlineData("Black", "#D93A3A", "#FFFFFF")]
        [InlineData("TrashPolka", "#D93A3A", "#FFFFFF")]
        [InlineData("Mourning", "#D93A3A", "#FFFFFF")]
        public Task TheAnswerThatDeletesIsRedAndEnterDoesNotGiveIt(string theme, string face, string ink) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            phone.Settle();
            var w = phone.App.Kit.W;
            Color? FaceOf(string words) => ((Button)phone.Find(words)).Background is ISolidColorBrush { Color.A: > 0 } brush ? brush.Color : null;
            Color IconOf(string words) => ((ISolidColorBrush)phone.Find(words).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First().Stroke!).Color;

            var asked = Dialogs.Ask(phone.App, w["Ctx_BmDeleteAll"], w["Bm_DeleteAllConfirm"], "trash", w["Ctx_BmDelete"]);
            phone.Settle();
            phone.Picture($"delete-{theme}");
            Assert.Equal(Color.Parse(face), FaceOf(w["Ctx_BmDelete"]));
            Assert.Equal(Color.Parse(ink), IconOf(w["Ctx_BmDelete"]));
            var word = Assert.Single(phone.Find(w["Ctx_BmDelete"]).GetVisualDescendants().OfType<TextBlock>());
            Assert.Equal(w["Ctx_BmDelete"], word.Text);
            Assert.Equal(Color.Parse(ink), ((ISolidColorBrush)word.Foreground!).Color);
            Assert.Null(FaceOf(w["Btn_Cancel"]));
            // 98SE's button is a raised gray one: light above and on the left, dark below and on the right.
            string[] edges = theme == "98SE" ? ["#FFFFFF", "#000000", "#DFDFDF", "#808080"] : [];
            Assert.Equal(edges.Select(Color.Parse), phone.Find(w["Ctx_BmDelete"]).GetVisualDescendants().OfType<Border>()
                .Where(b => b.BorderThickness != default).Select(b => ((ISolidColorBrush)b.BorderBrush!).Color));
            // Windows 98 has no soft shadows, and neither do 98SE's cards on the desktop.
            Assert.Equal(theme != "98SE", ((Dialog)phone.App.Front!).Card.BoxShadow.Count > 0);

            // Enter on a real keyboard never deletes by itself.
            phone.Key(Avalonia.Input.Key.Enter);
            Assert.False(asked.IsCompletedSuccessfully && asked.Result);
            phone.App.Back();
            phone.Settle();
            Assert.False(await asked);

            // A question that deletes nothing keeps the accent.
            _ = Dialogs.Ask(phone.App, w["Btn_OK"], null, "tick", w["Btn_OK"]);
            phone.Settle();
            Assert.Null(FaceOf(w["Btn_OK"]));
            Assert.Equal(phone.App.Kit.P.Color("PrimaryBrush"), IconOf(w["Btn_OK"]));
        });

        // A thumb that means one of the two answers can't reach the other, and every language's words fit in the button.
        [Fact]
        public async Task CancelIsFarFromTheAnswerThatDeletesInEveryLanguage()
        {
            foreach (var (language, _) in Words.Languages)
                await Phone.Run(phone =>
                {
                    var w = phone.App.Kit.W;
                    foreach (string key in new[] { "Ctx_BmDelete", "Portfolio_Remove", "Protect_Remove", "Ctx_BmDeleteAll", "ClearAllData" })
                    {
                        _ = Dialogs.Ask(phone.App, "Rack?", null, "trash", w[key]);
                        phone.Settle();
                        Rect all = phone.Bounds(((Dialog)phone.App.Front!).Card), no = phone.Bounds(phone.Find(w["Btn_Cancel"])), yes = phone.Bounds(phone.Find(w[key]));
                        string where = $"{language} {key}: {no} {yes} in {all}";
                        bool turned = phone.App.FlowDirection == FlowDirection.RightToLeft;
                        Assert.True(no.Width >= 48 && no.Height >= 48 && yes.Width >= 140 && yes.Height >= 48, where);
                        Assert.True(turned ? all.Right - no.Right < 24 && yes.X - all.X < 24 : no.X - all.X < 24 && all.Right - yes.Right < 24, where);
                        Assert.True((turned ? no.X - yes.Right : yes.X - no.Right) >= 24, where);
                        var word = phone.Find(w[key]).GetVisualDescendants().OfType<TextBlock>().Single();
                        Assert.True(word.TextLayout.TextLines.Count <= 2 && !word.TextLayout.TextLines.Any(l => l.HasOverflowed) && yes.Contains(phone.Bounds(word)), where + " " + phone.Bounds(word));
                        if (key == "ClearAllData") phone.Picture($"delete-words-{language}");
                        phone.App.Back();
                    }
                }, language: language);
        }
    }
}
