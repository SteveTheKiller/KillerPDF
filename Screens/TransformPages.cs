using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Writing;

namespace KillerPDF.Screens
{
    /// <summary>Crop: a box dragged over the page, put on it or on other pages at the same place.</summary>
    internal static class Cropping
    {
        internal static void Show(AppView app)
        {
            if (app.Reading is not { } reading) return;
            var w = app.Kit.W;
            var pages = app.Kit.Box("");
            pages.PlaceholderText = w["Crop_RangeTip"];
            Avalonia.Automation.AutomationProperties.SetName(pages, w["Crop_Pages"]);
            // Read as it is typed: the crop is written away from the screen, where the box can't be read.
            string range = "";
            pages.TextChanged += (_, _) => range = pages.Text ?? "";
            var label = app.Kit.Text(w["Crop_Pages"], 13, "MutedTextBrush");
            var field = app.Kit.Field(pages);
            field.Margin = new(0, 4, 0, 0);
            var face = new Border { Background = Brushes.Transparent };
            int cropped = 0;
            app.Show(new PlacePage(app, w["Lbl_Crop"], face, 0, 0.9,
                (file, page, part) => Write(file, string.IsNullOrWhiteSpace(range) ? [page] : Burning.Range(range, file.Pages.Count), part, out cropped) ?? file.Bytes,
                extra: new StackPanel { Children = { label, field } }, start: new Rect(0.05, 0.05, 0.9, 0.9),
                said: () => cropped > 0 ? w.Of("Cropped", cropped) : null));
        }

        /// <summary>Each page cut down to the same part of it, as it is shown, by its crop and trim boxes.</summary>
        internal static byte[]? Write(PdfFile file, IEnumerable<int> pages, Rect part, out int count)
        {
            var editor = new PdfIncrementalPageEditor(file.Document);
            count = 0;
            foreach (int page in pages.Distinct().Order())
            {
                if (page < 0 || page >= file.Info.Count) continue;
                var box = Redacting.Area(file.Info[page], part);
                if (box.Width < 1 || box.Height < 1) continue;
                editor.SetCropBox(page, box.Left, box.Bottom, box.Width, box.Height);
                editor.SetPageBox(page, PdfPageBox.Trim, box.Left, box.Bottom, box.Width, box.Height);
                count++;
            }
            return count == 0 ? null : editor.Build();
        }
    }

