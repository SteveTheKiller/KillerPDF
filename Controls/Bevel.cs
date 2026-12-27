#nullable enable
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace KillerFamily.Theming
{
    /// <summary>
    /// The family bevel for wordmarks and headings: the text keeps its own color, its upper-left
    /// edges catch a slightly lighter shade and its lower-right edges a slightly darker one, so it
    /// reads as raised lettering instead of text with a dark outline. Set Bevel.Enabled on a
    /// TextBlock (HeadingAccent turns it on for headings). The edge is one device pixel at any
    /// size: thin hand-drawn strokes turn pale when the lit edge is any wider.
    /// </summary>
    public static class Bevel
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(Bevel), new PropertyMetadata(false, OnEnabledChanged));

        public static bool GetEnabled(DependencyObject element) => element.GetValue(EnabledProperty) is true;
        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

        /// <summary>How much the lit edge moves toward white and the shaded edge toward black.</summary>
        internal const double Light = 0.12, Shade = 0.22;

        private static void OnEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            if (element is not FrameworkElement target) return;
            target.Loaded -= Refresh;
            target.SizeChanged -= Refresh;
            if (args.NewValue is not true)
            {
                target.ClearValue(UIElement.EffectProperty);
#if !(NET48 || WINDOWS)
                if (target is TextBlock lettering) Rims.Put(lettering, false);   // Linux draws the bevel as rims, not an effect
#endif
                return;
            }
            target.Loaded += Refresh;
            target.SizeChanged += Refresh;
            Track(target);
            Apply(target);
        }

        private static void Refresh(object? sender, RoutedEventArgs args)
        {
            if (sender is not FrameworkElement target) return;
            if (target is TextBlock name) Marker.FindWordmark(name);
            Apply(target);
            // A window the element sits in tells it when it moves to a monitor with another scale.
            if (Window.GetWindow(target) is { } window && window.GetValue(WindowHookedProperty) is not true)
            {
                window.SetValue(WindowHookedProperty, true);
                window.DpiChanged += (_, _) => RefreshAll();
            }
        }

        // Every enabled element, weakly, so a High Contrast switch or a monitor change can redo the
        // one-pixel depth that was worked out for the old setting.
        private static readonly System.Collections.Generic.List<WeakReference<FrameworkElement>> Tracked = new();
        private static bool _hooked;
        private static readonly DependencyProperty WindowHookedProperty = DependencyProperty.RegisterAttached(
            "WindowHooked", typeof(bool), typeof(Bevel), new PropertyMetadata(false));

        private static void Track(FrameworkElement target)
        {
            if (!_hooked)
            {
                _hooked = true;
                SystemParameters.StaticPropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(SystemParameters.HighContrast)) RefreshAll();
                };
            }
            Tracked.RemoveAll(w => !w.TryGetTarget(out var t) || ReferenceEquals(t, target));
            Tracked.Add(new WeakReference<FrameworkElement>(target));
        }

        /// <summary>Redoes the bevel on every enabled element: after a High Contrast or DPI change.</summary>
        internal static void RefreshAll()
        {
            foreach (var weak in Tracked.ToArray())
                if (weak.TryGetTarget(out var target) && GetEnabled(target)) Apply(target);
        }

        private static void Apply(FrameworkElement target)
        {
#if !(NET48 || WINDOWS)
            if (target is TextBlock lettering) Rims.Put(lettering, GetEnabled(lettering) && !SystemParameters.HighContrast && !Marker.ThemeHasInk());
#else
            double size = target is TextBlock text ? text.FontSize : 14;
            target.Effect = SystemParameters.HighContrast || Marker.ThemeHasInk() ? null : For(target, size);   // ink themes keep letters flat
#endif
        }

