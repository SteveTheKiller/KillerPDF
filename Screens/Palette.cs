using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace KillerPDF.Screens
{
    /// <summary>The colors of one of the Windows app's themes, read from its own .xaml files. A brush is
    /// asked for by the name it has there.</summary>
    internal sealed class Palette
    {
        /// <summary>In the order of the Windows app's list.</summary>
        internal static readonly string[] Themes =
            ["Dark", "Light", "Black", "98SE", "TrashPolka", "Blood", "Greed", "Cyanotic", "Ectoplasm", "Decay", "Malaise", "Sepulchre", "Delirium", "Mourning"];

        internal static readonly string[] Accents = ["Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Magenta"];

        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private readonly Dictionary<string, IImmutableBrush> _brushes = [];
        private readonly Dictionary<string, double> _corners = [];

        internal Palette(string theme, string accent)
        {
            Theme = Themes.Contains(theme) ? theme : "Dark";
            Read("Themes/" + Theme + ".xaml");
            Accent = HasAccents(Theme) && Accents.Contains(accent) ? accent : BuiltInAccent(Theme);
            if (HasAccents(Theme)) Read($"Accents/{Theme}/{Accent}.xaml");   // the built-in accent has no file of its own
            // KillerPDF's own values over the family's, in the order of the Windows app.
            Read($"App/{Theme}.xaml");
            if (HasAccents(Theme)) Read($"App/Accents/{Theme}/{Accent}.xaml");
            Derive();
        }

        // What the phone screens ask for and some themes leave to the Windows app's defaults.
        private void Derive()
        {
            void Set(string name, Color color) => _brushes[name] = new ImmutableSolidColorBrush(color);
            if (!_brushes.ContainsKey("InputFieldBrush") && _brushes.ContainsKey("SurfaceBrush")) Set("InputFieldBrush", Color("SurfaceBrush"));
            // Plain, also where the window behind it has a gradient (Services/ThemeManager.cs).
            if (!_brushes.ContainsKey("TextFieldBrush")) Set("TextFieldBrush", Color("BackgroundBrush"));
        }

        /// <summary>Whether the theme has a brush by this name.</summary>
        internal bool Has(string name) => _brushes.ContainsKey(name);

        internal string Theme { get; }
        internal string Accent { get; }

        /// <summary>How strong the film grain is. 98SE has none, and Black only its bright specks.</summary>
        internal double GrainOpacity { get; private set; }
        internal bool GrainHighlightsOnly { get; private set; }

        internal static bool HasAccents(string theme) => theme is "Dark" or "Light" or "Black" or "98SE" or "TrashPolka";

        private static string BuiltInAccent(string theme) => theme == "TrashPolka" ? "Red" : "Green";

        /// <summary>What the Windows app starts with before anything is chosen (Services/AppTheme.cs).</summary>
        internal static string FirstAccent(string theme) => theme switch { "98SE" => "Blue", _ => BuiltInAccent(theme) };

        /// <summary>Where the accent of a theme is kept: each family of themes remembers its own.</summary>
        internal static string AccentSetting(string theme) => theme + "Accent";

        internal IBrush this[string name] => Brush(name);

        /// <summary>Whether the theme writes its accents in highlighter ink, as Light does: things are filled with the ink, and
        /// thin things and words are dark.</summary>
        internal bool HasInk => _brushes.ContainsKey("MarkerBrush");

        /// <summary>The accent where it fills something, and what is behind OnPrimaryBrush.</summary>
        internal IBrush Fill => Brush(HasInk ? "AccentFillBrush" : "PrimaryBrush");

        internal Color FillColor => Color(HasInk ? "AccentFillBrush" : "PrimaryBrush");

        /// <summary>The red words are in, on a pane.</summary>
        internal Color DangerWords => _brushes.ContainsKey("DangerRed") ? Color("DangerRed") : Avalonia.Media.Color.FromRgb(0xE0, 0x44, 0x44);

        /// <summary>The red of the button that deletes, with white on it, as in the Windows app (DangerButton in Controls/MarkerStroke.cs).
        /// A theme whose red is a pale one for words has another red for that. Null in 98SE, where only the words are red.</summary>
        internal Color? DangerFill => Theme == "98SE" ? null
            : _brushes.ContainsKey("DangerFillBrush") ? Color("DangerFillBrush")
            : _brushes.ContainsKey("DangerRed") && Contrast(Colors.White, Color("DangerRed")) >= 4.5 ? Color("DangerRed")
            : Avalonia.Media.Color.FromRgb(0xD9, 0x3A, 0x3A);

        internal Color Color(string name) => Brush(name) switch
        {
            ISolidColorBrush solid => solid.Color,
            IGradientBrush { GradientStops.Count: > 0 } ramp => ramp.GradientStops[0].Color,
            _ => Colors.Gray,
        };

        /// <summary>One plain color, also where the theme has a gradient for a whole window.</summary>
        internal IBrush Flat(string name) => new ImmutableSolidColorBrush(Color(name));

        internal CornerRadius Corner(string name = "ControlCornerRadius") => new(_corners.GetValueOrDefault(name, 0));

        internal bool IsDark => Luminance(Color("PaneBrush")) < 0.4;

        /// <summary>Black or white, whichever can be read on a color.</summary>
        internal static Color On(Color ground) => Contrast(ground, Ink) >= Contrast(ground, Colors.White) ? Ink : Colors.White;

        private static readonly Color Ink = Avalonia.Media.Color.FromRgb(0x11, 0x11, 0x11);

        internal static Color Mix(Color from, Color to, double part)
        {
            byte One(byte a, byte b) => (byte)Math.Round(a + (b - a) * part);
            return Avalonia.Media.Color.FromRgb(One(from.R, to.R), One(from.G, to.G), One(from.B, to.B));
        }

        internal static double Luminance(Color c)
        {
            static double One(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * One(c.R) + 0.7152 * One(c.G) + 0.0722 * One(c.B);
        }

        internal static double Contrast(Color a, Color b)
        {
            double x = Luminance(a) + 0.05, y = Luminance(b) + 0.05;
            return Math.Max(x, y) / Math.Min(x, y);
        }

        private IImmutableBrush Brush(string name) =>
            _brushes.TryGetValue(name, out var brush) ? brush : throw new KeyNotFoundException(Theme + " has no " + name);

        private void Read(string file)
        {
            using var stream = typeof(Palette).Assembly.GetManifestResourceStream(file);
            if (stream == null) return;
            foreach (var element in XDocument.Load(stream).Root!.Elements())
            {
                if ((string?)element.Attribute(X + "Key") is not { } key) continue;
                switch (element.Name.LocalName)
                {
                    case "SolidColorBrush" when (string?)element.Attribute("Color") is { } color:
                        _brushes[key] = new ImmutableSolidColorBrush(Avalonia.Media.Color.Parse(color), Number(element, "Opacity", 1));
                        break;
                    case "LinearGradientBrush":
                        var stops = element.Descendants().Where(e => e.Name.LocalName == "GradientStop")
                            .Select(e => new ImmutableGradientStop(Number(e, "Offset", 0), Avalonia.Media.Color.Parse((string)e.Attribute("Color")!))).ToList();
                        _brushes[key] = new ImmutableLinearGradientBrush(stops, startPoint: Place(element, "StartPoint", "0,0"), endPoint: Place(element, "EndPoint", "1,1"));
                        break;
                    case "CornerRadius":
                        _corners[key] = double.Parse(element.Value.Split(',')[0], CultureInfo.InvariantCulture);
                        break;
                    case "Double" when key == "GrainOpacity":
                        GrainOpacity = double.Parse(element.Value, CultureInfo.InvariantCulture);
                        break;
                    case "Boolean" when key == "GrainHighlightsOnly":
                        GrainHighlightsOnly = bool.Parse(element.Value);
                        break;
                }
            }
        }

        private static double Number(XElement element, string name, double otherwise) =>
            double.TryParse((string?)element.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : otherwise;

        private static RelativePoint Place(XElement element, string name, string otherwise)
        {
            var parts = ((string?)element.Attribute(name) ?? otherwise).Split(',').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            return new(parts[0], parts[1], RelativeUnit.Relative);
        }
    }
}
