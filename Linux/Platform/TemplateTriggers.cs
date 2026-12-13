// The triggers of a WPF template, run the way WPF runs them: every one that matches applies, and the last one written wins.
// wpf2ava.py writes the list from the Windows XAML; this only evaluates it.
using System.ComponentModel;

namespace KillerPDF.Controls;

internal sealed class TemplateTriggers
{
    /// <summary>A value that comes from the theme and follows it.</summary>
    internal sealed record Res(string Key);
    /// <summary>The template never set this property, so its own value comes back.</summary>
    internal static readonly object Unset = new();
    internal sealed record Set(Avalonia.Controls.Control On, AvaloniaProperty Property, object? Value);
    internal sealed record When(Func<bool> Match, params Set[] Sets);

    private readonly When[] _all;
    private readonly Set[] _rest;
    private readonly Dictionary<(Avalonia.Controls.Control, AvaloniaProperty), object?> _now = [];

    internal TemplateTriggers(Avalonia.Controls.Control root, INotifyPropertyChanged item, Set[] rest, params When[] all)
    {
        (_rest, _all) = (rest, all);
        PropertyChangedEventHandler changed = (_, _) => Apply();
        // The item outlives its tab, so it only holds the tab while the tab is on screen.
        root.AttachedToVisualTree += (_, _) => { item.PropertyChanged -= changed; item.PropertyChanged += changed; Apply(); };
        root.DetachedFromVisualTree += (_, _) => item.PropertyChanged -= changed;
        Apply();
    }

    internal void Apply()
    {
        var next = _rest.ToDictionary(s => (s.On, s.Property), s => s.Value);
        foreach (var when in _all) if (when.Match()) foreach (var set in when.Sets) next[(set.On, set.Property)] = set.Value;
        foreach (var (key, value) in next)
        {
            if (_now.TryGetValue(key, out var old) ? Equals(old, value) : Equals(value, Unset)) continue;
            _now[key] = value;
            var (on, property) = key;
            if (ReferenceEquals(value, Unset)) on.ClearValue(property);
            else if (value is Res res) on.SetResourceReference(property, res.Key);
            else on.SetValue(property, value);
        }
    }
}
