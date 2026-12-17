using System.Text;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's macros on the phone: kept, edited, brought in and run on the open document into a
    /// new file.</summary>
    public sealed class MacroPageTests
    {
        private static async Task Open(Phone phone)
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.ThreePages(), "key-doc").Picked);
            phone.Settle();
        }

        [Fact]
        public Task TheToolListsTheSavedMacros() => Phone.Run(async phone =>
        {
            await Open(phone);
            Macros.Store(phone.App).Save(new PdfMacro("Tidy", [new PdfMacroStep(PdfMacroOperation.Optimize)]));
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["DocumentTools_Macros"]);
            phone.Settle();
            Assert.IsType<MacroListPage>(phone.App.Front);
            Assert.True(phone.Shows("Tidy"));
            phone.Picture("macros");
        });

        [Fact]
        public Task AStarterIsSavedUnderItsName() => Phone.Run(async phone =>
        {
            await Open(phone);
            var list = new MacroListPage(phone.App);
            phone.App.Show(list);
            var page = MacroPage.Starter(phone.App, PdfMacroStarterKind.Sharing);
            phone.App.Show(page);
            phone.Settle();
            phone.Picture("macro");
            Assert.True(page.Save());
            var saved = Assert.Single(Macros.Store(phone.App).LoadAll());
            Assert.Equal(phone.App.Kit.W["Macro_StarterSharing"], saved.Name);
            Assert.Equal(PdfMacro.CreateStarter(PdfMacroStarterKind.Sharing).Steps.Select(s => s.Operation), saved.Steps.Select(s => s.Operation));
        });

        [Fact]
        public Task StepsAreAddedMovedAndRenamedTogether() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new MacroPage(phone.App, new PdfMacro("Mine", [new PdfMacroStep(PdfMacroOperation.Optimize)]), null);
            phone.App.Show(page);
            page.Add(PdfMacroOperation.Flatten);
            page.Move(1, -1);
            Assert.Equal([PdfMacroOperation.Flatten, PdfMacroOperation.Optimize], page.Steps.Select(s => s.Operation));
            // A step with settings asks for them first, as on the desktop.
            page.Add(PdfMacroOperation.Resize);
            phone.Settle();
            var values = Assert.IsType<StepValuesPage>(phone.App.Front);
            values.Set(0, "50");
            values.Apply();
            Assert.Equal(50, PdfResizeMacro.ReadPercent(page.Steps[^1]));
            page.Rename("Renamed");
            Assert.True(page.Save());
            Assert.Equal("Renamed", Assert.Single(Macros.Store(phone.App).LoadAll()).Name);
        });

        [Fact]
        public Task AMacroIsBroughtInFromAFile() => Phone.Run(async phone =>
        {
            await Open(phone);
            var json = new PdfMacro("Shared", [new PdfMacroStep(PdfMacroOperation.Flatten)]).ToJson();
            phone.App.PickAnyFile = () => Task.FromResult<Picked?>(new Disk("shared.json", Encoding.UTF8.GetBytes(json), "key-json").Picked);
            var list = new MacroListPage(phone.App);
            phone.App.Show(list);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Exchange_Import"]);
            await list.Importing;
            Assert.Equal("Shared", Assert.Single(Macros.Store(phone.App).LoadAll()).Name);
        });

        [Fact]
        public Task RunningWritesANewFileAndShowsTheReport() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new MacroPage(phone.App, new PdfMacro("Small", [PdfResizeMacro.ScaleStep(50), new PdfMacroStep(PdfMacroOperation.Save)]), null);
            phone.App.Show(page);
            var target = new Disk("Doc-Small.pdf", [], "key-out");
            phone.Host.SaveTo = target;
            page.Run();
            await page.Running;
            Assert.Equal("Doc-Small.pdf", phone.Host.Suggested);
            var before = PdfDocumentInformation.Read(PdfDocument.Open(Fixtures.ThreePages()));
            var after = PdfDocumentInformation.Read(PdfDocument.Open(target.Bytes));
            Assert.Equal(before.PageCount, after.PageCount);
            Assert.IsType<ReportPage>(phone.App.Front);
        });

        private static async Task Until(Phone phone, string name)
        {
            for (int i = 0; i < 200 && phone.Named(name) == null; i++) { phone.Settle(); await Task.Delay(20); }
            Assert.NotNull(phone.Named(name));
        }

        private static int Found(byte[] pdf, string words)
        {
            var document = PdfDocument.Open(pdf);
            var reader = new PdfPageContentReader(document);
            var pages = Enumerable.Range(0, PdfPageInformation.Read(document).Count).Select(i => (PdfPageContent?)reader.Read(i)).ToList();
            return PdfRedactionSearch.Find(pages, new PdfRedactionSearchOptions { Kind = PdfRedactionSearchKind.ExactText, Query = words }, CancellationToken.None).Matches.Count;
        }

        [Fact]
        public Task TheRedactStepAsksForTheWordsAndTakesThemOut() => Phone.Run(async phone =>
        {
            await Open(phone);
            Assert.True(Found(Fixtures.ThreePages(), "HHHHHHHH") > 0);
            var page = new MacroPage(phone.App, new PdfMacro("Hide", [new PdfMacroStep(PdfMacroOperation.Redact), new PdfMacroStep(PdfMacroOperation.Save)]), null);
            phone.App.Show(page);
            var target = new Disk("Doc-Hide.pdf", [], "key-out");
            phone.Host.SaveTo = target;
            page.Run();
            await Until(phone, phone.App.Kit.W["Lbl_Redact"]);
            phone.Picture("macro-redact-words");
            ((Avalonia.Controls.TextBox)phone.Find(phone.App.Kit.W["Lbl_Redact"])).Text = "HHHHHHHH\n";
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await page.Running;
            Assert.NotEmpty(target.Bytes);
            Assert.Equal(0, Found(target.Bytes, "HHHHHHHH"));
        });

        [Fact]
        public Task TheOcrStepDownloadsItsLanguageFirst() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new MacroPage(phone.App, new PdfMacro("Read", [new PdfMacroStep(PdfMacroOperation.Ocr), new PdfMacroStep(PdfMacroOperation.Save)]), null);
            phone.App.Show(page);
            phone.Host.SaveTo = new Disk("Doc-Read.pdf", [], "key-out");
            page.Run();
            await Until(phone, phone.App.Kit.W["Btn_OK"]);
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await page.Running;
            Assert.NotEmpty(phone.Host.Downloaded);
            Assert.NotEmpty(phone.Host.ReadIn);
            Assert.IsType<ReportPage>(phone.App.Front);
        });

        [Fact]
        public Task ABatchRunWritesEachPickedFileIntoTheFolder() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.App.PickDocuments = () => Task.FromResult<IReadOnlyList<Picked>>(
                [new Disk("One.pdf", Fixtures.ThreePages(), "key-one").Picked, new Disk("Two.pdf", Fixtures.ThreePages(), "key-two").Picked]);
            var page = new MacroPage(phone.App, new PdfMacro("Small", [PdfResizeMacro.ScaleStep(50), new PdfMacroStep(PdfMacroOperation.Save)]), null);
            phone.App.Show(page);
            page.Batch();
            await page.Running;
            Assert.Equal(["One-Small.pdf", "Two-Small.pdf"], phone.Host.InFolder.Keys.Order());
            Assert.All(phone.Host.InFolder.Values, d => Assert.Equal(3, PdfPageInformation.Read(PdfDocument.Open(d.Bytes)).Count));
            Assert.IsType<ReportPage>(phone.App.Front);
            phone.Picture("macro-batch");
        });
    }
}
