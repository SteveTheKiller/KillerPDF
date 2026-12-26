#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
#if NET48 || WINDOWS
using System.Windows.Documents;
using System.Windows.Media.Effects;
#endif

namespace KillerFamily.Theming
{
#if NET48 || WINDOWS
    /// <summary>Uses the logo color for headings, raised with the family bevel.</summary>
    public static class HeadingAccent
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(HeadingAccent), new PropertyMetadata(false, OnEnabledChanged));

        public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

        private static readonly IValueConverter Converter = new HeadingOutlineConverter();

        private static void OnEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            if (element is not TextBlock text) return;
            text.Loaded -= RefreshOutline;
            text.SizeChanged -= RefreshOutline;
            if (!(bool)args.NewValue)
            {
                text.ClearValue(TextBlock.ForegroundProperty);
                text.ClearValue(UIElement.EffectProperty);
                Marker.SetEnabled(text, false);
                return;
            }
            text.SetResourceReference(TextBlock.ForegroundProperty, "AccentLogo");
            Marker.SetEnabled(text, true);
            text.SetBinding(UIElement.EffectProperty, new Binding(nameof(TextBlock.Foreground))
            {
                RelativeSource = RelativeSource.Self,
                Converter = Converter,
                ConverterParameter = text,
            });
            text.Loaded += RefreshOutline;
            text.SizeChanged += RefreshOutline;
        }

        private static void RefreshOutline(object sender, RoutedEventArgs args) =>
            ((TextBlock)sender).GetBindingExpression(UIElement.EffectProperty)?.UpdateTarget();

        private sealed class HeadingOutlineConverter : IValueConverter
        {
            public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                // Raised lettering in the heading's own color, not a dark edge around it (Bevel.cs).
                if (SystemParameters.HighContrast || Marker.ThemeHasInk() || value is not SolidColorBrush || parameter is not TextBlock text) return null;
                return Bevel.For(text, text.FontSize);
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
        }
    }

#else
    /// <summary>Uses the logo color for headings, raised with the family bevel (Bevel draws it on Linux from the letters' outlines).</summary>
    public static class HeadingAccent
    {
        public static readonly Avalonia.AttachedProperty<bool> EnabledProperty =
            Avalonia.AvaloniaProperty.RegisterAttached<Avalonia.Controls.TextBlock, bool>("Enabled", typeof(HeadingAccent));

        static HeadingAccent() => EnabledProperty.Changed.AddClassHandler<Avalonia.Controls.TextBlock>((text, args) =>
        {
            if (args.NewValue is true) text.SetResourceReference(Avalonia.Controls.TextBlock.ForegroundProperty, "AccentLogo");
            else text.ClearValue(Avalonia.Controls.TextBlock.ForegroundProperty);
            Bevel.SetEnabled(text, args.NewValue is true);
            Marker.SetEnabled(text, args.NewValue is true);
        });

        public static bool GetEnabled(Avalonia.AvaloniaObject element) => element.GetValue(EnabledProperty);
        public static void SetEnabled(Avalonia.AvaloniaObject element, bool value) => element.SetValue(EnabledProperty, value);
    }
