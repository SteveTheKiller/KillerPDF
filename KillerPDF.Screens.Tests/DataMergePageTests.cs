using System.Text;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's Data merge on the phone: each record fills a copy of the form, written into a folder.</summary>
    public sealed class DataMergePageTests
    {
        private static readonly byte[] Csv = Encoding.UTF8.GetBytes("Name,City\nAda,London\nBo,Oslo\n");

        private static async Task<DataMergePage> Open(Phone phone)
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.Form(), "key-doc").Picked);
            phone.Settle();
            var page = new DataMergePage(phone.App, DataMergePage.Records("people.csv", Csv));
            phone.App.Show(page);
            phone.Settle();
            return page;
        }

        private static string Name(byte[] bytes) =>
            PdfFormDataExporter.Export(PdfDocument.Open(bytes), includeAnnotations: false).Fields.First(f => f.Name == "Name").Values.FirstOrDefault() ?? "";

        [Fact]
        public Task TheToolAsksForTheData() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.Form(), "key-doc").Picked);
            phone.Settle();
            phone.App.PickAnyFile = () => Task.FromResult<Picked?>(new Disk("people.csv", Csv, "key-csv").Picked);
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["DocumentTools_DataMerge"]);
            for (int i = 0; i < 20 && phone.App.Front is not DataMergePage; i++) { await Task.Delay(10); phone.Settle(); }
            Assert.IsType<DataMergePage>(phone.App.Front);
        });

        [Fact]
        public Task EachRecordIsAFileInTheFolder() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            // The column named as a field is matched to start with, as on the desktop.
            var only = Assert.Single(page.Mappings);
            Assert.Equal(("Name", "Name"), (only.SourceField, only.TargetField));
            phone.Picture("data-merge");
            await page.Run();
            Assert.Equal(["Doc-merged-2.pdf", "Doc-merged.pdf"], phone.Host.InFolder.Keys.Order());
            Assert.Equal("Ada", Name(phone.Host.InFolder["Doc-merged.pdf"].Bytes));
            Assert.Equal("Bo", Name(phone.Host.InFolder["Doc-merged-2.pdf"].Bytes));
            Assert.IsType<ReportPage>(phone.App.Front);
        });

        [Fact]
        public Task AnotherColumnCanFillAField() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            page.Mappings.Clear();
            page.Add(new PdfDataMergeFieldMapping("City", "Name"));
            await page.Run();
            Assert.Equal("Oslo", Name(phone.Host.InFolder["Doc-merged-2.pdf"].Bytes));
        });

        [Fact]
        public Task NoMatchingColumnIsSaid() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.Form(), "key-doc").Picked);
            var page = new DataMergePage(phone.App, DataMergePage.Records("other.json", Encoding.UTF8.GetBytes("[{\"Town\":\"Rome\"}]")));
            phone.App.Show(page);
            Assert.Empty(page.Mappings);
            await page.Run();
            phone.Settle();
            Assert.Same(page, phone.App.Front);
            Assert.Empty(phone.Host.InFolder);
        });
    }
}
