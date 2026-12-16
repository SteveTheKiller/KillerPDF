using Avalonia.Controls;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Security;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Printing hands the document to the system's printing, which asks for the rest itself.</summary>
    public sealed class PrintTests
    {
        private static void Tools(Phone phone)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
        }

        private static async Task Print(Phone phone)
        {
            Tools(phone);
            phone.Tap(phone.App.Kit.W.Name("TT_Print"));
            await phone.App.Printing;
            phone.Settle();
        }

        // Opens a locked file with the password for reading.
        private static async Task OpenLocked(Phone phone, byte[] bytes)
        {
            var disk = new Disk("Locked.pdf", bytes, "key-locked");
            phone.Host.Next = disk.Picked;
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_Open"));
            await Answer(phone, "hunter2");
            await phone.Done();
        }

        private static async Task Answer(Phone phone, string password)
        {
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((TextBox)phone.Named("Password")!).Text = password;
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
        }

        private static PdfPasswordEncryptionOptions NoPrinting => new()
        {
            UserPassword = "hunter2", OwnerPassword = "owner-hunter2", AllowLowQualityPrinting = false, AllowHighQualityPrinting = false,
        };

        private static int Pages(byte[] bytes) => PdfPageInformation.Read(PdfDocument.Open(bytes)).Count;

        [Fact]
        public Task TheDocumentGoesToTheSystemWithItsChanges() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Report.pdf", Fixtures.Sized(3), "key-report").Picked);
            await phone.App.Viewer!.Change(f => new KillerPdf.Engine.Editing.PdfIncrementalPageEditor(f.Document).RotateClockwise(0).Build());
            await phone.Done();
            await Print(phone);
            var (name, bytes) = Assert.Single(phone.Host.Printed);
            Assert.Equal("Report", name);
            Assert.Equal(phone.App.Reading!.File.Bytes, bytes);
            Assert.Equal(90, PdfPageInformation.Read(PdfDocument.Open(bytes))[0].Rotation);
        });

        [Fact]
        public Task ControlPPrints() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Report.pdf", Fixtures.Sized(2), "key-report").Picked);
            phone.Key(Avalonia.Input.Key.P, Avalonia.Input.RawInputModifiers.Control);
            await phone.App.Printing;
            Assert.Single(phone.Host.Printed);
        });

        [Fact]
        public Task ALockedFileGoesWithoutItsPassword() => Phone.Run(async phone =>
        {
            await OpenLocked(phone, Fixtures.Blank(Fixtures.Locked));
            await Print(phone);
            var (_, bytes) = Assert.Single(phone.Host.Printed);
            Assert.False(PdfDocument.Open(bytes).IsEncrypted);
            Assert.Equal(2, Pages(bytes));
        });

        [Fact]
        public Task AFileThatForbidsPrintingAsksForTheOwnersPassword() => Phone.Run(async phone =>
        {
            await OpenLocked(phone, Fixtures.Blank(NoPrinting));
            Tools(phone);
            phone.Tap(phone.App.Kit.W.Name("TT_Print"));
            await Answer(phone, "nope");
            for (int i = 0; i < 200 && !phone.Shows(phone.App.Kit.W["Protection_ReasonWrongPassword"]); i++) { await Task.Delay(25); phone.Settle(); }
            phone.Picture("print-owner");
            Assert.Empty(phone.Host.Printed);
            await Answer(phone, "owner-hunter2");
            await phone.App.Printing;
            var (_, bytes) = Assert.Single(phone.Host.Printed);
            Assert.False(PdfDocument.Open(bytes).IsEncrypted);
        });

        [Fact]
        public Task CallingOffTheOwnersPasswordPrintsNothing() => Phone.Run(async phone =>
        {
            await OpenLocked(phone, Fixtures.Blank(NoPrinting));
            Tools(phone);
            phone.Tap(phone.App.Kit.W.Name("TT_Print"));
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            phone.Tap(phone.App.Kit.W["Btn_Cancel"]);
            await phone.App.Printing;
            Assert.Empty(phone.Host.Printed);
        });

        [Fact]
        public Task WithoutPrintingThereIsNoRow() => Phone.Run(async phone =>
        {
            phone.Host.CanPrint = false;
            await phone.Open(new Disk("Report.pdf", Fixtures.Sized(2), "key-report").Picked);
            Tools(phone);
            Assert.Null(phone.Named(phone.App.Kit.W.Name("TT_Print")));
        });

        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        public Task TheToolsShowPrint(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Report.pdf", Fixtures.Sized(2), "key-report").Picked);
            Tools(phone);
            phone.Picture($"print-tools-{theme}-{language ?? "en"}");
            Assert.NotNull(phone.Named(phone.App.Kit.W.Name("TT_Print")));
        }, width, height, language);
    }
}
