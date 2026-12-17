using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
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
            var measure = await Measure(phone);
            phone.Choose(w.Short("Crop_Units"), w["Measure_Unit_in"]);
            var page = Page(phone);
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
            var measure = await Measure(phone);
            phone.Tap(w["Measure_Area"]);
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

        [Theory]
        [InlineData("Measure_Perimeter", PdfMeasurementKind.Perimeter, 6.25)]
        [InlineData("Measure_Angle", PdfMeasurementKind.Angle, 90)]
        public Task ThreeTapsMakeAPerimeterOrAnAngle(string tool, PdfMeasurementKind kind, double value) => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            var w = phone.App.Kit.W;
            var measure = await Measure(phone);
            if (kind != PdfMeasurementKind.Angle) phone.Choose(w.Short("Crop_Units"), w["Measure_Unit_in"]);
            phone.Tap(w[tool]);
            // Up the left side and across the top: 200 points and then 250, with a square corner between.
            var page = Page(phone);
            foreach (var (x, y) in new[] { (0.25, 0.75), (0.25, 0.25), (0.75, 0.25) })
                phone.TapAt(new Point(page.X + page.Width * x, page.Y + page.Height * y));
            Assert.InRange(measure.Current.Value(Turned), value * 0.98, value * 1.02);
            if (kind == PdfMeasurementKind.Angle) Assert.False(phone.Named(w.Short("Crop_Units") + ", " + w["Measure_Unit_in"])?.IsEffectivelyVisible ?? false);
            phone.Tap(w["Btn_OK"]);
            await measure.Saving;
            await phone.Done();
            Assert.Equal(kind, Assert.Single(PdfMeasurementAnnotationReader.Read(phone.App.Reading!.File.Document)).Kind);
        });

        [Fact]
        public Task TheChosenUnitIsKeptForNextTime() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Blank.pdf", Fixtures.Blank(), "key-blank").Picked);
            var w = phone.App.Kit.W;
            var measure = await Measure(phone);
            phone.Choose(w.Short("Crop_Units"), w["Measure_Unit_cm"]);
            Assert.Equal("cm", measure.Current.Unit);
            phone.Key(Avalonia.Input.Key.Escape);
            phone.Settle();
            var again = await Measure(phone);
            Assert.NotSame(measure, again);
            Assert.Equal("cm", again.Current.Unit);
            Assert.NotNull(phone.Named(w.Short("Crop_Units") + ", " + w["Measure_Unit_cm"]));
        });

        [Fact]
        public Task APageScaleMeasuresInItsOwnUnits() => Phone.Run(async phone =>
        {
            byte[] plan = new PdfIncrementalAnnotationEditor(PdfDocument.Open(Fixtures.Blank()))
                .SetPageMeasurementScale(0, new PdfMeasurementProfile("1 in = 10 ft", 10.0 / 72, "ft", 2)).Build();
            await phone.Open(new Disk("Plan.pdf", plan, "key-plan").Picked);
            var w = phone.App.Kit.W;
            var measure = await Measure(phone);
            Assert.True(phone.Shows("1 in = 10 ft"));
            Assert.Equal("ft", measure.Current.Unit);
            var page = Page(phone);
            phone.Drag(new Point(page.X + page.Width * 0.25, page.Center.Y), new Point(page.X + page.Width * 0.75, page.Center.Y));
            // Half of 500 points is 3.47 inches on paper, and 34.7 feet at this scale.
            Assert.InRange(measure.Current.Value(Turned), 34.0, 35.4);
            phone.Tap(w["Btn_OK"]);
            await measure.Saving;
            await phone.Done();
            var saved = Assert.Single(PdfMeasurementAnnotationReader.Read(phone.App.Reading!.File.Document));
            Assert.Equal("1 in = 10 ft", saved.Profile!.Name);
            Assert.Equal("ft", saved.Profile.UnitSymbol);
        });

        // Measure from Document tools, once the page is drawn.
        private static async Task<MeasurePage> Measure(Phone phone)
        {
            var w = phone.App.Kit.W;
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(w["Rail_DocumentTools"]);
            phone.Tap(w["Lbl_Measure"]);
            phone.Settle();
            var measure = Assert.IsType<MeasurePage>(phone.App.Front);
            for (int i = 0; i < 200 && phone.App.GetVisualDescendants().OfType<Image>().All(image => image.Source == null); i++) { await Task.Delay(25); phone.Settle(); }
            phone.Settle();
            return measure;
        }

        // Where the turned page is drawn on the screen.
        private static Rect Page(Phone phone)
        {
            var stage = phone.Bounds(phone.Named(phone.App.Kit.W["Phone_MeasureHint"])!);
            double scale = Math.Min(stage.Width / Wide, stage.Height / High);
            return new Rect(stage.Center.X - Wide / 2 * scale, stage.Center.Y - High / 2 * scale, Wide * scale, High * scale);
        }
    }
}
