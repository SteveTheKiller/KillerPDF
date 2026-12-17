using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    internal enum Measuring { Distance, Perimeter, Area, Angle }

    /// <summary>What a measurement is: its kind, its points as parts of the page as it is shown, and its
    /// unit, worked out in the page's own points so a turned page measures the same.</summary>
    internal sealed record Measurement(Measuring Kind, IReadOnlyList<Point> Points, string Unit, double UnitsPerPoint, int Precision)
    {
        internal int Fewest => Kind switch { Measuring.Distance or Measuring.Perimeter => 2, _ => 3 };

        internal bool Ready => Points.Count >= Fewest && (Kind != Measuring.Distance || Points.Count == 2);

        internal static IReadOnlyList<PdfPoint> OnPage(PdfPageInformation page, IReadOnlyList<Point> points) =>
            [.. points.Select(p => Marks.ToPage(page, p))];

        /// <summary>Its value: units, square units, or degrees.</summary>
        internal double Value(PdfPageInformation page)
        {
            var p = OnPage(page, Points);
            return Kind switch
            {
                Measuring.Distance or Measuring.Perimeter => Length(p) * UnitsPerPoint,
                Measuring.Area => Math.Abs(SignedArea(p)) * UnitsPerPoint * UnitsPerPoint,
                _ => p.Count >= 3 ? Degrees(p[0], p[1], p[2]) : 0,
            };
        }

        internal string Label(PdfPageInformation page, CultureInfo culture) => Kind switch
        {
            Measuring.Area => MeasurementUnits.FormatArea(Value(page), Unit, Precision, culture),
            Measuring.Angle => MeasurementUnits.FormatAngle(Value(page), culture),
            _ => MeasurementUnits.FormatLength(Value(page), Unit, Precision, culture),
        };

        private static double Length(IReadOnlyList<PdfPoint> p)
        {
            double length = 0;
            for (int i = 1; i < p.Count; i++) length += Math.Sqrt(Math.Pow(p[i].X - p[i - 1].X, 2) + Math.Pow(p[i].Y - p[i - 1].Y, 2));
            return length;
        }

        private static double SignedArea(IReadOnlyList<PdfPoint> p)
        {
            double sum = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var (a, b) = (p[i], p[(i + 1) % p.Count]);
                sum += a.X * b.Y - b.X * a.Y;
            }
            return sum / 2;
        }

        private static double Degrees(PdfPoint first, PdfPoint corner, PdfPoint second)
        {
            double a = Math.Atan2(first.Y - corner.Y, first.X - corner.X), b = Math.Atan2(second.Y - corner.Y, second.X - corner.X);
            double degrees = Math.Abs(a - b) * 180 / Math.PI;
            return degrees > 180 ? 360 - degrees : degrees;
        }

        /// <summary>The measurement written as the dimension line, polyline, polygon or angle Acrobat reads,
        /// as the Windows app writes it.</summary>
        internal byte[] Write(PdfFile file, int index, CultureInfo culture)
        {
            var page = file.Info[index];
            var p = OnPage(page, Points);
            string label = Label(page, culture);
            var profile = new PdfMeasurementProfile(Scale ?? MeasurementUnits.ActualSizeText(Unit), UnitsPerPoint, Unit, Math.Clamp(Precision, 0, 12));
            var caption = new PdfMeasurementCaption(Middle(p), 10) { Turn = page.Rotation };
            var red = new PdfRgbColor(0.86, 0.15, 0.15);
            var editor = new PdfIncrementalAnnotationEditor(file.Document);
            switch (Kind)
            {
                case Measuring.Distance:
                    editor.AddDistanceMeasurement(index, p[0], p[1], profile, red, 1, 1, label, caption: caption);
                    break;
                case Measuring.Perimeter:
                    editor.AddPolyline(index, p, red, 1, 1, label, intent: PdfVertexAnnotationIntent.Dimension, measurement: profile, caption: caption);
                    break;
                case Measuring.Area:
                    editor.AddPolygon(index, p, red, null, 1, 1, label, intent: PdfVertexAnnotationIntent.Dimension, measurement: profile, caption: caption);
                    break;
                default:
                    editor.AddAngleMeasurement(index, p[0], p[1], p[2], red, 1, 1, 1, label, caption: caption);
                    break;
            }
            return editor.Build();
        }

        /// <summary>The page's own scale name, when it has one.</summary>
        internal string? Scale { get; init; }

        // Where its label goes: the middle of its points, or inside an angle.
        private static PdfPoint Middle(IReadOnlyList<PdfPoint> p) => new(p.Average(q => q.X), p.Average(q => q.Y));
    }

    /// <summary>Measure: distance, perimeter, area and angle, tapped onto the page and saved as measurements
    /// other PDF apps read. A page with a drawing scale measures by it; others at actual size.</summary>
    internal sealed class MeasurePage : Page
    {
        private const string UnitSetting = "MeasureUnit";
        private readonly int _index;
        private readonly PdfPageInformation _info;
        private readonly Image _image = new() { Stretch = Stretch.Uniform };
        private readonly Panel _stage = new() { Background = Brushes.Transparent, ClipToBounds = true };
        private readonly Polyline _line = new() { StrokeThickness = 2, IsHitTestVisible = false };
        private readonly Canvas _marks = new() { IsHitTestVisible = false };
        private readonly TextBlock _value;
        private readonly UniformGrid _kinds = new() { Columns = 4, Rows = 1 };
        private readonly Border _units;
        private readonly List<Point> _points = [];
        private readonly (double UnitsPerPoint, string Unit, string Name)? _scale;
        private Measuring _kind = Measuring.Distance;
        private string _unit;
        private Picture? _page;
        private bool _dragging;

        internal MeasurePage(AppView app) : base(app)
        {
            var reading = app.Reading!;
            _index = reading.Page;
            _info = reading.File.Info[_index];
            _scale = ScaleOf(reading.File, _index);
            bool metric;
            try { metric = new RegionInfo(App.Host.Region.Name).IsMetric; }
            catch (ArgumentException) { metric = false; }
            string fallback = MeasurementUnits.DefaultUnitId(metric);
            _unit = Settings.Get(UnitSetting) is { } kept && MeasurementUnits.Offered.Any(u => u.Id == kept) ? kept : _scale?.Unit ?? fallback;
            _value = K.Text("", 22);
            _value.HorizontalAlignment = HorizontalAlignment.Center;
            _value.Margin = new(0, 4, 0, 4);
            // A number and its unit read the same way in every language.
            _value.FlowDirection = FlowDirection.LeftToRight;
            Avalonia.Automation.AutomationProperties.SetLiveSetting(_value, Avalonia.Automation.AutomationLiveSetting.Polite);
            _line.Stroke = K.P["PrimaryBrush"];
            _marks.Children.Add(_line);
            _stage.Children.Add(_image);
            _stage.Children.Add(_marks);
            _stage.Margin = new(12, 0);
            _stage.FlowDirection = FlowDirection.LeftToRight;
            _stage.PointerPressed += Pressed;
            _stage.PointerMoved += Moved;
            _stage.PointerReleased += (_, e) => { _dragging = false; e.Pointer.Capture(null); };
            _stage.SizeChanged += (_, _) => Show();
            Avalonia.Automation.AutomationProperties.SetName(_stage, W["Phone_MeasureHint"]);
            var hint = K.Text(W["Phone_MeasureHint"], 14, "MutedTextBrush");
            var scale = K.Text(W.Of("Measure_Scale", _scale?.Name ?? W["Measure_ActualSize"]), 13, "DimTextBrush");
            _units = Pick(W.Short("Crop_Units"), () => UnitName(_unit), () => MeasurementUnits.Offered.Select(unit => (UnitName(unit.Id), unit.Id == _unit, (Action)(() =>
            {
                _unit = unit.Id;
                Settings.Set(UnitSetting, unit.Id);
                Show();
            }))));
            var top = new StackPanel { Margin = new(18, 0, 18, 4), Spacing = 6, Children = { _kinds, _units, hint, scale, _value } };
            var undo = K.IconButton("undo", W["Lbl_Undo"], () => { if (_points.Count > 0) _points.RemoveAt(_points.Count - 1); Show(); }, 20);
            var clear = K.IconButton("trash", W["Redact_Clear"], () => { _points.Clear(); Show(); }, 20);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 24, Margin = new(0, 4, 0, 8), Children = { undo, clear } };
            var body = new Grid { RowDefinitions = new("Auto,*,Auto"), Children = { top, _stage, tools } };
            Grid.SetRow(_stage, 1);
            Grid.SetRow(tools, 2);
            Child = Titled(W["Lbl_Measure"], body, K.Act("tick", W["Btn_OK"], () => _ = Save()), scrolls: false);
            Choices();
            _ = Load(reading.File);
        }

        /// <summary>Done when the measurement is on the page.</summary>
        internal Task Saving { get; private set; } = Task.CompletedTask;

        internal Measurement Current => new(_kind, [.. _points], _unit, UnitsPerPoint, MeasurementUnits.DefaultPrecision(_unit)) { Scale = _scale?.Name };

        private double UnitsPerPoint => _scale is { } s && MeasurementUnits.CanConvert(s.Unit)
            ? MeasurementUnits.ConvertScale(s.UnitsPerPoint, s.Unit, _unit)
            : MeasurementUnits.ActualSizeUnitsPerPoint(_unit);

        // The drawing scale saved for the whole page, if there is one.
        private static (double, string, string)? ScaleOf(PdfFile file, int index)
        {
            try
            {
                var found = PdfMeasurementAnnotationReader.ReadPageScales(file.Document)
                    .FirstOrDefault(a => a.PageIndex == index && a.Region == null) ?? PdfMeasurementAnnotationReader.ReadPageScales(file.Document)
                    .FirstOrDefault(a => a.PageIndex == null);
                if (found?.Profile is { } p && MeasurementUnits.CanConvert(p.UnitSymbol)) return (p.UnitsPerPoint, p.UnitSymbol, p.Name);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            return null;
        }

        private async Task Load(PdfFile file)
        {
            try
            {
                _page = await Task.Run(() => file.Render(_index, 900, default));
                _image.Source = ScanPage.Show(_page);
                Show();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
        }

        private string UnitName(string id) => W["Measure_Unit_" + id.Replace("-", "", StringComparison.Ordinal)];

        private void Choices()
        {
            _kinds.Children.Clear();
            foreach (var kind in Enum.GetValues<Measuring>())
                _kinds.Children.Add(Tool(kind.ToString().ToLowerInvariant(), W["Measure_" + kind], kind == _kind, () =>
                {
                    _kind = kind;
                    _points.Clear();
                    Choices();
                    Show();
                }));
            _units.IsVisible = _kind != Measuring.Angle;
        }

        private Rect Shown()
        {
            var room = _stage.Bounds.Size;
            if (_page is not { } page || room.Width <= 0 || room.Height <= 0) return default;
            double scale = Math.Min(room.Width / page.Width, room.Height / page.Height);
            double w = page.Width * scale, h = page.Height * scale;
            return new Rect((room.Width - w) / 2, (room.Height - h) / 2, w, h);
        }

        private static Point At(Rect shown, Point p) => new(shown.X + p.X * shown.Width, shown.Y + p.Y * shown.Height);

        private void Show()
        {
            var shown = Shown();
            while (_marks.Children.Count > 1) _marks.Children.RemoveAt(1);
            var at = _points.Select(p => At(shown, p)).ToList();
            if (_kind == Measuring.Area && at.Count > 2) at.Add(at[0]);
            _line.Points = shown.Width > 0 ? at : [];
            if (shown.Width > 0)
                foreach (var p in _points.Select(p => At(shown, p)))
                {
                    var dot = new Ellipse { Width = 14, Height = 14, Fill = K.P["PrimaryBrush"], Stroke = Brushes.White, StrokeThickness = 2 };
                    Canvas.SetLeft(dot, p.X - 7);
                    Canvas.SetTop(dot, p.Y - 7);
                    _marks.Children.Add(dot);
                }
            var now = Current;
            _value.Text = now.Points.Count >= now.Fewest ? now.Label(_info, App.Host.Region) : " ";
        }

        private void Pressed(object? sender, PointerPressedEventArgs e)
        {
            var shown = Shown();
            if (shown.Width <= 0) return;
            var at = Part(shown, e.GetPosition(_stage));
            if (_kind == Measuring.Distance)
            {
                // Its far end goes where the second tap is; a drag pulls it out from the first. A tap after
                // both ends are down starts again.
                if (_points.Count == 2 && _points[0] == _points[1]) _points[1] = at;
                else
                {
                    _points.Clear();
                    _points.AddRange([at, at]);
                }
            }
            else
            {
                if (_kind == Measuring.Angle && _points.Count >= 3) _points.Clear();
                _points.Add(at);
            }
            _dragging = true;
            e.Pointer.Capture(_stage);
            Show();
            e.Handled = true;
        }

        private void Moved(object? sender, PointerEventArgs e)
        {
            if (!_dragging || _points.Count == 0) return;
            var shown = Shown();
            if (shown.Width <= 0) return;
            _points[^1] = Part(shown, e.GetPosition(_stage));
            Show();
        }

        private static Point Part(Rect shown, Point at) =>
            new(Math.Clamp((at.X - shown.X) / shown.Width, 0, 1), Math.Clamp((at.Y - shown.Y) / shown.Height, 0, 1));

        private async Task Save()
        {
            var now = Current;
            if (App.Viewer is not { } viewer || !now.Ready || now.Value(_info) <= 0) return;
            App.Close(this);
            var culture = App.Host.Region;
            int index = _index;
            Saving = viewer.Change(file => now.Write(file, index, culture));
            await Saving;
        }
    }
}
