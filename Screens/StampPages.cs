using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Writing;

namespace KillerPDF.Screens
{
    /// <summary>Writes into a page's own content, the way the Windows app burns its page numbers and watermark:
    /// drawn in the page as it is shown, from its bottom left corner upward, whatever way the page is turned.</summary>
    internal static class Burning
    {
        internal static byte[] Write(PdfFile file, IEnumerable<int> pages, Action<int, PdfContentStreamBuilder, double, double> draw)
        {
            var editor = new PdfIncrementalPageEditor(file.Document);
            bool any = false;
            foreach (int index in pages)
            {
                var page = file.Info[index];
                var shown = file.Pages[index];
                double sw = shown.Width, sh = shown.Height, pw = page.Width, ph = page.Height;
                // As Placing.Stamp turns a shown box onto the page: the page is shown turned clockwise.
                var (a, b, c, d, e, f) = page.Rotation switch
                {
                    90 => (0, ph / sw, -pw / sh, 0, pw, 0),
                    180 => (-pw / sw, 0, 0, -ph / sh, pw, ph),
                    270 => (0, -ph / sw, pw / sh, 0, 0, ph),
                    _ => (1d, 0d, 0d, 1d, 0d, 0d),
                };
                // The overlay starts at the sheet's corner, not the corner of the part of it that is shown.
                double left = Math.Max(0, page.Left), bottom = Math.Max(0, page.Bottom);
                var content = new PdfContentStreamBuilder().SaveState().Transform(a, b, c, d, e + left, f + bottom);
                draw(index, content, sw, sh);
                content.RestoreState();
                editor.AppendPageArtifact(index, left + pw, bottom + ph, content);
                any = true;
            }
            if (!any) throw new InvalidOperationException("No page was chosen.");
            return editor.Build();
        }

        /// <summary>One line of words with its baseline at a place, in a color and see-through as asked.</summary>
        internal static void Line(PdfContentStreamBuilder content, TrueTypeFont font, double size, string text, double x, double baseline, Color color, double opacity) =>
            content.SaveState().SetFillRgb(color.R / 255d, color.G / 255d, color.B / 255d).SetOpacity(opacity)
                .BeginText().SetFont(font, size).SetTextMatrix(1, 0, 0, 1, x, baseline).ShowUnicodeText(text).EndText().RestoreState();

        internal static double Measure(TrueTypeFont font, string text, double size) =>
            text.EnumerateRunes().Sum(r => font.GetPdfAdvanceWidth(font.GetGlyphId(r.Value))) * size / 1000;

        /// <summary>The pages a range names, as the Windows app reads one: "1-3, 5", and all of them when empty.</summary>
        internal static SortedSet<int> Range(string? range, int count)
        {
            var set = new SortedSet<int>();
            if (string.IsNullOrWhiteSpace(range))
            {
                for (int i = 0; i < count; i++) set.Add(i);
                return set;
            }
            foreach (string part in range.Split(',', '،', '，'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                int dash = p.IndexOf('-', 1);
                if (dash > 0)
                {
                    if (int.TryParse(p[..dash].Trim(), CultureInfo.InvariantCulture, out int from) && int.TryParse(p[(dash + 1)..].Trim(), CultureInfo.InvariantCulture, out int to))
                        for (int i = Math.Max(1, Math.Min(from, to)), last = Math.Min(count, Math.Max(from, to)); i <= last; i++) set.Add(i - 1);
                }
                else if (int.TryParse(p, CultureInfo.InvariantCulture, out int single) && single >= 1 && single <= count) set.Add(single - 1);
            }
            return set;
        }
    }

    /// <summary>Where on a page a stamp sits, as the Windows app's Position list names the places.</summary>
    internal enum Spot { TopLeft, TopCenter, TopRight, Center, BottomLeft, BottomCenter, BottomRight }

