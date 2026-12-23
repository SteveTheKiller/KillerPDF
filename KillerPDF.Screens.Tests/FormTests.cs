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

        [Fact]
        public Task TouchingARadioButtonPicksItAndLetsTheOtherGo() => Phone.Run(async phone =>
        {
            var builder = new KillerPdf.Engine.Authoring.PdfDocumentBuilder();
            builder.AddPage(612, 792, new KillerPdf.Engine.Authoring.PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            builder.AddRadioGroup("Length", [new(0, 72, 560, 40, 40, "night"), new(0, 272, 560, 40, 40, "week")], "night");
            var disk = new Disk("Loan.pdf", builder.Build(), "key-loan");
            await phone.Open(disk.Picked);
            phone.TapAt(phone.At(phone.App.Viewer!.Slots[0], 292 / 612.0, 1 - 580 / 792.0));
            await Filled(phone);
            await phone.App.Save();
            var buttons = PdfFormWidgetReader.ReadPage(PdfFile.Open(disk.Bytes, "check").Document, 0);
            Assert.Equal(2, buttons.Count);
            Assert.All(buttons, b => Assert.Equal("week", b.Value.TrimStart('/')));
        });

        // A letter page with a signature field from 72 to 272 across and 400 to 450 up, and beside it a text field
        // that asks for initials by its name, 320 to 400 across.
        private static byte[] ToSign()
        {
            var builder = new KillerPdf.Engine.Authoring.PdfDocumentBuilder();
            builder.AddPage(612, 792, new KillerPdf.Engine.Authoring.PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            builder.AddSignatureField(0, "Approval", 72, 400, 200, 50);
            builder.AddTextField(0, "Tenant initials", 320, 400, 80, 50);
            return builder.Build();
        }

        private static Avalonia.Point SignField(Phone phone, double across) => phone.At(phone.App.Viewer!.Slots[0], across / 612, 1 - 425 / 792.0);

        [Theory]
        [InlineData(172, 72, 272, 0)]
        [InlineData(360, 320, 400, 1)]
        public Task TouchingASignatureFieldSignsIt(double across, double left, double right, int kind) => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Lease.pdf", ToSign(), "key-lease").Picked);
            var w = phone.App.Kit.W;
            phone.TapAt(SignField(phone, across));
            Assert.IsType<SignaturesPage>(phone.App.Front);
            phone.Tap(w["Sig_Create"]);
            var draw = Assert.IsType<SignaturesPage.DrawPage>(phone.App.Front);
            phone.Picture($"sign-field-draw-{kind}");
            var pad = phone.Bounds(draw.Pad);
            phone.Drag(new(pad.X + pad.Width * 0.2, pad.Y + pad.Height * 0.7), new(pad.X + pad.Width * 0.5, pad.Y + pad.Height * 0.3), new(pad.X + pad.Width * 0.8, pad.Y + pad.Height * 0.6));
            phone.Tap(w["Sig_SaveSig"]);
            await Filled(phone);

            // Straight into the field, as large as it fits, in its middle.
            Assert.Null(phone.App.Front);
            var (mark, shown) = Assert.Single(Marks.On(phone.App.Reading!.File, 0));
            Assert.Equal("Stamp", mark.Subtype);
            Assert.InRange(shown.X * 612, left, right);
            Assert.InRange(shown.Right * 612, left, right);
            Assert.InRange(shown.Y * 792, 342, 392);
            Assert.InRange(shown.Bottom * 792, 342, 392);
            Assert.Equal((left + right) / 2, shown.Center.X * 612, 0);
            Assert.True(shown.Width * 612 > (right - left) * 0.5 || shown.Height * 792 > 40);
            Assert.True(phone.Shows(w["St_FieldSigned"]));
            phone.Picture($"sign-field-signed-{kind}");
            Assert.Equal(kind, Assert.Single(new SignatureStore(phone.Host).All()).Kind);

            // Touched again it is the signature that answers, and it can be taken off to sign anew.
            phone.TapAt(SignField(phone, across));
            phone.Tap(w["Ctx_BmDelete"]);
            await Filled(phone);
            Assert.Empty(Marks.On(phone.App.Reading!.File, 0));
            phone.TapAt(SignField(phone, across));
            Assert.IsType<SignaturesPage>(phone.App.Front);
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
