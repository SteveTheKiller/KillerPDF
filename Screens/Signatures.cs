using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>A signature drawn with a finger, kept to sign with again. Stored in the Windows app's own
    /// signatures.json shape (Models/EditingTypes.cs, SavedSignature), so the same fields mean the same.</summary>
    internal sealed class Signature
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "Signature";
        public int Kind { get; set; }
        public double StrokeWidth { get; set; } = 2.5;
        public List<List<Spot>> Strokes { get; set; } = [];
        public double CanvasWidth { get; set; } = 400;
        public double CanvasHeight { get; set; } = 150;
        public uint? InkColor { get; set; }

        internal sealed class Spot
        {
            public double X { get; set; }
            public double Y { get; set; }
        }

        [JsonIgnore]
        internal Color Ink => InkColor is { } argb ? Color.FromUInt32(argb) : Colors.Black;
    }

    /// <summary>The signatures kept on this phone, in the app's folder.</summary>
    internal sealed class SignatureStore(Host host)
    {
        private string File => Path.Combine(host.DataFolder, "signatures.json");

        internal List<Signature> All()
        {
            try { return System.IO.File.Exists(File) ? JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), SignaturesJson.Default.ListSignature) ?? [] : []; }
            // A file that can't be read is no reason to lose the screen; it is written over at the next save.
            catch (Exception ex) when (ex is JsonException or IOException) { host.Log(ex); return []; }
        }

        internal void Save(List<Signature> all)
        {
            Directory.CreateDirectory(host.DataFolder);
            string temporary = File + ".part";
            System.IO.File.WriteAllText(temporary, JsonSerializer.Serialize(all, SignaturesJson.Default.ListSignature));
            System.IO.File.Move(temporary, File, overwrite: true);
        }
    }

    // Written ahead of time, so a trimmed phone build reads and writes it without reflection.
    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(List<Signature>))]
    internal sealed partial class SignaturesJson : JsonSerializerContext;

    /// <summary>Strokes drawn to fit the control, keeping their shape. With a finger it is the pad they are
    /// drawn on.</summary>
    internal sealed class StrokesView : Control
    {
        // Writing is the way it was drawn in every language.
        public StrokesView() => FlowDirection = FlowDirection.LeftToRight;

        internal List<List<Point>> Strokes { get; } = [];
        internal double Across = 400, Down = 150;
        internal Color Ink = Colors.Black;
        internal double Width2 = 2.5;
        private List<Point>? _drawing;

        /// <summary>Strokes can be drawn on it, in its own size.</summary>
        internal bool IsPad { get; init; }

        internal event Action? Changed;

        internal static StrokesView Of(Signature signature)
        {
            var view = new StrokesView
            {
                Across = signature.CanvasWidth, Down = signature.CanvasHeight, Ink = signature.Ink, Width2 = signature.StrokeWidth,
                IsHitTestVisible = false,
            };
            view.Strokes.AddRange(signature.Strokes.Select(s => s.Select(p => new Point(p.X, p.Y)).ToList()));
            return view;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (!IsPad) return;
            // The pad's size when drawing starts is the signature's own; strokes already there keep it.
            if (Strokes.Count == 0) (Across, Down) = (Bounds.Width, Bounds.Height);
            _drawing = [Own(e.GetPosition(this))];
            Strokes.Add(_drawing);
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
            Changed?.Invoke();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (_drawing == null) return;
            var at = Own(e.GetPosition(this));
            if (Math.Abs(at.X - _drawing[^1].X) + Math.Abs(at.Y - _drawing[^1].Y) < 1) return;
            _drawing.Add(at);
            InvalidateVisual();
        }

        // A place on the control, in the signature's own size, kept inside it.
        private Point Own(Point at)
        {
            var (scale, left, top) = Fit();
            return new(Math.Clamp((at.X - left) / scale, 0, Across), Math.Clamp((at.Y - top) / scale, 0, Down));
        }

        private (double Scale, double Left, double Top) Fit()
        {
            double scale = Math.Min(Bounds.Width / Across, Bounds.Height / Down);
            return (scale, (Bounds.Width - Across * scale) / 2, (Bounds.Height - Down * scale) / 2);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_drawing == null) return;
            _drawing = null;
            e.Pointer.Capture(null);
            Changed?.Invoke();
        }

        public override void Render(DrawingContext context)
        {
            if (IsPad) context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            if (Across <= 0 || Down <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return;
            var (scale, left, top) = Fit();
            var pen = new ImmutablePen(new ImmutableSolidColorBrush(Ink), Math.Max(1, Width2 * scale), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            foreach (var stroke in Strokes)
            {
                if (stroke.Count == 1) { context.DrawEllipse(pen.Brush, null, new Point(left + stroke[0].X * scale, top + stroke[0].Y * scale), pen.Thickness / 2, pen.Thickness / 2); continue; }
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    g.BeginFigure(new(left + stroke[0].X * scale, top + stroke[0].Y * scale), false);
                    foreach (var p in stroke.Skip(1)) g.LineTo(new(left + p.X * scale, top + p.Y * scale));
                    g.EndFigure(false);
                }
                context.DrawGeometry(null, pen, geometry);
            }
        }
    }

    /// <summary>Writes a signature or a picture onto a page as a stamp, the way the Windows app keeps them
    /// apart from the page's own content.</summary>
    internal static class Placing
    {
        /// <summary>The file with the stamp in this part of the page as it is shown, from its top left. What
        /// is drawn is upright on the screen however the page is turned.</summary>
        internal static byte[] Stamp(PdfFile file, int index, Rect part, Action<PdfContentStreamBuilder, double, double> draw, string contents)
        {
            var (x, y, pw, ph, form) = Form(file, index, part, draw);
            return new PdfIncrementalAnnotationEditor(file.Document).AddStamp(index, x, y, pw, ph, form, contents).Build();
        }

        /// <summary>A drawing for a part of a page as it is shown, turned onto the page's own space, with where it
        /// goes on the page.</summary>
        internal static (double X, double Y, double Width, double Height, PdfFormXObject Form) Form(PdfFile file, int index, Rect part,
            Action<PdfContentStreamBuilder, double, double> draw)
        {
            var page = file.Info[index];
            var shown = file.Pages[index];
            double sw = part.Width * shown.Width, sh = part.Height * shown.Height;
            var a = Marks.ToPage(page, part.TopLeft);
            var b = Marks.ToPage(page, part.BottomRight);
            double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y), pw = Math.Abs(a.X - b.X), ph = Math.Abs(a.Y - b.Y);
            // From the shown box, upward, onto the page's own: the page is shown turned clockwise.
            var (ma, mb, mc, md, me, mf) = page.Rotation switch
            {
                90 => (0, ph / sw, -pw / sh, 0, pw, 0),
                180 => (-pw / sw, 0, 0, -ph / sh, pw, ph),
                270 => (0, -ph / sw, pw / sh, 0, 0, ph),
                _ => (pw / sw, 0d, 0d, ph / sh, 0d, 0d),
            };
            var content = new PdfContentStreamBuilder().SaveState().Transform(ma, mb, mc, md, me, mf);
            draw(content, sw, sh);
            content.RestoreState();
            return (x, y, pw, ph, new PdfFormXObject(pw, ph, content));
        }

        /// <summary>A picture as it goes into the file: a photo as JPEG where the system makes one, anything with
        /// see-through parts with them kept.</summary>
        internal static PdfImage Image(Picture picture, Func<byte[], int, int, byte[]>? jpeg)
        {
            var bgra = picture.Pixels;
            bool opaque = true;
            for (int i = 3; i < bgra.Length && opaque; i += 4) opaque = bgra[i] == 255;
            if (opaque && jpeg != null) return PdfImage.FromJpeg(jpeg(bgra, picture.Width, picture.Height));
            if (opaque)
            {
                var rgb = new byte[picture.Width * picture.Height * 3];
                for (int i = 0, j = 0; j < rgb.Length; i += 4, j += 3) (rgb[j], rgb[j + 1], rgb[j + 2]) = (bgra[i + 2], bgra[i + 1], bgra[i]);
                return PdfImage.FromRgb(picture.Width, picture.Height, rgb);
            }
            var rgba = new byte[bgra.Length];
            for (int i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (bgra[i + 2], bgra[i + 1], bgra[i], bgra[i + 3]);
            return PdfImage.FromRgba(picture.Width, picture.Height, rgba);
        }

        /// <summary>Draws a signature's strokes to fill a box, from its lower left corner.</summary>
        internal static void Strokes(PdfContentStreamBuilder content, Signature signature, double width, double height)
        {
            double scale = Math.Min(width / signature.CanvasWidth, height / signature.CanvasHeight);
            double left = (width - signature.CanvasWidth * scale) / 2, top = (height - signature.CanvasHeight * scale) / 2;
            var ink = signature.Ink;
            content.SetStrokeRgb(ink.R / 255.0, ink.G / 255.0, ink.B / 255.0).SetFillRgb(ink.R / 255.0, ink.G / 255.0, ink.B / 255.0)
                .SetLineWidth(Math.Max(0.4, signature.StrokeWidth * scale)).SetLineCap(PdfLineCap.Round).SetLineJoin(PdfLineJoin.Round);
            foreach (var stroke in signature.Strokes.Where(s => s.Count > 0))
            {
                double X(Signature.Spot p) => left + p.X * scale;
                double Y(Signature.Spot p) => height - top - p.Y * scale;
                content.MoveTo(X(stroke[0]), Y(stroke[0]));
                // A tap is a dot: a line of no length with round ends.
                if (stroke.Count == 1) content.LineTo(X(stroke[0]) + 0.01, Y(stroke[0]));
                foreach (var p in stroke.Skip(1)) content.LineTo(X(p), Y(p));
                content.Stroke();
            }
        }
    }
}
