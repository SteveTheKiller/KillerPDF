using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Inverted colors, a new blank document, and clearing every mark.</summary>
    public sealed class ViewingTests
    {
        // A white page with a red picture in its middle third.
        private static byte[] Pictured()
        {
            var red = new byte[8 * 8 * 4];
            for (int i = 0; i < red.Length; i += 4) (red[i], red[i + 1], red[i + 2], red[i + 3]) = (0, 0, 255, 255);
            var image = Placing.Image(new Picture(red, 8, 8), null);
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder().DrawImage(image, 204, 264, 204, 264));
            return builder.Build();
        }

        private static void FromTools(Phone phone, string row)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(row);
            phone.Settle();
        }

        private static Control Switch(Phone phone, string name) =>
            phone.App.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => AutomationProperties.GetName(b) == name);

        [Fact]
        public void InvertingKeepsPicturesUnlessAskedNot()
        {
            var file = PdfFile.Open(Pictured(), "x");
            var keep = Viewing.Pictures(file, 0);
            var only = Assert.Single(keep);
            Assert.Equal(new Rect(1 / 3.0, 1 / 3.0, 1 / 3.0, 1 / 3.0), only, new RectNear());
            var page = file.Render(0, 300, default);
            var turned = Viewing.Invert(page, keep);
            int corner = (10 * page.Width + 10) * 4, middle = (page.Height / 2 * page.Width + page.Width / 2) * 4;
            Assert.True(turned.Pixels[corner] < 20 && turned.Pixels[corner + 2] < 20);
            Assert.True(turned.Pixels[middle + 2] > 230 && turned.Pixels[middle] < 30);
            var all = Viewing.Invert(page, []);
            Assert.True(all.Pixels[middle + 2] < 30 && all.Pixels[middle] > 230);
        }

        [Theory]
        [InlineData("Dark")]
        [InlineData("98SE")]
        public Task InvertedPagesAreDrawnDark(string theme) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Picture.pdf", Pictured(), "key-picture").Picked);
            FromTools(phone, phone.App.Kit.W["DocInvertSetting"]);
            phone.Tap(Switch(phone, phone.App.Kit.W["DocInvertSetting"]));
            phone.Settle();
            Assert.True(Viewing.Inverted);
            phone.Picture($"invert-card-{theme}");
            phone.Key(Avalonia.Input.Key.Escape);
            phone.App.Viewer!.ShowPanel(false);
            phone.Settle();
            await phone.Done();
            phone.Settle();
            phone.Picture($"inverted-{theme}");
            var slot = phone.App.Viewer!.GetVisualDescendants().OfType<PageSlot>().First();
            var shown = Assert.IsType<Avalonia.Media.Imaging.WriteableBitmap>(slot.GetVisualDescendants().OfType<Image>().First().Source);
            using var buffer = shown.Lock();
            var corner = new byte[4];
            System.Runtime.InteropServices.Marshal.Copy(buffer.Address + 10 * buffer.RowBytes + 40, corner, 0, 4);
            Assert.True(corner[0] < 20 && corner[2] < 20, $"{corner[0]},{corner[2]}");
        });

        [Fact]
        public Task PicturesTooTurnsThePicturesAsWell() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Picture.pdf", Pictured(), "key-picture").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["DocInvertSetting"]);
            var images = Switch(phone, w["InvertImagesToo"]);
            Assert.False(images.IsEnabled);
            phone.Tap(Switch(phone, w["DocInvertSetting"]));
            Assert.True(images.IsEnabled);
            phone.Tap(images);
            Assert.True(Viewing.ImagesToo);
            phone.Picture("invert-card-images");
            phone.Key(Avalonia.Input.Key.Escape);
            phone.App.Viewer!.ShowPanel(false);
            phone.Settle();
            await phone.Done();
            phone.Settle();
            var slot = phone.App.Viewer!.GetVisualDescendants().OfType<PageSlot>().First();
            var shown = Assert.IsType<Avalonia.Media.Imaging.WriteableBitmap>(slot.GetVisualDescendants().OfType<Image>().First().Source);
            using var buffer = shown.Lock();
            var middle = new byte[4];
            System.Runtime.InteropServices.Marshal.Copy(buffer.Address + shown.PixelSize.Height / 2 * buffer.RowBytes + shown.PixelSize.Width / 2 * 4, middle, 0, 4);
            // Red turned to its opposite has all the green that red had none of.
            Assert.True(middle[1] > 230, $"{middle[0]},{middle[1]},{middle[2]}");
        });

        [Fact]
        public Task ANewBlankDocumentOpensUnsaved() => Phone.Run(async phone =>
        {
            phone.Settle();
            phone.Tap(phone.App.Kit.W["KS_NewBlank"]);
            phone.Settle();
            var blank = Assert.IsType<BlankPage>(phone.App.Front);
            var w = phone.App.Kit.W;
            phone.Choose(w.Short("Print_Paper"), "A4");
            phone.Choose(w.Short("Print_Orientation"), w["Print_Landscape"]);
            phone.Picture("blank-new");
            phone.Tap(phone.App.Kit.W["Lbl_New"]);
            await blank.Making;
            await phone.Done();
            var reading = phone.App.Reading!;
            Assert.True(reading.Changed);
            Assert.Equal(phone.App.Kit.W["Untitled"] + ".pdf", reading.File.Name);
            Assert.Single(reading.File.Pages);
            Assert.Equal(841.89, reading.File.Pages[0].Width, 1);
            Assert.Equal(595.28, reading.File.Pages[0].Height, 1);
        });

        [Fact]
        public Task ClearAllTakesEveryMarkButTheFields() => Phone.Run(async phone =>
        {
            var file = PdfFile.Open(Fixtures.Form(), "x");
            file = file.With(Marks.Note(file, 0, new Point(0.5, 0.5), "One", Colors.Red));
            file = file.With(Marks.Note(file, 0, new Point(0.3, 0.8), "Two", Colors.Blue));
            await phone.Open(new Disk("Form.pdf", file.Bytes, "key-form").Picked);
            Assert.Equal(2, Clearing.Marks(phone.App.Reading!.File).Count);
            FromTools(phone, phone.App.Kit.W["TT_ClearAnnotations"]);
            await phone.App.Viewer!.Marking;
            await phone.Done();
            var now = phone.App.Reading!.File;
            Assert.Empty(Clearing.Marks(now));
            Assert.NotEmpty(PdfFormWidgetReader.ReadPage(now.Document, 0));
            Assert.True(phone.App.Reading.CanUndo);
            FromTools(phone, phone.App.Kit.W["TT_ClearAnnotations"]);
            await phone.Done();
            Assert.Same(now, phone.App.Reading!.File);
        });

        private sealed class RectNear : IEqualityComparer<Rect>
        {
            public bool Equals(Rect a, Rect b) => Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(a.Width - b.Width) < 0.01 && Math.Abs(a.Height - b.Height) < 0.01;
            public int GetHashCode(Rect r) => 0;
        }
    }
}