#if !(NET48 || WINDOWS)
        /// <summary>Avalonia takes no pixel shaders as effects; Rims draws the bevel instead.</summary>
        internal static IEffect? For(Visual visual, double fontSize) => null;

        /// <summary>
        /// The edges the Windows shader finds, drawn from the letters' own outlines on a layer over the text: inside each
        /// letter, where the letter moved one device pixel down and right no longer covers, it catches the light; where
        /// moved up and left no longer covers, the shade.
        /// </summary>
        private sealed class Rims : Avalonia.Controls.Control
        {
            private readonly TextBlock _text;

            // The edges as last built, and what they were built from: TextBlock makes a new TextLayout whenever its
            // text, size or width change, so a layout pass anywhere else in the window costs nothing here.
            private (object? Layout, double Scale, object? Ink, Avalonia.Point Corner) _built;
            private List<(Avalonia.Media.Geometry Edge, Avalonia.Media.IBrush Color)> _edges = [];

            private Rims(TextBlock text)
            {
                _text = text;
                IsHitTestVisible = false;
                text.LayoutUpdated += (_, _) => { if (!_on) return; Stay(); if (!Equals(_built, Key())) InvalidateVisual(); };
            }

            private (object? Layout, double Scale, object? Ink, Avalonia.Point Corner) Key()
            {
                double scale = TopLevel.GetTopLevel(_text)?.RenderScaling ?? 1;
                return (_text.TextLayout, scale, (_text.Foreground as Avalonia.Media.ISolidColorBrush)?.Color, Corner(scale));
            }

            // Where TextBlock starts its text: behind the padding in whole pixels, and higher when there isn't room for all of it.
            private Avalonia.Point Corner(double scale)
            {
                var padding = Avalonia.Layout.LayoutHelper.RoundLayoutThickness(_text.Padding, scale);
                double over = Math.Max(0, _text.TextLayout.Height - _text.Bounds.Height);
                return new(padding.Left, padding.Top - _text.VerticalAlignment switch
                {
                    Avalonia.Layout.VerticalAlignment.Center => over / 2,
                    Avalonia.Layout.VerticalAlignment.Bottom => over,
                    _ => 0,
                });
            }

            // The layer is a child of the text itself, so it hides, fades and is covered with it. The window's adorner
            // layer lies over everything: there the edges showed through cards and stayed after their card had closed.
            private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, Rims> Layers = new();
            private bool _on;

            internal static void Put(TextBlock text, bool on)
            {
                if (!Layers.TryGetValue(text, out var layer))
                {
                    if (!on) return;
                    Layers.Add(text, layer = new Rims(text));
                }
                layer._on = on;
                if (on) { layer.Stay(); return; }
                ChildrenOf(text).Remove(layer);
                (layer._edges, layer._built) = ([], default);
            }

            // Text made of runs drops its children whenever it is arranged, so the layer goes back after each layout.
            private void Stay()
            {
                if (Avalonia.VisualTree.VisualExtensions.GetVisualParent(this) == null) ChildrenOf(_text).Add(this);
            }

            // The text's own list of children, which Avalonia 12.2 hands out typed as an enumeration.
            private static Avalonia.Collections.IAvaloniaList<Avalonia.Visual> ChildrenOf(Avalonia.Visual text) =>
                (Avalonia.Collections.IAvaloniaList<Avalonia.Visual>)Avalonia.VisualTree.VisualExtensions.GetVisualChildren(text);

            public override void Render(Avalonia.Media.DrawingContext context)
            {
                var key = Key();
                if (!Equals(_built, key)) (_edges, _built) = (Build(key.Scale), key);
                foreach (var (edge, color) in _edges) context.DrawGeometry(color, null, edge);
            }

            private List<(Avalonia.Media.Geometry, Avalonia.Media.IBrush)> Build(double scale)
            {
                var edges = new List<(Avalonia.Media.Geometry, Avalonia.Media.IBrush)>();
                double pixel = 1 / scale;
                var down = Avalonia.Matrix.CreateTranslation(pixel, pixel);
                var up = Avalonia.Matrix.CreateTranslation(-pixel, -pixel);
                var corner = Corner(scale);
                double top = corner.Y;
                foreach (var line in _text.TextLayout.TextLines)
                {
                    double x = corner.X + line.Start;
                    foreach (var run in line.TextRuns)
                    {
                        if (run is Avalonia.Media.TextFormatting.ShapedTextRun shaped
                            && shaped.Properties.ForegroundBrush is Avalonia.Media.ISolidColorBrush { Color: var color } && color.A > 0)
                        {
                            // The run's outline carries its own baseline; runs of other sizes share the line's.
                            var place = Avalonia.Matrix.CreateTranslation(x, top + line.Baseline - shaped.GlyphRun.BaselineOrigin.Y);
                            var letters = shaped.GlyphRun.BuildGeometry();
                            edges.Add(Rim(letters, place, place * down, Lit(color)));
                            edges.Add(Rim(letters, place, place * up, Shaded(color)));
                        }
                        if (run is Avalonia.Media.TextFormatting.DrawableTextRun drawn) x += drawn.Size.Width;
                    }
                    top += line.Height;
                }
                return edges;
            }

            // The part of the letters, placed, that the same letters placed one step over don't cover.
            private static (Avalonia.Media.Geometry, Avalonia.Media.IBrush) Rim(Avalonia.Media.Geometry letters,
                Avalonia.Matrix place, Avalonia.Matrix moved, Avalonia.Media.Color color)
            {
                var here = letters.Clone();
                here.Transform = new Avalonia.Media.MatrixTransform(place);
                var there = letters.Clone();
                there.Transform = new Avalonia.Media.MatrixTransform(moved);
                return (new Avalonia.Media.CombinedGeometry(Avalonia.Media.GeometryCombineMode.Exclude, here, there),
                    new Avalonia.Media.Immutable.ImmutableSolidColorBrush(color));
            }

            private static Avalonia.Media.Color Lit(Avalonia.Media.Color c) => Avalonia.Media.Color.FromArgb(c.A,
                (byte)(c.R + (255 - c.R) * Light), (byte)(c.G + (255 - c.G) * Light), (byte)(c.B + (255 - c.B) * Light));

            private static Avalonia.Media.Color Shaded(Avalonia.Media.Color c) => Avalonia.Media.Color.FromArgb(c.A,
                (byte)(c.R * (1 - Shade)), (byte)(c.G * (1 - Shade)), (byte)(c.B * (1 - Shade)));
        }
