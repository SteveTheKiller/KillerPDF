using System.Text;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's Document tools that are a card of commands, Preflight, Form data and Bookmark data,
    /// opened from the panel: each command does on the phone what it does on the desktop.</summary>
    public sealed class ToolCardTests
    {
        private static async Task Open(Phone phone, byte[] bytes, string name = "Doc.pdf")
        {
            await phone.Open(new Disk(name, bytes, "key-" + name).Picked);
            phone.Settle();
        }

        private static void FromTools(Phone phone, string key)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W[key]);
            phone.Settle();
        }

        private static PdfFormWidgetInfo Field(PdfDocument document, string name) =>
            PdfFormWidgetReader.ReadPage(document, 0).Single(w => w.FieldName == name);

        [Fact]
        public Task ThePreflightCardOpensTheReport() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_Preflight");
            phone.Picture("preflight-card");
            // The card's first command has the tool's own name.
            phone.Tap(phone.App.Kit.W["DocumentTools_Preflight"]);
            phone.Settle();
            var report = Assert.IsType<ReportPage>(phone.App.Front);
            Assert.DoesNotContain("Str_", report.Text);
        });

        [Fact]
        public Task ALanguageRepairShowsBeforeAndAfterAndIsApplied() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            var w = phone.App.Kit.W;
            RepairPage.Show(phone.App, w["Repair_Language"] + ": en-US",
                document => PdfPreflightCorrectionPlan.SetDocumentLanguage(document, "en-US").Apply());
            phone.Settle();
            var page = Assert.IsType<RepairPage>(phone.App.Front);
            Assert.Contains(w["Repair_Before"], page.Text);
            Assert.Contains(w["Repair_After"], page.Text);
            phone.Picture("repair-review");
            await page.Apply();
            await phone.Done();
            Assert.Equal("en-US", PdfDocumentInformation.Read(phone.App.Reading!.File.Document).Language);
            Assert.True(phone.App.Reading.CanUndo);
        });

        [Fact]
        public Task MetadataThatIsAllThereNeedsNoRepair() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            var before = phone.App.Front;
            // A repair that changes nothing does not open its review.
            RepairPage.Show(phone.App, "same", document => phone.App.Reading!.File.Bytes);
            phone.Settle();
            Assert.Same(before, phone.App.Front);
        });

        [Fact]
        public Task FormDataIsExportedAsXfdf() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Form(), "Form.pdf");
            FromTools(phone, "DocumentTools_FormData");
            phone.Picture("form-data-card");
            var target = new Disk("Form-forms.xfdf", [], "key-xfdf");
            phone.Host.SaveTo = target;
            Assert.True(await Exchange.Export(phone.App, "xfdf"));
            Assert.Equal("Form-forms.xfdf", phone.Host.Suggested);
            Assert.Contains("Name", Encoding.UTF8.GetString(target.Bytes));
        });

        [Fact]
        public Task FormDataIsImportedAfterALook() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Form(), "Form.pdf");
            byte[] xfdf = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><xfdf xmlns=\"http://ns.adobe.com/xfdf/\"><fields><field name=\"Name\"><value>Ada Lovelace</value></field></fields></xfdf>");
            Exchange.ImportForms(phone.App, "data.xfdf", xfdf);
            phone.Settle();
            var page = Assert.IsType<ImportPage>(phone.App.Front);
            phone.Picture("form-import");
            await page.Apply(false);
            await phone.Done();
            Assert.Equal("Ada Lovelace", Field(phone.App.Reading!.File.Document, "Name").Value);
        });

        [Fact]
        public Task BookmarksGoOutAndComeBack() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            var target = new Disk("Doc-bookmarks.json", [], "key-json");
            phone.Host.SaveTo = target;
            Assert.True(await Exchange.ExportBookmarks(phone.App));
            Assert.Contains("Introduction", Encoding.UTF8.GetString(target.Bytes));

            phone.App.CloseDocument();
            phone.Settle();
            await Open(phone, Fixtures.ThreePages(outline: false), "Plain.pdf");
            Assert.Empty(phone.App.Reading!.File.Outline);
            const string json = """
                {"schemaVersion":1,"bookmarks":[
                  {"title":"Start","pageIndex":0,"destination":{"kind":"fit","values":[]},"children":[]},
                  {"title":"End","pageIndex":2,"destination":{"kind":"fit","values":[]},"children":[]}]}
                """;
            Exchange.ImportBookmarks(phone.App, json);
            phone.Settle();
            var page = Assert.IsType<ImportPage>(phone.App.Front);
            phone.Picture("bookmark-import");
            await page.Apply(true);
            await phone.Done();
            Assert.Equal(["Start", "End"], phone.App.Reading!.File.Outline.Select(b => b.Title));
        });

        [Fact]
        public Task FlatteningFormsLeavesNoFields() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Form(), "Form.pdf");
            FromTools(phone, "DocumentTools_FormData");
            phone.Tap(phone.App.Kit.W["FormTools_Flatten"]);
            phone.Settle();
            phone.Picture("flatten-forms-ask");
            phone.Tap(phone.App.Kit.W["FormTools_Flatten"]);
            phone.Settle();
            await phone.App.Viewer!.Marking;
            await phone.Done();
            Assert.Empty(PdfFormWidgetReader.ReadPage(phone.App.Reading!.File.Document, 0));
        });

        [Fact]
        public Task TheBookmarkDataCardHasItsCommands() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_BookmarkData");
            phone.Picture("bookmark-data-card");
            Assert.NotNull(phone.Find(phone.App.Kit.W["Exchange_ExportBookmarks"]));
            Assert.NotNull(phone.Find(phone.App.Kit.W["Exchange_ImportBookmarks"]));
        });
    }
}
