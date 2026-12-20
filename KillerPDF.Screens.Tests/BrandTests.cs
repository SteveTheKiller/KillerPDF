using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The app's icon and name side by side, measured by what is drawn instead of the room it takes.</summary>
    public sealed class BrandTests
    {
        private const double Scale = 4;

        [Fact]
        public Task TheNameStandsLevelWithTheIconInThePanel() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Brand.pdf", Fixtures.Sized(1), "key-brand").Picked);
            phone.App.Viewer!.ShowPanel(true);
            await phone.Done();
            phone.Picture("brand-panel");
            Check(phone.Find(phone.App.Kit.W.Name("TT_About")));
        });

        [Fact]
        public Task TheNameStandsLevelWithTheIconInAbout() => Phone.Run(phone =>
        {
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            phone.Picture("brand-about");
            Check(phone.App.Front!);
        });

        // Drawn alone on nothing, so every pixel that is not clear is the icon or a letter.
        private static void Check(Visual within)
        {
            var name = within.GetVisualDescendants().OfType<TextBlock>().First(t => t.Inlines is { Count: 2 });
            var brand = (StackPanel)name.Parent!;
            var icon = brand.Children.OfType<Image>().Single();
            var size = new PixelSize((int)(brand.Bounds.Width * Scale), (int)(brand.Bounds.Height * Scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * Scale, 96 * Scale));
            bitmap.Render(brand);
            var bytes = new byte[size.Width * size.Height * 4];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { pin.Free(); }

            int edge = (int)((icon.Bounds.Right + name.Bounds.Left) / 2 * Scale);
            var (iconTop, iconBottom) = Rows(0, edge);
            var (nameTop, nameBottom) = Rows(edge, size.Width);
            double letter = name.Inlines![0].FontSize;
            int left = (int)(name.Bounds.Left * Scale);
            var (killTop, baseline) = Rows(left, left + (int)(letter * 0.45 * Scale));   // the K alone
            string measured = $"icon {iconTop:0.##} to {iconBottom:0.##}, K {killTop:0.##} to {baseline:0.##}, name {nameTop:0.##} to {nameBottom:0.##}";
            Assert.True(Math.Abs((iconTop + iconBottom) - (killTop + baseline)) / 2 <= 0.75, "the middles differ: " + measured);
            Assert.True(iconBottom - baseline >= letter * 0.5, "the icon does not hang below the name: " + measured);
            Assert.True(iconBottom - iconTop >= nameBottom - nameTop, "the icon is smaller than the name: " + measured);
            // From the top of the F to the end of the D's drip, 34 units at a name of 20.
            Assert.True(nameBottom - nameTop >= letter * 1.65, "the name is cut off: " + measured);

            (double Top, double Bottom) Rows(int from, int to)
            {
                var drawn = Enumerable.Range(0, size.Height).Where(y => Enumerable.Range(from, to - from).Any(x => bytes[(y * size.Width + x) * 4 + 3] > 60)).ToList();
                return (drawn[0] / Scale, (drawn[^1] + 1) / Scale);
            }
        }
    }
}
