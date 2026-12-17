// What Controls/GlyphInk.cs and Controls/FooterLink.cs ask of WPF.
global using TextBlockAutomationPeer = KillerFamily.Compat.ElementPeer;
global using IInvokeProvider = Avalonia.Automation.Provider.IInvokeProvider;
using System.Windows;
using System.Windows.Automation.Peers;
using Avalonia.Layout;

namespace KillerFamily.Compat
{
    /// <summary>WPF's element peer as one of Avalonia's own, so a class with a peer of its own needs no other base class.</summary>
    public class ElementPeer(Avalonia.Controls.Control owner) : Avalonia.Automation.Peers.ControlAutomationPeer(owner)
    {
        /// <summary>Avalonia finds a pattern by the interfaces a peer implements; this one is only asked by the peers themselves.</summary>
        public virtual object? GetPattern(PatternInterface pattern) => null;
    }

    /// <summary>Keeps a glyph's margin on its ink while its text or font changes.</summary>
    internal static class InkWatch
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, EventHandler<AvaloniaPropertyChangedEventArgs>> Watched = new();
        internal static void Stop(TextBlock text)
        {
            if (Watched.TryGetValue(text, out var on)) { text.PropertyChanged -= on; Watched.Remove(text); }
            text.ClearValue(Layoutable.MarginProperty);
        }
        internal static void Start(TextBlock text, Func<string, FontFamily, double, FontStyle, FontWeight, FontStretch, Thickness> offset)
        {
            Stop(text);
            void Fit() => text.Margin = offset(text.Text ?? "", text.FontFamily, text.FontSize, text.FontStyle, text.FontWeight, text.FontStretch);
            void On(object? s, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == TextBlock.TextProperty || e.Property == TextBlock.FontFamilyProperty || e.Property == TextBlock.FontSizeProperty
                    || e.Property == TextBlock.FontStyleProperty || e.Property == TextBlock.FontWeightProperty || e.Property == TextBlock.FontStretchProperty) Fit();
            }
            text.PropertyChanged += On;
            Watched.Add(text, On);
            Fit();
        }
    }
}
namespace System.Windows.Automation
{
    public sealed class ElementNotEnabledException() : InvalidOperationException("The element is not enabled.");
    public sealed class ElementNotAvailableException() : InvalidOperationException("The element is not available.");
}
