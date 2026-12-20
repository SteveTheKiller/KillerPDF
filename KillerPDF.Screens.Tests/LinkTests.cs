using Avalonia;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Links in a PDF: a touch follows them, and nothing treats one as a mark.</summary>
    public sealed class LinkTests
    {
        private const string Address = "https://example.com/price-list?item=4";

        // Three pages. On the first, from the top: a web link with a description, as tagged files have, a link to
        // the third page, a web address without https, and one that would start a program.
        private static byte[] Linked()
        {
            var builder = new PdfDocumentBuilder();
            for (int i = 0; i < 3; i++)
                builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            builder.AddUriLink(0, 72, 650, 300, 40, Address, contents: "Our price list");
            builder.AddPageLink(0, 72, 560, 300, 40, 2);
            builder.AddUriLink(0, 72, 470, 300, 40, "mailto:sales@example.com");
            builder.AddUriLink(0, 72, 380, 300, 40, "https://c/windows/notepad.exe");
            // The engine writes no such link itself, so the address is changed in the file, to one as long.
            string file = System.Text.Encoding.Latin1.GetString(builder.Build());
            Assert.Contains("https://c/windows", file);
            return System.Text.Encoding.Latin1.GetBytes(file.Replace("https://c/windows", "file:///c/windows"));
        }

        private static async Task Open(Phone phone, byte[]? bytes = null) =>
            await phone.Open(new Disk("Links.pdf", bytes ?? Linked(), "key-links").Picked);

        private static PageSlot Page(Phone phone) => phone.App.Viewer!.Slots[0];

        // The middle of what starts so many points from the bottom of the letter page.
        private static Point On(Phone phone, double bottom) => phone.At(Page(phone), 200 / 612.0, 1 - (bottom + 20) / 792.0);

        private static int Links(Phone phone) => PdfLinkReader.ReadPage(phone.App.Reading!.File.Document, 0).Count;

        [Fact]
        public Task AWebLinkOpensInTheBrowser() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 650));
            Assert.Equal([Address], phone.Host.Visited);
            Assert.Null(phone.App.Front);
            phone.TapAt(On(phone, 470));
            Assert.Equal("mailto:sales@example.com", phone.Host.Visited[^1]);
        });

        [Fact]
        public Task ALinkToAPageGoesThere() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 560));
            await phone.Done();
            Assert.Equal(2, phone.App.Reading!.Page);
            Assert.Empty(phone.Host.Visited);
        });

        [Fact]
        public Task ALinkThatWouldRunSomethingIsRefused() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.TapAt(On(phone, 380));
            Assert.Empty(phone.Host.Visited);
            Assert.True(phone.Shows(phone.App.Kit.W["LinkBlocked"]));
            phone.Picture("link-blocked");
        });

        [Fact]
        public Task ALinkTheSystemCannotOpenSaysSo() => Phone.Run(async phone =>
        {
            phone.Host.CanVisit = false;
            await Open(phone);
            phone.TapAt(On(phone, 650));
            Assert.True(phone.Shows(phone.App.Kit.W["LinkOpenFailed"]));
        });

        [Fact]
        public Task TheEraserLeavesLinksAlone() => Phone.Run(async phone =>
        {
            await Open(phone);
            phone.Tap(DocumentView.MarkName(phone.App.Kit.W));
            phone.Tap(MarkBar.Called(phone.App.Kit.W, Tool.Eraser));
            phone.TapAt(On(phone, 650));
            await phone.App.Viewer!.Marking;
            await phone.Done();
            Assert.Equal(4, Links(phone));
            Assert.False(phone.App.Reading!.Changed);
            Assert.Empty(phone.Host.Visited);
        });

        // A tagged file describes its links, and the reader of comments hands over everything with a text.
        [Fact]
        public Task ADescribedLinkIsNoComment() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = new CommentsPage(phone.App);
            phone.App.Show(page);
            phone.Settle();
            Assert.Equal(0, page.Rows);
            Assert.False(phone.Shows("Our price list"));
        });

        // As on Windows: what somebody put on top of a link can still be picked up.
        [Fact]
        public Task AMarkOverALinkComesFirst() => Phone.Run(async phone =>
        {
            await Open(phone, new PdfIncrementalAnnotationEditor(PdfDocument.Open(Linked()))
                .AddHighlight(0, 72, 650, 300, 40, color: new PdfRgbColor(1, 1, 0)).Build());
            phone.TapAt(On(phone, 650));
            Assert.True(phone.Shows(MarkBar.Called(phone.App.Kit.W, Tool.Highlight)));
            Assert.Empty(phone.Host.Visited);
        });
    }
}
