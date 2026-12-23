using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using KillerPDF.Services.Signing;

namespace KillerPDF.Screens
{
    /// <summary>The visible signature: the page with it on, which a tap opens to drag it into place, and its words,
    /// their size, a handwritten signature and the saved looks. The Windows app's signing window has the same.</summary>
    internal sealed partial class SignPage
    {
        // The look that was signed with last, by name.
        private const string LookSetting = "SignLook";
        private const int ByHand = 4;
        private static readonly string[] Positions = ["Sign_BottomLeft", "Sign_BottomRight", "Sign_TopLeft", "Sign_TopRight", "Sign_ByHand"];
        private static readonly double[] TextSizes = [6, 7, 8, 9, 10, 11, 12, 14, 16, 18, 24, 36, 48, 72];

        private readonly TextBox _words;
        private readonly Control _wordsField;
        private readonly SignatureLooks _looks;
        private int _page, _position = 1;
        private SignaturePart _part;
        private double _across = 220, _down = 72, _textSize = 9;
        private Signature? _hand;
        private string? _look;
        // A certified document takes the signature in its own field, and nowhere else.
        private SigningField? _field;
        private Image? _face;
        private bool _due;
        private CancellationTokenSource? _drawing;

        /// <summary>Done when the page behind the signature is drawn.</summary>
        internal Task Drawing { get; private set; } = Task.CompletedTask;

        /// <summary>Done when the look asked for last is kept, or was called off.</summary>
        internal Task Saving { get; private set; } = Task.CompletedTask;

        private void BuildVisible(Reading reading, SigningChoices choices)
        {
            _field = choices.Field;
            _page = Math.Clamp(_field?.PageIndex ?? _page, 0, reading.File.Pages.Count - 1);
            var info = reading.File.Info[_page];
            _part = _field is { } field ? SignatureFace.PartOf(info, field.Left, field.Bottom, field.Width, field.Height)
                : _position == ByHand ? SignatureFace.Keep(info, _part with { Width = _across, Height = _down })
                : SignatureFace.Corner(info, _position is 1 or 3, _position is 2 or 3, _across, _down);

            _body.Children.Add(Preview(reading));
            if (_field == null)
                _body.Children.Add(Pick(W.Short("Sign_Position"), () => W[Positions[_position]], () => Positions.Select((key, i) =>
                    (W[key], i == _position, (Action)(() =>
                    {
                        if (i == ByHand) { PlaceByHand(); return; }
                        _position = i;
                        Build();
                    })))));
            var where = K.Text(W.Of("PageOf", _page + 1, reading.File.Pages.Count), 13, "MutedTextBrush");
            where.Margin = new(0, 8, 0, 0);
            _body.Children.Add(where);

            _body.Children.Add(Label("Sign_AppearanceText"));
            _body.Children.Add(_wordsField);
            _body.Children.Add(Pick(W["Sign_FontSize"], TextSizes.Append(_textSize).Distinct().Order(), () => _textSize,
                size => size.ToString("0.##", CultureInfo.CurrentCulture), size => { _textSize = size; Redraw(); }));

            _body.Children.Add(Label("Sign_Hand"));
            _body.Children.Add(Hand());

            var looks = _looks.All();
            if (looks.Count > 0)
                _body.Children.Add(Pick(W["Sign_Look"], () => _look ?? W["FieldBorder_None"], () => looks.Select(look =>
                    (look.Name, look.Name == _look, (Action)(() => { Take(look); Build(); })))));
            _body.Children.Add(K.Row(W["Sign_LookSave"], () => Saving = SaveLook(), "save", hint: W["Sign_LookHint"]));
            if (_look != null) _body.Children.Add(K.Row(W["Ctx_BmDelete"], DeleteLook, "trash", hint: _look));
        }

        // ---- The page with the signature on it ----

        private Control Preview(Reading reading)
        {
            var (width, height) = SignatureFace.Shown(reading.File.Info[_page]);
            var paper = new Image { Width = width, Height = height, Stretch = Stretch.Fill };
            _face = new Image { Stretch = Stretch.Fill };
            // A page is the same way around in every language.
            var sheet = new Canvas { Width = width, Height = height, Background = Brushes.White, FlowDirection = FlowDirection.LeftToRight, Children = { paper, _face } };
            var shown = new Border
            {
                Child = new Viewbox { Child = sheet, MaxHeight = 300 }, BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 10, 0, 6),
            };
            Drawing = Draw(reading.File, _page, paper);
            Redraw();
            if (_field != null)
            {
                AutomationProperties.SetName(shown, W["Sign_VisibleAppearance"]);
                return shown;
            }
            var tap = K.Button(shown, W["Sign_ByHand"], PlaceByHand, 0);
            AutomationProperties.SetHelpText(tap, W["Phone_PlaceHint"]);
            tap.HorizontalAlignment = HorizontalAlignment.Center;
            return tap;
        }

        private async Task Draw(PdfFile file, int page, Image into)
        {
            _drawing?.Cancel();
            var stop = _drawing = new CancellationTokenSource();
            try
            {
                var picture = await Task.Run(() => file.Render(page, 700, stop.Token), stop.Token);
                if (!stop.IsCancellationRequested) into.Source = ScanPage.Show(picture);
            }
            catch (OperationCanceledException) { }
            // A page that can't be drawn can still be signed; the signature is placed on an empty sheet.
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
        }

