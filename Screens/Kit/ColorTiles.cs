using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace KillerPDF.Screens
{
    /// <summary>Ready-made colors as wide solid tiles, with a tick on the chosen one. The last opens the color picker,
    /// and shows the color that was picked there.</summary>
    internal static class ColorTiles
    {
        /// <param name="columns">Beside each other on an upright phone. On its side it has the width for twice as many, and not the height for two rows.</param>
        /// <param name="more">What the last tile is called.</param>
        /// <param name="none">A first tile that takes the color away.</param>
        internal static Grid Make(AppView app, int columns, IEnumerable<(string Name, Color Color)> ready, Func<Color?> now, Action<Color?> picked, string more, (string Name, string Icon)? none = null)
        {
            var k = app.Kit;
            var all = ready.DistinctBy(r => r.Color).ToList();
            var tiles = Columns(app.Bounds.Width > app.Bounds.Height ? columns * 2 : columns);
            static Control Tick(Color ground) => Kit.Icon("tick", 22, new SolidColorBrush(Palette.On(ground)));
            void Pick(Color? color) { picked(color); Fill(); }
            void Tile(string name, IBrush? face, Control? sign, bool isChosen, Action action)
            {
                var tap = k.Button(sign ?? new Control(), isChosen ? k.Chosen(name) : name, action, 0);
                (tap.MinHeight, tap.HorizontalAlignment) = (44, HorizontalAlignment.Stretch);
                (tap.BorderBrush, tap.BorderThickness) = (k.P["InputBorderBrush"], new(1));
                if (face != null) tap.Colors(face, face);
                k.SayOn(tap, isChosen);
                Append(tiles, tap);
            }
            void Fill()
            {
                tiles.Children.Clear();
                tiles.RowDefinitions.Clear();
                var chosen = now();
                if (none is { } clear) Tile(clear.Name, null, k.Icon(chosen == null ? "tick" : clear.Icon, chosen == null ? 22 : 16), chosen == null, () => Pick(null));
                foreach (var (name, color) in all) Tile(name, new SolidColorBrush(color), color == chosen ? Tick(color) : null, color == chosen, () => Pick(color));

                var own = chosen is { } other && all.TrueForAll(r => r.Color != other) ? chosen : null;
                var rainbow = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, 0, RelativeUnit.Relative) };
                for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new(new HsvColor(1, i * 60 % 360, 0.62, 0.95).ToRgb(), i / 6.0));
                Tile(more, own is { } face ? new SolidColorBrush(face) : rainbow, own is { } ground ? Tick(ground) : Kit.Icon("theme", 22, new SolidColorBrush(Palette.On(Colors.White))),
                    own != null, () => ColorPicker.Show(app, now() ?? k.P.Color("PrimaryBrush"), color => Pick(color)));
            }
            Fill();
            return tiles;
        }

        // Equal columns that end exactly at the edge. A UniformGrid rounds each one up, and the last is cut off.
        internal static Grid Columns(int count) => new() { ColumnDefinitions = new(string.Join(",", Enumerable.Repeat("*", count))), ColumnSpacing = 6, RowSpacing = 6 };

        internal static void Append(Grid to, Control control)
        {
            var (row, column) = Math.DivRem(to.Children.Count, to.ColumnDefinitions.Count);
            if (row == to.RowDefinitions.Count) to.RowDefinitions.Add(new(GridLength.Auto));
            Grid.SetRow(control, row);
            Grid.SetColumn(control, column);
            to.Children.Add(control);
        }
    }
}