#endif

    /// <summary>
    /// Light with the Yellow accent keeps its accent yellow and draws a thin gray outline around every
    /// yellow text and glyph so it reads on the light surfaces. A theme turns it on by giving
    /// WordmarkAccentShadowOpacity a value above 0; every other theme leaves that at 0 and nothing
    /// changes. Text that already draws its own effect, such as a wordmark halo copy, keeps it.
    /// Call Initialize once at startup, and Refresh after every theme change.
    /// </summary>
    internal static partial class AccentShadow
    {
        /// <summary>The outline color, a medium gray that rims the yellow without going black.</summary>
        internal static readonly Color RimColor = Color.FromRgb(0x5A, 0x5A, 0x5A);

        /// <summary>The outline width in device-independent pixels.</summary>
        internal const double RimWidth = 1.0;

        private static bool _initialized;
#if NET48 || WINDOWS
        private static readonly IValueConverter Converter = new OutlineConverter();
        private static readonly DependencyProperty TrackedProperty = DependencyProperty.RegisterAttached(
            "Tracked", typeof(bool), typeof(AccentShadow), new PropertyMetadata(false));
#endif
        private static readonly string[] AccentKeys =
            { "PrimaryBrush", "PrimaryHoverBrush", "PrimaryPressedBrush", "AccentLogo", "OutlineBtnBrush",
              "HeaderLineBrush", "SelectionAccent", "RadioAccent" };

#if NET48 || WINDOWS
        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.SizeChangedEvent,
                new SizeChangedEventHandler(OnTextSizeChanged), true);
        }

        // Text seen while the theme asks for no outline waits here, weakly, instead of carrying a
        // binding that runs on every color change for nothing. Refresh binds them when a theme turns
        // the outline on.
        private static readonly List<WeakReference<TextBlock>> Waiting = new List<WeakReference<TextBlock>>();
        private static int _pruneAt = 256;

#endif
        /// <summary>True when the current theme turns the outline on.</summary>
        internal static bool ThemeWantsOutline()
        {
            var app = Application.Current;
            return app != null && app.TryFindResource("WordmarkAccentShadowOpacity") is double opacity && opacity > 0;
        }

