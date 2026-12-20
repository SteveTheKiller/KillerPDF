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
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>Scans pages with the camera, as the Windows app scans them with a scanner. The camera shows
    /// the page it finds outlined; each picture taken is a page. Then the pages are listed: each one's corners
    /// can be moved onto the paper, and it can be turned, taken again or left out. All of them are kept in
    /// color, gray, or black and white, and go into a new PDF or at the end of the open one.</summary>
    internal sealed class ScanPage : Page
    {
        private sealed class Shot(Picture photo, Point[] corners)
        {
            internal Picture Photo { get; set; } = photo;
            internal Point[] Corners { get; set; } = corners;
            internal Bitmap? Small;
        }

        private enum View { Camera, List, Page }

        private readonly ICamera _camera;
        private readonly List<Shot> _shots = [];
        private ScanLook _look = ScanLook.Original;
        private View _view;
        private int _editing = -1, _retaking = -1;

        // The camera's picture, and the page it finds in it.
        private readonly Image _preview = new() { Stretch = Stretch.Fill };
        private readonly Polygon _outline = new() { StrokeThickness = 3, IsVisible = false };
        private readonly Canvas _sight = new();
        private WriteableBitmap? _frame;
        private int _showing;
        private bool _running, _taking;
        private Tap? _shutter, _done;
        private Border? _last;

        internal ScanPage(AppView app, ICamera camera) : base(app)
        {
            _camera = camera;
            _outline.Stroke = K.P["PrimaryBrush"];
            _sight.Children.AddRange([_preview, _outline]);
            Shoot();
        }

        /// <summary>Done when the pages asked for last are in a document, or turned out not to be.</summary>
        internal Task Finishing { get; private set; } = Task.CompletedTask;

        /// <summary>Done when the picture asked for last is a page, or turned out not to be.</summary>
        internal Task Taking { get; private set; } = Task.CompletedTask;

        /// <summary>Done when the camera shows what it sees, or turned out not to.</summary>
        internal Task Starting { get; private set; } = Task.CompletedTask;

        // ---- The camera ----

        private void Shoot()
        {
            _view = View.Camera;
            _shutter = K.Button(new Ellipse { Width = 64, Height = 64, Fill = Brushes.White, Stroke = K.P["PrimaryBrush"], StrokeThickness = 4 },
                W["Phone_TakePicture"], Take, 76);
            _done = K.IconButton("tick", W["Btn_OK"], List, 24, color: "PrimaryBrush");
            _last = new Border { Width = 48, Height = 48, CornerRadius = new(6), ClipToBounds = true };
            var last = K.Button(_last, W["Scan_Start"], List, 56);
            Shown();
            var bar = new Grid { ColumnDefinitions = new("*,Auto,*"), Height = 96, Margin = new(18, 0) };
            last.HorizontalAlignment = HorizontalAlignment.Left;
            _done.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_shutter, 1);
            Grid.SetColumn(_done, 2);
            bar.Children.AddRange([last, _shutter, _done]);
            DockPanel.SetDock(bar, Dock.Bottom);
            // The camera's picture takes all the room the title and the shutter leave.
            var top = new DockPanel { Height = 56, Margin = new(6, 0, 6, 0) };
            var back = K.IconButton("back", W["Kb_Back"], Leave, 18);
            DockPanel.SetDock(back, Dock.Left);
            var title = K.Text(W["Scan_Title"], 20, wrap: TextWrapping.NoWrap);
            (title.VerticalAlignment, title.Margin) = (VerticalAlignment.Center, new(6, 0, 0, 0));
            AutomationProperties.SetHeadingLevel(title, 1);
            top.Children.AddRange([back, title]);
            DockPanel.SetDock(top, Dock.Top);
            var sight = new Viewbox { Child = _sight, Stretch = Stretch.Uniform };
            Child = new DockPanel { Children = { top, bar, sight } };
            Starting = Started();
        }

        // The page count beside the shutter, and what can be pressed while a picture is taken.
        private void Shown()
        {
            if (_view != View.Camera || _last == null) return;
            _shutter!.IsEnabled = !_taking && _running;
            _done!.IsEnabled = !_taking && _shots.Count > 0;
            _last.IsVisible = _shots.Count > 0;
            if (_shots.Count == 0) return;
            var count = K.Text(_shots.Count.ToString(System.Globalization.CultureInfo.CurrentCulture), 14, "OnPrimaryBrush");
            (count.HorizontalAlignment, count.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            var shade = new Border { Background = K.P["PrimaryBrush"], Opacity = 0.85, Width = 22, Height = 22, CornerRadius = new(11), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = count };
            _last.Child = new Panel { Children = { new Image { Source = Small(_shots[^1]), Stretch = Stretch.UniformToFill }, shade } };
        }

        private async Task Started()
        {
            try
            {
                if (!await _camera.Allowed())
                {
                    App.Toast(W["Phone_CameraDenied"]);
                    if (_shots.Count == 0) App.Close(this);
                    return;
                }
                await _camera.Start(Seen);
                _running = true;
                Shown();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Scan_Failed"] + " " + ex.Message);
                if (_shots.Count == 0) App.Close(this);
            }
        }

        private void Stop()
        {
            if (!_running) return;
            _running = false;
            _camera.Stop();
        }

        // On the camera's thread. A picture that comes while the one before is still being drawn is let go.
        private void Seen(Picture frame)
        {
            if (Interlocked.Exchange(ref _showing, 1) == 1) return;
            var corners = ScanPictures.Edges(frame);
            Dispatcher.UIThread.Post(() =>
            {
                try { if (_view == View.Camera && _running) Draw(frame, corners); }
                finally { Volatile.Write(ref _showing, 0); }
            });
        }

        private void Draw(Picture frame, Point[] corners)
        {
            if (_frame is not { } bitmap || bitmap.PixelSize.Width != frame.Width || bitmap.PixelSize.Height != frame.Height)
            {
                _frame = bitmap = new WriteableBitmap(new(frame.Width, frame.Height), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                (_sight.Width, _sight.Height, _preview.Width, _preview.Height) = (frame.Width, frame.Height, frame.Width, frame.Height);
                _outline.StrokeThickness = Math.Max(frame.Width, frame.Height) / 240.0;
            }
            Copy(frame, bitmap);
            _preview.Source = null;
            _preview.Source = bitmap;
            bool whole = corners.SequenceEqual(ScanPictures.Whole);
            _outline.IsVisible = !whole;
            _outline.Points = [.. corners.Select(c => new Point(c.X * frame.Width, c.Y * frame.Height))];
        }

        private void Take()
        {
            if (_taking || !_running) return;
            Taking = Taken();
        }

        private async Task Taken()
        {
            _taking = true;
            Shown();
            try
            {
                var photo = await _camera.Take();
                var shot = new Shot(photo, await Task.Run(() => ScanPictures.Edges(photo)));
                if (_retaking >= 0 && _retaking < _shots.Count)
                {
                    _shots[_retaking] = shot;
                    int page = _retaking;
                    _retaking = -1;
                    Edit(page);
                    return;
                }
                _shots.Add(shot);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Scan_Failed"] + " " + ex.Message);
            }
            finally
            {
                _taking = false;
                Shown();
            }
        }

        // ---- The pages ----

        private void List()
        {
            if (_shots.Count == 0 || _taking) return;
            Stop();
            _view = View.List;
            _editing = -1;
            var body = new StackPanel();
            for (int i = 0; i < _shots.Count; i++)
            {
                int page = i;
                var small = new Border { Width = 40, Height = 52, CornerRadius = new(4), ClipToBounds = true, Child = new Image { Source = Small(_shots[i]), Stretch = Stretch.UniformToFill } };
                body.Children.Add(K.Row(W.Of("PageOf", i + 1, _shots.Count), () => Edit(page), before: small));
            }
            body.Children.Add(K.Row(W["Phone_TakePicture"], Shoot, "camera"));
            var looks = new[] { (ScanLook.Original, W["Paragraph_Original"]), (ScanLook.Gray, W["Tf_Grayscale"]), (ScanLook.BlackWhite, W["Tf_BlackWhite"]) };
            var look = Pick(W.Short("Tf_ColorMode"), looks, () => looks.First(l => l.Item1 == _look), l => l.Item2, l =>
            {
                _look = l.Item1;
                foreach (var shot in _shots) shot.Small = null;
                List();
            });
            look.Margin = new(0, 0, 0, 12);
            body.Children.Add(look);
            if (App.Reading is { } reading && App.Viewer != null)
                body.Children.Add(K.Row(W.Of("Phone_ScanAddTo", reading.File.Name), () => Finish(add: true), "putin"));
            body.Children.Add(K.Row(W["Phone_ScanNew"], () => Finish(add: false), "document"));
            Child = Titled(W["Scan_Title"], body);
        }

        // A small picture of the page as it will be kept, made once for each look.
        private Bitmap Small(Shot shot) => shot.Small ??= Show(ScanPictures.Looked(ScanPictures.Flatten(shot.Photo, shot.Corners, 160), _look));

        // ---- One page ----

        private void Edit(int page)
        {
            Stop();
            _view = View.Page;
            _editing = page;
            var shot = _shots[page];
            var photo = ScanPictures.Flatten(shot.Photo, ScanPictures.Whole, 1200);
            double reach = Math.Max(photo.Width, photo.Height) / 22.0;
            var area = new Canvas { Width = photo.Width, Height = photo.Height, Background = Brushes.Transparent };
            var outline = new Polygon { Stroke = K.P["PrimaryBrush"], StrokeThickness = reach / 5, Fill = new SolidColorBrush(Colors.White, 0.08) };
            var handles = Enumerable.Range(0, 4).Select(_ => new Ellipse
            {
                Width = reach * 2, Height = reach * 2, Fill = new SolidColorBrush(K.P.Color("PrimaryBrush"), 0.35), Stroke = K.P["PrimaryBrush"], StrokeThickness = reach / 5,
            }).ToArray();
            area.Children.Add(new Image { Source = Show(photo), Width = photo.Width, Height = photo.Height });
            area.Children.Add(outline);
            area.Children.AddRange(handles);
            void Place()
            {
                var points = shot.Corners.Select(c => new Point(c.X * photo.Width, c.Y * photo.Height)).ToList();
                outline.Points = points;
                for (int i = 0; i < 4; i++) { Canvas.SetLeft(handles[i], points[i].X - reach); Canvas.SetTop(handles[i], points[i].Y - reach); }
            }
            Place();
            int held = -1;
            area.PointerPressed += (_, e) =>
            {
                var at = e.GetPosition(area);
                double nearest = reach * 2.5;
                for (int i = 0; i < 4; i++)
                {
                    var c = shot.Corners[i];
                    double d = Math.Sqrt(Math.Pow(c.X * photo.Width - at.X, 2) + Math.Pow(c.Y * photo.Height - at.Y, 2));
                    if (d < nearest) (nearest, held) = (d, i);
                }
                if (held < 0) return;
                e.Pointer.Capture(area);
                e.Handled = true;
            };
            area.PointerMoved += (_, e) =>
            {
                if (held < 0) return;
                var at = e.GetPosition(area);
                var corners = shot.Corners.ToArray();
                corners[held] = new(Math.Clamp(at.X / photo.Width, 0, 1), Math.Clamp(at.Y / photo.Height, 0, 1));
                shot.Corners = corners;
                Place();
            };
            area.PointerReleased += (_, e) =>
            {
                if (held < 0) return;
                held = -1;
                shot.Small = null;
                e.Pointer.Capture(null);
            };
            AutomationProperties.SetName(area, W["Phone_ScanEdgesHint"]);

            var hint = K.Text(W["Phone_ScanEdgesHint"], 14, "MutedTextBrush");
            hint.Margin = new(0, 10, 0, 4);
            var body = new StackPanel
            {
                Children =
                {
                    new Viewbox { Child = area, Stretch = Stretch.Uniform, MaxHeight = 420, Margin = new(0, 4, 0, 0) },
                    hint,
                    K.Row(W["Ctx_RotateCWShort"], () => Turn(page), "turnright"),
                    K.Row(W["Phone_Retake"], () => { _retaking = page; Shoot(); }, "camera"),
                    K.Row(W["Ctx_DeletePage"], () => Delete(page), "trash"),
                },
            };
            Child = Titled(W.Of("PageOf", page + 1, _shots.Count), body);
        }

        // A quarter clockwise. The corners go round with the photo.
        private void Turn(int page)
        {
            var shot = _shots[page];
            shot.Photo = ScanPictures.Turn(shot.Photo);
            var c = shot.Corners.Select(p => new Point(1 - p.Y, p.X)).ToArray();
            shot.Corners = [c[3], c[0], c[1], c[2]];
            shot.Small = null;
            Edit(page);
        }

        private void Delete(int page)
        {
            _shots.RemoveAt(page);
            if (_shots.Count == 0) Shoot();
            else List();
        }

        // ---- Keeping them ----

        private void Finish(bool add)
        {
            if (!Finishing.IsCompleted) return;
            Finishing = Finished(add);
        }

        private async Task Finished(bool add)
        {
            var shots = _shots.Select(s => (s.Photo, s.Corners)).ToList();
            var look = _look;
            var jpeg = App.Host.Jpeg;
            Child = Titled(W["Scan_Title"], K.Text(W["Phone_Working"], 16, "MutedTextBrush"));
            byte[] bytes;
            try
            {
                bytes = await Task.Run(() => ScanPictures.Document([.. shots.Select(s => ScanPictures.Flatten(s.Photo, s.Corners))], look, jpeg));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Scan_Failed"] + " " + ex.Message);
                List();
                return;
            }
            App.Close(this);
            if (add && App.Viewer is { } viewer)
            {
                await viewer.Change(f => new PdfIncrementalPageEditor(f.Document).InsertImportedDocument(f.Pages.Count, PdfDocument.Open(bytes)).Build());
                App.Toast(W.Counted("Scan_Done", shots.Count, shots.Count));
                return;
            }
            string name = $"{W["Scan_Start"]} {DateTime.Now:yyyy-MM-dd HHmm}.pdf";
            await App.Made(name, bytes);
        }

        /// <summary>Back goes from a page to the list, and from the list to the camera. Pages taken are not
        /// thrown away unasked.</summary>
        internal override void Leave()
        {
            switch (_view)
            {
                case View.Page: List(); return;
                case View.List: Shoot(); return;
            }
            if (_shots.Count == 0) { Stop(); App.Close(this); return; }
            _ = Discard();
        }

        private async Task Discard()
        {
            if (!await Dialogs.Ask(App, W["Scan_Title"], _shots.Count == 1 ? W["Phone_ScanDiscardOne"] : W.Of("Phone_ScanDiscard", _shots.Count), "trash", W["Btn_OK"])) return;
            Stop();
            App.Close(this);
        }

        // ---- Pictures ----

        internal static WriteableBitmap Show(Picture picture)
        {
            var bitmap = new WriteableBitmap(new(picture.Width, picture.Height), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            Copy(picture, bitmap);
            return bitmap;
        }

        private static void Copy(Picture picture, WriteableBitmap bitmap)
        {
            using var into = bitmap.Lock();
            int row = picture.Width * 4;
            if (into.RowBytes == row) { Marshal.Copy(picture.Pixels, 0, into.Address, row * picture.Height); return; }
            for (int y = 0; y < picture.Height; y++) Marshal.Copy(picture.Pixels, y * row, into.Address + y * into.RowBytes, row);
        }
    }
}
