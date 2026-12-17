using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's accessibility review on the phone: the findings, a fix for each missing language or
    /// description, and the reading order and table header repairs.</summary>
    public sealed class AccessibilityPageTests
    {
        // Two paragraphs and a figure with no description, under one Document element.
        private static byte[] Tagged()
        {
            var content = new PdfContentStreamBuilder()
                .BeginMarkedContent(PdfStructureType.Paragraph, 0).Rectangle(20, 200, 100, 20).Fill().EndMarkedContent()
                .BeginMarkedContent(PdfStructureType.Paragraph, 1).Rectangle(20, 150, 100, 20).Fill().EndMarkedContent()
                .BeginMarkedContent(PdfStructureType.Figure, 2).Rectangle(20, 50, 80, 80).Fill().EndMarkedContent();
            return new PdfDocumentBuilder().AddPage(300, 300, content)
                .AddStructureContainer(PdfStructureType.Document)
                .AddStructureElement(PdfStructureType.Paragraph, 0, 0, 1)
                .AddStructureElement(PdfStructureType.Paragraph, 0, 1, 1)
                .AddStructureElement(PdfStructureType.Figure, 0, 2, 1)
                .Build();
        }

        private static async Task<AccessibilityPage> Open(Phone phone, byte[] bytes)
        {
            await phone.Open(new Disk("Doc.pdf", bytes, "key-doc").Picked);
            phone.Settle();
            var page = new AccessibilityPage(phone.App);
            phone.App.Show(page);
            phone.Settle();
            return page;
        }

        [Fact]
        public Task TheFindingsAreListed() => Phone.Run(async phone =>
        {
            var page = await Open(phone, Tagged());
            phone.Picture("accessibility");
            Assert.Contains(page.Report.Findings, f => f.Code == PdfAccessibilityFindingCode.MissingFigureAlternateDescription);
            Assert.NotNull(phone.Find(phone.App.Kit.W["A11y_FigureIssue"]));
            Assert.NotNull(phone.Find(phone.App.Kit.W["Repair_ReadingOrder"]));
        });

        [Fact]
        public Task AFigureGetsItsDescription() => Phone.Run(async phone =>
        {
            var page = await Open(phone, Tagged());
            var figure = page.Report.Findings.First(f => f.Code == PdfAccessibilityFindingCode.MissingFigureAlternateDescription);
            int before = page.Report.Findings.Count;
            await page.Apply(figure, "A gray square");
            Assert.Equal(before - 1, page.Report.Findings.Count);
            Assert.DoesNotContain(page.Report.Findings, f => f.Code == PdfAccessibilityFindingCode.MissingFigureAlternateDescription);
            // It is one change, so Undo brings the finding back.
            phone.App.Viewer!.Undo();
            await phone.App.Viewer.Marking;
            Assert.Contains(PdfAccessibilityInspector.Inspect(phone.App.Reading!.File.Document).Findings,
                f => f.Code == PdfAccessibilityFindingCode.MissingFigureAlternateDescription);
        });

        [Fact]
        public Task TheLanguageIsSet() => Phone.Run(async phone =>
        {
            var page = await Open(phone, Tagged());
            var language = page.Report.Findings.FirstOrDefault(f => f.Code == PdfAccessibilityFindingCode.MissingDocumentLanguage);
            Assert.NotNull(language);
            await page.Apply(language!, "en-US");
            Assert.DoesNotContain(page.Report.Findings, f => f.Code == PdfAccessibilityFindingCode.MissingDocumentLanguage);
        });

        [Fact]
        public Task TheReadingOrderIsChanged() => Phone.Run(async phone =>
        {
            await Open(phone, Tagged());
            var nodes = StructureRepairs.Read(phone.App.Reading!.File.Document, phone.App.Kit.W);
            var parent = nodes.First(n => n.Role == "Document");
            Assert.Equal(3, parent.Children.Length);
            var order = new ReadingOrderPage(phone.App, parent, [.. parent.Children.Select(c => nodes.First(n => n.Number == c))]);
            phone.App.Show(order);
            phone.Settle();
            order.Move(0, 1);
            phone.Picture("reading-order");
            int[] wanted = [parent.Children[1], parent.Children[0], parent.Children[2]];
            Assert.Equal(wanted, order.Order);
            order.Review();
            phone.Settle();
            var repair = Assert.IsType<RepairPage>(phone.App.Front);
            await repair.Apply();
            var after = StructureRepairs.Read(phone.App.Reading!.File.Document, phone.App.Kit.W).First(n => n.Role == "Document");
            Assert.Equal(wanted, after.Children);
        });

        [Fact]
        public Task AnUntaggedFileHasNothingToReorder() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Blank());
            StructureRepairs.ReadingOrder(phone.App);
            Assert.IsType<AccessibilityPage>(phone.App.Front);
        });
    }
}