    /// <summary>What Transform does to a page. Turning, scaling and mirroring keep the page as it is, text and
    /// all; the corners, levels, color and quality make it a picture, as on Windows.</summary>
    internal sealed record Shape(double Angle = 0, double Scale = 1, bool KeepSize = false, bool FlipH = false, bool FlipV = false,
        Point[]? Corners = null, int Black = 0, int White = 255, double Gamma = 1, ScanLook Look = ScanLook.Original, int Threshold = 160,
        int Dpi = 0, bool UseJpeg = false)
    {
        internal bool Moves => Math.Abs(Angle) >= 0.001 || Math.Abs(Scale - 1) >= 0.001 || FlipH || FlipV;

        internal bool Pictures => Corners != null || Black > 0 || White < 255 || Math.Abs(Gamma - 1) >= 0.001 || Look != ScanLook.Original || Dpi > 0 || UseJpeg;

        /// <summary>The levels, then the color, on every pixel of a picture.</summary>
        internal Picture Adjusted(Picture picture)
        {
            if (Black == 0 && White == 255 && Math.Abs(Gamma - 1) < 0.001 && Look == ScanLook.Original) return picture;
            var map = new byte[256];
            double low = Black, span = Math.Max(1, White - Black);
            for (int v = 0; v < 256; v++) map[v] = (byte)Math.Round(255 * Math.Pow(Math.Clamp((v - low) / span, 0, 1), 1 / Gamma));
            var from = picture.Pixels;
            var into = new byte[from.Length];
            for (int i = 0; i + 3 < from.Length; i += 4)
            {
                byte b = map[from[i]], g = map[from[i + 1]], r = map[from[i + 2]];
                if (Look != ScanLook.Original)
                {
                    byte y = (byte)((b * 29 + g * 150 + r * 77) >> 8);
                    if (Look == ScanLook.BlackWhite) y = y >= Threshold ? (byte)255 : (byte)0;
                    (b, g, r) = (y, y, y);
                }
                (into[i], into[i + 1], into[i + 2], into[i + 3]) = (b, g, r, from[i + 3]);
            }
            return picture with { Pixels = into };
        }

        /// <summary>The pages changed, in one new revision. One that is encrypted is changed plain and encrypted
        /// again under the same key.</summary>
        internal byte[] Write(PdfFile file, IReadOnlyCollection<int> pages, Func<byte[], int, int, byte[]>? jpeg, CancellationToken stop = default)
        {
            var document = Redacting.Plain(file, out var key);
            byte[]? built = null;
            if (Pictures)
            {
                var editor = new PdfIncrementalPageEditor(document);
                editor.AllowUntaggedPageImports();
                foreach (int page in pages)
                {
                    stop.ThrowIfCancellationRequested();
                    var shown = file.Pages[page];
                    int dpi = Dpi > 0 ? Dpi : 150;
                    int across = Math.Clamp((int)Math.Round(shown.Width / 72 * dpi), 16, 8000);
                    var picture = file.Render(page, across, stop);
                    // Points per pixel, the same both ways, so a straightened page keeps the page's own scale.
                    double points = shown.Width / picture.Width;
                    if (Corners != null) picture = ScanPictures.Flatten(picture, Corners, Math.Max(picture.Width, picture.Height));
                    picture = Adjusted(picture);
                    double width = picture.Width * points, height = picture.Height * points;
                    var image = Look == ScanLook.Original || UseJpeg ? Placing.Image(picture, UseJpeg ? jpeg : null) : ScanPictures.Image(picture, ScanLook.Original, null);
                    var one = new PdfDocumentBuilder();
                    one.AddPage(width, height, new PdfContentStreamBuilder().DrawImage(image, 0, 0, width, height));
                    editor.RemovePage(page).InsertImportedPage(page, PdfDocument.Open(one.Build()), 0).SetRotation(page, 0);
                }
                built = editor.Build();
                document = PdfDocument.Open(built);
            }
            byte[] bytes;
            if (!Moves) bytes = built ?? throw new InvalidOperationException("Nothing to change.");
            else
            {
                var boxes = PdfPageBoxInformation.Read(document);
                var info = PdfPageInformation.Read(document);
                var transforms = new Dictionary<int, PdfPageTransform>();
                foreach (int page in pages)
                {
                    var crop = boxes[page].CropBox;
                    transforms[page] = PageTransformGeometry.For(crop.Left, crop.Bottom, crop.Width, crop.Height, info[page].Rotation,
                        Angle, Scale, KeepSize, FlipH, FlipV);
                }
                bytes = PdfPageTransformer.Transform(document, transforms);
            }
            return key == null ? bytes : PdfDocumentEncryptionWriter.EncryptUnder(PdfDocument.Open(bytes), key);
        }
    }

    /// <summary>Transform: turns, scales and mirrors pages, straightens a photographed page, and sets its levels,
    /// color and quality, with the page shown as it will come out.</summary>
    internal sealed class TransformPage : Page
    {
        private static readonly double[] QuickAngles = [-90, -5, -1, 1, 5, 90, 180];
        private static readonly double[] Scales = [0.5, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 2];
        private static readonly int[] Blacks = [0, 16, 32, 64], Whites = [255, 240, 224, 192], Thresholds = [96, 128, 160, 192], Resolutions = [72, 150, 200, 300];
        private static readonly double[] Gammas = [0.5, 0.75, 1, 1.5, 2];
        private readonly Image _preview = new() { Stretch = Stretch.Uniform, RenderTransformOrigin = RelativePoint.Center };
        private readonly TextBox _angle, _pages;
        private readonly WrapPanel _angles = Chips(), _scales = Chips(), _sizing = Chips(), _blacks = Chips(), _whites = Chips(), _gammas = Chips(),
            _looks = Chips(), _thresholds = Chips(), _dpis = Chips();
        private readonly StackPanel _threshold, _dpi;
        private readonly TextBlock _wrong;
        private Picture? _page;
        private Shape _shape = new();
        private bool _setDpi;