    /// <summary>Stamp Pages: page numbers and a watermark, each over its own pages, written into the pages as the
    /// Windows app writes them. Undo takes them off again.</summary>
    internal sealed class StampPage : Page
    {
        private static readonly Spot[] NumberSpots = [Spot.TopLeft, Spot.TopCenter, Spot.TopRight, Spot.BottomLeft, Spot.BottomCenter, Spot.BottomRight];
        private static readonly Spot[] MarkSpots = [Spot.TopLeft, Spot.TopCenter, Spot.TopRight, Spot.Center, Spot.BottomLeft, Spot.BottomCenter, Spot.BottomRight];
        private static readonly double[] NumberSizes = [8, 10, 12, 14, 18];
        private static readonly double[] MarkSizes = [36, 48, 64, 96];
        private static readonly double[] Scales = [0.5, 1, 1.5, 2];
        private static readonly double[] Angles = [0, 45, 90];
        private static readonly double[] Opacities = [0.1, 0.25, 0.5, 0.75, 1];
        private static readonly (uint Argb, string Key)[] Colors =
            [(0xFF000000, "Color_Black"), (0xFF888888, "Phone_Gray"), (0xFFC62828, "Color_Red"), (0xFF1F4FBF, "Color_Blue")];

        private readonly TextBox _format, _start, _numberPages, _text, _markPages;
        private readonly WrapPanel _numberSpots = Chips(), _numberSizes = Chips(), _numberColors = Chips();
        private readonly WrapPanel _scales = Chips(), _kinds = Chips(), _markSpots = Chips(), _markSizes = Chips(), _angles = Chips(), _opacities = Chips(), _markColors = Chips();
        private readonly StackPanel _numbers, _mark, _textPart, _picturePart;
        private readonly TextBlock _pictureName, _wrong;
        private bool _numbering = true, _marking, _mirror, _isPicture;
        private Spot _numberSpot = Spot.BottomCenter, _markSpot = Spot.Center;
        private double _numberSize = 12, _markSize = 64, _scale = 1, _angle = 45, _opacity = 0.25;
        private Color _numberColor = Color.FromUInt32(0xFF000000), _markColor = Color.FromUInt32(0xFF888888);
        private Picture? _picture;
        private static readonly double[] ClearWidths = [0.1, 0.2, 0.3, 0.5, 1];
        private static readonly double[] ClearHeights = [0.04, 0.06, 0.1, 0.2];
        private readonly TextBox _clearPages;
        private readonly WrapPanel _clearSpots = Chips(), _clearWidths = Chips(), _clearHeights = Chips();
        private readonly StackPanel _clear;
        private bool _clearing;
        private Spot _clearSpot = Spot.BottomCenter;
        private double _clearWidth = 0.3, _clearHeight = 0.06;

        internal StampPage(AppView app) : base(app)
        {
            var body = new StackPanel();
            body.Children.Add(Line(W["Stamp_SecNumbers"], null, K.Switch(_numbering, W["Stamp_SecNumbers"], on => { _numbering = on; Shown(); })));
            _format = Boxed(W["Stamp_Format"], "{n}");
            _start = Boxed(W["Stamp_StartAt"], "1", digits: true);
            _numberPages = Boxed(W["Stamp_Pages"], "");
            _numberPages.PlaceholderText = W["Print_AllPages"];
            var hint = K.Text(W["Stamp_Hint"], 13, "DimTextBrush");
            hint.Margin = new(0, 4, 0, 0);
            _numbers = new StackPanel
            {
                Children =
                {
                    Label("Stamp_Format"), Spaced(K.Field(_format)), hint,
                    Label("Stamp_StartAt"), Spaced(K.Field(_start)),
                    Label("Stamp_Position"), _numberSpots,
                    Label("Stamp_FontSize"), _numberSizes,
                    Label("Stamp_Color"), _numberColors,
                    Label("Stamp_Pages"), Spaced(K.Field(_numberPages)),
                    Line(W["Stamp_Mirror"], null, K.Switch(_mirror, W["Stamp_Mirror"], on => _mirror = on)),
                },
            };
            body.Children.Add(_numbers);

            var markLine = Line(W["Stamp_SecWatermark"], null, K.Switch(_marking, W["Stamp_SecWatermark"], on => { _marking = on; Shown(); }));
            markLine.Margin = new(0, 12, 0, 0);
            body.Children.Add(markLine);
            _text = Boxed(W["Stamp_WmTextLabel"], W["Stamp_DefaultText"]);
            _markPages = Boxed(W["Stamp_Pages"], "");
            _markPages.PlaceholderText = W["Print_AllPages"];
            _pictureName = K.Text("", 14, "MutedTextBrush");
            _textPart = new StackPanel { Children = { Label("Stamp_WmTextLabel"), Spaced(K.Field(_text)), Label("Stamp_FontSize"), _markSizes, Label("Stamp_Color"), _markColors } };
            _picturePart = new StackPanel { Children = { K.Row(W.Short("Stamp_ChooseImage"), Choose, "image"), _pictureName, Label("Stamp_Scale"), _scales } };
            _mark = new StackPanel
            {
                Children =
                {
                    _kinds, _textPart, _picturePart,
                    Label("Stamp_Position"), _markSpots,
                    Label("Stamp_Angle"), _angles,
                    Label("Stamp_Opacity"), _opacities,
                    Label("Stamp_Pages"), Spaced(K.Field(_markPages)),
                },
            };
            _kinds.Margin = new(0, 6, 0, 0);
            body.Children.Add(_mark);

            var clearLine = Line(W["Stamp_SecClear"], null, K.Switch(_clearing, W["Stamp_SecClear"], on => { _clearing = on; Shown(); }));
            clearLine.Margin = new(0, 12, 0, 0);
            body.Children.Add(clearLine);
            _clearPages = Boxed(W["Stamp_Pages"], "");
            _clearPages.PlaceholderText = W["Print_AllPages"];
            var clearHint = K.Text(W["Stamp_ClearHint"], 13, "DimTextBrush");
            clearHint.Margin = new(0, 4, 0, 0);
            _clear = new StackPanel
            {
                Children =
                {
                    clearHint,
                    Label("Stamp_Position"), _clearSpots,
                    Label("Stamp_AreaWidth"), _clearWidths,
                    Label("Stamp_AreaHeight"), _clearHeights,
                    Label("Stamp_Pages"), Spaced(K.Field(_clearPages)),
                },
            };
            body.Children.Add(_clear);
            _wrong = Dialogs.Wrong(K);
            body.Children.Add(_wrong);
            var go = K.Primary("tick", W["Tf_Apply"], Apply, words: true);
            go.Margin = new(0, 20, 0, 0);
            body.Children.Add(go);
            Child = Titled(W["Stamp_Suffix"], body);
            Shown();
        }

