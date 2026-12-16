using Avalonia.Controls;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>A form is filled in by touching its fields: a text field asks for its text on a card of its
    /// own, and a check box ticks. The values are in the file that is saved.</summary>
    public sealed class FormTests
    {
        private static PdfFormWidgetInfo Field(byte[] bytes, string name) =>
            PdfFormWidgetReader.ReadPage(PdfFile.Open(bytes, "check").Document, 0).Single(w => w.FieldName == name);

        private static async Task<Disk> Open(Phone phone)
        {
            var disk = new Disk("Form.pdf", Fixtures.Form(), "key-form");
            await phone.Open(disk.Picked);
            return disk;
        }

        private static async Task Filled(Phone phone)
        {
            await phone.App.Viewer!.Marking;
            await phone.Done();
        }

        // The field is 72 to 372 points across and 650 to 690 up a 612 by 792 page.
        private static Avalonia.Point NameField(Phone phone) => phone.At(phone.App.Viewer!.Slots[0], 0.36, 0.154);

        [Fact]
        public Task TouchingATextFieldAsksForItsText() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            phone.TapAt(NameField(phone));
            phone.Picture("form-text-card");
            ((TextBox)phone.Find("Name")).Text = "Jane Doe";
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await Filled(phone);
            Assert.True(phone.App.Reading!.Changed);
            await phone.App.Save();
            Assert.Equal("Jane Doe", Field(disk.Bytes, "Name").Value);
        });

        [Fact]
        public Task AFieldTakesHebrew() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            phone.TapAt(NameField(phone));
            ((TextBox)phone.Find("Name")).Text = "יעל כהן";
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await Filled(phone);
            phone.Picture("form-hebrew-value");
            await phone.App.Save();
            Assert.Equal("יעל כהן", Field(disk.Bytes, "Name").Value);
        }, language: "HeIL");

        [Fact]
        public Task CancelLeavesTheFieldAsItWas() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(NameField(phone));
            ((TextBox)phone.Find("Name")).Text = "Nobody";
            phone.Tap(phone.App.Kit.W["Btn_Cancel"]);
            await Filled(phone);
            Assert.False(phone.App.Reading!.Changed);
        });

        // The box is 72 to 112 across and 560 to 600 up.
        [Fact]
        public Task TouchingACheckBoxTicksItAndAgainClearsIt() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var box = phone.At(phone.App.Viewer!.Slots[0], 0.15, 0.268);
            phone.TapAt(box);
            await Filled(phone);
            await phone.App.Save();
            var ticked = Field(disk.Bytes, "Agree");
            Assert.Equal(ticked.OnValue, ticked.Value);
            phone.TapAt(phone.At(phone.App.Viewer!.Slots[0], 0.15, 0.268));
            await Filled(phone);
            await phone.App.Save();
            Assert.NotEqual(ticked.OnValue, Field(disk.Bytes, "Agree").Value);
        });
    }
}
