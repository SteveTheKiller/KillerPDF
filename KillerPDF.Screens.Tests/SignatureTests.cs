using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Signatures drawn with a finger and pictures from the phone, put on a page where they are dragged.</summary>
    public sealed class SignatureTests
    {
        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task ADrawnSignatureIsKeptAndGoesWhereItIsDragged(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(Fixtures.Hand("Three.pdf", Fixtures.ThreePages()));
            var w = phone.App.Kit.W;
            string name = $"{theme}-{language ?? "en"}-{width}x{height}";
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(w["Rail_DocumentTools"]);
            phone.Tap(w["Lbl_Signature"]);
            Assert.IsType<SignaturesPage>(phone.App.Front);
            phone.Picture($"sig-none-{name}");

            phone.Tap(w["Sig_Create"]);
            var draw = Assert.IsType<SignaturesPage.DrawPage>(phone.App.Front);
            var pad = phone.Bounds(draw.Pad);
            Point At(double x, double y) => new(pad.X + pad.Width * x, pad.Y + pad.Height * y);
            phone.Drag(At(0.12, 0.7), At(0.2, 0.3), At(0.3, 0.75), At(0.42, 0.35), At(0.55, 0.7), At(0.7, 0.4), At(0.86, 0.6));
            phone.Drag(At(0.1, 0.82), At(0.9, 0.8));
            phone.Tap(w["Sig_ColorBlue"]);
            phone.Picture($"sig-draw-{name}");

            phone.Tap(w["Sig_SaveSig"]);
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            phone.Picture($"sig-place-{name}");
            var before = place.Part;
            // Dragged down and to the left, from inside the box.
            var stage = phone.Bounds(phone.Named(w["Phone_PlaceHint"])!);
            var middle = new Point(stage.Center.X, stage.Center.Y);
            phone.Drag(middle, middle + new Vector(-stage.Width * 0.15, stage.Height * 0.2));
            Assert.True(place.Part.Y > before.Y && place.Part.X < before.X);
            var part = place.Part;
            phone.Tap(w["Btn_OK"]);
            await place.Placing;
            await phone.Done();
            phone.Picture($"sig-placed-{name}");

            var reading = phone.App.Reading!;
            var stamp = Assert.Single(Marks.On(reading.File, reading.Page), m => m.Mark.Contents == "Signature");
            Assert.Equal(part.X, stamp.Shown.X, 2);
            Assert.Equal(part.Y, stamp.Shown.Y, 2);
            Assert.Equal(part.Width, stamp.Shown.Width, 2);
            Assert.True(reading.Changed);

            // Kept for next time.
            phone.App.Show(new SignaturesPage(phone.App));
            phone.Settle();
            phone.Picture($"sig-list-{name}");
            Assert.NotNull(phone.Named(w["Sig_RemoveSignature"]));
        }, width, height, language);

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public Task APictureGoesWhereItIsShownOnUprightAndTurnedPages(int page) => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Three.pdf", Fixtures.ThreePages()));
            var w = phone.App.Kit.W;
            phone.App.PickPicture = () => Task.FromResult<Picked?>(new Picked("Mark.png", () => Task.FromResult<Stream>(new MemoryStream(Png())), null));
            await PlacePage.Picture(phone.App);
            phone.Settle();
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            for (int i = 0; i < page; i++) phone.Tap(w["Kb_NextPage"]);
            Assert.Equal(page, place.Index);
            phone.Picture($"image-place-{page}");
            var part = place.Part;
            phone.Tap(w["Btn_OK"]);
            await place.Placing;
            await phone.Done();
            phone.Picture($"image-placed-{page}");

            var file = phone.App.Reading!.File;
            // The picture is drawn on the page, red in the middle of where it was put.
            var drawn = file.Render(page, 400, CancellationToken.None);
            int x = (int)((part.X + part.Width / 2) * drawn.Width), y = (int)((part.Y + part.Height / 2) * drawn.Height);
            int at = (y * drawn.Width + x) * 4;
            Assert.True(drawn.Pixels[at + 2] > 200 && drawn.Pixels[at + 1] < 60 && drawn.Pixels[at] < 60, $"BGR {drawn.Pixels[at]},{drawn.Pixels[at + 1]},{drawn.Pixels[at + 2]} at {x},{y}");
            var stamp = Assert.Single(Marks.On(file, page), m => m.Mark.Contents == "Markup");
            Assert.Equal(part.X, stamp.Shown.X, 2);
            Assert.Equal(part.Y, stamp.Shown.Y, 2);
            Assert.Equal(part.Width, stamp.Shown.Width, 2);
            Assert.Equal(part.Height, stamp.Shown.Height, 2);
        });

        [Fact]
        public Task APictureTooBigIsMadeSmallerAndKeepsItsSeeThroughParts() => Phone.Run(_ =>
        {
            var picture = new TestHost().Decode(Png(4000, 1000));
            Assert.NotNull(picture);
            Assert.Equal(Host.Largest, picture.Width);
            Assert.Equal(750, picture.Height);
            // The corner is see-through, the middle is solid red.
            Assert.Equal(0, picture.Pixels[3]);
            int middle = (picture.Height / 2 * picture.Width + picture.Width / 2) * 4;
            Assert.Equal((byte)0, picture.Pixels[middle]);
            Assert.Equal((byte)255, picture.Pixels[middle + 2]);
            Assert.Equal((byte)255, picture.Pixels[middle + 3]);
        });

        // A red disc on nothing, as a PNG.
        private static byte[] Png(int width = 400, int height = 300)
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            using (var context = bitmap.CreateDrawingContext())
                context.DrawEllipse(Brushes.Red, new Avalonia.Media.Pen(Brushes.Black, 6), new Point(width / 2.0, height / 2.0), width / 2.0 - 8, height / 2.0 - 8);
            using var into = new MemoryStream();
            bitmap.Save(into, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            return into.ToArray();
        }
    }
}
