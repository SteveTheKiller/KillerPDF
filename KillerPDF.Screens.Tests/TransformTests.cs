using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Crop and Transform: what each does to the pages, and that a turn or a resize keeps the words as
    /// words while the picture settings make the page a picture.</summary>
    public sealed class TransformTests
    {
        private static TextBox Box(Phone phone, string name) =>
            phone.App.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == name);

        private static void Press(Phone phone, string name) =>
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == name));

        private static void FromTools(Phone phone, string row)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(row);
            phone.Settle();
        }

        private static string Text(PdfFile file, int page) => new PdfPageContentReader(file.Document).Read(page).Text;

        private static Control Switch(Phone phone, string name) =>
            phone.App.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => AutomationProperties.GetName(b) == name);

        // Red at a place on a drawn page, measured from the page's left and bottom edges in points.
        private static bool Red(Picture page, double x, double y)
        {
            int at = ((int)(page.Height * (1 - y / 792)) * page.Width + (int)(page.Width * x / 612)) * 4;
            return page.Pixels[at + 2] > 150 && page.Pixels[at] < 80;
        }

        private static async Task Transform(Phone phone, bool asks = false, string? picture = null)
        {
            var transform = Assert.IsType<TransformPage>(phone.App.Front);
            if (picture != null) phone.Picture(picture);
            var before = phone.App.Reading!.File;
            Press(phone, phone.App.Kit.W["Tf_Apply"]);
            phone.Settle();
            if (asks)
            {
                for (int i = 0; i < 200 && phone.App.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == phone.App.Kit.W["Tf_Apply"]) < 2; i++)
                { await Task.Delay(25); phone.Settle(); }
                if (picture != null) phone.Picture(picture + "-ask");
                Press(phone, phone.App.Kit.W["Tf_Apply"]);
            }
            for (int i = 0; i < 200 && ReferenceEquals(transform.Transforming, Task.CompletedTask); i++) { await Task.Delay(25); phone.Settle(); }
            await transform.Transforming;
            await phone.Done();
            phone.Settle();
            Assert.NotSame(before, phone.App.Reading!.File);
        }

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("Dark", "HeIL")]
        public Task CropCutsEveryPageInTheRangeAlike(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(3), "key-words").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Lbl_Crop"]);
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            Assert.Equal(new Rect(0.05, 0.05, 0.9, 0.9), place.Part);
            Box(phone, w["Crop_Pages"]).Text = "1-2";
            phone.Settle();
            phone.Picture($"crop-{language ?? "en"}");
            phone.Tap(w["Btn_OK"]);
            await place.Placing;
            await phone.Done();
            Assert.Empty(phone.Host.Problems);
            var file = phone.App.Reading!.File;
            for (int page = 0; page < 2; page++)
            {
                Assert.Equal(612 * 0.9, file.Pages[page].Width, 1);
                Assert.Equal(792 * 0.9, file.Pages[page].Height, 1);
            }
            Assert.Equal(612, file.Pages[2].Width, 1);
            Assert.Contains("Plain words", Text(file, 0));
            if (language == null) { phone.Settle(); phone.Picture("cropped"); }
        }, language: language);

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", null)]
        [InlineData("Dark", "HeIL")]
        public Task AQuarterTurnKeepsTheWords(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(2), "key-words").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Tf_Suffix"]);
            phone.Tap(w["Ctx_RotateCWShort"]);
            phone.Settle();
            Assert.Equal(90, Assert.IsType<TransformPage>(phone.App.Front).Current.Angle);
            await Transform(phone, picture: $"transform-{theme}-{language ?? "en"}");
            var file = phone.App.Reading!.File;
            Assert.Equal(792, file.Pages[0].Width, 1);
            Assert.Equal(612, file.Pages[0].Height, 1);
            Assert.Equal(612, file.Pages[1].Width, 1);
            Assert.Contains("Plain words fill the rest", Text(file, 0));
            Assert.True(phone.App.Reading.CanUndo);
            if (language == null && theme == "Dark") phone.Picture("transformed");
        }, language: language);

        [Fact]
        public Task HalfSizeShrinksThePagesInTheRange() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Words.pdf", Fixtures.Worded(3), "key-words").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Tf_Suffix"]);
            phone.Choose(w.Short("Tf_Size"), "50%");
            Box(phone, w["Crop_Pages"]).Text = "2-3";
            await Transform(phone);
            var file = phone.App.Reading!.File;
            Assert.Equal(612, file.Pages[0].Width, 1);
            Assert.Equal(306, file.Pages[1].Width, 1);
            Assert.Equal(396, file.Pages[2].Height, 1);
            Assert.Contains("Plain words", Text(file, 2));
        });

        [Fact]
        public Task GrayscaleMakesThePageAGrayPicture() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Shapes.pdf", Fixtures.ThreePages(), "key-shapes").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Tf_Suffix"]);
            phone.Choose(w.Short("Tf_ColorMode"), w["Tf_Grayscale"]);
            phone.Settle();
            await Transform(phone, asks: true, picture: "transform-gray");
            var file = phone.App.Reading!.File;
            Assert.DoesNotContain("HHHH", Text(file, 0));
            Assert.Equal(612, file.Pages[0].Width, 1);
            Assert.Equal(792, file.Pages[0].Height, 1);
            // The red box is gray now; the next page keeps its blue.
            var page = file.Render(0, 306, default);
            int at = ((int)(page.Height * (1 - 660.0 / 792)) * page.Width + (int)(page.Width * 172.0 / 612)) * 4;
            Assert.Equal(page.Pixels[at], page.Pixels[at + 2]);
            Assert.True(page.Pixels[at] < 200);
            var next = file.Render(1, 300, default);
            int middle = (next.Height / 2 * next.Width + next.Width / 2) * 4;
            Assert.True(next.Pixels[middle] > 150 && next.Pixels[middle + 2] < 80);
        });

        [Fact]
        public Task AFlipMirrorsThePageAndKeepsTheWords() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Shapes.pdf", Fixtures.ThreePages(), "key-shapes").Picked);
            var w = phone.App.Kit.W;
            Assert.True(Red(phone.App.Reading!.File.Render(0, 306, default), 172, 660));
            FromTools(phone, w["Tf_Suffix"]);
            phone.Tap(Switch(phone, w["Tf_FlipH"]));
            Assert.True(Assert.IsType<TransformPage>(phone.App.Front).Current.FlipH);
            Box(phone, w["Crop_Pages"]).Text = "1";
            await Transform(phone);
            var file = phone.App.Reading!.File;
            var page = file.Render(0, 306, default);
            Assert.True(Red(page, 612 - 172, 660));
            Assert.False(Red(page, 172, 660));
            Assert.Contains("HHHH", Text(file, 0));
        });

        [Fact]
        public Task ASetResolutionAndJpegMakeThePageAJpegPicture() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Shapes.pdf", Fixtures.ThreePages(), "key-shapes").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Tf_Suffix"]);
            phone.Tap(Switch(phone, w["Tf_SetDpi"]));
            phone.Choose(w.Short("ExportImg_Dpi"), "72");
            phone.Tap(Switch(phone, w["Tf_UseJpeg"]));
            var shape = Assert.IsType<TransformPage>(phone.App.Front).Current;
            Assert.Equal(72, shape.Dpi);
            Assert.True(shape.UseJpeg);
            Box(phone, w["Crop_Pages"]).Text = "1";
            await Transform(phone, asks: true, picture: "transform-jpeg");
            var file = phone.App.Reading!.File;
            Assert.DoesNotContain("HHHH", Text(file, 0));
            var image = Assert.Single(new PdfPageContentReader(file.Document).Read(0).GetImages());
            Assert.Equal(72, image.HorizontalDpi!.Value, 0);
            Assert.Contains("/DCTDecode", System.Text.Encoding.Latin1.GetString(file.Bytes));
            // Out of the range, the next page is left as it was drawn.
            Assert.Empty(new PdfPageContentReader(file.Document).Read(1).GetImages());
        });

        [Fact]
        public Task CornersStraightenAPage() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Shapes.pdf", Fixtures.ThreePages(), "key-shapes").Picked);
            var w = phone.App.Kit.W;
            FromTools(phone, w["Tf_Suffix"]);
            var transform = Assert.IsType<TransformPage>(phone.App.Front);
            for (int i = 0; i < 200 && phone.App.GetVisualDescendants().OfType<Image>().All(image => image.Source == null); i++) { await Task.Delay(25); phone.Settle(); }
            phone.Tap(w["Tf_CorrectPerspective"]);
            phone.Settle();
            var corners = Assert.IsType<CornersPage>(phone.App.Front);
            // The top left corner pulled in toward the middle.
            var stage = phone.Bounds(phone.Named(w["Tf_PerspectiveHint"])!);
            double scale = Math.Min(stage.Width / 612, stage.Height / 792);
            var page = new Rect(stage.Center.X - 306 * scale, stage.Center.Y - 396 * scale, 612 * scale, 792 * scale);
            phone.Drag(page.TopLeft + new Vector(2, 2), page.TopLeft + new Vector(page.Width * 0.2, page.Height * 0.1));
            Assert.True(corners.Corners[0].X > 0.15 && corners.Corners[0].Y > 0.05, $"{corners.Corners[0]}");
            phone.Picture("transform-corners");
            phone.Tap(w["Btn_OK"]);
            phone.Settle();
            Assert.Same(transform, phone.App.Front);
            Assert.NotNull(transform.Current.Corners);
            Assert.True(transform.Current.Pictures);
            await Transform(phone, asks: true);
            Assert.DoesNotContain("HHHH", Text(phone.App.Reading!.File, 0));
        });

        [Fact]
        public Task ALockedFileKeepsItsPasswordWhenTurned() => Phone.Run(async phone =>
        {
            phone.Host.Next = new Disk("Locked.pdf", Fixtures.ThreePages(password: Fixtures.Locked), "key-locked").Picked;
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_Open"));
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((TextBox)phone.Named("Password")!).Text = "hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await phone.Done();
            FromTools(phone, phone.App.Kit.W["Tf_Suffix"]);
            phone.Tap(phone.App.Kit.W["Ctx_RotateCWShort"]);
            await Transform(phone);
            byte[] bytes = phone.App.Reading!.File.Bytes;
            Assert.True(PdfDocument.Open(bytes).IsEncrypted);
            var opened = PdfFile.Open(bytes, "x", "hunter2");
            Assert.Equal(792, opened.Pages[0].Width, 1);
            Assert.Contains("HHHH", Text(opened, 0));
        });

        [Fact]
        public void CropSetsTheBoxOnATurnedPageAsItIsShown()
        {
            var file = PdfFile.Open(Fixtures.ThreePages(), "x");
            // The third page is turned a quarter; its top strip as shown is its left strip on the sheet.
            byte[] bytes = Cropping.Write(file, [0, 2], new Rect(0, 0, 1, 0.5), out int count)!;
            Assert.Equal(2, count);
            var cropped = PdfFile.Open(bytes, "x");
            Assert.Equal(612, cropped.Pages[0].Width, 1);
            Assert.Equal(396, cropped.Pages[0].Height, 1);
            Assert.Equal(792, cropped.Pages[2].Width, 1);
            Assert.Equal(306, cropped.Pages[2].Height, 1);
        }

        [Fact]
        public void LevelsAndColorWorkOnEveryPixel()
        {
            var picture = new Picture([10, 120, 250, 255, 200, 200, 200, 255], 2, 1);
            var stretched = new Shape(Black: 64, White: 192).Adjusted(picture);
            Assert.Equal([0, 112, 255, 255, 255, 255, 255, 255], stretched.Pixels);
            var gray = new Shape(Look: ScanLook.Gray).Adjusted(picture);
            Assert.Equal(gray.Pixels[0], gray.Pixels[2]);
            var black = new Shape(Look: ScanLook.BlackWhite, Threshold: 160).Adjusted(picture);
            Assert.Equal([0, 0, 0, 255, 255, 255, 255, 255], black.Pixels);
        }
    }
}