        /// <summary>Done when the stamps are on the pages.</summary>
        internal Task Stamping { get; private set; } = Task.CompletedTask;

        private TextBox Boxed(string name, string text, bool digits = false)
        {
            var box = K.Box("");
            box.Text = text;
            Avalonia.Automation.AutomationProperties.SetName(box, name);
            if (digits) TextInputOptions.SetContentType(box, TextInputContentType.Digits);
            return box;
        }

        private static Border Spaced(Border field)
        {
            field.Margin = new(0, 4, 0, 0);
            return field;
        }


        private string Named(Spot spot) => W[spot switch
        {
            Spot.TopLeft => "Pos_TopLeft",
            Spot.TopCenter => "Pos_TopCenter",
            Spot.TopRight => "Pos_TopRight",
            Spot.Center => "Pos_Center",
            Spot.BottomLeft => "Pos_BottomLeft",
            Spot.BottomCenter => "Pos_BottomCenter",
            _ => "Pos_BottomRight",
        }];

        private static string Percent(double value) => (value * 100).ToString("0", CultureInfo.CurrentCulture) + "%";
        private string Number(double value) => value.ToString("0", App.Host.Region);

        // Every choice drawn again, with the parts that are off hidden.
        private void Shown()
        {
            _numbers.IsVisible = _numbering;
            _mark.IsVisible = _marking;
            _textPart.IsVisible = !_isPicture;
            _picturePart.IsVisible = _isPicture;
            _pictureName.IsVisible = _picture != null;
            Fill(_numberSpots, NumberSpots, s => s == _numberSpot, Named, s => _numberSpot = s);
            Fill(_numberSizes, NumberSizes, s => s == _numberSize, Number, s => _numberSize = s);
            Fill(_numberColors, Colors, c => c.Argb == _numberColor.ToUInt32(), c => W[c.Key], c => _numberColor = Color.FromUInt32(c.Argb));
            Fill(_kinds, [false, true], p => p == _isPicture, p => W[p ? "Stamp_WmImage" : "Stamp_WmText"], p => _isPicture = p);
            Fill(_markSizes, MarkSizes, s => s == _markSize, Number, s => _markSize = s);
            Fill(_markColors, Colors, c => c.Argb == _markColor.ToUInt32(), c => W[c.Key], c => _markColor = Color.FromUInt32(c.Argb));
            Fill(_scales, Scales, s => s == _scale, Percent, s => _scale = s);
            Fill(_markSpots, MarkSpots, s => s == _markSpot, Named, s => _markSpot = s);
            Fill(_angles, Angles, a => a == _angle, a => Number(a) + "°", a => _angle = a);
            Fill(_opacities, Opacities, o => o == _opacity, Percent, o => _opacity = o);
            _clear.IsVisible = _clearing;
            Fill(_clearSpots, MarkSpots, s => s == _clearSpot, Named, s => _clearSpot = s);
            Fill(_clearWidths, ClearWidths, w => w == _clearWidth, Percent, w => _clearWidth = w);
            Fill(_clearHeights, ClearHeights, h => h == _clearHeight, Percent, h => _clearHeight = h);
        }

