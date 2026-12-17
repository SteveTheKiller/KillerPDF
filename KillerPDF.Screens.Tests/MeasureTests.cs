using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Measuring on a page: the values as they read, and the measurement saved as other apps read it.</summary>
    public sealed class MeasureTests
    {
        // A 400 by 500 point part of the sheet, turned on its side: shown 500 points wide and 400 high.
        private static readonly PdfPageInformation Turned = PdfFile.Open(Fixtures.Blank(), "x").Info[0];
        private const double Wide = 500, High = 400;

        [Fact]
        public void ValuesReadInTheirUnitsOnATurnedPage()
        {
            var across = new Measurement(Measuring.Distance, [new(0.25, 0.5), new(0.75, 0.5)], "in", 1 / 72.0, 2);
            Assert.Equal(Wide / 2 / 72, across.Value(Turned), 6);
            Assert.Equal("3.47 in", across.Label(Turned, CultureInfo.InvariantCulture));
            var metric = across with { Unit = "mm", UnitsPerPoint = 25.4 / 72, Precision = 1 };
            Assert.Equal("88.2 mm", metric.Label(Turned, CultureInfo.InvariantCulture));
            var square = new Measurement(Measuring.Area, [new(0, 0), new(0.5, 0), new(0.5, 0.5), new(0, 0.5)], "in", 1 / 72.0, 2);
            Assert.Equal(Wide / 2 / 72 * (High / 2 / 72), square.Value(Turned), 6);
            var corner = new Measurement(Measuring.Angle, [new(0.5, 0), new(0, 0), new(0, 0.5)], "in", 1 / 72.0, 2);
            Assert.Equal(90, corner.Value(Turned), 6);
            var walk = new Measurement(Measuring.Perimeter, [new(0, 0), new(0.5, 0), new(0.5, 0.5)], "in", 1 / 72.0, 2);
            Assert.Equal((Wide + High) / 2 / 72, walk.Value(Turned), 6);
        }

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", null)]
        [InlineData("Dark", "HeIL")]
        public Task ADistanceIsSavedAsAMeasurement(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            var w = phone.App.Kit.W;
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(w["Rail_DocumentTools"]);
            phone.Tap(w["Lbl_Measure"]);
            phone.Settle();
            var measure = Assert.IsType<MeasurePage>(phone.App.Front);
            phone.Tap("in");
            for (int i = 0; i < 200 && phone.App.GetVisualDescendants().OfType<Image>().All(image => image.Source == null); i++) { await Task.Delay(25); phone.Settle(); }
            phone.Settle();
            var stage = phone.Bounds(phone.Named(w["Phone_MeasureHint"])!);
            double scale = Math.Min(stage.Width / Wide, stage.Height / High);
            var page = new Rect(stage.Center.X - Wide / 2 * scale, stage.Center.Y - High / 2 * scale, Wide * scale, High * scale);
            phone.Drag(new Point(page.X + page.Width * 0.25, page.Center.Y), new Point(page.X + page.Width * 0.75, page.Center.Y));
            Assert.Equal(Wide / 2 / 72, measure.Current.Value(Turned), 1);
            Assert.True(phone.Shows("3.4") || phone.Shows("3,4") || phone.Shows("3.5") || phone.Shows("3,5"));
            phone.Picture($"measure-{theme}-{language ?? "en"}");
            phone.Tap(w["Btn_OK"]);
            await measure.Saving;
            await phone.Done();
            var saved = Assert.Single(PdfMeasurementAnnotationReader.Read(phone.App.Reading!.File.Document));
            Assert.Equal(0, saved.PageIndex);
            if (language == null && theme == "Dark") { phone.Settle(); phone.Picture("measured"); }
        }, language: language);

        [Fact]
        public Task TapsMakeAnArea() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            var w = phone.App.Kit.W;
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(w["Rail_DocumentTools"]);
            phone.Tap(w["Lbl_Measure"]);
            phone.Settle();
            var measure = Assert.IsType<MeasurePage>(phone.App.Front);
            phone.Tap(w["Measure_Area"]);
            for (int i = 0; i < 200 && phone.App.GetVisualDescendants().OfType<Image>().All(image => image.Source == null); i++) { await Task.Delay(25); phone.Settle(); }
            phone.Settle();
            var stage = phone.Bounds(phone.Named(w["Phone_MeasureHint"])!);
            foreach (var (x, y) in new[] { (0.3, 0.3), (0.7, 0.3), (0.7, 0.7), (0.3, 0.7) })
                phone.TapAt(new Point(stage.X + stage.Width * x, stage.Y + stage.Height * y));
            Assert.Equal(4, measure.Current.Points.Count);
            Assert.True(measure.Current.Ready);
            phone.Picture("measure-area");
            phone.Tap(w["Btn_OK"]);
            await measure.Saving;
            await phone.Done();
            Assert.Single(PdfMeasurementAnnotationReader.Read(phone.App.Reading!.File.Document));
        });
    }
}
