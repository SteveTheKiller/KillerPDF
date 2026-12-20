using Avalonia;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Push buttons in a form, by the same rules as the desktop: an address, a page and a reset are carried
    /// out when the button is touched, and anything else, such as a script, only says it was not.</summary>
    public sealed class FormButtonTests
    {
        private const string Address = "https://example.com/order-form-help-page";

        // Three pages. On the first, from the top: a name holding "Alex" with no default, then four buttons. The
        // builder writes only buttons that open an address, so the other three are changed in the file to as long.
        private static byte[] Buttons()
        {
            var builder = new PdfDocumentBuilder();
            for (int i = 0; i < 3; i++)
                builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            builder.AddTextField(0, "name", 72, 650, 300, 40);
            builder.AddUriPushButton(0, "help", 72, 560, 300, 40, "Help", Address);
            builder.AddUriPushButton(0, "last", 72, 470, 300, 40, "Last", "https://example.com/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa1");
            builder.AddUriPushButton(0, "clear", 72, 380, 300, 40, "Clear", "https://example.com/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa2");
            builder.AddUriPushButton(0, "script", 72, 290, 300, 40, "Run", "https://example.com/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa3");
            string file = System.Text.Encoding.Latin1.GetString(builder.Build());
            file = Same(file, "https://example.com/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa1", "/S /Named /N /LastPage");
            file = Same(file, "https://example.com/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa2", "/S /ResetForm /Fields [(name)]");
            file = Same(file, "https://example.com/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa3", "/S /JavaScript /JS (app.alert\\(1\\))");
            return System.Text.Encoding.Latin1.GetBytes(file);
        }

        // Puts another action in place of a button's address, padded to as long, so every object stays where the
        // file says it is. The builder writes the address as UTF-16 in hexadecimal.
        private static string Same(string file, string address, string action)
        {
            string hex = "FEFF" + string.Concat(address.Select(c => ((int)c).ToString("X4")));
            var found = System.Text.RegularExpressions.Regex.Match(file, @"/S\s*/URI\s*/URI\s*<" + hex + ">",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            Assert.True(found.Success, address);
            return file.Remove(found.Index, found.Length).Insert(found.Index, action.PadRight(found.Length));
        }

        // Opens the form and types "Alex" in the name, as a person would.
        private static async Task Open(Phone phone)
        {
            await phone.Open(new Disk("Buttons.pdf", Buttons(), "key-buttons").Picked);
            phone.TapAt(phone.At(phone.App.Viewer!.Slots[0], 200 / 612.0, 1 - 670 / 792.0));
            ((Avalonia.Controls.TextBox)phone.Find("name")).Text = "Alex";
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await phone.App.Viewer!.Marking;
            await phone.Done();
        }

        private static Point On(Phone phone, double bottom) => phone.At(phone.App.Viewer!.Slots[0], 200 / 612.0, 1 - (bottom + 20) / 792.0);

        private static string Name(Phone phone) =>
            PdfFormWidgetReader.ReadPage(phone.App.Reading!.File.Document, 0).Single(w => w.FieldName == "name").Value;

        [Fact]
        public Task AButtonWithAnAddressOpensIt() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 560));
            await phone.Done();
            Assert.Equal([Address], phone.Host.Visited);
            Assert.Equal("Alex", Name(phone));
        });

        [Fact]
        public Task AButtonToAPageGoesThere() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 470));
            await phone.Done();
            Assert.Equal(2, phone.App.Reading!.Page);
        });

        [Fact]
        public Task AResetButtonClearsItsFieldsAndUndoBringsThemBack() => Phone.Run(async phone =>
        {
            await Open(phone);
            Assert.Equal("Alex", Name(phone));
            phone.TapAt(On(phone, 380));
            await phone.App.Viewer!.Marking;
            await phone.Done();
            Assert.Equal("", Name(phone));
            phone.Picture("form-button-reset");
            Assert.True(phone.Shows(phone.App.Kit.W["FormButton_Reset"]));
            phone.App.Viewer!.Undo();
            await phone.App.Viewer!.Marking;
            await phone.Done();
            Assert.Equal("Alex", Name(phone));
        });

        // Every message goes through one toast, so one is enough to show it never lies on the page counter.
        [Fact]
        public Task AMessageNeverCoversThePageCounter() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 380));
            await phone.App.Viewer!.Marking;
            await phone.Done();
            var toast = phone.App.ToastShown!;
            var pill = phone.App.Viewer!.CounterPill;
            var root = (Avalonia.Visual)phone.App;
            var a = toast.Bounds.WithX(0).WithY(0).TransformToAABB(toast.TransformToVisual(root)!.Value);
            var b = pill.Bounds.WithX(0).WithY(0).TransformToAABB(pill.TransformToVisual(root)!.Value);
            Assert.False(a.Intersects(b), $"message {a} lies on the counter {b}");
        });

        [Fact]
        public Task AScriptButtonOnlySaysItWasNotRun() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 290));
            await phone.Done();
            Assert.True(phone.Shows(phone.App.Kit.W["FormButton_Unsupported"]));
            Assert.Empty(phone.Host.Visited);
            Assert.Equal(0, phone.App.Reading!.Page);
            Assert.Equal("Alex", Name(phone));
        });
    }
}
