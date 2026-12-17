using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Fonts;

namespace KillerPDF.Screens
{
    // The Windows app's text stamp library, read and written in the same shape, so a copy of the file carries
    // the same stamps and lists from one to the other.
    internal sealed class TextStampList
    {
        public string Name { get; set; } = "";
        public List<string> Values { get; set; } = [];
        public string Default { get; set; } = "";
    }

    internal sealed class TextStampKind
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public string FontName { get; set; } = "Segoe UI";
        public double FontSize { get; set; } = 14;
        public bool Bold { get; set; } = true;
        // Stamp red, the color of an ink stamp.
        public byte ColorR { get; set; } = 0xC6;
        public byte ColorG { get; set; } = 0x28;
        public byte ColorB { get; set; } = 0x28;
        public bool Frame { get; set; } = true;

        [JsonIgnore] internal Color Color => Color.FromRgb(ColorR, ColorG, ColorB);
    }

    internal sealed class TextStampBook
    {
        public List<TextStampList> Variables { get; set; } = [];
        public List<TextStampKind> Templates { get; set; } = [];
    }

    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(TextStampBook))]
    internal sealed partial class TextStampsJson : JsonSerializerContext;

    internal sealed class TextStampStore(Host host)
    {
        private string File => Path.Combine(host.DataFolder, "text-stamps.json");

        internal TextStampBook Read()
        {
            try { return System.IO.File.Exists(File) ? JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), TextStampsJson.Default.TextStampBook) ?? new() : new(); }
            catch (Exception ex) when (ex is JsonException or IOException) { host.Log(ex); return new(); }
        }

        internal void Save(TextStampBook book)
        {
            Directory.CreateDirectory(host.DataFolder);
            string temporary = File + ".part";
            System.IO.File.WriteAllText(temporary, JsonSerializer.Serialize(book, TextStampsJson.Default.TextStampBook));
            System.IO.File.Move(temporary, File, overwrite: true);
        }
    }

    /// <summary>A stamp's {tokens}, read as the Windows app reads them: {date} and {date:format} are the date, a
    /// list's name is the value picked from it, and {{ and }} are braces. A token it can't read stays as typed.</summary>
    internal static class StampTokens
    {
        private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "date", "page", "pages", "label", "filename", "title", "author" };

        internal static bool IsListName(string? name) =>
            !string.IsNullOrEmpty(name) && name.Length <= 40 && name.Trim().Length == name.Length
            && name.IndexOfAny(['{', '}', ':']) < 0 && !name.Any(char.IsControl) && !Reserved.Contains(name);

        internal static string Resolve(string text, DateTime now, IReadOnlyDictionary<string, string> values)
        {
            var output = new StringBuilder(text.Length);
            for (int index = 0; index < text.Length;)
            {
                char c = text[index];
                if ((c == '{' || c == '}') && index + 1 < text.Length && text[index + 1] == c) { output.Append(c); index += 2; continue; }
                int closing = c == '{' ? text.IndexOf('}', index + 1) : -1;
                if (closing < 0) { output.Append(c); index++; continue; }
                string token = text[(index + 1)..closing];
                output.Append(Token(token, now, values) ?? text[index..(closing + 1)]);
                index = closing + 1;
            }
            return output.ToString();
        }

        /// <summary>Each {old} token as {renamed}, read the way Resolve reads them, so {{ and }} stay braces.</summary>
        internal static string Rename(string text, string old, string renamed)
        {
            var output = new StringBuilder(text.Length);
            for (int index = 0; index < text.Length;)
            {
                char c = text[index];
                if ((c == '{' || c == '}') && index + 1 < text.Length && text[index + 1] == c) { output.Append(c).Append(c); index += 2; continue; }
                int closing = c == '{' ? text.IndexOf('}', index + 1) : -1;
                if (closing < 0) { output.Append(c); index++; continue; }
                if (text[(index + 1)..closing] == old) output.Append('{').Append(renamed).Append('}');
                else output.Append(text, index, closing + 1 - index);
                index = closing + 1;
            }
            return output.ToString();
        }

        /// <summary>The lists a stamp uses, once each, in the order they first appear.</summary>
        internal static List<TextStampList> Lists(string text, IEnumerable<TextStampList> lists)
        {
            var byName = new Dictionary<string, TextStampList>(StringComparer.Ordinal);
            foreach (var list in lists) byName.TryAdd(list.Name, list);
            var used = new List<TextStampList>();
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] == '{' && index + 1 < text.Length && text[index + 1] == '{') { index++; continue; }
                if (text[index] != '{') continue;
                int closing = text.IndexOf('}', index + 1);
                if (closing < 0) break;
                if (byName.TryGetValue(text[(index + 1)..closing], out var list) && !used.Contains(list)) used.Add(list);
                index = closing;
            }
            return used;
        }

        private static string? Token(string token, DateTime now, IReadOnlyDictionary<string, string> values)
        {
            if (token == "date") return now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (token.StartsWith("date:", StringComparison.Ordinal))
            {
                string format = token[5..];
                if (format.Length == 0) return null;
                var culture = (CultureInfo)CultureInfo.CurrentCulture.Clone();
                // / and : stay as typed, as on Windows.
                culture.DateTimeFormat.DateSeparator = "/";
                culture.DateTimeFormat.TimeSeparator = ":";
                try { return now.ToString(format, culture); }
                catch (FormatException) { return null; }
            }
            return values.TryGetValue(token, out string? value) ? value : null;
        }
    }

    /// <summary>Text stamps: the kept stamps to put on a page, a way to make one, and the lists they draw on.</summary>
    internal sealed class TextStampsPage : Page
    {
        private readonly TextStampStore _store;
        private readonly StackPanel _list = new();

        internal TextStampsPage(AppView app) : base(app)
        {
            _store = new TextStampStore(app.Host);
            Child = Titled(W["TStamp_Section"], _list);
            Fill();
        }

        internal void Fill()
        {
            _list.Children.Clear();
            _list.Children.Add(K.Row(W["TStamp_New"], () => App.Show(new TextStampEditor(App, this, null)), "plus"));
            _list.Children.Add(K.Row(W["TStamp_Lists"], () => App.Show(new StampListsPage(App)), "label"));
            var book = _store.Read();
            if (book.Templates.Count == 0)
            {
                var none = K.Text(W["TStamp_None"], 15, "MutedTextBrush");
                none.Margin = new(0, 16, 0, 0);
                _list.Children.Add(none);
                return;
            }
            _list.Children.Add(Heading(W["TStamp_Section"]));
            var now = DateTime.Now;
            foreach (var kind in book.Templates) _list.Children.Add(Kept(kind, book, now));
        }

        // A kept stamp as it will look, to tap, with ways to change it or take it off the phone.
        private Control Kept(TextStampKind kind, TextStampBook book, DateTime now)
        {
            var values = book.Variables.ToDictionary(v => v.Name, v => v.Default, StringComparer.Ordinal);
            var face = Face(kind, StampTokens.Resolve(kind.Text, now, values), 1);
            face.HorizontalAlignment = HorizontalAlignment.Left;
            var paper = new Border { Background = Brushes.White, CornerRadius = K.P.Corner(), Padding = new(10, 8), Child = face };
            var name = K.Text(kind.Name, 13, "MutedTextBrush");
            var use = K.Button(new StackPanel { Spacing = 4, Children = { name, paper } }, kind.Name, () => Chosen(kind), 0);
            (use.HorizontalAlignment, use.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
            var edit = K.IconButton("rename", W["TStamp_Edit"], () => App.Show(new TextStampEditor(App, this, kind)));
            var remove = K.IconButton("trash", W["Ctx_BmDelete"], () => Remove(kind));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { edit, remove } };
            DockPanel.SetDock(buttons, Dock.Right);
            return new DockPanel { Margin = new(0, 6, 0, 0), LastChildFill = true, Children = { buttons, use } };
        }

        /// <summary>A stamp as it looks: its words in its color, in a square frame if it has one.</summary>
        internal static Border Face(TextStampKind kind, string text, double scale)
        {
            double size = Math.Clamp(kind.FontSize, 4, 200) * scale;
            var words = new TextBlock
            {
                Text = text, FontSize = size, Foreground = new SolidColorBrush(kind.Color),
                FontWeight = kind.Bold ? FontWeight.Bold : FontWeight.Normal, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            return new Border
            {
                BorderBrush = new SolidColorBrush(kind.Color), BorderThickness = new(kind.Frame ? Math.Max(1, size / 10) : 0),
                Padding = new(size / 3, size / 6), Child = words,
            };
        }

        private async void Remove(TextStampKind kind)
        {
            if (!await Dialogs.Ask(App, W["Ctx_BmDelete"], kind.Name, "trash", W["Btn_OK"])) return;
            var book = _store.Read();
            book.Templates.RemoveAll(t => t.Id == kind.Id);
            try { _store.Save(book); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); }
            Fill();
        }

        // A stamp with lists asks for their values first, with each list's default picked.
        private void Chosen(TextStampKind kind)
        {
            var book = _store.Read();
            var lists = StampTokens.Lists(kind.Text, book.Variables);
            if (lists.Count == 0) Place(App, kind, StampTokens.Resolve(kind.Text, DateTime.Now, new Dictionary<string, string>()), this);
            else App.Show(new StampValuesPage(App, kind, lists, this));
        }

        /// <summary>Onto the page with it, sized to its words, and back to the document after.</summary>
        internal static void Place(AppView app, TextStampKind kind, string text, Page? from)
        {
            if (app.Reading is not { } reading) return;
            // Its size on the page: its words at its own size in points, measured as they will be drawn.
            var face = Face(kind, text, 1);
            face.Measure(Size.Infinity);
            var natural = face.DesiredSize;
            var shown = reading.File.Pages[reading.Page];
            double width = Math.Clamp(natural.Width / shown.Width, 0.05, 0.9);
            if (from != null) app.Close(from);
            app.Show(new PlacePage(app, kind.Name, new Viewbox { Stretch = Stretch.Uniform, Child = Face(kind, text, 1) }, natural.Width / natural.Height, width,
                (file, page, part) => Write(file, page, part, kind, text, natural.Width, app.Host.FontFiles)));
        }

        /// <summary>The stamp as a text box on the page, its words scaled with the box and drawn the way the page is
        /// shown, with its frame round it.</summary>
        internal static byte[] Write(PdfFile file, int index, Rect part, TextStampKind kind, string text, double naturalWidth, IReadOnlyList<string> fonts)
        {
            var font = Marks.FontFor(fonts, text) ?? throw new InvalidOperationException("No font has these letters.");
            var shown = file.Pages[index];
            double scale = part.Width * shown.Width / naturalWidth;
            double size = Math.Clamp(kind.FontSize, 4, 200) * scale;
            var color = kind.Color;
            var (x, y, w, h, form) = Placing.Form(file, index, part, (content, width, height) =>
            {
                content.SaveState().SetStrokeRgb(color.R / 255d, color.G / 255d, color.B / 255d).SetFillRgb(color.R / 255d, color.G / 255d, color.B / 255d);
                if (kind.Frame)
                {
                    double line = Math.Max(1, size / 10);
                    content.SetLineWidth(line).Rectangle(line / 2, line / 2, width - line, height - line).Stroke();
                }
                double across = Burning.Measure(font, text, size);
                content.BeginText().SetFont(font, size).SetTextMatrix(1, 0, 0, 1, (width - across) / 2, (height - size * 0.7) / 2)
                    .ShowUnicodeText(text).EndText().RestoreState();
            });
            return new PdfIncrementalAnnotationEditor(file.Document).AddFreeText(index, x, y, w, h, text, form).Build();
        }
    }

    /// <summary>The values for the lists a stamp uses, each list's default picked to start.</summary>
    internal sealed class StampValuesPage : Page
    {
        private readonly Dictionary<string, string> _values;

        internal StampValuesPage(AppView app, TextStampKind kind, List<TextStampList> lists, Page from) : base(app)
        {
            _values = lists.ToDictionary(l => l.Name, l => l.Default, StringComparer.Ordinal);
            var body = new StackPanel();
            foreach (var list in lists)
            {
                body.Children.Add(Heading(list.Name));
                var chips = Chips();
                void Fill()
                {
                    chips.Children.Clear();
                    foreach (string value in list.Values)
                        chips.Children.Add(K.Chip(value, _values[list.Name] == value, () => { _values[list.Name] = value; Fill(); }));
                }
                Fill();
                body.Children.Add(chips);
            }
            var go = K.Primary("tick", W["TStamp_Place"], () => TextStampsPage.Place(App, kind, StampTokens.Resolve(kind.Text, DateTime.Now, _values), this), words: true);
            go.Margin = new(0, 20, 0, 0);
            body.Children.Add(go);
            Child = Titled(kind.Name, body);
        }
    }

    /// <summary>Makes or changes a text stamp: its name, its words with the date or a list put in, its size,
    /// color, weight and frame, with how it will look.</summary>
    internal sealed class TextStampEditor : Page
    {
        private static readonly double[] Sizes = [10, 14, 18, 24, 36];
        private static readonly (uint Argb, string Key)[] Inks =
            [(0xFFC62828, "Color_Red"), (0xFF1F4FBF, "Color_Blue"), (0xFF2E7D32, "Color_Green"), (0xFF000000, "Color_Black")];
        private readonly TextStampsPage _list;
        private readonly TextStampKind _kind;
        private readonly bool _isNew;
        private readonly TextBox _name, _text;
        private readonly WrapPanel _inserts = Chips(), _sizes = Chips(), _inks = Chips();
        private readonly Border _preview = new() { Background = Brushes.White, Padding = new(10, 8), MinHeight = 60 };

        internal TextStampEditor(AppView app, TextStampsPage list, TextStampKind? kind) : base(app)
        {
            _list = list;
            _isNew = kind == null;
            var book = new TextStampStore(app.Host).Read();
            _kind = kind == null ? new TextStampKind { Name = NextName(book), Text = "{date:yyyy/MM/dd}" } : Copy(kind);
            _preview.CornerRadius = K.P.Corner();
            _name = K.Box("");
            _name.Text = _kind.Name;
            Avalonia.Automation.AutomationProperties.SetName(_name, W["TStamp_Name"]);
            _text = K.Box("");
            _text.Text = _kind.Text;
            Avalonia.Automation.AutomationProperties.SetName(_text, W["TStamp_Text"]);
            _text.TextChanged += (_, _) => { _kind.Text = _text.Text ?? ""; Preview(); };
            var hint = K.Text(W["TStamp_Hint"], 13, "DimTextBrush");
            hint.Margin = new(0, 4, 0, 0);
            var body = new StackPanel
            {
                Children =
                {
                    Label("TStamp_Name"), Spaced(K.Field(_name)),
                    Label("TStamp_Text"), Spaced(K.Field(_text)), hint,
                    Label("TStamp_Insert"), _inserts,
                    Label("TStamp_Size"), _sizes,
                    Label("Stamp_Color"), _inks,
                    Line(W["TStamp_Bold"], null, K.Switch(_kind.Bold, W["TStamp_Bold"], on => { _kind.Bold = on; Preview(); })),
                    Line(W["TStamp_Frame"], null, K.Switch(_kind.Frame, W["TStamp_Frame"], on => { _kind.Frame = on; Preview(); })),
                    Label("TStamp_Preview"), _preview,
                },
            };
            _inserts.Margin = _sizes.Margin = _inks.Margin = _preview.Margin = new(0, 6, 0, 0);
            foreach (var (key, token) in new[] { ("TStamp_InsDate", "{date:yyyy/MM/dd}"), ("TStamp_InsTime", "{date:HH:mm}") })
                _inserts.Children.Add(K.Chip(W[key], false, () => Insert(token)));
            foreach (var kept in book.Variables) _inserts.Children.Add(K.Chip(kept.Name, false, () => Insert("{" + kept.Name + "}")));
            Child = Titled(W["TStamp_EditorTitle"], body, K.Act("tick", W["Btn_Save"], Save));
            Choices();
            Preview();
        }

        private static TextStampKind Copy(TextStampKind kind) => new()
        {
            Id = kind.Id, Name = kind.Name, Text = kind.Text, FontName = kind.FontName, FontSize = kind.FontSize, Bold = kind.Bold,
            ColorR = kind.ColorR, ColorG = kind.ColorG, ColorB = kind.ColorB, Frame = kind.Frame,
        };

        private string NextName(TextStampBook book)
        {
            string name = W["TStamp_DefaultName"];
            for (int n = 2; book.Templates.Any(t => t.Name == name); n++) name = W["TStamp_DefaultName"] + " " + n.ToString(App.Host.Region);
            return name;
        }

        private static Border Spaced(Border field)
        {
            field.Margin = new(0, 4, 0, 0);
            return field;
        }

        private void Insert(string token)
        {
            string text = _text.Text ?? "";
            int at = Math.Clamp(_text.CaretIndex, 0, text.Length);
            _text.Text = text.Insert(at, token);
            _text.CaretIndex = at + token.Length;
        }

        private void Choices()
        {
            _sizes.Children.Clear();
            foreach (double size in Sizes) _sizes.Children.Add(K.Chip(size.ToString("0", App.Host.Region), size == _kind.FontSize, () => { _kind.FontSize = size; Choices(); Preview(); }));
            _inks.Children.Clear();
            foreach (var (argb, key) in Inks)
            {
                var color = Color.FromUInt32(argb);
                _inks.Children.Add(K.Chip(W[key], color == _kind.Color, () => { (_kind.ColorR, _kind.ColorG, _kind.ColorB) = (color.R, color.G, color.B); Choices(); Preview(); }));
            }
        }

        private void Preview()
        {
            var book = new TextStampStore(App.Host).Read();
            var values = book.Variables.ToDictionary(v => v.Name, v => v.Default, StringComparer.Ordinal);
            var face = TextStampsPage.Face(_kind, StampTokens.Resolve(_kind.Text, DateTime.Now, values), 1);
            face.HorizontalAlignment = HorizontalAlignment.Center;
            _preview.Child = face;
        }

        /// <summary>Done when the stamp is kept.</summary>
        internal void Save()
        {
            _kind.Name = string.IsNullOrWhiteSpace(_name.Text) ? W["TStamp_DefaultName"] : _name.Text.Trim();
            if (string.IsNullOrWhiteSpace(_kind.Text)) return;
            var store = new TextStampStore(App.Host);
            var book = store.Read();
            int at = book.Templates.FindIndex(t => t.Id == _kind.Id);
            if (at >= 0) book.Templates[at] = _kind;
            else book.Templates.Add(_kind);
            try { store.Save(book); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); return; }
            App.Close(this);
            _list.Fill();
        }
    }

    /// <summary>The lists stamps draw on, such as the names people sign with: each a name, its values one to a
    /// line, and the one picked to start.</summary>
    internal sealed class StampListsPage : Page
    {
        private readonly TextStampStore _store;
        private readonly StackPanel _list = new();

        internal StampListsPage(AppView app) : base(app)
        {
            _store = new TextStampStore(app.Host);
            Child = Titled(W["TStamp_ListsTitle"], _list);
            Fill();
        }

        internal void Fill()
        {
            _list.Children.Clear();
            var hint = K.Text(W["TStamp_ListsHint"], 14, "MutedTextBrush");
            _list.Children.Add(hint);
            _list.Children.Add(K.Row(W["TStamp_NewList"], () => App.Show(new StampListEditor(App, this, null)), "plus"));
            var book = _store.Read();
            if (book.Variables.Count == 0)
            {
                var none = K.Text(W["TStamp_ListsEmpty"], 15, "MutedTextBrush");
                none.Margin = new(0, 16, 0, 0);
                _list.Children.Add(none);
            }
            foreach (var list in book.Variables)
                _list.Children.Add(K.Row(list.Name, () => App.Show(new StampListEditor(App, this, list)), "label", hint: string.Join(", ", list.Values)));
        }
    }

    /// <summary>One list: its name, its values one to a line, and its default.</summary>
    internal sealed class StampListEditor : Page
    {
        private readonly StampListsPage _lists;
        private readonly string? _was;
        private readonly TextBox _name, _values;
        private readonly WrapPanel _defaults = Chips();
        private readonly TextBlock _wrong;
        private string _default;

        internal StampListEditor(AppView app, StampListsPage lists, TextStampList? list) : base(app)
        {
            _lists = lists;
            _was = list?.Name;
            _default = list?.Default ?? "";
            _name = K.Box("");
            _name.Text = list?.Name ?? W["TStamp_DefaultList"];
            Avalonia.Automation.AutomationProperties.SetName(_name, W["TStamp_ListName"]);
            _values = K.Box("");
            (_values.AcceptsReturn, _values.TextWrapping, _values.MinHeight) = (true, TextWrapping.Wrap, 120);
            _values.Text = string.Join("\n", list?.Values ?? []);
            Avalonia.Automation.AutomationProperties.SetName(_values, W["TStamp_Values"]);
            _values.TextChanged += (_, _) => Defaults();
            _wrong = Dialogs.Wrong(K);
            var nameField = K.Field(_name);
            var valuesField = K.Field(_values);
            nameField.Margin = valuesField.Margin = _defaults.Margin = new(0, 4, 0, 0);
            var body = new StackPanel
            {
                Children = { Label("TStamp_ListName"), nameField, Label("TStamp_Values"), valuesField, Label("TStamp_Default"), _defaults, _wrong },
            };
            if (list != null)
            {
                var remove = K.Row(W["Ctx_BmDelete"], Remove, "trash");
                remove.Margin = new(0, 16, 0, 0);
                body.Children.Add(remove);
            }
            Child = Titled(W["TStamp_ListsTitle"], body, K.Act("tick", W["Btn_Save"], Save));
            Defaults();
        }

        private List<string> Values() => [.. (_values.Text ?? "").Replace("\r", "").Split('\n').Select(v => v.Trim()).Where(v => v.Length > 0).Distinct()];

        private void Defaults()
        {
            var values = Values();
            if (!values.Contains(_default)) _default = values.FirstOrDefault() ?? "";
            _defaults.Children.Clear();
            foreach (string value in values) _defaults.Children.Add(K.Chip(value, value == _default, () => { _default = value; Defaults(); }));
        }

        private void Save()
        {
            string name = (_name.Text ?? "").Trim();
            var store = new TextStampStore(App.Host);
            var book = store.Read();
            if (!StampTokens.IsListName(name)) { _wrong.Say(W["TStamp_BadListName"]); return; }
            if (name != _was && book.Variables.Any(v => v.Name == name)) { _wrong.Say(W.Of("TStamp_ListNameTaken", name)); return; }
            var list = new TextStampList { Name = name, Values = Values(), Default = _default };
            int at = book.Variables.FindIndex(v => v.Name == _was);
            if (at >= 0) book.Variables[at] = list;
            else book.Variables.Add(list);
            // A renamed list keeps its place in every stamp.
            if (_was != null && _was != name)
                foreach (var kind in book.Templates) kind.Text = StampTokens.Rename(kind.Text, _was, name);
            try { store.Save(book); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); return; }
            App.Close(this);
            _lists.Fill();
        }

        private async void Remove()
        {
            if (!await Dialogs.Ask(App, W["Ctx_BmDelete"], _was, "trash", W["Btn_OK"])) return;
            var store = new TextStampStore(App.Host);
            var book = store.Read();
            book.Variables.RemoveAll(v => v.Name == _was);
            try { store.Save(book); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); App.Toast(ex.Message); return; }
            App.Close(this);
            _lists.Fill();
        }
    }
}
