using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Fillable text fields made on a page and taken off again.</summary>
    public sealed class FieldTests
    {
        private static void FromTools(Phone phone, string row)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(row);
            phone.Settle();
        }

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", null)]
        [InlineData("Dark", "HeIL")]
        public Task AFieldIsMadeWhereTheBoxIs(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Form.pdf", Fixtures.Form(), "key-form").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["KS_FormField"]);
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            phone.Picture($"field-place-{theme}-{language ?? "en"}");
            phone.Tap(w["Btn_OK"]);
            await place.Placing;
            await phone.Done();
            phone.Settle();
            Assert.Empty(phone.Host.Problems);
            var made = PdfFormWidgetReader.ReadPage(phone.App.Reading!.File.Document, 0).Single(f => f.FieldName == "answer_001");
            Assert.Equal(PdfFormFieldKind.Text, made.FieldKind);
            Assert.Equal(w.Of("FormField_AnswerTooltip", 1), made.Tooltip);
            Assert.Equal(612 * 0.2, made.Left, 1);
            Assert.Equal(792 * 0.8, made.Top, 1);
            Assert.True(phone.Shows(w.Of("St_FormFieldCreated", "answer_001")));
            if (language == null && theme == "Dark") phone.Picture("field-made");
        }, language: language);

        [Fact]
        public void NamesSkipThoseTaken()
        {
            var file = PdfFile.Open(Fixtures.Form(), "x");
            var (bytes, first) = Fields.Add(file, 0, new Rect(0.1, 0.5, 0.3, 0.05), "Answer {0}");
            var (_, second) = Fields.Add(file.With(bytes), 0, new Rect(0.1, 0.6, 0.3, 0.05), "Answer {0}");
            Assert.Equal("answer_001", first);
            Assert.Equal("answer_002", second);
        }

        [Fact]
        public Task AFieldCanBeDeletedFromItsCard() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Form.pdf", Fixtures.Form(), "key-form").Picked);
            var w = phone.App.Kit.W;
            var page = phone.App.Viewer!.GetVisualDescendants().OfType<PageSlot>().First();
            // The Name field runs from 72 to 372 across and 650 to 690 up a letter page.
            phone.TapAt(phone.At(page, 200 / 612.0, 1 - 670 / 792.0));
            phone.Settle();
            phone.Picture("field-card");
            phone.Tap(w["Ctx_BmDelete"]);
            await phone.App.Viewer!.Marking;
            await phone.Done();
            Assert.DoesNotContain(PdfFormWidgetReader.ReadPage(phone.App.Reading!.File.Document, 0), f => f.FieldName == "Name");
            Assert.True(phone.Shows(w.Of("St_FormFieldDeleted", "Name")));
        });
    }
}