        /// <summary>Where the area to clear sits, in parts of the page as shown, inside the margins the stamps keep,
        /// as on Windows.</summary>
        internal static Rect ClearArea(Spot spot, double width, double height)
        {
            double w = Math.Clamp(width, 0.01, 1), h = Math.Clamp(height, 0.01, 1);
            const double mx = 0.05, my = 0.04;
            double x = spot is Spot.TopLeft or Spot.BottomLeft ? mx : spot is Spot.TopRight or Spot.BottomRight ? 1 - w - mx : (1 - w) / 2;
            double y = spot is Spot.TopLeft or Spot.TopCenter or Spot.TopRight ? my : spot == Spot.Center ? (1 - h) / 2 : 1 - h - my;
            return new Rect(Math.Clamp(x, 0, 1 - w), Math.Clamp(y, 0, 1 - h), w, h);
        }

        private void Fill<T>(WrapPanel panel, IEnumerable<T> values, Func<T, bool> chosen, Func<T, string> name, Action<T> choose)
        {
            panel.Margin = new(0, 6, 0, 0);
            panel.Children.Clear();
            foreach (T value in values) panel.Children.Add(K.Chip(name(value), chosen(value), () => { choose(value); Shown(); }));
        }

        private async void Choose()
        {
            if (await App.PickPicture() is not { } picked) return;
            try
            {
                await using var stream = await picked.Read();
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                _picture = App.Host.Decode(memory.ToArray());
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); _picture = null; }
            if (_picture == null) { App.Toast(W["Err_LoadImageFailed"] + " " + picked.Name); return; }
            _pictureName.Text = "⁨" + picked.Name + "⁩";
            Shown();
        }

