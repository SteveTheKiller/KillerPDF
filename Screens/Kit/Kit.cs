using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace KillerPDF.Screens
{
    /// <summary>A button that is nothing but its content and a color while it is pressed. Never a shadow.</summary>
    internal class Tap : Button
    {
        private IBrush? _rest, _down;

        internal Tap()
        {
            Template = new FuncControlTemplate<Tap>((tap, _) => new Border
            {
                [!Border.BackgroundProperty] = tap[!BackgroundProperty],
                [!Border.BorderBrushProperty] = tap[!BorderBrushProperty],
                [!Border.BorderThicknessProperty] = tap[!BorderThicknessProperty],
                [!Border.CornerRadiusProperty] = tap[!CornerRadiusProperty],
                Child = new ContentPresenter
                {
                    [!ContentPresenter.ContentProperty] = tap[!ContentProperty],
                    [!ContentPresenter.PaddingProperty] = tap[!PaddingProperty],
                    [!ContentPresenter.HorizontalContentAlignmentProperty] = tap[!HorizontalContentAlignmentProperty],
                    [!ContentPresenter.VerticalContentAlignmentProperty] = tap[!VerticalContentAlignmentProperty],
                },
            });
            HorizontalContentAlignment = HorizontalAlignment.Center;
            VerticalContentAlignment = VerticalAlignment.Center;
            Background = Brushes.Transparent;   // the whole area takes the finger
        }

        internal void Colors(IBrush? rest, IBrush? down)
        {
            (_rest, _down) = (rest ?? Brushes.Transparent, down);
            Paint();
        }

        private void Paint() => Background = _down != null && (IsPressed || IsMarked) ? _down : _rest;

        /// <summary>Keeps the color of a pressed button, while its menu is open.</summary>
        internal bool IsMarked { get; set { field = value; Paint(); } }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsPressedProperty && _down != null) Paint();
            if (change.Property == IsEffectivelyEnabledProperty) Opacity = IsEffectivelyEnabled ? 1 : 0.45;
        }
    }

    /// <summary>Makes the app's controls in one theme and one language. After a change of either, a new
    /// one builds the screens again. The app's own half has its name and icon, and the names of a few words and colors.</summary>
    internal sealed partial class Kit(Palette palette, Words words, Ink? ink = null)
    {
        internal static readonly FontFamily Sans = new("avares://KillerPDF.Screens/Assets/KillerSansUI-Regular.ttf#Killer Sans UI, $Default");
        private static readonly FontFamily Lacquer = new("avares://KillerPDF.Screens/Assets/Lacquer-Regular.ttf#Lacquer, $Default");
        private static readonly FontFamily Punktype = new("avares://KillerPDF.Screens/Assets/Punktype.ttf#Punktype, $Default");

        /// <summary>The smallest thing a finger is asked to hit.</summary>
        internal const double Finger = 48;

        internal Palette P { get; } = palette;
        internal Words W { get; } = words;

        /// <summary>What a page, the panel or a card stands on: the theme's color, with its ink if it has any.</summary>
        internal IBrush Ground(string name) => ink?[name] ?? P[name];
        internal bool HasInk => ink != null;

        internal TextBlock Text(string text, double size = 16, string color = "TextBrush", TextWrapping wrap = TextWrapping.Wrap) => new()
        {
            Text = text,
            FontSize = size,
            Foreground = P.Flat(color),
            TextWrapping = wrap,
            TextTrimming = wrap == TextWrapping.NoWrap ? TextTrimming.CharacterEllipsis : TextTrimming.None,
            VerticalAlignment = VerticalAlignment.Center,
        };

        internal Control Icon(string name, double size = 20, string color = "TextBrush") => Icon(name, size, P.Flat(color));

        internal static Control Icon(string name, double size, IBrush brush)
        {
            var icon = new Viewbox
            {
                Width = size,
                Height = size,
                Child = new Canvas
                {
                    Width = 24,
                    Height = 24,
                    Children = { new Avalonia.Controls.Shapes.Path { Data = Icons.Get(name), Stroke = brush, StrokeThickness = Dots.Contains(name) ? 2 : 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round } },
                },
            };
            if (!Directions.Contains(name)) icon.FlowDirection = FlowDirection.LeftToRight;
            return icon;
        }

        internal Tap Button(Control content, string name, Action action, double size = Finger)
        {
            var tap = new Tap { Content = content, MinWidth = size, MinHeight = size, CornerRadius = P.Corner() };
            tap.Colors(null, Veil(0.14));
            // What a tap does can fail, as on a full disk, and nothing above this would catch it.
            tap.Click += (_, _) => Try(action);
            AutomationProperties.SetName(tap, name);
            return tap;
        }

        private void Try(Action action)
        {
            try { action(); }
            catch (Exception ex) when (Failed != null && ex is not OutOfMemoryException) { Failed(ex); }
        }

        /// <summary>Hears what went wrong in a button.</summary>
        internal Action<Exception>? Failed { get; init; }

        /// <summary>Whether a choice is on, for a screen reader. Everybody else sees it by its color.</summary>
        internal void SayOn(Control control, bool isOn) => AutomationProperties.SetItemStatus(control, isOn ? W[ChosenWord] : "");

        /// <summary>The name of the chosen one, for a screen reader. Android gets only a control's name from Avalonia 12.2,
        /// so it has to be said there.</summary>
        internal string Chosen(string name) => name + ", " + W[ChosenWord];

        internal Tap IconButton(string icon, string name, Action action, double size = 20, double touch = Finger, string color = "TextBrush") =>
            Button(Icon(icon, size, color), name, action, touch);

        // An icon that says it alone, or one with words where it would leave somebody guessing. A screen reader
        // always gets the words. Words that are too long for the button take a second line.
        private Control Face(string icon, string text, double size, string color, bool words)
        {
            if (!words) return Icon(icon, 21, color);
            var said = Text(text, size, color);
            Grid.SetColumn(said, 1);
            return new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Children = { Icon(icon, 18, color), said } };
        }

        /// <summary>Something to do, in a button without a face of its own.</summary>
        internal Tap Act(string icon, string text, Action action, string color = "PrimaryBrush", bool words = false)
        {
            var tap = Button(Face(icon, text, 16, color, words), text, action);
            tap.Padding = new(14, 0);
            return tap;
        }

        /// <summary>The answer that deletes something: a wide button in the red of the Windows app's delete buttons, with its
        /// word. In 98SE it is the raised gray button there, and only what is on it is red.</summary>
        internal Tap Danger(string icon, string text, Action action)
        {
            var ink = new ImmutableSolidColorBrush(P.DangerFill == null ? P.DangerWords : Colors.White);
            var said = Text(text, 16);
            said.Foreground = ink;
            Grid.SetColumn(said, 1);
            var face = new Grid
            {
                ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Margin = new(14, 6),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children = { Icon(icon, 19, ink), said },
            };
            var tap = Button(face, text, action);
            tap.MinWidth = 140;
            if (P.DangerFill is { } red)
                tap.Colors(new ImmutableSolidColorBrush(red), new ImmutableSolidColorBrush(new Color(red.A, (byte)(red.R * 0.6), (byte)(red.G * 0.6), (byte)(red.B * 0.6))));
            else
            {
                tap.Content = Raised(tap, face);
                tap.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                tap.VerticalContentAlignment = VerticalAlignment.Stretch;
                tap.Colors(P["BackgroundBrush"], P["BackgroundBrush"]);
            }
            return tap;
        }

        // Windows 98's button: two lines on each side, light above and on the left, dark below and on the right. Pressed, they
        // swap and the face moves a step. The light stays on the left where text runs from right to left.
        private Panel Raised(Tap tap, Control face)
        {
            Border Edge(double inset, Thickness sides) => new() { Margin = new(inset), BorderThickness = sides, IsHitTestVisible = false, FlowDirection = FlowDirection.LeftToRight };
            Thickness light = new(1, 1, 0, 0), dark = new(0, 0, 1, 1);
            Border[] edges = [Edge(0, light), Edge(0, dark), Edge(1, light), Edge(1, dark)];
            void Paint()
            {
                string[] names = tap.IsPressed
                    ? ["BevelOuterDarkBrush", "BevelLightBrush", "BevelDarkBrush", "BevelInnerLightBrush"]
                    : ["BevelLightBrush", "BevelOuterDarkBrush", "BevelInnerLightBrush", "BevelDarkBrush"];
                for (int i = 0; i < edges.Length; i++) edges[i].BorderBrush = P[names[i]];
                face.RenderTransform = tap.IsPressed ? new TranslateTransform(1, 1) : null;
            }
            Paint();
            tap.PropertyChanged += (_, change) => { if (change.Property == Avalonia.Controls.Button.IsPressedProperty) Paint(); };
            var panel = new Panel();
            panel.Children.AddRange(edges);
            panel.Children.Add(face);
            return panel;
        }

        internal Tap Primary(string icon, string text, Action action, bool words = false)
        {
            var tap = Button(Face(icon, text, 17, OnPrimary, words), text, action);
            tap.MinHeight = 50;
            tap.HorizontalAlignment = HorizontalAlignment.Stretch;
            MakePrimary(tap);
            return tap;
        }

        // Trash Polka buttons never have a solid face. They are outlined and fill while pressed.
        internal bool IsOutlined => P.Theme == "TrashPolka";

        /// <summary>The name of the color for what is on a primary button.</summary>
        internal string OnPrimary => IsOutlined ? "TextBrush" : "OnPrimaryBrush";

        internal void MakePrimary(Tap tap)
        {
            if (IsOutlined)
            {
                tap.BorderBrush = P["PrimaryBrush"];
                tap.BorderThickness = new(1);
                tap.Colors(ink?[Ink.Button] ?? P["BackgroundBrush"], P["PrimaryBrush"]);
            }
            else tap.Colors(P.Fill, Pressed(P.FillColor));
        }

        /// <summary>A little of the text color over whatever is behind, which shows in every theme.</summary>
        internal IBrush Veil(double strength) => new ImmutableSolidColorBrush(P.Color("TextBrush"), strength);

        /// <summary>Only words: an address, or a choice that has no picture of its own.</summary>
        internal Tap TextButton(string text, Action action, string color = "PrimaryBrush")
        {
            var tap = Button(Text(text, 16, color), text, action);
            tap.Padding = new(14, 0);
            return tap;
        }

        /// <summary>One of several choices that are all in sight. Solid while it is chosen, in a color of its own
        /// if it has one.</summary>
        internal ToggleButton Chip(string text, bool isOn, Action action, string? icon = null, string? heard = null, Color? color = null)
        {
            string ink = isOn && color == null ? "SelectionFg" : "TextBrush";
            IBrush edge = color is { } own ? new ImmutableSolidColorBrush(own) : isOn ? P["SelectionBg"] : P["InputBorderBrush"];
            var words = Text(text, 15, wrap: TextWrapping.NoWrap);
            if (isOn) words.Foreground = color is { } fill ? new ImmutableSolidColorBrush(Palette.On(fill)) : P.Flat("SelectionFg");
            var chip = new ToggleButton
            {
                IsChecked = isOn, MinHeight = 42, MinWidth = 42, Padding = new(13, 0), CornerRadius = P.Corner(), BorderThickness = new(1), BorderBrush = edge,
                Background = !isOn ? Brushes.Transparent : color == null ? P["SelectionBg"] : edge,
                Content = icon == null ? words : text.Length == 0 ? Icon(icon, 20, ink) : new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { Icon(icon, icon == "x" ? 13 : 17, ink), words } },
                Template = new FuncControlTemplate<ToggleButton>((chip, _) => new Border
                {
                    [!Border.BackgroundProperty] = chip[!TemplatedControl.BackgroundProperty],
                    [!Border.BorderBrushProperty] = chip[!TemplatedControl.BorderBrushProperty],
                    [!Border.BorderThicknessProperty] = chip[!TemplatedControl.BorderThicknessProperty],
                    [!Border.CornerRadiusProperty] = chip[!TemplatedControl.CornerRadiusProperty],
                    [!Border.PaddingProperty] = chip[!TemplatedControl.PaddingProperty],
                    Child = new ContentPresenter { [!ContentPresenter.ContentProperty] = chip[!ContentControl.ContentProperty], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                }),
            };
            chip.Click += (_, _) => Try(action);
            AutomationProperties.SetName(chip, heard ?? text);
            return chip;
        }

        // Ink gets paler, never darker.
        internal IBrush Pressed(Color color) => new ImmutableSolidColorBrush(
            P.HasInk ? new Color(color.A, (byte)((color.R + 255) / 2), (byte)((color.G + 255) / 2), (byte)((color.B + 255) / 2))
            : Palette.Luminance(color) > 0.5
            ? new Color(color.A, (byte)(color.R * 0.8), (byte)(color.G * 0.8), (byte)(color.B * 0.8))
            : new Color(color.A, (byte)(color.R + (255 - color.R) / 5), (byte)(color.G + (255 - color.G) / 5), (byte)(color.B + (255 - color.B) / 5)));

        /// <summary>A text box without any frame of its own.</summary>
        internal TextBox Box(string placeholder, double size = 16)
        {
            var box = new TextBox
            {
                PlaceholderText = placeholder,
                PlaceholderForeground = P.Flat("DimTextBrush"),
                Background = Brushes.Transparent,
                BorderThickness = default,
                Padding = default,
                MinHeight = 0,
                FontSize = size,
                Foreground = P.Flat("TextBrush"),
                CaretBrush = P.Flat("PrimaryBrush"),
                SelectionBrush = new ImmutableSolidColorBrush(P.FillColor, P.HasInk ? 0.6 : 0.35),
                VerticalContentAlignment = VerticalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(box, placeholder);
            return box;
        }

        /// <summary>A text box in the recessed field the app uses, with things beside it.</summary>
        internal Border Field(TextBox box, Control? after = null, Control? before = null, double height = 50)
        {
            var row = new DockPanel();
            if (before != null) { before.Margin = new(0, 0, 10, 0); DockPanel.SetDock(before, Dock.Left); row.Children.Add(before); }
            if (after != null) { DockPanel.SetDock(after, Dock.Right); row.Children.Add(after); }
            row.Children.Add(box);
            var field = new Border
            {
                Child = row,
                MinHeight = height,
                Padding = new(12, 0, after == null ? 12 : 0, 0),
                Background = P[FieldBrush],
                BorderBrush = P["InputBorderBrush"],
                BorderThickness = new(1),
                CornerRadius = P.Corner(),
            };
            box.GotFocus += (_, _) => field.BorderBrush = P["PrimaryBrush"];
            box.LostFocus += (_, _) => field.BorderBrush = P["InputBorderBrush"];
            // Anywhere in the field is the text box.
            field.Tapped += (_, _) => box.Focus();
            return field;
        }

        /// <summary>A password field with the eye that shows what was typed.</summary>
        internal (Border Field, TextBox Box) Password(string name)
        {
            var box = Box(name);
            box.PasswordChar = '•';
            TextInputOptions.SetContentType(box, TextInputContentType.Password);
            TextInputOptions.SetIsSensitive(box, true);
            Tap eye = null!;
            eye = IconButton("eye", W[ShowWord], () =>
            {
                box.RevealPassword = !box.RevealPassword;
                eye.Content = Icon(box.RevealPassword ? "eyeoff" : "eye", 20, "DimTextBrush");
                AutomationProperties.SetName(eye, W[box.RevealPassword ? HideWord : ShowWord]);
            }, color: "DimTextBrush");
            return (Field(box, eye), box);
        }

        internal Control Switch(bool on, string name, Action<bool> changed)
        {
            var knob = new Ellipse();
            var track = new Border { Width = 44, Height = 24, CornerRadius = new(12), BorderThickness = new(2), Child = knob, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var toggle = new ToggleButton
            {
                IsChecked = on,
                MinWidth = Finger,
                MinHeight = Finger,
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Template = new FuncControlTemplate<ToggleButton>((_, _) => new Panel { Background = Brushes.Transparent, Children = { track } }),
            };
            void Draw()
            {
                bool isOn = toggle.IsChecked == true;
                track.Background = isOn ? P.Fill : Brushes.Transparent;
                track.BorderBrush = isOn ? P["PrimaryBrush"] : P.Flat("DimTextBrush");
                knob.Width = knob.Height = isOn ? 16 : 12;
                knob.Fill = isOn ? P.Flat("OnPrimaryBrush") : P.Flat("DimTextBrush");
                knob.HorizontalAlignment = isOn ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                knob.Margin = new(isOn ? 2 : 3);
            }
            toggle.IsCheckedChanged += (_, _) => { Draw(); Try(() => changed(toggle.IsChecked == true)); };
            AutomationProperties.SetName(toggle, name);
            Draw();
            return toggle;
        }

        internal const double CardPadding = 14;

        private double CardRadius => Math.Min(9, P.Corner("PanelCornerRadius").TopLeft * 1.5);

        /// <summary>The corners of what reaches a card's edge, just inside of its line.</summary>
        internal double CardCorner => Math.Max(0, CardRadius - 1);

        /// <summary>What a card casts on the screen behind it. Nothing in 98SE, as on the desktop.</summary>
        internal BoxShadows Lift(string shadow) => P.Theme == "98SE" ? default : BoxShadows.Parse(shadow);

        /// <summary>The card that menus and questions are on.</summary>
        internal Border Card(Control content)
        {
            var card = new Surface
            {
                Child = content,
                Background = Ground("MenuBackgroundBrush"),
                BorderBrush = P["MenuBorderBrush"],
                BorderThickness = new(1),
                CornerRadius = new(CardRadius),
                BoxShadow = Lift("0 8 28 0 #B0000000"),
                Padding = new(CardPadding),
                MaxWidth = 420,
            };
            card.Cover(P);
            return card;
        }

        /// <summary>One row of a list to choose from.</summary>
        internal Tap Row(string text, Action action, string? icon = null, bool isChosen = false, string? hint = null, Control? before = null, Control? after = null)
        {
            var line = new DockPanel();
            // The tick has its own place at the start, kept free in every row, so the words never move.
            // Where a row has an icon, the tick takes the icon's place.
            var front = new Border { Width = 22, Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = isChosen ? Icon("tick", 18, "PrimaryBrush") : icon == null ? null : Icon(icon, 20) };
            DockPanel.SetDock(front, Dock.Left);
            line.Children.Add(front);
            if (before != null) { before.Margin = new(0, 0, 12, 0); before.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(before, Dock.Left); line.Children.Add(before); }
            if (after != null) { after.Margin = new(12, 0, 0, 0); after.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(after, Dock.Right); line.Children.Add(after); }
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(text) } };
            if (hint != null) words.Children.Add(Text(hint, 12.5, "DimTextBrush"));
            line.Children.Add(words);
            var row = Button(line, isChosen ? Chosen(text) : text, action);
            SayOn(row, isChosen);
            Stretch(row);
            return row;
        }

        internal static void Stretch(Tap row)
        {
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            row.Padding = new(8, 4);
        }

        internal static void Focus(Control control) => Avalonia.Threading.Dispatcher.UIThread.Post(() => control.Focus(), Avalonia.Threading.DispatcherPriority.Input);
    }
}