#else
        /// <summary>A frozen bevel one device pixel deep on the visual's monitor.</summary>
        internal static Effect For(Visual visual, double fontSize)
        {
            double scale = VisualTreeHelper.GetDpi(visual).DpiScaleX;
            var effect = new BevelEffect(scale, Light, Shade);
            if (effect.CanFreeze) effect.Freeze();
            return effect;
        }

        // Compiled from this HLSL with fxc /T ps_2_0 /E main /Fo Bevel.ps Bevel.fx (Windows SDK):
        //
        //   sampler2D input : register(s0);
        //   float4 ddxDdy : register(c0);
        //   float depth : register(c1);
        //   float light : register(c2);
        //   float shade : register(c3);
        //
        //   float4 main(float2 uv : TEXCOORD) : COLOR
        //   {
        //       float4 c = tex2D(input, uv);
        //       float2 d = (ddxDdy.xy + ddxDdy.zw) * depth;
        //       float lit = saturate(c.a - tex2D(input, uv - d).a);
        //       float dark = saturate(c.a - tex2D(input, uv + d).a);
        //       float3 rgb = c.rgb + (c.aaa - c.rgb) * light * lit;
        //       rgb = rgb * (1 - shade * dark);
        //       return float4(rgb, c.a);
        //   }
        internal sealed class BevelEffect : ShaderEffect
        {
            public static readonly DependencyProperty InputProperty =
                RegisterPixelShaderSamplerProperty("Input", typeof(BevelEffect), 0);
            public static readonly DependencyProperty DepthProperty = DependencyProperty.Register(
                "Depth", typeof(double), typeof(BevelEffect), new UIPropertyMetadata(1.0, PixelShaderConstantCallback(1)));
            public static readonly DependencyProperty LightProperty = DependencyProperty.Register(
                "Light", typeof(double), typeof(BevelEffect), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(2)));
            public static readonly DependencyProperty ShadeProperty = DependencyProperty.Register(
                "Shade", typeof(double), typeof(BevelEffect), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(3)));

            private static readonly byte[] Bytecode =
            {
            0x00, 0x02, 0xFF, 0xFF, 0xFE, 0xFF, 0x42, 0x00, 0x43, 0x54, 0x41, 0x42, 0x1C, 0x00, 0x00, 0x00, 0xDB, 0x00, 0x00, 0x00, 0x00, 0x02, 0xFF, 0xFF,
            0x05, 0x00, 0x00, 0x00, 0x1C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0xD4, 0x00, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x02, 0x00, 0x88, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x98, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00, 0x06, 0x00,
            0xA0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xB0, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x02, 0x00, 0xB8, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0xC8, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x01, 0x00, 0x0A, 0x00, 0xA0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xCE, 0x00, 0x00, 0x00, 0x02, 0x00, 0x03, 0x00, 0x01, 0x00, 0x0E, 0x00, 0xA0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x64, 0x64, 0x78, 0x44,
            0x64, 0x79, 0x00, 0xAB, 0x01, 0x00, 0x03, 0x00, 0x01, 0x00, 0x04, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x64, 0x65, 0x70, 0x74,
            0x68, 0x00, 0xAB, 0xAB, 0x00, 0x00, 0x03, 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x69, 0x6E, 0x70, 0x75,
            0x74, 0x00, 0xAB, 0xAB, 0x04, 0x00, 0x0C, 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x6C, 0x69, 0x67, 0x68,
            0x74, 0x00, 0x73, 0x68, 0x61, 0x64, 0x65, 0x00, 0x70, 0x73, 0x5F, 0x32, 0x5F, 0x30, 0x00, 0x4D, 0x69, 0x63, 0x72, 0x6F, 0x73, 0x6F, 0x66, 0x74,
            0x20, 0x28, 0x52, 0x29, 0x20, 0x48, 0x4C, 0x53, 0x4C, 0x20, 0x53, 0x68, 0x61, 0x64, 0x65, 0x72, 0x20, 0x43, 0x6F, 0x6D, 0x70, 0x69, 0x6C, 0x65,
            0x72, 0x20, 0x31, 0x30, 0x2E, 0x31, 0x00, 0xAB, 0x51, 0x00, 0x00, 0x05, 0x04, 0x00, 0x0F, 0xA0, 0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x80, 0x00, 0x00, 0x03, 0xB0, 0x1F, 0x00, 0x00, 0x02,
            0x00, 0x00, 0x00, 0x90, 0x00, 0x08, 0x0F, 0xA0, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x01, 0x80, 0x00, 0x00, 0xAA, 0xA0, 0x00, 0x00, 0x00, 0xA0,
            0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x02, 0x80, 0x00, 0x00, 0xFF, 0xA0, 0x00, 0x00, 0x55, 0xA0, 0x04, 0x00, 0x00, 0x04, 0x01, 0x00, 0x03, 0x80,
            0x00, 0x00, 0xE4, 0x80, 0x01, 0x00, 0x00, 0xA1, 0x00, 0x00, 0xE4, 0xB0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x03, 0x80, 0x00, 0x00, 0xE4, 0x80,
            0x01, 0x00, 0x00, 0xA0, 0x00, 0x00, 0xE4, 0xB0, 0x42, 0x00, 0x00, 0x03, 0x00, 0x00, 0x0F, 0x80, 0x00, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0,
            0x42, 0x00, 0x00, 0x03, 0x01, 0x00, 0x0F, 0x80, 0x01, 0x00, 0xE4, 0x80, 0x00, 0x08, 0xE4, 0xA0, 0x42, 0x00, 0x00, 0x03, 0x02, 0x00, 0x0F, 0x80,
            0x00, 0x00, 0xE4, 0xB0, 0x00, 0x08, 0xE4, 0xA0, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x11, 0x80, 0x01, 0x00, 0xFF, 0x81, 0x02, 0x00, 0xFF, 0x80,
            0x02, 0x00, 0x00, 0x03, 0x01, 0x00, 0x07, 0x80, 0x02, 0x00, 0xE4, 0x81, 0x02, 0x00, 0xFF, 0x80, 0x05, 0x00, 0x00, 0x03, 0x01, 0x00, 0x07, 0x80,
            0x01, 0x00, 0xE4, 0x80, 0x02, 0x00, 0x00, 0xA0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x07, 0x80, 0x01, 0x00, 0xE4, 0x80, 0x00, 0x00, 0x00, 0x80,
            0x02, 0x00, 0xE4, 0x80, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x18, 0x80, 0x00, 0x00, 0xFF, 0x81, 0x02, 0x00, 0xFF, 0x80, 0x01, 0x00, 0x00, 0x02,
            0x01, 0x00, 0x01, 0x80, 0x03, 0x00, 0x00, 0xA0, 0x04, 0x00, 0x00, 0x04, 0x00, 0x00, 0x08, 0x80, 0x01, 0x00, 0x00, 0x80, 0x00, 0x00, 0xFF, 0x81,
            0x04, 0x00, 0x00, 0xA0, 0x05, 0x00, 0x00, 0x03, 0x02, 0x00, 0x07, 0x80, 0x00, 0x00, 0xFF, 0x80, 0x00, 0x00, 0xE4, 0x80, 0x01, 0x00, 0x00, 0x02,
            0x00, 0x08, 0x0F, 0x80, 0x02, 0x00, 0xE4, 0x80, 0xFF, 0xFF, 0x00, 0x00,
            };

            // Declared after Bytecode: static fields initialize in order.
            private static readonly PixelShader Shader = LoadShader();

            public BevelEffect(double depth, double light, double shade)
            {
                PixelShader = Shader;
                DdxUvDdyUvRegisterIndex = 0;
                SetValue(DepthProperty, depth);
                SetValue(LightProperty, light);
                SetValue(ShadeProperty, shade);
                // A value equal to the default raises no change, so push every register once.
                UpdateShaderValue(InputProperty);
                UpdateShaderValue(DepthProperty);
                UpdateShaderValue(LightProperty);
                UpdateShaderValue(ShadeProperty);
            }

            public double Depth => (double)GetValue(DepthProperty);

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
