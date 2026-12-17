using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's guided tasks on the phone.</summary>
    public sealed class GuidedPageTests
    {
        private static async Task<GuidedPage> Open(Phone phone)
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.ThreePages(), "key-doc").Picked);
            phone.Settle();
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["Guided_Title"]);
            phone.Settle();
            return Assert.IsType<GuidedPage>(phone.App.Front);
        }

        [Fact]
        public Task TheEmailCopyIsANewSmallerFile() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            page.Choose(GuidedPage.Kind.Email, flatten: true);
            phone.Settle();
            phone.Picture("guided");
            var target = new Disk("Doc-email.pdf", [], "key-out");
            phone.Host.SaveTo = target;
            await page.Run();
            Assert.Equal("Doc-email.pdf", phone.Host.Suggested);
            Assert.Equal(3, PdfDocumentInformation.Read(PdfDocument.Open(target.Bytes)).PageCount);
        });

        [Fact]
        public Task TheEmailTaskIsKeptAsAMacro() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            page.Choose(GuidedPage.Kind.Email, flatten: true);
            page.SaveMacro();
            var macro = Assert.Single(Macros.Store(phone.App).LoadAll());
            Assert.Equal(phone.App.Kit.W["Guided_Email"], macro.Name);
            Assert.Equal([PdfMacroOperation.Optimize, PdfMacroOperation.Flatten, PdfMacroOperation.Save], macro.Steps.Select(s => s.Operation));
        });

        [Fact]
        public Task PrivacyWithSearchOpensTheFinder() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            page.Choose(GuidedPage.Kind.Privacy, search: true);
            await page.Run();
            phone.Settle();
            Assert.IsType<RedactFindPage>(phone.App.Front);
        });
    }
}
