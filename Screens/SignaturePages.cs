using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace KillerPDF.Screens
{
    /// <summary>The signatures and initials kept on this phone. One is chosen to put on the page, or a new one
    /// is drawn, as the Windows app's signature menu does.</summary>
    internal sealed class SignaturesPage : Page
    {
        private readonly SignatureStore _store;
        private readonly StackPanel _list = new();

        private readonly KillerPdf.Engine.Documents.PdfFormWidgetInfo? _field;
        private readonly int _kind;

        private readonly Action<Signature>? _chosen;

        /// <param name="field">The field that asks for it. The signature then goes straight into it.</param>
        /// <param name="chosen">Takes the chosen signature, which then isn't put on the page.</param>
        internal SignaturesPage(AppView app, KillerPdf.Engine.Documents.PdfFormWidgetInfo? field = null, Action<Signature>? chosen = null) : base(app)
        {
            _field = field;
            _chosen = chosen;
            _kind = field != null && Marks.ToSign(app.Reading!.File, field) == Services.FormFillRole.Initials ? 1 : 0;
            _store = new SignatureStore(app.Host);
            Child = Titled(W["Sig_Title"], _list);
            Fill();
        }

        private void Fill()
        {
            _list.Children.Clear();
            _list.Children.Add(K.Row(W["Sig_Create"], () => App.Show(new DrawPage(App, Chosen, _kind)), "plus"));
            var all = _store.All();
            if (all.Count == 0)
            {
                var none = K.Text(W["Sig_None"], 15, "MutedTextBrush");
                none.Margin = new(0, 16, 0, 0);
                _list.Children.Add(none);
            }
            foreach (int kind in new[] { _kind, 1 - _kind })
            {
                var some = all.Where(s => s.Kind == kind).ToList();
                if (some.Count == 0) continue;
                _list.Children.Add(Heading(W[kind == 0 ? "Sig_Signatures" : "Sig_Initials"]));
                foreach (var signature in some) _list.Children.Add(Saved(signature, kind));
            }
        }

        // A kept signature as it looks, to tap, with a way to take it off the phone.
        private Control Saved(Signature signature, int kind)
        {
            string name = W[kind == 0 ? "Lbl_Signature" : "Sig_Initials"];
            var paper = new Border
            {
                Background = Brushes.White, CornerRadius = K.P.Corner(), Height = 76, Padding = new(10, 6),
                Child = StrokesView.Of(signature),
            };
            var use = K.Button(paper, name, () => Chosen(signature), 0);
            (use.HorizontalAlignment, use.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
            var remove = K.IconButton("trash", W[kind == 0 ? "Sig_RemoveSignature" : "Sig_RemoveInitials"], () => Remove(signature, kind));
            DockPanel.SetDock(remove, Dock.Right);
            return new DockPanel { Margin = new(0, 6, 0, 0), LastChildFill = true, Children = { remove, use } };
        }

        private async void Remove(Signature signature, int kind)
        {
            if (!await Dialogs.Ask(App, W[kind == 0 ? "Sig_RemoveSignature" : "Sig_RemoveInitials"], null, "trash", W["Portfolio_Remove"])) return;
            var all = _store.All();
            all.RemoveAll(s => s.Id == signature.Id);
            try { _store.Save(all); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); }
            Fill();
        }

        // Straight to the page with it, and back to the document after.
        private void Chosen(Signature signature)
        {
            App.Close(this);
            if (_chosen is { } take) { take(signature); return; }
            if (_field is { } field) { _ = Into(field, signature); return; }
            App.Show(new PlacePage(App, W[signature.Kind == 0 ? "Lbl_Signature" : "Sig_Initials"], StrokesView.Of(signature),
                signature.CanvasWidth / signature.CanvasHeight, signature.Kind == 0 ? 0.4 : 0.16,
                (file, page, part) => Placing.Stamp(file, page, part, (content, w, h) => Placing.Strokes(content, signature, w, h), "Signature")));
        }

        private async Task Into(KillerPdf.Engine.Documents.PdfFormWidgetInfo field, Signature signature)
        {
            if (App.Viewer is not { } viewer || App.Reading is not { } reading) return;
            var before = reading.File;
            await viewer.Change(file => Placing.Stamp(file, field.PageIndex, Marks.InField(file, field, signature.CanvasWidth, signature.CanvasHeight),
                (content, w, h) => Placing.Strokes(content, signature, w, h), "Signature"));
            if (!ReferenceEquals(before, reading.File)) App.Toast(W["St_FieldSigned"]);
        }

        /// <summary>A new signature, drawn with a finger, kept on the phone and then put on the page.</summary>
        internal sealed class DrawPage : Page
        {
            private static readonly uint[] Inks = [0xFF000000, 0xFF1F4FBF, 0xFF14286E];
            private static readonly string[] InkNames = ["Sig_ColorBlack", "Sig_ColorBlue", "Sig_ColorNavy"];

            private readonly Action<Signature> _made;
            private readonly StrokesView _pad = new() { IsPad = true };
            private readonly TextBlock _hint;
            private int _kind;
            private Color _ink = Color.FromUInt32(Inks[0]);

            internal DrawPage(AppView app, Action<Signature> made, int kind = 0) : base(app)
            {
                _made = made;
                _kind = kind;
                _hint = K.Text(W["Sig_DrawHere"], 15, wrap: Avalonia.Media.TextWrapping.Wrap);
                (_hint.Foreground, _hint.HorizontalAlignment, _hint.VerticalAlignment, _hint.IsHitTestVisible) = (new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)), HorizontalAlignment.Center, VerticalAlignment.Center, false);
                var baseline = new Rectangle { Height = 1, Fill = new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new(18, 0, 18, 34), IsHitTestVisible = false };
                AutomationProperties.SetName(_pad, W["Sig_DrawingPad"]);
                _pad.Changed += () => _hint.IsVisible = _pad.Strokes.Count == 0;
                var paper = new Border
                {
                    Background = Brushes.White, CornerRadius = K.P.Corner(), BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1),
                    Height = 200, ClipToBounds = true, Margin = new(0, 4, 0, 0),
                    Child = new Panel { Children = { baseline, _hint, _pad } },
                };
                var inks = Tiles([.. Inks.Select((ink, i) => (W[InkNames[i]], Color.FromUInt32(ink)))], () => _ink, color =>
                {
                    _ink = color;
                    _pad.Ink = color;
                    _pad.InvalidateVisual();
                });
                var initials = Line(W["Sig_Initials"], null, K.Switch(kind == 1, W["Sig_Initials"], on => _kind = on ? 1 : 0));
                initials.Margin = new(0, 12, 0, 0);
                var body = new StackPanel { Children = { paper, Label("Sig_InkColor"), inks, initials } };
                var tools = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { K.IconButton("eraser", W["Sig_Clear"], Clear), K.Act("tick", W["Sig_SaveSig"], Save) },
                };
                Child = Titled(W["Sig_Create"], body, tools);
            }

            internal StrokesView Pad => _pad;

            private void Clear()
            {
                _pad.Strokes.Clear();
                _hint.IsVisible = true;
                _pad.InvalidateVisual();
            }

            private void Save()
            {
                if (_pad.Strokes.Count == 0) return;
                // Kept as tight around the ink as it is drawn, so it goes on the page the size it looks.
                double edge = _pad.Width2 * 2;
                var points = _pad.Strokes.SelectMany(s => s).ToList();
                double left = points.Min(p => p.X) - edge, top = points.Min(p => p.Y) - edge;
                double right = points.Max(p => p.X) + edge, bottom = points.Max(p => p.Y) + edge;
                var signature = new Signature
                {
                    Name = W[_kind == 0 ? "Lbl_Signature" : "Sig_Initials"], Kind = _kind, StrokeWidth = _pad.Width2,
                    CanvasWidth = Math.Max(1, right - left), CanvasHeight = Math.Max(1, bottom - top),
                    // Black is what a signature without a color of its own is drawn in.
                    InkColor = _ink.ToUInt32() == Inks[0] ? null : _ink.ToUInt32(),
                    Strokes = [.. _pad.Strokes.Select(s => s.Select(p => new Signature.Spot { X = p.X - left, Y = p.Y - top }).ToList())],
                };
                var store = new SignatureStore(App.Host);
                var all = store.All();
                all.Add(signature);
                try { store.Save(all); }
                // It still goes on the page; only keeping it for next time failed.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); }
                App.Close(this);
                _made(signature);
            }
        }
    }

    /// <summary>A signature or a picture over the page it goes on: dragged to its place, sized by its corner,
    /// and written into the file when it is right.</summary>
    internal sealed class PlacePage : Page
    {
        private readonly Func<PdfFile, int, Rect, byte[]>? _write;
        private readonly Action<int, Rect>? _chosen;
        private readonly Action<Size>? _sized;
        private readonly Size _smallest;
        private Size _told;
        private readonly double _aspect;
        private readonly Image _page = new() { Stretch = Stretch.Uniform };
        private readonly Panel _stage = new() { ClipToBounds = true, Background = Brushes.Transparent };
        private readonly Border _box;
        private readonly Ellipse _handle;
        private readonly TextBlock _where;
        private readonly Tap _previous, _next;
        private int _index;
        private Rect _part;
        private CancellationTokenSource? _drawing;

        // What a finger does from where it went down: moves the box, or sizes it from its corner.
        private (bool Sizing, Point From, Rect Was)? _dragging;
        private readonly Func<string?>? _said;

        /// <param name="aspect">Width over height of what is placed, kept as it is sized; zero or less lets it take any shape.</param>
        /// <param name="extra">Choices shown under the hint, such as which pages it goes on.</param>
        /// <param name="start">Where the box starts, in parts of the page; otherwise in the middle, as wide as asked.</param>
        /// <param name="said">What to say once it is on the page, or null to say nothing.</param>
        /// <param name="page">The page to start on; otherwise the one being read.</param>
        /// <param name="smallest">How small it can be made, in points.</param>
        /// <param name="sized">Told the size in points when it is first shown and whenever it changes, to draw the face for it.</param>
        /// <param name="chosen">Takes the page and the part of it instead of anything being written.</param>
        internal PlacePage(AppView app, string title, Control face, double aspect, double width, Func<PdfFile, int, Rect, byte[]>? write,
            Control? extra = null, Rect? start = null, Func<string?>? said = null,
            int? page = null, Size smallest = default, Action<Size>? sized = null, Action<int, Rect>? chosen = null) : base(app)
        {
            _write = write;
            _said = said;
            (_smallest, _sized, _chosen) = (smallest, sized, chosen);
            _aspect = aspect;
            _index = page ?? app.Reading!.Page;
            face.IsHitTestVisible = false;
            _box = new Border
            {
                BorderBrush = K.P["PrimaryBrush"], BorderThickness = new(1.5), Background = K.Veil(0.06), Child = face, IsHitTestVisible = false,
            };
            _handle = new Ellipse { Width = 22, Height = 22, Fill = K.P["PrimaryBrush"], Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
            _stage.Children.Add(_page);
            var marks = new Canvas { IsHitTestVisible = false, Children = { _box, _handle } };
            _stage.Children.Add(marks);
            _stage.PointerPressed += Pressed;
            _stage.PointerMoved += Moved;
            _stage.PointerReleased += (_, e) => { _dragging = null; e.Pointer.Capture(null); };
            _stage.SizeChanged += (_, _) => { Show(); Draw(); };
            AutomationProperties.SetName(_stage, W["Phone_PlaceHint"]);

            var hint = K.Text(W["Phone_PlaceHint"], 14, "MutedTextBrush");
            hint.Margin = new(18, 0, 18, 8);
            _where = K.Text("", 15, wrap: Avalonia.Media.TextWrapping.NoWrap);
            (_where.VerticalAlignment, _where.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
            _previous = K.IconButton("left", W["Kb_PrevPage"], () => Turn(-1));
            _next = K.IconButton("right", W["Kb_NextPage"], () => Turn(1));
            var bottom = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Height = 56, Margin = new(6, 0), Children = { _previous, _where, _next } };
            Grid.SetColumn(_where, 1);
            Grid.SetColumn(_next, 2);
            Control top = hint;
            if (extra != null)
            {
                extra.Margin = new(18, 0, 18, 8);
                top = new StackPanel { Children = { hint, extra } };
            }
            var body = new Grid { RowDefinitions = new("Auto,*,Auto"), Children = { top, _stage, bottom } };
            Grid.SetRow(_stage, 1);
            Grid.SetRow(bottom, 2);
            _stage.Margin = new(12, 0);
            // A page is the same way around in every language, and so is where a finger drags on it.
            _stage.FlowDirection = FlowDirection.LeftToRight;
            Child = Titled(title, body, K.Act("tick", W["Btn_OK"], Put), scrolls: false);
            if (start is { } part) { _part = Kept(part); Draw(); }
            else Start(width);
        }

        /// <summary>Done when the stamp is in the file and the pages are drawn from it.</summary>
        internal Task Placing { get; private set; } = Task.CompletedTask;

        /// <summary>Where the box is, as parts of the page as it is shown, from its top left.</summary>
        internal Rect Part => _part;

        internal int Index => _index;

        // In the middle of the page, as wide as asked, and as tall as its shape makes it.
        private void Start(double width)
        {
            var size = App.Reading!.File.Pages[_index];
            // No shape of its own: a strip, like a line of text, to be sized from there.
            double w = width, h = _aspect > 0 ? w * size.Width / _aspect / size.Height : Math.Min(w, 0.06);
            if (h > 0.6) (w, h) = (w * 0.6 / h, 0.6);
            _part = new Rect((1 - w) / 2, (1 - h) / 2, w, h);
            Draw();
        }

        // The page, fitted, and where it sits on the stage.
        private Rect Shown()
        {
            var size = App.Reading!.File.Pages[_index];
            var room = _stage.Bounds.Size;
            if (room.Width <= 0 || room.Height <= 0) return default;
            double scale = Math.Min(room.Width / size.Width, room.Height / size.Height);
            double w = size.Width * scale, h = size.Height * scale;
            return new Rect((room.Width - w) / 2, (room.Height - h) / 2, w, h);
        }

        private async void Draw()
        {
            var file = App.Reading!.File;
            _where.Text = W.Of("PageOf", _index + 1, file.Pages.Count);
            (_previous.IsEnabled, _next.IsEnabled) = (_index > 0, _index < file.Pages.Count - 1);
            var shown = Shown();
            if (shown.Width <= 0) return;
            _drawing?.Cancel();
            var stop = _drawing = new CancellationTokenSource();
            int index = _index, pixels = (int)Math.Ceiling(shown.Width * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1));
            try
            {
                var picture = await Task.Run(() => file.Render(index, pixels, stop.Token), stop.Token);
                if (stop.IsCancellationRequested) return;
                _page.Source = ScanPage.Show(picture);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
        }

        // The box and its corner where the part is.
        private void Show()
        {
            var shown = Shown();
            if (shown.Width <= 0) return;
            double x = shown.X + _part.X * shown.Width, y = shown.Y + _part.Y * shown.Height;
            double w = _part.Width * shown.Width, h = _part.Height * shown.Height;
            (_box.Width, _box.Height) = (w, h);
            Canvas.SetLeft(_box, x);
            Canvas.SetTop(_box, y);
            Canvas.SetLeft(_handle, x + w - _handle.Width / 2);
            Canvas.SetTop(_handle, y + h - _handle.Height / 2);
            var page = App.Reading!.File.Pages[_index];
            var size = new Size(_part.Width * page.Width, _part.Height * page.Height);
            if (_sized == null || (Math.Abs(size.Width - _told.Width) < 0.5 && Math.Abs(size.Height - _told.Height) < 0.5)) return;
            _told = size;
            _sized(size);
        }

        private void Turn(int by)
        {
            var file = App.Reading!.File;
            int next = Math.Clamp(_index + by, 0, file.Pages.Count - 1);
            if (next == _index) return;
            // The same size on the new page, kept on it.
            var before = file.Pages[_index];
            double w = _part.Width * before.Width, h = _part.Height * before.Height;
            _index = next;
            var size = file.Pages[_index];
            double pw = Math.Min(1, w / size.Width), ph = Math.Min(1, h / size.Height);
            _part = Kept(new Rect(_part.Center.X - pw / 2, _part.Center.Y - ph / 2, pw, ph));
            _page.Source = null;
            Show();
            Draw();
        }

        private static Rect Kept(Rect part)
        {
            double w = Math.Min(1, part.Width), h = Math.Min(1, part.Height);
            return new Rect(Math.Clamp(part.X, 0, 1 - w), Math.Clamp(part.Y, 0, 1 - h), w, h);
        }

        private void Pressed(object? sender, PointerPressedEventArgs e)
        {
            var shown = Shown();
            if (shown.Width <= 0) return;
            var at = e.GetPosition(_stage);
            var corner = new Point(shown.X + _part.Right * shown.Width, shown.Y + _part.Bottom * shown.Height);
            bool sizing = Math.Abs(at.X - corner.X) <= Kit.Finger / 2 + 4 && Math.Abs(at.Y - corner.Y) <= Kit.Finger / 2 + 4;
            var box = new Rect(shown.X + _part.X * shown.Width, shown.Y + _part.Y * shown.Height, _part.Width * shown.Width, _part.Height * shown.Height);
            // A tap away from the box brings it there, under the finger, to be dragged on from.
            if (!sizing && !box.Contains(at))
            {
                double px = (at.X - shown.X) / shown.Width, py = (at.Y - shown.Y) / shown.Height;
                _part = Kept(new Rect(px - _part.Width / 2, py - _part.Height / 2, _part.Width, _part.Height));
                Show();
            }
            _dragging = (sizing, at, _part);
            e.Pointer.Capture(_stage);
            e.Handled = true;
        }

        private void Moved(object? sender, PointerEventArgs e)
        {
            if (_dragging is not { } drag) return;
            var shown = Shown();
            if (shown.Width <= 0) return;
            var at = e.GetPosition(_stage);
            double dx = (at.X - drag.From.X) / shown.Width, dy = (at.Y - drag.From.Y) / shown.Height;
            if (!drag.Sizing)
                _part = Kept(new Rect(drag.Was.X + dx, drag.Was.Y + dy, drag.Was.Width, drag.Was.Height));
            else if (_aspect <= 0)
            {
                // Any shape: the corner follows the finger both ways, as far as the page lets it.
                var page = App.Reading!.File.Pages[_index];
                double right = 1 - drag.Was.X, down = 1 - drag.Was.Y;
                double w = Math.Clamp(drag.Was.Width + dx, Math.Min(right, Math.Max(16 / shown.Width, _smallest.Width / page.Width)), right);
                double h = Math.Clamp(drag.Was.Height + dy, Math.Min(down, Math.Max(16 / shown.Height, _smallest.Height / page.Height)), down);
                _part = new Rect(drag.Was.X, drag.Was.Y, w, h);
            }
            else
            {
                // The shape stays; the corner follows the finger across, as far as the page lets it.
                var size = App.Reading!.File.Pages[_index];
                double perWidth = size.Width / _aspect / size.Height;
                double smallest = Math.Max(16 / shown.Width, 16 / shown.Height / perWidth);
                double w = Math.Max(smallest, drag.Was.Width + Math.Max(dx, dy / perWidth));
                w = Math.Min(w, Math.Min(1 - drag.Was.X, (1 - drag.Was.Y) / perWidth));
                _part = new Rect(drag.Was.X, drag.Was.Y, w, w * perWidth);
            }
            Show();
        }

        private void Put()
        {
            if (App.Viewer is not { } viewer) return;
            int index = _index;
            var part = _part;
            App.Close(this);
            if (_chosen is { } take) { take(index, part); return; }
            if (_write is not { } write) return;
            viewer.GoTo(index, part.Y);
            Placing = Placed(viewer.Change(file => write(file, index, part)));
        }

        private async Task Placed(Task change)
        {
            await change;
            if (_said?.Invoke() is { Length: > 0 } words) App.Toast(words);
        }

        internal override void Leave()
        {
            _drawing?.Cancel();
            App.Close(this);
        }

        /// <summary>Add Image: a picture from the phone, read the way its camera held it, then placed.</summary>
        internal static async Task Picture(AppView app)
        {
            if (await app.PickPicture() is not { } picked) return;
            Picture? picture;
            try
            {
                byte[] bytes;
                using (var read = await picked.Read())
                using (var into = new MemoryStream())
                {
                    await read.CopyToAsync(into);
                    bytes = into.ToArray();
                }
                picture = await Task.Run(() => app.Host.Decode(bytes));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                app.Host.Log(ex);
                picture = null;
            }
            if (picture == null) { app.Toast(app.Kit.W["Err_LoadImageFailed"] + " " + picked.Name); return; }
            if (app.Viewer == null) return;
            var face = new Image { Source = Bitmap(picture), Stretch = Stretch.Fill };
            app.Show(new PlacePage(app, app.Kit.W.Name("Lbl_Image"), face, (double)picture.Width / picture.Height, 0.5,
                (file, page, part) =>
                {
                    var image = Screens.Placing.Image(picture, app.Host.Jpeg);
                    return Screens.Placing.Stamp(file, page, part, (content, w, h) => content.DrawImage(image, 0, 0, w, h), "Markup");
                }));
        }

        /// <summary>A picture to show with its see-through parts.</summary>
        internal static WriteableBitmap Bitmap(Picture picture)
        {
            var bitmap = new WriteableBitmap(new(picture.Width, picture.Height), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            using var into = bitmap.Lock();
            int row = picture.Width * 4;
            for (int y = 0; y < picture.Height; y++) Marshal.Copy(picture.Pixels, y * row, into.Address + y * into.RowBytes, row);
            return bitmap;
        }
    }
}