#if NET48 || WINDOWS
        /// <summary>Call after a theme change. Binds the outline on text that was set aside while the
        /// previous theme wanted none.</summary>
        internal static void Refresh()
        {
            Bevel.RefreshAll();   // an ink theme keeps its letters flat
            foreach (var weak in LinkTexts.ToArray())
                if (weak.TryGetTarget(out var known)) UpdateLinks(known); else LinkTexts.Remove(weak);
            if (!ThemeWantsOutline()) return;
            var pending = Waiting.ToArray();
            Waiting.Clear();
            foreach (var weak in pending)
                if (weak.TryGetTarget(out var text)) Bind(text);
            _pruneAt = 256;
        }

        private static void OnTextSizeChanged(object sender, SizeChangedEventArgs args)
        {
            if (sender is not TextBlock text) return;
            if ((bool)text.GetValue(TrackedProperty))
            {
                // A move to a monitor with another scale keeps the rim one unit wide.
                if (BindingOperations.IsDataBound(text, UIElement.EffectProperty)
                    && text.GetValue(ScaleProperty) is double last && last != VisualTreeHelper.GetDpi(text).DpiScaleX)
                    text.GetBindingExpression(UIElement.EffectProperty)?.UpdateTarget();
                // Words may have come after the text was first laid out.
                if (ThemeWantsOutline()) TrackLinks(text);
                return;
            }
            text.SetValue(TrackedProperty, true);
            if (text.Effect != null || BindingOperations.IsDataBound(text, UIElement.EffectProperty)) return;
            if (!ThemeWantsOutline())
            {
                if (Waiting.Count >= _pruneAt)
                {
                    Waiting.RemoveAll(w => !w.TryGetTarget(out _));
                    _pruneAt = Math.Max(256, Waiting.Count * 2);
                }
                Waiting.Add(new WeakReference<TextBlock>(text));
                return;
            }
            Bind(text);
        }

        private static readonly DependencyProperty ScaleProperty = DependencyProperty.RegisterAttached(
            "Scale", typeof(double), typeof(AccentShadow), new PropertyMetadata(0.0));

        private static void Bind(TextBlock text)
        {
            if (text.Effect != null || BindingOperations.IsDataBound(text, UIElement.EffectProperty)) return;
            // Bound to the text's own color, so hover and selection colors and theme changes add or
            // remove the outline as the color changes. The converter reads the text's DPI scale each
            // time, which keeps the rim one unit wide on every monitor.
            text.SetBinding(UIElement.EffectProperty, new Binding(nameof(TextBlock.Foreground))
            {
                RelativeSource = RelativeSource.Self,
                Converter = Converter,
                ConverterParameter = text,
            });
            TrackLinks(text);
        }

        // A link inside a sentence is no element of its own, and an effect takes the whole text block. So its rim is its
        // letters' outline, stroked in the rim color and laid behind the sentence as its background, as every rim is on Linux.
        private static readonly List<WeakReference<TextBlock>> LinkTexts = new List<WeakReference<TextBlock>>();
        private static readonly DependencyProperty LinkRimProperty = DependencyProperty.RegisterAttached(
            "LinkRim", typeof(LinkRim), typeof(AccentShadow), new PropertyMetadata(null));

        private sealed class LinkRim
        {
            internal EventHandler? OnLayout;
            internal string Shape = "";
            internal Brush? Drawn;
        }

        private static void TrackLinks(TextBlock text)
        {
            // Asked through the logical tree, since reading Inlines turns a plain string into them.
            if (text.GetValue(LinkRimProperty) != null || !HasLink(LogicalTreeHelper.GetChildren(text))) return;
            text.SetValue(LinkRimProperty, new LinkRim());
            LinkTexts.Add(new WeakReference<TextBlock>(text));
            UpdateLinks(text);
        }

        private static bool HasLink(System.Collections.IEnumerable inlines)
        {
            foreach (object inline in inlines)
                if (inline is Hyperlink || inline is Span span && HasLink(span.Inlines)) return true;
            return false;
        }

        /// <summary>Draws the rims where the links stand now, again after every layout pass that moved one, and takes them away
        /// when the theme wants none.</summary>
        private static void UpdateLinks(TextBlock text)
        {
            if (!(text.GetValue(LinkRimProperty) is LinkRim rim)) return;
            bool wanted = ThemeWantsOutline();
            if (wanted && rim.OnLayout == null) text.LayoutUpdated += rim.OnLayout = (_, _) => UpdateLinks(text);
            else if (!wanted && rim.OnLayout != null) { text.LayoutUpdated -= rim.OnLayout; rim.OnLayout = null; }
            if (wanted && (!text.IsVisible || !text.IsMeasureValid || !text.IsArrangeValid)) return;

            var words = new List<LinkWord>();
            // Text with an effect of its own keeps it, as standing text does.
            if (wanted && text.Effect == null) AddLinks(text.Inlines, false, words);
            double dpi = VisualTreeHelper.GetDpi(text).PixelsPerDip;
            string shape = words.Count == 0 ? "" : string.Join("|", words) + dpi + text.RenderSize + text.FlowDirection;
            if (shape == rim.Shape || text.Background != null && !ReferenceEquals(text.Background, rim.Drawn)) return;
            rim.Shape = shape;
            rim.Drawn = words.Count == 0 ? null : DrawLinks(text, words, dpi);
            if (rim.Drawn == null) text.ClearValue(TextBlock.BackgroundProperty);
            else text.Background = rim.Drawn;
        }

        /// <summary>The part of a link that stands on one line.</summary>
        private sealed class LinkWord
        {
            internal readonly Run Run;
            internal readonly double Top;
            internal double Left;
            internal string Text = "";
            internal LinkWord(Run run, Rect first) { Run = run; Top = first.Top; Left = first.Left; }
            public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} {1:0.##} {2:0.##} {3} {4} {5}",
                Text, Left, Top, Run.FontFamily, Run.FontSize, Run.FontWeight);
        }

        private static void AddLinks(InlineCollection inlines, bool inLink, List<LinkWord> words)
        {
            foreach (Inline inline in inlines)
            {
                if (inline is Span span) AddLinks(span.Inlines, inLink || span is Hyperlink, words);
                if (!inLink || !(inline is Run run) || !Applies(run.Foreground)) continue;
                LinkWord? word = null;
                for (int i = 0; i < run.Text.Length; i++)
                {
                    Rect letter = run.ContentStart.GetPositionAtOffset(i).GetCharacterRect(LogicalDirection.Forward);
                    if (letter.IsEmpty) continue;
                    if (word == null || Math.Abs(word.Top - letter.Top) > 0.5) words.Add(word = new LinkWord(run, letter));
                    word.Text += run.Text[i];
                    word.Left = Math.Min(word.Left, letter.Left);
                }
            }
        }

        private static Brush DrawLinks(TextBlock text, List<LinkWord> words, double dpi)
        {
            var letters = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var word in words)
            {
                var line = new FormattedText(word.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(word.Run.FontFamily, word.Run.FontStyle, word.Run.FontWeight, word.Run.FontStretch),
                    word.Run.FontSize, Brushes.Black, null, TextOptions.GetTextFormattingMode(text), dpi);
                var one = new GeometryGroup { FillRule = FillRule.Nonzero };
                one.Children.Add(line.BuildGeometry(new Point()));
                // Text written from right to left is laid out mirrored, so its letters are turned back around, from their far edge.
                one.Transform = text.FlowDirection == FlowDirection.RightToLeft
                    ? new MatrixTransform(-1, 0, 0, 1, word.Left + line.WidthIncludingTrailingWhitespace, word.Top)
                    : (Transform)new TranslateTransform(word.Left, word.Top);
                letters.Children.Add(one);
            }
            var bounds = new Rect(text.RenderSize);
            var drawing = new DrawingGroup();
            // The clear face keeps the drawing the size of the text, so nothing is stretched or moved.
            drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(bounds)));
            drawing.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(RimColor), RimWidth * 2) { LineJoin = PenLineJoin.Round }, letters));
            var brush = new DrawingBrush(drawing) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds, ViewportUnits = BrushMappingMode.Absolute, Viewport = bounds };
            brush.Freeze();
            return brush;
        }

