using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's portfolio editors on the phone: how the portfolio opens, and its columns, folders and
    /// each file's values.</summary>
    public sealed class PortfolioPageTests
    {
        private static byte[] TwoFiles() => new PdfDocumentBuilder().AddBlankPage()
            .AddAttachment("a.txt", "one"u8.ToArray(), "text/plain")
            .AddAttachment("b.txt", "two"u8.ToArray(), "text/plain")
            .Build();

        private static async Task Open(Phone phone)
        {
            await phone.Open(new Disk("Doc.pdf", TwoFiles(), "key-doc").Picked);
            phone.Settle();
        }

        [Fact]
        public Task TheCardOffersTheEditors() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            var w = phone.App.Kit.W;
            phone.Tap(w["Rail_DocumentTools"]);
            phone.Tap(w["DocumentTools_Portfolio"]);
            phone.Settle();
            Assert.NotNull(phone.Find(w["DocumentTools_EditPortfolio"]));
            phone.Tap(w["DocumentTools_EditPortfolioStructure"]);
            phone.Settle();
            Assert.IsType<PortfolioStructurePage>(phone.App.Front);
        });

        [Fact]
        public Task ThePresentationIsSaved() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new PortfolioPage(phone.App);
            phone.App.Show(page);
            phone.Settle();
            phone.Picture("portfolio");
            page.Choose(PdfCollectionView.Tile, "b.txt", false);
            await page.Save();
            var collection = PdfCollectionReader.Read(phone.App.Reading!.File.Document);
            Assert.NotNull(collection);
            Assert.Equal(PdfCollectionView.Tile, collection!.View);
            Assert.Equal("b.txt", collection.InitialDocument);
        });

        [Fact]
        public Task TheStructureIsSaved() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new PortfolioStructurePage(phone.App);
            phone.App.Show(page);
            page.AddField(null);
            page.AddSort(null);
            page.Sorts[0].Key.Text = page.Fields[0].Key.Text;
            page.AddFolder(null);
            page.AddValue("a.txt", null);
            page.Values[0].Key.Text = page.Fields[0].Key.Text;
            page.Values[0].Value.Text = "Contract";
            phone.Settle();
            phone.Picture("portfolio-structure");
            await page.Save();
            var document = phone.App.Reading!.File.Document;
            var collection = PdfCollectionReader.Read(document)!;
            Assert.Equal("field1", Assert.Single(collection.Fields).Key);
            Assert.Single(collection.Sort);
            Assert.Single(collection.Folders);
            var a = PdfAttachmentReader.Read(document).First(x => x.FileName == "a.txt");
            Assert.Equal("Contract", Assert.Single(a.CollectionValues).Text);
        });

        [Fact]
        public Task AWrongStructureIsSaid() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new PortfolioStructurePage(phone.App);
            phone.App.Show(page);
            page.AddField(null);
            page.AddField(null);
            page.Fields[1].Key.Text = page.Fields[0].Key.Text;
            await page.Save();
            Assert.Same(page, phone.App.Front);
            phone.Settle();
            Assert.True(phone.Shows(phone.App.Kit.W["Portfolio_StructureInvalid"]));
            Assert.Null(PdfCollectionReader.Read(phone.App.Reading!.File.Document));
        });
    }
}