        // Once for everything that changed since the last time.
        private void Redraw()
        {
            if (_due) return;
            _due = true;
            Dispatcher.UIThread.Post(() =>
            {
                _due = false;
                if (!_visible || _face is not { } face) return;
                (face.Width, face.Height) = (_part.Width, _part.Height);
                Canvas.SetLeft(face, _part.X);
                Canvas.SetTop(face, _part.Y);
                face.Source = Face(_part.Width, _part.Height);
            }, DispatcherPriority.Background);
        }

        private IImage? Face(double width, double height)
        {
            string name = _key?.Name ?? (Settings.Get(NameSetting) is { Length: > 0 } kept ? kept : W["Sign_PreviewSigner"]);
            try
            {
                var drawn = SignatureFace.Picture(width, height, Look(name, DateTimeOffset.Now), (int)Math.Clamp(width * 3, 64, 2400));
                return ScanPage.Show(new Picture(drawn.Pixels.ToArray(), drawn.Width, drawn.Height));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); return null; }
        }

        private VisibleLook Look(string name, DateTimeOffset when) => new(
            KillerPDF.Screens.Signing.Shown(_words.Text ?? "", name, when, _reason.Text, _location.Text), _textSize,
            text => Marks.FontFor(App.Host.FontFiles, text),
            _hand is { } hand ? new SignatureHand(hand.CanvasWidth, hand.CanvasHeight, content => Placing.Strokes(content, hand, hand.CanvasWidth, hand.CanvasHeight)) : null,
            SignatureWords.Shape);

        // Over the whole screen, to be dragged into place and sized by its corner.
        private void PlaceByHand()
        {
            if (App.Reading is not { } reading) return;
            var (width, height) = SignatureFace.Shown(reading.File.Info[_page]);
            var face = new Image { Stretch = Stretch.Fill };
            App.Show(new PlacePage(App, W["Sign_Name"], face, 0, 0.4, null,
                start: new Rect(_part.X / width, _part.Y / height, _part.Width / width, _part.Height / height),
                page: _page, smallest: new Size(SignatureFace.MinWidth, SignatureFace.MinHeight),
                sized: size => face.Source = Face(size.Width, size.Height),
                chosen: (page, part) =>
                {
                    var (across, down) = SignatureFace.Shown(reading.File.Info[page]);
                    (_page, _position) = (page, ByHand);
                    _part = new(part.X * across, part.Y * down, part.Width * across, part.Height * down);
                    (_across, _down) = (_part.Width, _part.Height);
                    Build();
                }));
        }

        // ---- Handwriting and looks ----

        // The signature that goes in, as it looks, with a way to leave it out again.
        private Control Hand()
        {
            void Choose() => App.Show(new SignaturesPage(App, chosen: signature => { _hand = signature; Build(); }), HandGone);
            if (_hand is not { } hand)
            {
                var none = this.Choose(W["Sign_Hand"], W["FieldBorder_None"], Choose);
                none.Margin = new(0, 6, 0, 0);
                return none;
            }
            var paper = new Border { Background = Brushes.White, CornerRadius = K.P.Corner(), Height = 76, Padding = new(10, 6), Child = StrokesView.Of(hand) };
            var change = K.Button(paper, W["Sign_Hand"], Choose, 0);
            (change.HorizontalAlignment, change.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
            var without = K.IconButton("x", W["Sig_Clear"], () => { _hand = null; Build(); });
            DockPanel.SetDock(without, Dock.Right);
            return new DockPanel { Margin = new(0, 6, 0, 0), Children = { without, change } };
        }

        // The one in use may have been taken off the phone on that screen.
        private void HandGone()
        {
            if (_hand is not { } hand || new SignatureStore(App.Host).All().Any(s => s.Id == hand.Id)) return;
            _hand = null;
            Build();
        }

        private void Take(SavedLook look)
        {
            _look = look.Name;
            _words.Text = look.Text;
            (_textSize, _across, _down) = (look.FontSize, look.Width, look.Height);
            // Handwriting that was taken off the phone since is left out.
            _hand = new SignatureStore(App.Host).All().FirstOrDefault(s => s.Id == look.SignatureId);
        }

        private async Task SaveLook()
        {
            string? name = await Dialogs.Line(App, W["Sign_LookSave"], _look ?? "", W["Btn_Save"], text => text.Length == 0 ? W["TStamp_Name"] : null);
            if (name == null) return;
            // On a page smaller than the smallest signature, the signature is smaller too.
            var look = new SavedLook
            {
                Name = name, Text = _words.Text ?? "", FontSize = _textSize, SignatureId = _hand?.Id,
                Width = Math.Max(SignatureFace.MinWidth, Math.Round(_across)), Height = Math.Max(SignatureFace.MinHeight, Math.Round(_down)),
            };
            if (!look.IsUsable) { App.Toast(W["Sign_BadAppearance"]); return; }
            Keep(() => _looks.Save(look), name);
        }

        private void DeleteLook()
        {
            if (_look is { } name) Keep(() => _looks.Delete(name), null);
        }

        private void Keep(Action change, string? look)
        {
            try { change(); _look = look; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); }
            Build();
        }
    }
}
