using Avalonia;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Words found on a page whose shown part does not start at the corner of the sheet are shown
    /// where they are.</summary>
    public sealed class ContentPlaceTests
    {
        [Fact]
        public void AFoundWordIsShownWhereItIsOnACroppedPage()
        {
            var whole = PdfFile.Open(Fixtures.Worded(1), "x");
            var word = new PdfPageContentReader(whole.Document).Read(0).GetWords().First();
            var before = Marks.ContentToShown(whole.Info[0], word.BoundingBox);
            var editor = new PdfIncrementalPageEditor(whole.Document);
            editor.SetCropBox(0, 30, 40, 500, 700);
            var cropped = PdfFile.Open(editor.Build(), "x");
            var moved = new PdfPageContentReader(cropped.Document).Read(0).GetWords().First();
            var after = Marks.ContentToShown(cropped.Info[0], moved.BoundingBox);
            // The same spot on the sheet, seen through a window that starts 30 points in and ends 52 points
            // short of the top.
            Assert.Equal((before.X * 612 - 30) / 500, after.X, 3);
            Assert.Equal((before.Y * 792 - 52) / 700, after.Y, 3);
        }
    }
}