        private void Apply()
        {
            if (App.Reading is not { } reading || App.Viewer is not { } viewer) return;
            _wrong.IsVisible = false;
            int count = reading.File.Pages.Count;
            var numbered = _numbering ? Burning.Range(_numberPages.Text, count) : [];
            var marked = _marking ? Burning.Range(_markPages.Text, count) : [];
            var cleared = _clearing ? Burning.Range(_clearPages.Text, count) : [];
            if (numbered.Count + marked.Count + cleared.Count == 0) { _wrong.Say(W["Print_NoPages"]); return; }
            if (!int.TryParse((_start.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int start)) start = 1;
            string format = string.IsNullOrEmpty(_format.Text) ? "{n}" : _format.Text;
            string words = _text.Text ?? "";
            if (_marking && (_isPicture ? _picture == null : words.Trim().Length == 0)) { _wrong.Say(W[_isPicture ? "Stamp_ChooseImage" : "Stamp_WmTextLabel"]); return; }
            var fonts = App.Host.FontFiles;
            var stamp = new Stamp(format, start, _numberSpot, _numberSize, _numberColor, _mirror,
                words, _isPicture ? _picture : null, _markSpot, _markSize, _scale, _angle, _opacity, _markColor);
            App.Close(this);
            int pages = numbered.Union(marked).Count();
            var area = ClearArea(_clearSpot, _clearWidth, _clearHeight);
            Stamping = Run(viewer, cleared, area, pages == 0 ? null : file => stamp.Write(file, numbered, marked, text => Marks.FontFor(fonts, text), App.Host.Jpeg), pages);
        }

        // The area cleared first, when it is on, and then the stamps; a clear that is turned down leaves the pages
        // as they were and puts no stamps on.
        private async Task Run(DocumentView viewer, IReadOnlySet<int> cleared, Rect area, Func<PdfFile, byte[]?>? change, int pages)
        {
            string said = "";
            if (cleared.Count > 0)
            {
                await viewer.Marking;
                var file = viewer.File;
                var regions = cleared.Select(p =>
                {
                    var page = file.Info[p];
                    var on = Redacting.Area(page, area);
                    return new PdfRedactionRegion(p, new PdfContentBounds(on.Left - page.Left, on.Bottom - page.Bottom, on.Right - page.Left, on.Top - page.Bottom));
                }).ToList();
                try
                {
                    var pictures = await Task.Run(() => Redacting.PicturePages(file, regions));
                    if (pictures.Count > 0 && !await Dialogs.Ask(App, W["Stamp_Suffix"],
                            W.Of("Stamp_ClearRasterPrompt", string.Join(", ", pictures.Select(p => (p + 1).ToString(App.Host.Region)))), "redact", W["Redact_ConvertAll"]))
                        return;
                    var (bytes, result) = await Task.Run(() => Redacting.Apply(file, regions, pictures, removeOnly: true));
                    var unread = result.PagesWithUnreadImages;
                    if (unread.Count > 0 && !await Dialogs.Ask(App, W["Stamp_Suffix"],
                            W.Of(unread.Count == 1 ? "Redact_UnreadImage" : "Redact_UnreadImages", string.Join(", ", unread.Select(p => (p + 1).ToString(App.Host.Region)))), "redact", W["Btn_OK"]))
                        return;
                    await viewer.Change(now => ReferenceEquals(now, file) ? bytes : null);
                    said = W.Of("Stamp_Cleared", cleared.Count);
                }
                catch (Exception ex) when (ex is FormatException or InvalidOperationException or NotSupportedException or ArgumentException)
                {
                    App.Host.Log(ex);
                    App.Toast(W.Of("Stamp_ClearFailed", ex.Message));
                    return;
                }
            }
            if (change != null)
            {
                await viewer.Change(change);
                said = said.Length == 0 ? W.Of("Stamp_Applied", pages) : said + ". " + W.Of("Stamp_Applied", pages);
            }
            App.Toast(said);
        }
    }

    /// <summary>What Stamp Pages puts on the pages, and how it draws it, as the Windows app's burn does.</summary>
    internal sealed record Stamp(string Format, int Start, Spot NumberSpot, double NumberSize, Color NumberColor, bool Mirror,
        string Text, Picture? Picture, Spot MarkSpot, double MarkSize, double Scale, double Angle, double Opacity, Color MarkColor)
    {
        internal byte[] Write(PdfFile file, IReadOnlySet<int> numbered, IReadOnlySet<int> marked, Func<string, TrueTypeFont?> font,
            Func<byte[], int, int, byte[]>? jpeg)
        {
            int first = numbered.Count == 0 ? 0 : numbered.Min(), total = file.Pages.Count;
            PdfImage? image = Picture is { } picture ? Placing.Image(picture, jpeg) : null;
            TrueTypeFont? markFont = image == null && marked.Count > 0 ? font(Text) ?? throw new InvalidOperationException("No font has these letters.") : null;
            return Burning.Write(file, numbered.Union(marked), (index, content, width, height) =>
            {
                // The watermark goes under the number, as on Windows.
                if (marked.Contains(index)) DrawMark(content, image, markFont, width, height);
                if (!numbered.Contains(index)) return;
                string text = Format.Replace("{n}", (Start + index - first).ToString(CultureInfo.InvariantCulture))
                    .Replace("{N}", total.ToString(CultureInfo.InvariantCulture));
                if (text.Length == 0 || font(text) is not { } face) return;
                double size = NumberSize, w = Burning.Measure(face, text, size), h = size * 1.2;
                double mx = width * .05, my = height * .04;
                int across = NumberSpot is Spot.TopLeft or Spot.BottomLeft ? 0 : NumberSpot is Spot.TopRight or Spot.BottomRight ? 2 : 1;
                if (Mirror && across != 1 && index % 2 == 1) across = 2 - across;
                double x = across == 0 ? mx : across == 2 ? width - w - mx : (width - w) / 2;
                // From the top as Windows measures it, then turned upward.
                double top = NumberSpot is Spot.TopLeft or Spot.TopCenter or Spot.TopRight ? my : height - h - my;
                Burning.Line(content, face, size, text, x, height - (top + size), NumberColor, 1);
            });
        }

        private void DrawMark(PdfContentStreamBuilder content, PdfImage? image, TrueTypeFont? font, double width, double height)
        {
            double w, h;
            if (image != null)
            {
                // At its own size at 96 dots an inch, no wider than the page, then scaled.
                w = image.Width * 72.0 / 96;
                h = image.Height * 72.0 / 96;
                if (w > width) (w, h) = (width, h * width / w);
                (w, h) = (w * Scale, h * Scale);
            }
            else
            {
                h = MarkSize * 1.2;
                w = Burning.Measure(font!, Text, MarkSize);
            }
            double mx = width * .05, my = height * .04;
            double cx = MarkSpot is Spot.TopLeft or Spot.BottomLeft ? mx + w / 2 : MarkSpot is Spot.TopRight or Spot.BottomRight ? width - mx - w / 2 : width / 2;
            double fromTop = MarkSpot is Spot.TopLeft or Spot.TopCenter or Spot.TopRight ? my + h / 2 : MarkSpot == Spot.Center ? height / 2 : height - my - h / 2;
            double radians = Angle * Math.PI / 180;
            content.SaveState().Transform(Math.Cos(radians), Math.Sin(radians), -Math.Sin(radians), Math.Cos(radians), cx, height - fromTop);
            if (image != null) content.SetOpacity(Opacity).DrawImage(image, -w / 2, -h / 2, w, h);
            else Burning.Line(content, font!, MarkSize, Text, -w / 2, -MarkSize / 2, MarkColor, Opacity);
            content.RestoreState();
        }
    }

