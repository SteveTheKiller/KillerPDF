// A text field's content host with the compact theme's tighter inset (Controls/InputContentHost.cs on Windows).
using Avalonia.Controls.Presenters;

namespace KillerFamily.Controls;

public sealed class InputContentHost : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);
    public static readonly AvaloniaProperty CompactPaddingProperty = AvaloniaProperty.Register("CompactPadding", typeof(Thickness), typeof(InputContentHost),
        new PropertyMetadata(null, (host, _) => ((InputContentHost)host).Inset()));
    private TextPresenter? _text;
    private TemplatedControl? _field;

    internal void Hold(TextPresenter text, TemplatedControl field)
    {
        // A field templated again hands its host over again: the watch on the field it had is taken off first, so they never pile up.
        if (_field != null) _field.PropertyChanged -= PaddingChanged;
        (_text, _field) = (text, field);
        field.PropertyChanged += PaddingChanged;
        Inset();
    }

    private void PaddingChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TemplatedControl.PaddingProperty) Inset();
    }

    /// <summary>The compact inset, plus any room the field keeps on one side beyond the other.</summary>
    private void Inset()
    {
        if (_text == null || _field == null) return;
        var own = _field.Padding;
        _text.Margin = GetValue(CompactPaddingProperty) is Thickness inset
            ? new Thickness(inset.Left + Math.Max(0, own.Left - own.Right), inset.Top, inset.Right + Math.Max(0, own.Right - own.Left), inset.Bottom) : own;
    }
}
