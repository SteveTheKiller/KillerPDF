using System.Globalization;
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
    /// <summary>Picks any color: the Windows app's picker (Controls/ColorPickerDialog.cs) for a finger. The square
    /// is the saturation across and the brightness up, the strip is the hue, and nine colors are kept for
    /// the next time. Killendar's Screens/ColorPicker.cs, which every phone app has.</summary>
    internal static class ColorPicker
    {
        private const string Saved = "UserSwatches";
        private const int Slots = 9;
        private const double SquareHeight = 176, StripWidth = 40, Ring = 24;

        // The ones the Windows app starts with.
        private static readonly string[] First = ["#DD504B", "#E8962C", "#E8D44B", "#1EA54C", "#50AEE8", "#9A6AE8", "#E85CA8", "#9A9A9A", "#FFFFFF"];

        internal static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        private static bool Reads(string? text, out Color color)
        {
            string digits = (text ?? "").Trim().TrimStart('#');
            color = default;
            if (digits.Length != 6 || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value)) return false;
            color = Color.FromUInt32(0xFF000000 | value);
            return true;
        }

        internal static List<Color> Swatches()
        {
            var kept = (Settings.Get(Saved) ?? "").Split(',').Select(s => Reads(s, out var c) ? c : (Color?)null).OfType<Color>().Take(Slots).ToList();
            return kept.Count > 0 ? kept : [.. First.Select(Color.Parse)];
        }

        internal static void Show(AppView app, Color start, Action<Color> picked, Action? closed = null)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var now = start.ToHsv();
            bool writing = false, replaces = false;
            Dialog dialog = null!;
            Color Now() => new HsvColor(1, now.H, now.S, now.V).ToRgb();

            static LinearGradientBrush Ramp(bool down, params Color[] colors)
            {
                var ramp = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(down ? 0 : 1, down ? 1 : 0, RelativeUnit.Relative) };
                for (int i = 0; i < colors.Length; i++) ramp.GradientStops.Add(new(colors[i], (double)i / (colors.Length - 1)));
                return ramp;
            }

            // ---- The square and the strip ----

            var hue = new Border();
            // White inside black can be seen on every color.
            var ring = new Panel
            {
                Width = Ring, Height = Ring,
                Children = { new Ellipse { Stroke = Brushes.Black, StrokeThickness = 4, Opacity = 0.55 }, new Ellipse { Stroke = Brushes.White, StrokeThickness = 2, Margin = new(1) } },
            };
            var bar = new Border { Width = StripWidth + 6, Height = 12, CornerRadius = k.P.Corner(), BorderBrush = Brushes.Black, BorderThickness = new(1), Child = new Border { BorderBrush = Brushes.White, BorderThickness = new(2), CornerRadius = k.P.Corner() } };
            Border Area(string name, double width, Control mark, params Control[] layers)
            {
                var over = new Canvas { Children = { mark } };
                var all = new Panel();
                all.Children.AddRange([.. layers, over]);
                var area = new Border { Child = all, Width = width, Height = SquareHeight, Background = Brushes.Transparent, FlowDirection = FlowDirection.LeftToRight };
                AutomationProperties.SetName(area, name);
                return area;
            }
            var square = Area(w["Color_SatValue"], double.NaN, ring, hue, new Border { Background = Ramp(false, Colors.White, Color.FromArgb(0, 255, 255, 255)) },
                new Border { Background = Ramp(true, Color.FromArgb(0, 0, 0, 0), Colors.Black) });
            var strip = Area(w["Color_Hue"], StripWidth, bar, new Border { Background = Ramp(true, [.. Enumerable.Range(0, 7).Select(i => new HsvColor(1, i * 60 % 360, 1, 1).ToRgb())]) });

            var number = k.Box("#RRGGBB");
            AutomationProperties.SetName(number, w["Color_Hex"]);
            (number.MaxLength, number.FlowDirection) = (7, FlowDirection.LeftToRight);
            var sample = new Border { CornerRadius = k.P.Corner(), BorderBrush = k.P["InputBorderBrush"], BorderThickness = new(1), MinHeight = 50 };

            void Sync(bool typed = false)
            {
                hue.Background = new SolidColorBrush(new HsvColor(1, now.H % 360, 1, 1).ToRgb());
                Canvas.SetLeft(ring, now.S * square.Bounds.Width - Ring / 2);
                Canvas.SetTop(ring, (1 - now.V) * SquareHeight - Ring / 2);
                Canvas.SetLeft(bar, -3);
                Canvas.SetTop(bar, now.H / 360 * SquareHeight - 6);
                sample.Background = new SolidColorBrush(Now());
                if (typed) return;
                writing = true;
                number.Text = Hex(Now());
                writing = false;
            }
            // A gray has no hue, and the strip stays where it was.
            void Take(Color color, bool typed = false)
            {
                var to = color.ToHsv();
                now = new(1, to.S == 0 ? now.H : to.H, to.S, to.V);
                Sync(typed);
            }
            void Follow(Border area, Action<double, double> move)
            {
                void Move(PointerEventArgs e)
                {
                    var at = e.GetPosition(area);
                    move(Math.Clamp(at.X / area.Bounds.Width, 0, 1), Math.Clamp(at.Y / area.Bounds.Height, 0, 1));
                    Sync();
                    e.Handled = true;
                }
                area.PointerPressed += (_, e) =>
                {
                    e.Pointer.Capture(area);
                    e.PreventGestureRecognition();   // or the card would scroll with the finger
                    Move(e);
                };
                area.PointerMoved += (_, e) => { if (ReferenceEquals(e.Pointer.Captured, area)) Move(e); };
                area.PointerReleased += (_, e) => e.Pointer.Capture(null);
            }
            Follow(square, (x, y) => now = new(1, now.H, x, 1 - y));
            Follow(strip, (_, y) => now = new(1, y * 360, now.S, now.V));
            square.SizeChanged += (_, _) => Sync();
            number.TextChanged += (_, _) => { if (!writing && Reads(number.Text, out var color)) Take(color, typed: true); };

            // ---- The colors that are kept ----

            var kept = new UniformGrid { Columns = 5, ColumnSpacing = 6, RowSpacing = 6 };
            void Keep()
            {
                kept.Children.Clear();
                var all = Swatches();
                for (int i = 0; i < all.Count; i++)
                {
                    int slot = i;
                    var color = all[i];
                    var tap = k.Button(new Control(), Hex(color), () =>
                    {
                        if (!replaces) { Take(color); return; }
                        all[slot] = Now();
                        Settings.Set(Saved, string.Join(",", all.Select(Hex)));
                        replaces = false;
                        Keep();
                    }, 40);
                    tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                    (tap.BorderBrush, tap.BorderThickness) = (replaces ? k.P["PrimaryBrush"] : k.P["InputBorderBrush"], new(replaces ? 2 : 1));
                    tap.Colors(new SolidColorBrush(color), new SolidColorBrush(color, 0.7));
                    kept.Children.Add(tap);
                }
                // Puts the color of now in the place that is tapped next.
                var replace = k.Chip("", replaces, () => { replaces = !replaces; Keep(); }, icon: "keep", heard: w["Btn_Replace"]);
                (replace.Padding, replace.MinHeight, replace.HorizontalAlignment) = (default, 40, HorizontalAlignment.Stretch);
                kept.Children.Add(replace);
            }
            Keep();

            // ---- The card ----

            Grid.SetColumn(strip, 1);
            var field = k.Field(number);
            Grid.SetColumn(field, 1);
            var surface = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Children = { square, strip } };
            var rest = new StackPanel
            {
                Spacing = 10,
                Children = { new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 8, Children = { sample, field } }, kept },
            };
            bool flat = app.Bounds.Width > app.Bounds.Height && app.Bounds.Height < 500;
            if (flat) Grid.SetColumn(rest, 1); else Grid.SetRow(rest, 1);
            var content = new StackPanel
            {
                Children =
                {
                    new Grid { ColumnDefinitions = new(flat ? "*,*" : "*"), RowDefinitions = new(flat ? "Auto" : "Auto,Auto"), ColumnSpacing = 16, RowSpacing = 12, Margin = new(4, 4, 4, 0), Children = { surface, rest } },
                    Dialogs.Answers(Dialogs.Cancel(app, () => app.Close(dialog)), k.Act("tick", w["Btn_OK"], () => { var color = Now(); app.Close(dialog); picked(color); })),
                },
            };
            dialog = Dialogs.Custom(app, w["Color_Pick"], content, closed: closed, width: flat ? 640 : 420);
            Sync();
        }
    }
}