    /// <summary>Bates numbers: one number on every page, counted on from a start, with a prefix and a suffix, written
    /// by the engine the Windows app's Bates batch uses, so the pages read the same.</summary>
    internal sealed class BatesPage : Page
    {
        private static readonly Spot[] Spots = [Spot.BottomRight, Spot.BottomCenter, Spot.BottomLeft, Spot.TopRight, Spot.TopCenter, Spot.TopLeft];
        private static readonly double[] Sizes = [8, 10, 12, 14];
        private readonly TextBox _prefix, _start, _digits, _suffix;
        private readonly WrapPanel _spots = Chips(), _sizes = Chips();
        private readonly TextBlock _example, _wrong;
        private Spot _spot = Spot.BottomRight;
        private double _size = 10;
        private bool _overlap;

        internal BatesPage(AppView app) : base(app)
        {
            _prefix = Boxed(W["PageLabels_Prefix"], "");
            _start = Boxed(W["Stamp_StartAt"], "1", digits: true);
            _digits = Boxed(W["Production_Digits"], "6", digits: true);
            _suffix = Boxed(W["Production_Suffix"], "");
            _example = K.Text("", 16);
            _example.Margin = new(0, 12, 0, 0);
            _example.FlowDirection = FlowDirection.LeftToRight;
            _example.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            foreach (var box in new[] { _prefix, _start, _digits, _suffix }) box.TextChanged += (_, _) => Example();
            _wrong = Dialogs.Wrong(K);
            var body = new StackPanel
            {
                Children =
                {
                    Label("PageLabels_Prefix"), Spaced(K.Field(_prefix)),
                    Label("Stamp_StartAt"), Spaced(K.Field(_start)),
                    Label("Production_Digits"), Spaced(K.Field(_digits)),
                    Label("Production_Suffix"), Spaced(K.Field(_suffix)),
                    _example,
                    Label("Stamp_Position"), _spots,
                    Label("Stamp_FontSize"), _sizes,
                    Line(W["Production_AllowOverlap"], null, K.Switch(_overlap, W["Production_AllowOverlap"], on => _overlap = on)),
                    _wrong,
                },
            };
            _spots.Margin = _sizes.Margin = new(0, 6, 0, 0);
            var go = K.Primary("tick", W["Tf_Apply"], Apply, words: true);
            go.Margin = new(0, 20, 0, 0);
            body.Children.Add(go);
            Child = Titled(W["Phone_Bates"], body);
            Choices();
            Example();
        }

        /// <summary>Done when the numbers are on the pages, or were not.</summary>
        internal Task Numbering { get; private set; } = Task.CompletedTask;

        private TextBox Boxed(string name, string text, bool digits = false)
        {
            var box = K.Box("");
            box.Text = text;
            Avalonia.Automation.AutomationProperties.SetName(box, name);
            if (digits) TextInputOptions.SetContentType(box, TextInputContentType.Digits);
            return box;
        }

