using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using KillerPdf.Engine.Documents;
using KillerPDF.Services.Signing;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The page on the left of the signing window, with the visible signature on it. The signature is dragged to its
    /// place and sized by its corners, or with the arrow keys, and it looks as it will in the signed copy.
    /// </summary>
    internal sealed class SignaturePlacer : DockPanel
    {
        private const double HandleSize = 12;
        private readonly IReadOnlyList<PdfPageInformation> _pages;
        private readonly Func<int, BitmapSource?> _render;
        private readonly Dictionary<int, BitmapSource?> _rendered = [];
        private readonly Image _paper = new() { Stretch = Stretch.Fill };
        private readonly Image _face = new() { Stretch = Stretch.Fill };
        private readonly Grid _sheet = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
        private readonly UserControl _box = new() { Focusable = true, IsTabStop = true };
        private readonly Border _outline = new() { BorderThickness = new Thickness(1) };
        private readonly Ellipse[] _handles = new Ellipse[4];
        private readonly Border _frame;
        private readonly TextBlock _counter;
        private readonly Button _previous, _next;
        private SignaturePart _part = new(SignatureFace.Margin, SignatureFace.Margin, 240, 84), _dragPart;
        private Point _dragStart;
        private int _drag = NoDrag;
        private const int NoDrag = -2, Moving = -1;
        private bool _signing = true;

        /// <summary>The signature was moved or sized on the page.</summary>
        internal event Action? Placed;

        /// <summary>Another page is shown.</summary>
        internal event Action? PageChanged;

        /// <summary>A picture of the signature at this size in points, this many pixels wide.</summary>
        internal Func<double, double, int, BitmapSource?>? Face { get; set; }

        /// <summary>The page the signature has to stay on, in its own field, or null when it can go anywhere.</summary>
        internal int? FieldPage { get; init; }

        internal int PageIndex { get; private set; }
        internal PdfPageInformation Page => _pages[PageIndex];
        internal FrameworkElement Box => _box;

        internal SignaturePlacer(IReadOnlyList<PdfPageInformation> pages, Func<int, BitmapSource?> render, ImageSource? grain, string name, string help)
        {
            _pages = pages;
            _render = render;
            _frame = new Border
            {
                BorderThickness = new Thickness(1), CornerRadius = UiKit.RadCard, ClipToBounds = true,
                Margin = new Thickness(4, 0, 4, pages.Count > 1 ? 0 : 4)
            };
            _frame.SetResourceReference(Border.BackgroundProperty, "BgCanvas");
            _frame.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            // The page reads left to right in every language, and so do places on it.
            var inside = new Grid { FlowDirection = FlowDirection.LeftToRight };
            if (grain is not null)
                inside.Children.Add(new Border
                {
                    IsHitTestVisible = false,
                    Opacity = Application.Current?.TryFindResource("GrainOpacity") is double opacity ? opacity : 0.05,
                    Background = new ImageBrush(grain) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 256, 256), Stretch = Stretch.None }
                });
            RenderOptions.SetBitmapScalingMode(_paper, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_face, BitmapScalingMode.HighQuality);
            _sheet.Children.Add(new Border
            {
                Background = Brushes.White, IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.45 }
            });
            _sheet.Children.Add(_paper);
            _sheet.Children.Add(_canvas);
            inside.Children.Add(_sheet);
            _frame.Child = inside;

            var face = new Grid { Background = Brushes.Transparent };
            face.Children.Add(_face);
            _outline.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush");
            face.Children.Add(_outline);
            _box.Content = face;
            _box.Cursor = DragCursors.Open;
            _box.ToolTip = help;
            _box.FocusVisualStyle = null;
            AutomationProperties.SetName(_box, name);
            AutomationProperties.SetHelpText(_box, help);
            _box.MouseLeftButtonDown += (_, e) => { _box.Focus(); Begin(Moving, e); };
            _box.KeyDown += Box_KeyDown;
            _box.GotKeyboardFocus += (_, _) => _outline.BorderThickness = new Thickness(2);
            _box.LostKeyboardFocus += (_, _) => _outline.BorderThickness = new Thickness(1);
            _canvas.Children.Add(_box);
            for (int i = 0; i < 4; i++)
            {
                int corner = i;
                var handle = new Ellipse
                {
                    Width = HandleSize, Height = HandleSize, Stroke = Brushes.White, StrokeThickness = 1.5,
                    Cursor = i % 2 == 0 ? Cursors.SizeNWSE : Cursors.SizeNESW
                };
                handle.SetResourceReference(Shape.FillProperty, "PrimaryBrush");
                handle.MouseLeftButtonDown += (_, e) => Begin(corner, e);
                _handles[i] = handle;
                _canvas.Children.Add(handle);
            }
            _canvas.MouseMove += Canvas_Move;
            _canvas.MouseLeftButtonUp += (_, e) => { if (_drag != NoDrag) { _canvas.ReleaseMouseCapture(); e.Handled = true; } };
            // A capture lost to an alt-tab or a dialog never reaches the up handler.
            _canvas.LostMouseCapture += (_, _) => End();
            _frame.SizeChanged += (_, _) =>
            {
                double radius = _frame.CornerRadius.TopLeft;
                inside.Clip = new RectangleGeometry(new Rect(0, 0, inside.ActualWidth, inside.ActualHeight), radius, radius);
                Arrange();
            };

            _counter = new TextBlock { FontFamily = UiKit.MonoFont, FontSize = 12, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _counter.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _previous = PageNavButtons.Previous(() => Show(PageIndex - 1));
            _next = PageNavButtons.Next(() => Show(PageIndex + 1));
            if (pages.Count > 1)
            {
                var navigation = new Grid { Height = PageWindowLayout.ControlHeight, Margin = new Thickness(4) };
                navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                navigation.ColumnDefinitions.Add(new ColumnDefinition());
                navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(_counter, 1);
                Grid.SetColumn(_next, 2);
                navigation.Children.Add(_previous);
                navigation.Children.Add(_counter);
                navigation.Children.Add(_next);
                DockPanel.SetDock(navigation, Dock.Bottom);
                System.Windows.Controls.Panel.SetZIndex(navigation, 1);
                Children.Add(navigation);
            }
            Children.Add(UiKit.PaneWithShadow(_frame));
            Turn(0);
        }

        /// <summary>Where the signature is on the page shown. Setting it says nothing to <see cref="Placed"/>.</summary>
        internal SignaturePart Part
        {
            get => _part;
            set
            {
                bool sized = value.Width != _part.Width || value.Height != _part.Height;
                _part = value;
                Arrange();
                if (sized) Redraw();
            }
        }

        /// <summary>Whether there is a visible signature to place.</summary>
        internal bool ShowsSignature
        {
            get => _signing;
            set { _signing = value; Arrange(); }
        }

        /// <summary>How much wider the pane has to be for the whole page to fill its height.</summary>
        internal double FittedExtraWidth() => PageWindowLayout.FittedExtraWidth(
            new Size(_frame.ActualWidth - 2, _frame.ActualHeight - 2), Shown);

        private Size Shown => SignatureFace.Shown(Page) is var (width, height) ? new Size(width, height) : default;

        internal void Show(int index)
        {
            if (index < 0 || index >= _pages.Count || index == PageIndex) return;
            Turn(index);
            PageChanged?.Invoke();
        }

        private void Turn(int index)
        {
            End();
            PageIndex = index;
            if (!_rendered.TryGetValue(index, out var picture)) _rendered[index] = picture = _render(index);
            _paper.Source = picture;
            _counter.Text = $"{index + 1} / {_pages.Count}";
            _previous.IsEnabled = index > 0;
            _next.IsEnabled = index + 1 < _pages.Count;
            Arrange();
        }

        /// <summary>Draws the signature again after its words or its handwriting changed.</summary>
        internal void Redraw()
        {
            if (!_signing || Face is null) return;
            // Twice the size on the screen, so it is sharp on any display.
            int pixels = (int)Math.Clamp(_part.Width * Math.Max(Factor, 1) * 2, 64, 2400);
            _face.Source = Face(_part.Width, _part.Height, pixels);
        }

        private double Factor => Shown is { Width: > 0 } shown && _sheet.Width > 0 ? _sheet.Width / shown.Width : 1;

        // The page fitted into the pane, and the signature on it.
        private void Arrange()
        {
            var frame = new Size(Math.Max(0, _frame.ActualWidth - 2), Math.Max(0, _frame.ActualHeight - 2));
            var fitted = PageWindowLayout.FitPage(frame, Shown, Shown);
            double before = Factor;
            (_sheet.Width, _sheet.Height) = (fitted.Width, fitted.Height);
            double factor = Factor;
            bool here = _signing && (FieldPage is not { } only || only == PageIndex);
            _box.Visibility = here ? Visibility.Visible : Visibility.Collapsed;
            _box.Cursor = FieldPage is null ? DragCursors.Open : Cursors.Arrow;
            double left = _part.X * factor, top = _part.Y * factor, width = _part.Width * factor, height = _part.Height * factor;
            (_box.Width, _box.Height) = (width, height);
            Canvas.SetLeft(_box, left);
            Canvas.SetTop(_box, top);
            for (int i = 0; i < 4; i++)
            {
                _handles[i].Visibility = here && FieldPage is null ? Visibility.Visible : Visibility.Collapsed;
                Canvas.SetLeft(_handles[i], left + (i is 1 or 2 ? width : 0) - HandleSize / 2);
                Canvas.SetTop(_handles[i], top + (i >= 2 ? height : 0) - HandleSize / 2);
            }
            if (Math.Abs(factor - before) > before * 0.2) Redraw();
        }

        private void Begin(int what, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (FieldPage is not null) return;
            _drag = what;
            _dragPart = _part;
            _dragStart = e.GetPosition(_canvas);
            _canvas.CaptureMouse();
            if (what == Moving) DragCursors.BeginDrag();
        }

        private void End()
        {
            if (_drag == NoDrag) return;
            if (_drag == Moving) DragCursors.EndDrag();
            _drag = NoDrag;
        }

        private void Canvas_Move(object sender, MouseEventArgs e)
        {
            if (_drag == NoDrag) return;
            Point at = e.GetPosition(_canvas);
            Change(_dragPart, _drag, (at.X - _dragStart.X) / Factor, (at.Y - _dragStart.Y) / Factor);
        }

        // Moves the whole part, or one of its corners while the other three stay on the page.
        private void Change(SignaturePart start, int corner, double x, double y)
        {
            SignaturePart to;
            if (corner == Moving) to = SignatureFace.Keep(Page, start with { X = start.X + x, Y = start.Y + y });
            else
            {
                double left = start.X, top = start.Y, right = start.X + start.Width, bottom = start.Y + start.Height;
                double narrow = Math.Min(SignatureFace.MinWidth, Shown.Width), low = Math.Min(SignatureFace.MinHeight, Shown.Height);
                if (corner is 0 or 3) left = Math.Clamp(left + x, 0, Math.Max(0, right - narrow));
                else right = Math.Clamp(right + x, Math.Min(left + narrow, Shown.Width), Shown.Width);
                if (corner is 0 or 1) top = Math.Clamp(top + y, 0, Math.Max(0, bottom - low));
                else bottom = Math.Clamp(bottom + y, Math.Min(top + low, Shown.Height), Shown.Height);
                to = SignatureFace.Keep(Page, new(left, top, right - left, bottom - top));
            }
            if (to == _part) return;
            Part = to;
            Placed?.Invoke();
        }

        // An arrow key moves the signature a point, ten with Ctrl. With Shift it moves the lower right corner.
        private void Box_KeyDown(object? sender, KeyEventArgs e)
        {
            if (FieldPage is not null) return;
            double step = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? 10 : 1;
            var (x, y) = e.Key switch
            {
                Key.Left => (-step, 0d),
                Key.Right => (step, 0d),
                Key.Up => (0d, -step),
                Key.Down => (0d, step),
                _ => (0d, 0d)
            };
            if (x == 0 && y == 0) return;
            e.Handled = true;
            Change(_part, (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 2 : Moving, x, y);
        }
    }
}
