using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace KillerPDF
{
    // Text stamps (#542): templates of text and {tokens}, placed from the Sign card. A list variable is set up
    // once, such as the name people want on a stamp or the usual review comments, with a default. The library
    // lives in the data folder beside the signatures, so a portable copy can carry shared lists.
    public sealed class TextStampVariable
    {
        public string Name { get; set; } = "";
        public List<string> Values { get; set; } = [];
        public string Default { get; set; } = "";
    }

    public sealed record TextStampTemplate
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public string FontName { get; set; } = "Segoe UI";
        public double FontSize { get; set; } = 14;
        public bool Bold { get; set; } = true;
        // Stamp red by default, the color of an ink stamp.
        public byte ColorR { get; set; } = 0xC6;
        public byte ColorG { get; set; } = 0x28;
        public byte ColorB { get; set; } = 0x28;
        public bool Frame { get; set; } = true;

        public Color GetColor() => Color.FromRgb(ColorR, ColorG, ColorB);
        public void SetColor(Color color) { ColorR = color.R; ColorG = color.G; ColorB = color.B; }
    }

    public sealed class TextStampLibrary
    {
        public List<TextStampVariable> Variables { get; set; } = [];
        public List<TextStampTemplate> Templates { get; set; } = [];
    }

    // Reads a template the way page furniture reads its tokens: {name} is a token and {{ and }} are a brace.
    // It never throws, because a stamp is typed by hand: a token it cannot read stays in the text as typed.
    internal static class TextStampTokens
    {
        // The macro and page furniture tokens, kept out of the variable names so {date} always means the date.
        private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        {
            "date", "page", "pages", "label", "filename", "title", "author"
        };

        internal static bool IsValidVariableName(string? name) =>
            !string.IsNullOrEmpty(name) && name.Length <= 40 && name.Trim().Length == name.Length
            && name.IndexOfAny(['{', '}', ':']) < 0 && !name.Any(char.IsControl) && !Reserved.Contains(name);

        internal static string Resolve(string text, DateTime now, IReadOnlyDictionary<string, string> values)
        {
            ArgumentNullException.ThrowIfNull(text);
            var output = new StringBuilder(text.Length);
            for (int index = 0; index < text.Length;)
            {
                char character = text[index];
                if ((character == '{' || character == '}') && index + 1 < text.Length && text[index + 1] == character)
                {
                    output.Append(character);
                    index += 2;
                    continue;
                }
                int closing = character == '{' ? text.IndexOf('}', index + 1) : -1;
                if (closing < 0)
                {
                    output.Append(character);
                    index++;
                    continue;
                }
                string token = text[(index + 1)..closing];
                output.Append(Token(token, now, values) ?? text[index..(closing + 1)]);
                index = closing + 1;
            }
            return output.ToString();
        }

        // A renamed list keeps its place in every stamp: each {Old} token becomes {New}, read the way Resolve reads
        // them, so {{ and }} stay escapes. All names change in one pass, so swapping two names swaps their tokens.
        internal static string RenameVariables(string text, IReadOnlyDictionary<string, string> renames)
        {
            ArgumentNullException.ThrowIfNull(text);
            if (renames.Count == 0) return text;
            var output = new StringBuilder(text.Length);
            for (int index = 0; index < text.Length;)
            {
                char character = text[index];
                if ((character == '{' || character == '}') && index + 1 < text.Length && text[index + 1] == character)
                {
                    output.Append(character).Append(character);
                    index += 2;
                    continue;
                }
                int closing = character == '{' ? text.IndexOf('}', index + 1) : -1;
                if (closing < 0)
                {
                    output.Append(character);
                    index++;
                    continue;
                }
                string token = text[(index + 1)..closing];
                if (renames.TryGetValue(token, out string? renamed)) output.Append('{').Append(renamed).Append('}');
                else output.Append(text, index, closing + 1 - index);
                index = closing + 1;
            }
            return output.ToString();
        }

        internal static void RenameVariables(TextStampLibrary library, IReadOnlyDictionary<string, string> renames)
        {
            if (renames.Count == 0) return;
            foreach (TextStampTemplate template in library.Templates)
                template.Text = RenameVariables(template.Text, renames);
        }

        // The list variables a template uses, once each, in the order they first appear.
        internal static IReadOnlyList<TextStampVariable> ListVariables(string text, IEnumerable<TextStampVariable> variables)
        {
            var byName = new Dictionary<string, TextStampVariable>(StringComparer.Ordinal);
            foreach (TextStampVariable variable in variables) byName.TryAdd(variable.Name, variable);
            var used = new List<TextStampVariable>();
            foreach (string token in Tokens(text))
                if (byName.TryGetValue(token, out TextStampVariable? variable) && !used.Contains(variable))
                    used.Add(variable);
            return used;
        }

        private static IEnumerable<string> Tokens(string text)
        {
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] == '{' && index + 1 < text.Length && text[index + 1] == '{') { index++; continue; }
                if (text[index] != '{') continue;
                int closing = text.IndexOf('}', index + 1);
                if (closing < 0) yield break;
                yield return text[(index + 1)..closing];
                index = closing;
            }
        }

        private static string? Token(string token, DateTime now, IReadOnlyDictionary<string, string> values)
        {
            if (token == "date") return now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (token.StartsWith("date:", StringComparison.Ordinal))
            {
                string format = token[5..];
                if (format.Length == 0) return null;
                try { return now.ToString(format, DateCulture(format)); }
                catch (FormatException) { return null; }
            }
            return values.TryGetValue(token, out string? value) ? value : null;
        }

        // Month and day names follow the app's culture, but / and : stay as typed: .NET reads them as the
        // culture's separators, which would turn 2026/12/05 into 2026.12.05 in German. A format with an era
        // (g) uses the Japanese calendar, so ggy年 reads 令和8年.
        private static CultureInfo DateCulture(string format)
        {
            CultureInfo culture;
            if (HasEra(format))
            {
                culture = (CultureInfo)CultureInfo.GetCultureInfo("ja-JP").Clone();
                culture.DateTimeFormat.Calendar = new JapaneseCalendar();
            }
            else culture = (CultureInfo)CultureInfo.CurrentCulture.Clone();
            if (culture.IsReadOnly) culture = (CultureInfo)culture.Clone();
            culture.DateTimeFormat.DateSeparator = "/";
            culture.DateTimeFormat.TimeSeparator = ":";
            return culture;
        }

        // An era is a g that .NET reads as a format letter: not inside '...' or "...", not after a backslash, and
        // not the one-letter standard format g, which is the culture's general date and time.
        private static bool HasEra(string format)
        {
            if (format.Length == 1) return false;
            for (int index = 0; index < format.Length; index++)
            {
                char character = format[index];
                if (character == '\\') { index++; continue; }
                if (character == '\'' || character == '"')
                {
                    for (index++; index < format.Length && format[index] != character; index++)
                        if (format[index] == '\\') index++;
                    continue;
                }
                if (character == 'g') return true;
            }
            return false;
        }
    }

    // Turns a resolved stamp into page markup: a text box sized to its text, and with a frame, a square-cornered
    // outline round it, grouped so they move together. After this it is ordinary markup that never updates.
    internal static class TextStampPlacement
    {
        private const double Pad = 4;

        // Positions and sizes are in the page's canvas units. The template's size is in points, so it is divided
        // by the page's points per canvas unit, the same way a typed text box turns 14 into 14 pt on export.
        internal static IReadOnlyList<PageAnnotation> Build(TextStampTemplate template, string text, int pageIndex,
            Point position, double pageWidth, double pageHeight, double pointsPerUnit = 1)
        {
            double points = double.IsFinite(template.FontSize) ? Math.Clamp(template.FontSize, 4, 200) : 14;
            double size = double.IsFinite(pointsPerUnit) && pointsPerUnit > 0 ? points / pointsPerUnit : points;
            // The family the saved file will draw with: a name such as 寺田 is not in Segoe UI, so it takes the
            // first installed family that has every letter, and the box is measured in that same family.
            string family = Services.FontCoverage.PickFamily(
                string.IsNullOrWhiteSpace(template.FontName) ? "Segoe UI" : template.FontName, text);
            var typeface = new Typeface(new FontFamily(family),
                FontStyles.Normal, template.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            var measured = new FormattedText(text.Length == 0 ? " " : text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                typeface, size, Brushes.Black, 1.0);
            // The text box pads its text 2 each side, and a little more keeps the last letter off the wrap.
            double width = Math.Ceiling(measured.WidthIncludingTrailingWhitespace) + 8;
            double height = Math.Ceiling(Math.Max(measured.Height, size * 1.2)) + 4;
            double pad = size / points * Pad;
            double inset = template.Frame ? pad : 0;
            double x = Math.Clamp(position.X, inset, Math.Max(inset, pageWidth - width - inset));
            double y = Math.Clamp(position.Y, inset, Math.Max(inset, pageHeight - height - inset));

            var box = new TextAnnotation
            {
                PageIndex = pageIndex,
                Position = new Point(x, y),
                Content = text,
                FontName = family,
                FontSize = size,
                Bold = template.Bold,
                Width = width,
                Height = height
            };
            box.SetColor(template.GetColor());
            box.SetFill(Colors.Transparent);
            if (!template.Frame) return [box];

            string group = Guid.NewGuid().ToString("N");
            box.GroupId = group;
            double line = Math.Max(1, Math.Round(size / 10, 1));
            double left = x - pad, top = y - pad, right = x + width + pad, bottom = y + height + pad;
            var frame = new InkAnnotation
            {
                PageIndex = pageIndex,
                StrokeWidth = line,
                SquareEnds = true,
                GroupId = group,
                Points = [new(left, top), new(right, top), new(right, bottom), new(left, bottom), new(left, top)]
            };
            frame.SetColor(template.GetColor());
            return [frame, box];
        }
    }
}