        private static Border Spaced(Border field)
        {
            field.Margin = new(0, 4, 0, 0);
            return field;
        }

        private void Choices()
        {
            _spots.Children.Clear();
            foreach (var spot in Spots)
                _spots.Children.Add(K.Chip(W[spot switch
                {
                    Spot.BottomRight => "Pos_BottomRight",
                    Spot.BottomCenter => "Pos_BottomCenter",
                    Spot.BottomLeft => "Pos_BottomLeft",
                    Spot.TopRight => "Pos_TopRight",
                    Spot.TopCenter => "Pos_TopCenter",
                    _ => "Pos_TopLeft",
                }], spot == _spot, () => { _spot = spot; Choices(); }));
            _sizes.Children.Clear();
            foreach (double size in Sizes) _sizes.Children.Add(K.Chip(size.ToString("0", App.Host.Region), size == _size, () => { _size = size; Choices(); }));
        }

        private PdfBatesMacroOptions? Options()
        {
            if (!long.TryParse((_start.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out long start) || start < 0) return null;
            if (!int.TryParse((_digits.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int digits) || digits is < 1 or > 18) return null;
            return new PdfBatesMacroOptions
            {
                StartNumber = start, DigitCount = digits, Prefix = _prefix.Text ?? "", Suffix = _suffix.Text ?? "",
                Edge = _spot is Spot.TopLeft or Spot.TopCenter or Spot.TopRight ? PdfPageFurnitureEdge.Header : PdfPageFurnitureEdge.Footer,
                Alignment = _spot is Spot.TopLeft or Spot.BottomLeft ? PdfPageFurnitureAlignment.Left
                    : _spot is Spot.TopCenter or Spot.BottomCenter ? PdfPageFurnitureAlignment.Center : PdfPageFurnitureAlignment.Right,
                FontSize = _size, AllowCollisions = _overlap,
            };
        }

        // The first page's number and the last's, as the Windows app shows the range before it writes.
        private void Example()
        {
            if (App.Reading is not { } reading || Options() is not { } options) { _example.Text = ""; return; }
            var numbers = PdfBatesNumbering.Plan([reading.File.Pages.Count], new PdfBatesNumberingOptions
            {
                StartNumber = options.StartNumber, DigitCount = options.DigitCount, Prefix = options.Prefix, Suffix = options.Suffix,
            });
            _example.Text = numbers.Count == 0 ? "" : numbers.Count == 1 ? numbers[0].Text : numbers[0].Text + " ... " + numbers[^1].Text;
        }

        private void Apply()
        {
            if (App.Reading is null || App.Viewer is not { } viewer) return;
            _wrong.IsVisible = false;
            if (Options() is not { } options) { _wrong.Say(W["Production_Digits"]); return; }
            if (options.Prefix.Concat(options.Suffix).Any(c => c > 0xFF)) { _wrong.Say(W["Phone_BatesLetters"]); return; }
            Numbering = Run(viewer, options);
        }

        private async Task Run(DocumentView viewer, PdfBatesMacroOptions options)
        {
            string? failed = null;
            await viewer.Change(file =>
            {
                try { return Numbered(file, options); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { failed = ex.Message; return null; }
            });
            if (failed != null) { _wrong.Say(W.Of("Stamp_Failed", failed)); return; }
            App.Close(this);
            App.Toast(W.Of("Stamp_Applied", App.Reading?.File.Pages.Count ?? 0));
        }

        /// <summary>The file with its Bates numbers. One that is encrypted is numbered plain and encrypted again under
        /// the same key, as Reduce File Size does it.</summary>
        internal static byte[] Numbered(PdfFile file, PdfBatesMacroOptions options)
        {
            var document = file.Document;
            var key = document.IsEncrypted ? document.CaptureEncryption() : null;
            byte[] plain = key == null ? file.Bytes
                : PdfDocumentWriter.Write(document, new PdfDocumentWriteOptions { RemoveEncryption = true, ForRestrictedViewing = true, AllowSignatureInvalidation = true });
            byte[] numbered = PdfPageFurnitureMacro.ExecuteBatesBatch(PdfPageFurnitureMacro.BatesBatchStep(options), [plain])[0];
            return key == null ? numbered : PdfDocumentEncryptionWriter.EncryptUnder(PdfDocument.Open(numbered), key);
        }
    }
}
