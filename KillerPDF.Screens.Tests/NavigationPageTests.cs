using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's navigation tools and document reports, opened from Document tools: each drawn for a
    /// look, and what each writes.</summary>
    public sealed class NavigationPageTests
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

        [Fact]
        public Task PageLabelsAreWritten() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_PageLabels");
            var page = Assert.IsType<PageLabelsPage>(phone.App.Front);
            page.Set(0, "1", PdfPageLabelStyle.LowerRoman, "", "1");
            page.Set(1, "3", PdfPageLabelStyle.Decimal, "A-", "1");
            phone.Settle();
            phone.Picture("page-labels");
            await page.Save();
            await phone.Done();
            Assert.Equal(["i", "ii", "A-1"], PdfPageLabelReader.Read(phone.App.Reading!.File.Document));
        });

        [Fact]
        public Task PageLabelsThatOverlapAreRefused() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_PageLabels");
            var page = Assert.IsType<PageLabelsPage>(phone.App.Front);
            page.Set(1, "1", PdfPageLabelStyle.Decimal, "", "1");
            Assert.Null(page.Ranges());
            await page.Save();
            Assert.Same(page, phone.App.Front);
        });

        [Fact]
        public Task InitialViewIsWritten() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_InitialView");
            var page = Assert.IsType<InitialViewPage>(phone.App.Front);
            phone.Picture("initial-view");
            page.Layout = PdfPageLayout.TwoPageLeft;
            page.Mode = PdfPageMode.UseOutlines;
            await page.Save();
            await phone.Done();
            var view = PdfDocumentInformation.Read(phone.App.Reading!.File.Document).InitialView;
            Assert.Equal(PdfPageLayout.TwoPageLeft, view.PageLayout);
            Assert.Equal(PdfPageMode.UseOutlines, view.PageMode);
        });

        [Fact]
        public Task ATableOfContentsGoesInFront() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            int before = phone.App.Reading!.File.Pages.Count;
            FromTools(phone, "DocumentTools_InsertToc");
            var page = Assert.IsType<ContentsPage>(phone.App.Front);
            phone.Picture("contents");
            await page.Insert();
            await phone.Done();
            Assert.True(phone.App.Reading!.File.Pages.Count > before);
        });

        // The letters come from the system's fonts, and Arabic and Hindi ones are joined. U+1FBFA belongs to no character yet.
        [Theory]
        [InlineData("目次", "")]
        [InlineData("목차", "")]
        [InlineData("جدول المحتويات", "")]
        [InlineData("विषय सूची", "")]
        [InlineData("天 \U0001FBFA", "\U0001FBFA")]
        public Task ATableOfContentsPrintsEveryScriptTheSystemHasAFontFor(string title, string missing) => Phone.Run(async phone =>
        {
            byte[] source = new PdfDocumentBuilder().AddBlankPage().AddBookmark(title, 0).Build();
            var result = PdfTableOfContentsWriter.Write(PdfDocument.Open(source), new PdfTableOfContentsWriteOptions { Letters = Services.ContentsLetters.Layout() });

            Assert.Equal(missing, string.Concat(result.MissingCharacters));
            string text = string.Concat(new PdfPageContentReader(PdfDocument.Open(result.Document)).Read(0).Letters.Select(letter => letter.Value));
            foreach (char letter in title.Replace("\U0001FBFA", "?").Where(letter => letter != ' ')) Assert.Contains(letter, text);

            await Open(phone, source);
            FromTools(phone, "DocumentTools_InsertToc");
            await Assert.IsType<ContentsPage>(phone.App.Front).Insert();
            var said = Assert.IsAssignableFrom<Avalonia.Controls.Control>(phone.App.ToastShown);
            Assert.Equal(missing.Length > 0, Avalonia.Automation.AutomationProperties.GetName(said)!.Contains("No font on this phone"));
        });

        [Fact]
        public Task NavigationAuditSaysWhenAllIsWell() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_NavigationAudit");
            var page = Assert.IsType<NavigationAuditPage>(phone.App.Front);
            phone.Picture("navigation-audit");
            Assert.NotNull(page.Findings);
        });

        [Fact]
        public Task AutoBookmarksSaysWhenThereIsNoText() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.Blank());
            FromTools(phone, "DocumentTools_AutoBookmarks");
            Assert.IsType<AutoBookmarksPage>(phone.App.Front);
            phone.Picture("auto-bookmarks");
            phone.Tap(phone.App.Kit.W["AutoBookmarks_Detect"]);
            phone.Settle();
            Assert.IsType<AutoBookmarksPage>(phone.App.Front);
        });

        [Theory]
        [InlineData("DocumentTools_PrintProduction")]
        [InlineData("DocumentTools_Separations")]
        [InlineData("DocumentTools_Layers")]
        public Task EachReportShowsItsText(string key) => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, key);
            var report = Assert.IsType<ReportPage>(phone.App.Front);
            Assert.False(string.IsNullOrWhiteSpace(report.Text));
            // The words come from the app's strings, never their keys.
            Assert.DoesNotContain("Str_", report.Text);
            phone.Picture("report-" + key.Replace("DocumentTools_", "").ToLowerInvariant());
        });
    }
}