        internal TransformPage(AppView app) : base(app)
        {
            _angle = K.Box("0");
            _angle.Text = "0";
            Avalonia.Automation.AutomationProperties.SetName(_angle, W["Tf_Angle"]);
            TextInputOptions.SetContentType(_angle, TextInputContentType.Number);
            _angle.TextChanged += (_, _) =>
            {
                if (double.TryParse((_angle.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out double angle) && Math.Abs(angle) <= 360)
                    Change(_shape with { Angle = angle }, choices: false);
            };
            _pages = K.Box("");
            _pages.PlaceholderText = W["Crop_RangeTip"];
            Avalonia.Automation.AutomationProperties.SetName(_pages, W["Crop_Pages"]);
            _wrong = Dialogs.Wrong(K);
            var stage = new Border
            {
                Height = 240, Margin = new(0, 0, 0, 8), ClipToBounds = true, Background = K.Veil(0.06), CornerRadius = K.P.Corner(),
                Child = new Border { Margin = new(24), Child = _preview },
            };
            _threshold = new StackPanel { Children = { Label("Tf_Threshold"), _thresholds } };
            _dpi = new StackPanel { Children = { _dpis } };
            var angleField = K.Field(_angle);
            var pagesField = K.Field(_pages);
            angleField.Margin = pagesField.Margin = new(0, 4, 0, 0);
            var go = K.Primary("tick", W["Tf_Apply"], () => _ = Apply(), words: true);
            go.Margin = new(0, 20, 0, 0);
            var body = new StackPanel
            {
                Children =
                {
                    stage,
                    Label("Tf_Angle"), angleField, _angles,
                    Label("Tf_Size"), _scales,
                    Label("Tf_WhenScaling"), _sizing,
                    Line(W["Tf_FlipH"], null, K.Switch(false, W["Tf_FlipH"], on => Change(_shape with { FlipH = on }, choices: false))),
                    Line(W["Tf_FlipV"], null, K.Switch(false, W["Tf_FlipV"], on => Change(_shape with { FlipV = on }, choices: false))),
                    K.Row(W["Tf_CorrectPerspective"], Straighten, "crop", hint: W["Tf_PerspectiveHint"]),
                    Label("Tf_LevelsBlack"), _blacks,
                    Label("Tf_LevelsWhite"), _whites,
                    Label("Tf_LevelsGamma"), _gammas,
                    Label("Tf_ColorMode"), _looks, _threshold,
                    Line(W["Tf_SetDpi"], null, K.Switch(false, W["Tf_SetDpi"], on => { _setDpi = on; Change(_shape with { Dpi = on ? 150 : 0 }); })), _dpi,
                    Line(W["Tf_UseJpeg"], null, K.Switch(false, W["Tf_UseJpeg"], on => Change(_shape with { UseJpeg = on }, choices: false))),
                    Label("Crop_Pages"), pagesField,
                    _wrong, go,
                },
            };
            Child = Titled(W["Tf_Suffix"], body);
            Choices();
            _ = Load();
        }

        /// <summary>Done when the pages are changed.</summary>
        internal Task Transforming { get; private set; } = Task.CompletedTask;

        internal Shape Current => _shape;

        private async Task Load()
        {
            if (App.Reading is not { } reading) return;
            var file = reading.File;
            int index = reading.Page;
            try
            {
                _page = await Task.Run(() => file.Render(index, 600, default));
                Preview();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
        }

        private void Change(Shape shape, bool choices = true)
        {
            bool look = shape.Black != _shape.Black || shape.White != _shape.White || shape.Gamma != _shape.Gamma || shape.Look != _shape.Look || shape.Threshold != _shape.Threshold
                || shape.Corners != _shape.Corners;
            _shape = shape;
            if (choices) Choices();
            if (look) Preview();
            else Turned();
        }

        // The page as it will look: straightened and adjusted in its pixels, turned, scaled and mirrored as it is shown.
        private void Preview()
        {
            if (_page is not { } page) return;
            if (_shape.Corners != null) page = ScanPictures.Flatten(page, _shape.Corners, 600);
            _preview.Source = ScanPage.Show(_shape.Adjusted(page));
            Turned();
        }

        private void Turned()
        {
            double sx = (_shape.FlipH ? -1 : 1) * _shape.Scale, sy = (_shape.FlipV ? -1 : 1) * _shape.Scale;
            _preview.RenderTransform = new TransformGroup { Children = { new ScaleTransform(sx, sy), new RotateTransform(_shape.Angle) } };
        }

        private string Percent(double value) => (value * 100).ToString("0", App.Host.Region) + "%";

        private void Choices()
        {
            Fill(_angles, QuickAngles, _ => false, a => a.ToString("0", App.Host.Region) + "°", a => _angle.Text = (((_shape.Angle + a) % 360 + 540) % 360 - 180).ToString("0.##", CultureInfo.CurrentCulture));
            Fill(_scales, Scales, s => Math.Abs(s - _shape.Scale) < 0.001, Percent, s => Change(_shape with { Scale = s }));
            Fill(_sizing, [false, true], k => k == _shape.KeepSize, k => W[k ? "Tf_KeepSize" : "Tf_ResizePage"], k => Change(_shape with { KeepSize = k }));
            Fill(_blacks, Blacks, b => b == _shape.Black, b => b.ToString(App.Host.Region), b => Change(_shape with { Black = b }));
            Fill(_whites, Whites, v => v == _shape.White, v => v.ToString(App.Host.Region), v => Change(_shape with { White = v }));
            Fill(_gammas, Gammas, g => Math.Abs(g - _shape.Gamma) < 0.001, g => g.ToString("0.##", App.Host.Region), g => Change(_shape with { Gamma = g }));
            Fill(_looks, [ScanLook.Original, ScanLook.Gray, ScanLook.BlackWhite], l => l == _shape.Look,
                l => W[l switch { ScanLook.Gray => "Tf_Grayscale", ScanLook.BlackWhite => "Tf_BlackWhite", _ => "Paragraph_Original" }], l => Change(_shape with { Look = l }));
            Fill(_thresholds, Thresholds, t => t == _shape.Threshold, t => t.ToString(App.Host.Region), t => Change(_shape with { Threshold = t }));
            Fill(_dpis, Resolutions, d => d == _shape.Dpi, d => d.ToString(App.Host.Region), d => Change(_shape with { Dpi = d }));
            _threshold.IsVisible = _shape.Look == ScanLook.BlackWhite;
            _dpi.IsVisible = _setDpi;
        }

        private void Fill<T>(WrapPanel panel, IEnumerable<T> values, Func<T, bool> chosen, Func<T, string> name, Action<T> choose)
        {
            panel.Margin = new(0, 6, 0, 0);
            panel.Children.Clear();
            foreach (T value in values) panel.Children.Add(K.Chip(name(value), chosen(value), () => choose(value)));
        }

        private void Straighten()
        {
            if (_page is not { } page) return;
            App.Show(new CornersPage(App, page, _shape.Corners, corners => Change(_shape with { Corners = corners })));
        }

        private async Task Apply()
        {
            if (App.Reading is not { } reading || App.Viewer is not { } viewer) return;
            var shape = _shape;
            if (!shape.Moves && !shape.Pictures) { App.Close(this); return; }
            var file = reading.File;
            var pages = string.IsNullOrWhiteSpace(_pages.Text) ? [reading.Page] : Burning.Range(_pages.Text, file.Pages.Count);
            if (pages.Count == 0) { _wrong.Say(W["Print_NoPages"]); return; }
            if (shape.Pictures && !await Dialogs.Ask(App, W["Tf_Suffix"], W["Tf_Warn"], "flatten", W["Tf_Apply"])) return;
            App.Close(this);
            var jpeg = App.Host.Jpeg;
            Transforming = Run(viewer, file => shape.Write(file, pages, jpeg), pages);
        }

        private async Task Run(DocumentView viewer, Func<PdfFile, byte[]?> change, IReadOnlyCollection<int> pages)
        {
            try
            {
                await viewer.Change(change);
                App.Toast(pages.Count == 1 ? W.Of("Tf_Done", pages.First() + 1) : W.Of("Tf_DoneBatch", pages.Count));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Tf_Failed", ex.Message)); }
        }
    }

    /// <summary>The four corners of a photographed page dragged onto its outline, to straighten it into a
    /// rectangle.</summary>
    internal sealed class CornersPage : Page
    {
        private static readonly Point[] Square = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        private readonly Picture _page;
        private readonly Action<Point[]?> _done;
        private readonly Image _image = new() { Stretch = Stretch.Uniform };
        private readonly Panel _stage = new() { Background = Brushes.Transparent, ClipToBounds = true };
        private readonly Polygon _outline = new() { StrokeThickness = 2, IsHitTestVisible = false };
        private readonly Ellipse[] _handles = new Ellipse[4];
        private Point[] _corners;
        private int _dragging = -1;

        internal CornersPage(AppView app, Picture page, Point[]? corners, Action<Point[]?> done) : base(app)
        {
            _page = page;
            _done = done;
            _corners = [.. corners ?? Square];
            _image.Source = ScanPage.Show(page);
            _outline.Stroke = K.P["PrimaryBrush"];
            var marks = new Canvas { IsHitTestVisible = false, Children = { _outline } };
            for (int i = 0; i < 4; i++)
            {
                _handles[i] = new Ellipse { Width = 24, Height = 24, Fill = K.P["PrimaryBrush"], Stroke = Brushes.White, StrokeThickness = 2 };
                marks.Children.Add(_handles[i]);
            }
            _stage.Children.Add(_image);
            _stage.Children.Add(marks);
            _stage.Margin = new(12, 0);
            // A page is the same way around in every language.
            _stage.FlowDirection = FlowDirection.LeftToRight;
            _stage.PointerPressed += Pressed;
            _stage.PointerMoved += Moved;
            _stage.PointerReleased += (_, e) => { _dragging = -1; e.Pointer.Capture(null); };
            _stage.SizeChanged += (_, _) => Show();
            Avalonia.Automation.AutomationProperties.SetName(_stage, W["Tf_PerspectiveHint"]);
            var hint = K.Text(W["Tf_PerspectiveHint"], 14, "MutedTextBrush");
            hint.Margin = new(18, 0, 18, 8);
            var reset = K.Row(W["Tf_ResetCorners"], () => { _corners = [.. Square]; Show(); }, "undo");
            reset.Margin = new(12, 4, 12, 8);
            var body = new Grid { RowDefinitions = new("Auto,*,Auto"), Children = { hint, _stage, reset } };
            Grid.SetRow(_stage, 1);
            Grid.SetRow(reset, 2);
            Child = Titled(W["Tf_CorrectPerspective"], body, K.Act("tick", W["Btn_OK"], Done), scrolls: false);
        }

        internal Point[] Corners => _corners;

        private Rect Shown()
        {
            var room = _stage.Bounds.Size;
            if (room.Width <= 0 || room.Height <= 0) return default;
            double scale = Math.Min(room.Width / _page.Width, room.Height / _page.Height);
            double w = _page.Width * scale, h = _page.Height * scale;
            return new Rect((room.Width - w) / 2, (room.Height - h) / 2, w, h);
        }

        private Point At(Rect shown, Point corner) => new(shown.X + corner.X * shown.Width, shown.Y + corner.Y * shown.Height);

        private void Show()
        {
            var shown = Shown();
            if (shown.Width <= 0) return;
            _outline.Points = [.. _corners.Select(c => At(shown, c))];
            for (int i = 0; i < 4; i++)
            {
                var at = At(shown, _corners[i]);
                Canvas.SetLeft(_handles[i], at.X - _handles[i].Width / 2);
                Canvas.SetTop(_handles[i], at.Y - _handles[i].Height / 2);
            }
        }

        private void Pressed(object? sender, PointerPressedEventArgs e)
        {
            var shown = Shown();
            if (shown.Width <= 0) return;
            var at = e.GetPosition(_stage);
            // The nearest corner follows the finger.
            _dragging = Enumerable.Range(0, 4).MinBy(i => Distance(At(shown, _corners[i]), at));
            e.Pointer.Capture(_stage);
            Moved(sender, e);
            e.Handled = true;
        }

        private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private void Moved(object? sender, PointerEventArgs e)
        {
            if (_dragging < 0) return;
            var shown = Shown();
            if (shown.Width <= 0) return;
            var at = e.GetPosition(_stage);
            _corners[_dragging] = new Point(Math.Clamp((at.X - shown.X) / shown.Width, 0, 1), Math.Clamp((at.Y - shown.Y) / shown.Height, 0, 1));
            Show();
        }

        private void Done()
        {
            bool square = _corners.Zip(Square).All(p => Distance(p.First, p.Second) < 0.002);
            App.Close(this);
            _done(square ? null : _corners);
        }
    }
}
