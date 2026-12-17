using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace KillerPDF.Screens
{
    /// <summary>
    /// The tools along the bottom while marks are being made, as on KillerNotes' sketchpad
    /// (Screens/SketchPage.cs): a grid of tools, and under it how thick and in which color they draw. The
    /// chosen tool is solid. On a phone held sideways the tools are one row.
    /// </summary>
    internal sealed class MarkBar : Surface
    {
        private const double Small = 44;
        private static readonly double[] Widths = [1, 2, 4, 8];

        // The desktop's own names for each, so that every language has them.
        private static readonly (Tool Tool, string Icon, string Key)[] Tools =
        [
            (Tool.Draw, "draw", "Annot_Drawing"), (Tool.Highlight, "highlight", "Annot_Highlight"), (Tool.Underline, "underline", "Annot_Underline"),
            (Tool.Strike, "strike", "Annot_Strikethrough"), (Tool.Line, "line", "Lbl_Line"), (Tool.Box, "box", "Bar_TT_ShapeBox"),
            (Tool.Ellipse, "ellipse", "Bar_TT_ShapeEllipse"), (Tool.TextBox, "textbox", "Annot_TextBox"), (Tool.Note, "note", "Annot_Comment"),
            (Tool.Eraser, "eraser", "Bar_Eraser"),
        ];

        internal static string Called(Words w, Tool tool) => w.Short(Tools.First(t => t.Tool == tool).Key);

        internal static string IconOf(Tool tool) => Tools.First(t => t.Tool == tool).Icon;

        private readonly AppView _app;
        private readonly Reading _reading;
        private readonly UniformGrid _tools = new();
        private readonly Dictionary<Tool, Tap> _tool = [];
        private readonly UniformGrid _colors = new() { Rows = 1 };
        private readonly List<(Color Color, Border Face)> _swatches = [];
        private readonly Tap _width, _more;
        private readonly Dictionary<Tap, bool> _lit = [];
        private bool? _isWide;

        internal MarkBar(AppView app, Reading reading)
        {
            (_app, _reading) = (app, reading);
            var k = app.Kit;
            foreach (var (tool, _, _) in Tools)
            {
                var tap = k.Button(new Panel(), Called(k.W, tool), () => Choose(tool), Small);
                tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                tap.Margin = new(1);
                _tools.Children.Add(_tool[tool] = tap);
            }
            _width = k.Button(new Panel(), k.W["Sign_Width"], NextWidth, Small);
            _more = k.Button(new Panel(), k.W.Short("Bar_MoreColors"), MoreColors, Small);
            ShowColors();
            // The width, the colors and the picker share one line, so the picker never sits alone on a line of its own.
            _colors.Margin = new(6, 2);
            Child = new StackPanel { Children = { _tools, _colors } };
            Background = k.Ground("BackgroundBrush");
            BorderBrush = k.P.Flat("MenuBorderBrush");
            BorderThickness = new(0, 1, 0, 0);
            Cover(k.P);
            Follow();
        }

        /// <summary>Called when a tool or how it draws was changed.</summary>
        internal event Action? Changed;

        internal Tap ToolButton(Tool tool) => _tool[tool];

        /// <summary>Keeps clear of the navigation bar, and lays the tools out for the way the phone is held.</summary>
        internal void Place(Thickness safe, bool wide)
        {
            Padding = new(safe.Left, 0, safe.Right, safe.Bottom);
            if (_isWide == wide) return;
            _isWide = wide;
            (_tools.Columns, _tools.Rows) = wide ? (Tools.Length, 1) : (Tools.Length / 2, 2);
            _tools.Margin = new(6, 4, 6, 0);
        }

        private void Choose(Tool tool)
        {
            _reading.Tool = tool;
            Follow();
            Changed?.Invoke();
        }

        private void NextWidth()
        {
            int at = Array.IndexOf(Widths, _reading.Width);
            _reading.Width = Widths[(at + 1) % Widths.Length];
            Follow();
        }

        // The color a highlight has is its own, so a red pen does not make a red highlight.
        private Color Ink
        {
            get => _reading.Tool == Tool.Highlight ? _reading.Marker : _reading.Ink;
            set { if (_reading.Tool == Tool.Highlight) _reading.Marker = value; else _reading.Ink = value; }
        }

        private void ShowColors()
        {
            var k = _app.Kit;
            _swatches.Clear();
            _colors.Children.Clear();
            _colors.Children.Add(_width);
            foreach (var color in ColorPicker.Swatches().Distinct())
            {
                var face = Swatch(color);
                _swatches.Add((color, face));
                _colors.Children.Add(k.Button(face, ColorPicker.Hex(color), () => { Ink = color; Follow(); }, Small));
            }
            _colors.Children.Add(_more);
            foreach (var tap in _colors.Children) { tap.MinWidth = 0; tap.HorizontalAlignment = HorizontalAlignment.Stretch; tap.Margin = new(1); }
        }

        private Border Swatch(Color color) => new() { Width = 30, Height = 30, CornerRadius = _app.Kit.P.Corner(), Background = new SolidColorBrush(color) };

        // Another color may have been kept there, also when none was picked.
        private void MoreColors() => ColorPicker.Show(_app, Ink, color => Ink = color, closed: () => { ShowColors(); Follow(); });

        private void Follow()
        {
            var k = _app.Kit;
            foreach (var (tool, icon, _) in Tools) Light(_tool[tool], _reading.Tool == tool, color => k.Icon(icon, 20, color));
            double thick = Math.Min(10, _reading.Width * 1.4);
            _width.Content = new Rectangle { Width = 24, Height = thick, RadiusX = thick / 2, RadiusY = thick / 2, Fill = k.P.Flat("TextBrush") };
            // The last one opens the picker, and shows a color that only came from there.
            var ink = Ink;
            Border? own = _swatches.Any(s => s.Color == ink) ? null : Swatch(ink);
            _more.Content = own ?? k.Icon("theme", 20);
            foreach (var (color, face) in own == null ? _swatches : [.. _swatches, (ink, own)])
            {
                bool isOn = color == ink;
                (face.BorderThickness, face.BorderBrush) = (new(isOn ? 3 : 1), k.P.Flat(isOn ? "TextBrush" : "DimTextBrush"));   // the accent can be the swatch's own color
            }
            bool colors = _reading.Tool != Tool.Eraser;
            foreach (var swatch in _colors.Children.Where(c => c != _width)) swatch.IsVisible = colors;
            _width.IsVisible = _reading.Tool is Tool.Draw or Tool.Line or Tool.Box or Tool.Ellipse;
        }

        private void Light(Tap tap, bool isOn, Func<string, Control> face)
        {
            if (_lit.TryGetValue(tap, out bool was) && was == isOn) return;
            _lit[tap] = isOn;
            var k = _app.Kit;
            tap.Content = face(isOn ? k.OnPrimary : "TextBrush");
            tap.BorderThickness = default;
            if (isOn)
            {
                tap.Colors(k.P["PrimaryBrush"], k.P["PrimaryBrush"]);
                AutomationProperties.SetItemStatus(tap, k.W["Phone_Chosen"]);
            }
            else
            {
                tap.Colors(null, k.Veil(0.14));
                AutomationProperties.SetItemStatus(tap, null);
            }
        }
    }

    /// <summary>What a finger, a pen or a mouse does on the pages.</summary>
    public static class Touches
    {
        public enum Act
        {
            /// <summary>Left to the pages, which scroll, zoom and are touched to open what is there.</summary>
            Leave,
            /// <summary>Makes a mark.</summary>
            Draw,
            /// <summary>Moves the pages with two fingers while one would draw.</summary>
            Move,
        }

        /// <summary>A pen always draws. With a tool, one finger draws and a second moves the pages instead.</summary>
        public static Act Decide(PointerType type, bool toolOn, int fingersDown) => type switch
        {
            PointerType.Pen => Act.Draw,
            _ when !toolOn => Act.Leave,
            PointerType.Touch when fingersDown >= 2 => Act.Move,
            _ => Act.Draw,
        };
    }
}
