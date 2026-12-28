using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>A question that destroys something: a red trash can alone at the start of the card, and the others at its end.</summary>
    public sealed class DeleteQuestionTests
    {
        // The red the desktop's themes write words in.
        [Theory]
        [InlineData("Dark", "#FF6666")]
        [InlineData("Light", "#A81C1C")]
        [InlineData("98SE", "#A81C1C")]
        [InlineData("Black", "#E04444")]
        [InlineData("TrashPolka", "#E04444")]
        [InlineData("Mourning", "#FF8A8A")]
        public Task TheAnswerThatDeletesIsRedAndEnterDoesNotGiveIt(string theme, string ink) => Phone.Run(async phone =>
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
            Assert.Equal(Color.Parse(ink), IconOf(w["Ctx_BmDelete"]));
            Assert.Null(FaceOf(w["Ctx_BmDelete"]));
            Assert.Null(FaceOf(w["Btn_Cancel"]));
            Assert.Empty(phone.Find(w["Ctx_BmDelete"]).GetVisualDescendants().OfType<TextBlock>());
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

        // A thumb that means one of the two answers can't reach the other, in every language.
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
                        Assert.True(no.Width >= 48 && no.Height >= 48 && yes.Width >= 48 && yes.Height >= 48, where);
                        Assert.True(turned ? all.Right - yes.Right < 24 && no.X - all.X < 24 : yes.X - all.X < 24 && all.Right - no.Right < 24, where);
                        Assert.True((turned ? yes.X - no.Right : no.X - yes.Right) >= 100, where);
                        phone.App.Back();
                    }
                }, language: language);
        }

        // A document that is closed with changes: Don't save alone, then Cancel and Save.
        [Theory]
        [InlineData("Dark", "EnUS")]
        [InlineData("98SE", "De")]
        [InlineData("Light", "Ar")]
        public Task DontSaveStandsAlone(string theme, string language) => Phone.Run(phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            phone.Settle();
            var w = phone.App.Kit.W;
            _ = Dialogs.Unsaved(phone.App, "Report.pdf");
            phone.Settle();
            phone.Picture($"unsaved-{theme}-{language}");
            Rect dont = phone.Bounds(phone.Find(w["Btn_DontSave"])), cancel = phone.Bounds(phone.Find(w["Btn_Cancel"])), save = phone.Bounds(phone.Find(w["Btn_Save"]));
            Assert.True(language == "Ar" ? dont.X - cancel.Right >= 100 && cancel.X >= save.Right : cancel.X - dont.Right >= 100 && save.X >= cancel.Right, $"{dont} {cancel} {save}");
        }, language: language);
    }
}