#endif
        /// <summary>True when the theme asks for the outline and the color is one of its accent colors.</summary>
        internal static bool Applies(Brush? brush)
        {
            var app = Application.Current;
            if (app == null || brush is not SolidColorBrush solid) return false;
            if (!ThemeWantsOutline()) return false;
            foreach (string key in AccentKeys)
                if (app.TryFindResource(key) is SolidColorBrush accent && accent.Color == solid.Color)
                    return true;
            return false;
        }

#if NET48 || WINDOWS
        private sealed class OutlineConverter : IValueConverter
        {
            private readonly Dictionary<double, Outline> _byScale = new Dictionary<double, Outline>();

            public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (!Applies(value as Brush)) return null;
                double scale = 1.0;
                if (parameter is TextBlock owner)
                {
                    double dpi = VisualTreeHelper.GetDpi(owner).DpiScaleX;
                    owner.SetValue(ScaleProperty, dpi);
                    if (dpi > 0) scale = dpi;
                }
                if (!_byScale.TryGetValue(scale, out var effect))
                {
                    effect = new Outline(RimColor, RimWidth * scale);
                    if (effect.CanFreeze) effect.Freeze();
                    _byScale[scale] = effect;
                }
                return effect;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                Binding.DoNothing;
        }

        // Draws a solid rim around every opaque pixel of the element, out to Radius device pixels.
        // The pixel shader below was compiled from this HLSL with
        // fxc /T ps_2_0 /E main /Fo Outline.ps Outline.fx (Windows 10 SDK):
        //
        //   sampler2D input : register(s0);
        //   float4 ddxDdy : register(c0);
        //   float4 rimColor : register(c1);
        //   float radius : register(c2);
        //
        //   float4 main(float2 uv : TEXCOORD) : COLOR
        //   {
        //       float4 c = tex2D(input, uv);
        //       float2 rx = ddxDdy.xy * radius;
        //       float2 ry = ddxDdy.zw * radius;
        //       float2 d1 = (rx + ry) * 0.7071;
        //       float2 d2 = (rx - ry) * 0.7071;
        //       float a = tex2D(input, uv + rx).a;
        //       a = max(a, tex2D(input, uv - rx).a);
        //       a = max(a, tex2D(input, uv + ry).a);
        //       a = max(a, tex2D(input, uv - ry).a);
        //       a = max(a, tex2D(input, uv + d1).a);
        //       a = max(a, tex2D(input, uv - d1).a);
        //       a = max(a, tex2D(input, uv + d2).a);
        //       a = max(a, tex2D(input, uv - d2).a);
        //       a = max(a, tex2D(input, uv + rx * 0.5).a);
        //       a = max(a, tex2D(input, uv - rx * 0.5).a);
        //       a = max(a, tex2D(input, uv + ry * 0.5).a);
        //       a = max(a, tex2D(input, uv - ry * 0.5).a);
        //       float4 rim = rimColor * a;
        //       return c + rim * (1 - c.a);
        //   }
        internal sealed class Outline : ShaderEffect
        {
            public static readonly DependencyProperty InputProperty =
                RegisterPixelShaderSamplerProperty("Input", typeof(Outline), 0);
            public static readonly DependencyProperty RimColorProperty = DependencyProperty.Register(
                "RimColor", typeof(Color), typeof(Outline), new UIPropertyMetadata(Colors.Black, PixelShaderConstantCallback(1)));
            public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
                "Radius", typeof(double), typeof(Outline), new UIPropertyMetadata(1.0, PixelShaderConstantCallback(2)));

            private static readonly byte[] Bytecode =
            {
            0x00, 0x02, 0xFF, 0xFF, 0xFE, 0xFF, 0x3C, 0x00, 0x43, 0x54, 0x41, 0x42, 0x1C, 0x00, 0x00, 0x00, 0xC4, 0x00, 0x00, 0x00, 0x00, 0x02, 0xFF, 0xFF,
            0x04, 0x00, 0x00, 0x00, 0x1C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0xBD, 0x00, 0x00, 0x00, 0x6C, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x02, 0x00, 0x74, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x84, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x02, 0x00,
            0x8C, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x9C, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x01, 0x00, 0x0A, 0x00, 0xA4, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0xB4, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00, 0x06, 0x00, 0x74, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x64, 0x64, 0x78, 0x44, 0x64, 0x79, 0x00, 0xAB, 0x01, 0x00, 0x03, 0x00, 0x01, 0x00, 0x04, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x69, 0x6E, 0x70, 0x75, 0x74, 0x00, 0xAB, 0xAB, 0x04, 0x00, 0x0C, 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x72, 0x61, 0x64, 0x69, 0x75, 0x73, 0x00, 0xAB, 0x00, 0x00, 0x03, 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x72, 0x69, 0x6D, 0x43, 0x6F, 0x6C, 0x6F, 0x72, 0x00, 0x70, 0x73, 0x5F, 0x32, 0x5F, 0x30, 0x00, 0x4D, 0x69, 0x63, 0x72, 0x6F, 0x73, 0x6F, 0x66,
            0x74, 0x20, 0x28, 0x52, 0x29, 0x20, 0x48, 0x4C, 0x53, 0x4C, 0x20, 0x53, 0x68, 0x61, 0x64, 0x65, 0x72, 0x20, 0x43, 0x6F, 0x6D, 0x70, 0x69, 0x6C,
            0x65, 0x72, 0x20, 0x31, 0x30, 0x2E, 0x31, 0x00, 0x51, 0x00, 0x00, 0x05, 0x03, 0x00, 0x0F, 0xA0, 0x81, 0x04, 0x35, 0x3F, 0x00, 0x00, 0x00, 0x3F,
            0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x80, 0x00, 0x00, 0x03, 0xB0, 0x1F, 0x00, 0x00, 0x02,
            0x00, 0x00, 0x00, 0x90, 0x00, 0x08, 0x0F, 0xA0, 0x01, 0x00, 0x00, 0x02, 0x00, 0x00, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0xA0, 0x04, 0x00, 0x00, 0x04,
            0x01, 0x00, 0x03, 0x80, 0x00, 0x00, 0xE4, 0x80, 0x02, 0x00, 0x00, 0xA0, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x02, 0x00, 0x03, 0x80,
            0x00, 0x00, 0xE4, 0x80, 0x02, 0x00, 0x00, 0xA1, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x03, 0x00, 0x01, 0x80, 0x00, 0x00, 0xAA, 0x80,
            0x02, 0x00, 0x00, 0xA0, 0x00, 0x00, 0x00, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x03, 0x00, 0x02, 0x80, 0x00, 0x00, 0xFF, 0x80, 0x02, 0x00, 0x00, 0xA0,
            0x00, 0x00, 0x55, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x04, 0x00, 0x01, 0x80, 0x00, 0x00, 0xAA, 0x80, 0x02, 0x00, 0x00, 0xA1, 0x00, 0x00, 0x00, 0xB0,
            0x04, 0x00, 0x00, 0x04, 0x04, 0x00, 0x02, 0x80, 0x00, 0x00, 0xFF, 0x80, 0x02, 0x00, 0x00, 0xA1, 0x00, 0x00, 0x55, 0xB0, 0x05, 0x00, 0x00, 0x03,
            0x05, 0x00, 0x01, 0x80, 0x00, 0x00, 0xAA, 0x80, 0x02, 0x00, 0x00, 0xA0, 0x05, 0x00, 0x00, 0x03, 0x05, 0x00, 0x02, 0x80, 0x00, 0x00, 0xFF, 0x80,
            0x02, 0x00, 0x00, 0xA0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x0C, 0x80, 0x00, 0x00, 0x1B, 0x80, 0x02, 0x00, 0x00, 0xA0, 0x05, 0x00, 0x1B, 0x80,
            0x04, 0x00, 0x00, 0x04, 0x06, 0x00, 0x03, 0x80, 0x00, 0x00, 0x1B, 0x80, 0x03, 0x00, 0x00, 0xA0, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04,
            0x07, 0x00, 0x03, 0x80, 0x00, 0x00, 0x1B, 0x80, 0x03, 0x00, 0x00, 0xA1, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x0C, 0x80,
            0x00, 0x00, 0x1B, 0x80, 0x02, 0x00, 0x00, 0xA0, 0x05, 0x00, 0x1B, 0x81, 0x04, 0x00, 0x00, 0x04, 0x08, 0x00, 0x03, 0x80, 0x00, 0x00, 0x1B, 0x80,
            0x03, 0x00, 0x00, 0xA0, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x09, 0x00, 0x03, 0x80, 0x00, 0x00, 0x1B, 0x80, 0x03, 0x00, 0x00, 0xA1,
            0x00, 0x00, 0xE4, 0xB0, 0x05, 0x00, 0x00, 0x03, 0x00, 0x00, 0x03, 0x80, 0x00, 0x00, 0xE4, 0x80, 0x02, 0x00, 0x00, 0xA0, 0x04, 0x00, 0x00, 0x04,
            0x0A, 0x00, 0x03, 0x80, 0x00, 0x00, 0xE4, 0x80, 0x03, 0x00, 0x55, 0xA0, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x03, 0x80,
            0x00, 0x00, 0xE4, 0x80, 0x03, 0x00, 0x55, 0xA1, 0x00, 0x00, 0xE4, 0xB0, 0x42, 0x00, 0x00, 0x03, 0x01, 0x00, 0x0F, 0x80, 0x01, 0x00, 0xE4, 0x80,
            0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x02, 0x00, 0x0F, 0x80, 0x02, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03,
            0x03, 0x00, 0x0F, 0x80, 0x03, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x04, 0x00, 0x0F, 0x80, 0x04, 0x00, 0xE4, 0x80,
            0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x07, 0x00, 0x0F, 0x80, 0x07, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03,
            0x06, 0x00, 0x0F, 0x80, 0x06, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x09, 0x00, 0x0F, 0x80, 0x09, 0x00, 0xE4, 0x80,
            0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x08, 0x00, 0x0F, 0x80, 0x08, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03,
            0x00, 0x00, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x0A, 0x00, 0x0F, 0x80, 0x0A, 0x00, 0xE4, 0x80,
            0x00, 0x08, 0xE4, 0xA0, 0x0B, 0x00, 0x00, 0x03, 0x00, 0x00, 0x01, 0x80, 0x01, 0x00, 0xFF, 0x80, 0x02, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03,
            0x01, 0x00, 0x01, 0x80, 0x00, 0x00, 0x00, 0x80, 0x03, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03, 0x00, 0x00, 0x01, 0x80, 0x01, 0x00, 0x00, 0x80,
            0x04, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03, 0x01, 0x00, 0x01, 0x80, 0x00, 0x00, 0x00, 0x80, 0x06, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03,
            0x00, 0x00, 0x01, 0x80, 0x01, 0x00, 0x00, 0x80, 0x07, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03, 0x01, 0x00, 0x01, 0x80, 0x00, 0x00, 0x00, 0x80,
            0x08, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03, 0x00, 0x00, 0x01, 0x80, 0x01, 0x00, 0x00, 0x80, 0x09, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03,
            0x01, 0x00, 0x01, 0x80, 0x00, 0x00, 0x00, 0x80, 0x0A, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03, 0x02, 0x00, 0x01, 0x80, 0x01, 0x00, 0x00, 0x80,
            0x00, 0x00, 0xFF, 0x80, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x03, 0x80, 0x05, 0x00, 0xE4, 0x80, 0x03, 0x00, 0x55, 0xA0, 0x00, 0x00, 0xE4, 0xB0,
            0x04, 0x00, 0x00, 0x04, 0x01, 0x00, 0x03, 0x80, 0x05, 0x00, 0xE4, 0x80, 0x03, 0x00, 0x55, 0xA1, 0x00, 0x00, 0xE4, 0xB0, 0x42, 0x00, 0x00, 0x03,
            0x01, 0x00, 0x0F, 0x80, 0x01, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x00, 0x00, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0x80,
            0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x03, 0x00, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0xB0, 0x00, 0x08, 0xE4, 0xA0, 0x0B, 0x00, 0x00, 0x03,
            0x01, 0x00, 0x01, 0x80, 0x02, 0x00, 0x00, 0x80, 0x00, 0x00, 0xFF, 0x80, 0x0B, 0x00, 0x00, 0x03, 0x00, 0x00, 0x01, 0x80, 0x01, 0x00, 0x00, 0x80,
            0x01, 0x00, 0xFF, 0x80, 0x05, 0x00, 0x00, 0x03, 0x00, 0x00, 0x0F, 0x80, 0x00, 0x00, 0x00, 0x80, 0x01, 0x00, 0xE4, 0xA0, 0x02, 0x00, 0x00, 0x03,
            0x01, 0x00, 0x01, 0x80, 0x03, 0x00, 0xFF, 0x81, 0x03, 0x00, 0xAA, 0xA0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0x80,
            0x01, 0x00, 0x00, 0x80, 0x03, 0x00, 0xE4, 0x80, 0x01, 0x00, 0x00, 0x02, 0x00, 0x08, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0x80, 0xFF, 0xFF, 0x00, 0x00,
            };

            // Declared after Bytecode: static fields initialize in order.
            private static readonly PixelShader Shader = LoadShader();

            public Outline(Color rim, double radius)
            {
                PixelShader = Shader;
                DdxUvDdyUvRegisterIndex = 0;
                PaddingLeft = PaddingTop = PaddingRight = PaddingBottom = radius + 1;
                SetValue(RimColorProperty, rim);
                SetValue(RadiusProperty, radius);
                // A value equal to the default raises no change, so push every register once.
                UpdateShaderValue(InputProperty);
                UpdateShaderValue(RimColorProperty);
                UpdateShaderValue(RadiusProperty);
            }

            public Color RimColor => (Color)GetValue(RimColorProperty);
            public double Radius => (double)GetValue(RadiusProperty);

            private static PixelShader LoadShader()
            {
                var shader = new PixelShader();
                shader.SetStreamSource(new MemoryStream(Bytecode));
                shader.Freeze();
                return shader;
            }
        }
#endif
    }
}
