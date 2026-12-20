using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

internal static partial class PdfEngineIntegration
{
    /// <summary>The values a reset gives the named fields: each one's default, or nothing where it has none.</summary>
    internal static FormEdits FormDefaults(PdfDocument document, IReadOnlyCollection<string> names)
    {
        var text = new Dictionary<string, string>(StringComparer.Ordinal);
        var choice = new Dictionary<string, string>(StringComparer.Ordinal);
        var several = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var checks = new Dictionary<string, bool>(StringComparer.Ordinal);
        var radios = new Dictionary<string, string>(StringComparer.Ordinal);
        var wanted = names.ToHashSet(StringComparer.Ordinal);
        foreach (PdfFormWidgetInfo widget in FormBindings(document).Pages.SelectMany(page => page))
        {
            string name = widget.FieldName;
            if (!wanted.Contains(name)) continue;
            string state = widget.DefaultValue.TrimStart('/');
            bool isOn = state.Length > 0 && state != "Off";
            switch (widget.FieldKind)
            {
                case PdfFormFieldKind.Text:
                    text[name] = widget.DefaultValue;
                    break;
                case PdfFormFieldKind.Choice when (widget.Flags & (1 << 21)) != 0:
                    several[name] = widget.DefaultValues.Count > 0 ? widget.DefaultValues
                        : widget.DefaultValue.Length > 0 ? [widget.DefaultValue] : [];
                    break;
                case PdfFormFieldKind.Choice:
                    choice[name] = widget.DefaultValue;
                    break;
                case PdfFormFieldKind.Button when (widget.Flags & (1 << 16)) != 0:
                    break;
                case PdfFormFieldKind.Button when (widget.Flags & (1 << 15)) != 0:
                    radios[name] = isOn ? "/" + state : RadioOff;
                    break;
                case PdfFormFieldKind.Button:
                    checks[name] = isOn;
                    break;
            }
        }
        return new FormEdits(text, choice, several, checks, radios, new Dictionary<string, double>());
    }

    // What a group of radio buttons holds when none of them is on.
    private const string RadioOff = "/Off";
}
