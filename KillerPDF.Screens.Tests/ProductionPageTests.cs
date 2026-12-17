using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's Production layouts on the phone: each makes a new PDF from the open one.</summary>
    public sealed class ProductionPageTests
    {
        private static async Task Open(Phone phone, byte[] bytes, string name = "Doc.pdf")
        {
            await phone.Open(new Disk(name, bytes, "key-" + name).Picked);
            phone.Settle();
        }

        [Fact]
        public Task TheCardHasEveryLayout() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            var w = phone.App.Kit.W;
            phone.Tap(w["Rail_DocumentTools"]);
            phone.Tap(w["DocumentTools_ProductionLayouts"]);
            phone.Settle();
            phone.Picture("production-card");
            foreach (string key in new[] { "Production_NUp", "Production_Booklet", "Production_Repeat", "Production_CutStack", "Production_Manual", "Production_Poster", "Phone_Bates" })
                Assert.NotNull(phone.Find(w[key]));
            phone.Tap(w["Production_NUp"]);
            phone.Settle();
            Assert.IsType<ProductionPage>(phone.App.Front);
            phone.Picture("production-nup");
        });

        [Fact]
        public Task TwoUpPutsThreePagesOnTwoSheets() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            var page = new ProductionPage(phone.App, PdfMacroOperation.ImposeNUp);
            phone.App.Show(page);
            phone.Settle();
            var made = await page.Build();
            Assert.NotNull(made);
            Assert.Equal(2, PdfDocumentInformation.Read(PdfDocument.Open(made!)).PageCount);
            // The open file is not changed.
            Assert.Equal(3, phone.App.Reading!.File.Pages.Count);
        });

        [Fact]
        public Task ALayoutIsSavedAsANewFile() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            var page = new ProductionPage(phone.App, PdfMacroOperation.ImposeBooklet);
            phone.App.Show(page);
            phone.Settle();
            phone.Picture("production-booklet");
            var target = new Disk("Doc-layout.pdf", [], "key-layout");
            phone.Host.SaveTo = target;
            phone.Tap(phone.App.Kit.W["Tf_Apply"]);
            await page.Making;
            Assert.Equal("Doc-layout.pdf", phone.Host.Suggested);
            Assert.True(PdfDocumentInformation.Read(PdfDocument.Open(target.Bytes)).PageCount > 0);
        });

        [Fact]
        public Task WrongNumbersAreSaid() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            var page = new ProductionPage(phone.App, PdfMacroOperation.ImposeNUp);
            phone.App.Show(page);
            page.Set("columns", "two");
            Assert.Null(await page.Build());
        });

        [Fact]
        public Task AMarkMadeOnThePhoneIsInTheLayout() => Phone.Run(async phone =>
        {
            var document = PdfDocument.Open(Fixtures.Blank());
            byte[] marked = new PdfIncrementalAnnotationEditor(document)
                .AddInk(0, [[new PdfPoint(100, 100), new PdfPoint(300, 300)]], new PdfRgbColor(1, 0, 0), 4).Build();
            await Open(phone, marked);
            var page = new ProductionPage(phone.App, PdfMacroOperation.ImposeNUp);
            phone.App.Show(page);
            var made = await page.Build();
            Assert.NotNull(made);
            var plain = PdfImpositionMacro.Execute(page.Step(), Fixtures.Blank()).ToArray();
            var sheet = PdfDocument.Open(made!);
            bool annotated = PdfCommentReader.ReadThreads(sheet).Count > 0;
            int paths = new PdfPageContentReader(sheet).Read(0).Paths.Count, plainPaths = new PdfPageContentReader(PdfDocument.Open(plain)).Read(0).Paths.Count;
            Assert.True(annotated || paths > plainPaths, $"The ink mark is gone from the layout ({paths} paths, {plainPaths} without it).");
        });
    }
}
