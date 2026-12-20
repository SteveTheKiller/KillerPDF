using KillerPdf.Engine.Authoring;

namespace KillerPdf.Engine.Documents;

/// <summary>Identifies the effective AcroForm field type of a widget.</summary>
public enum PdfFormFieldKind
{
    /// <summary>The field type is absent or not recognized.</summary>
    Unknown,
    /// <summary>A text field.</summary>
    Text,
    /// <summary>A button field, including checkboxes, radio buttons, and push buttons.</summary>
    Button,
    /// <summary>A choice field, including combo boxes and list boxes.</summary>
    Choice,
    /// <summary>A signature field.</summary>
    Signature
}

/// <summary>Describes one export and display pair in a choice field.</summary>
public sealed record PdfFormChoiceInfo
{
    /// <summary>Gets the value written into the field.</summary>
    public required string ExportValue { get; init; }
    /// <summary>Gets the value shown to the user.</summary>
    public required string DisplayValue { get; init; }
}

/// <summary>Describes one page widget with its effective inherited field state.</summary>
public sealed record PdfFormWidgetInfo
{
    /// <summary>Gets the zero-based page containing the widget.</summary>
    public required int PageIndex { get; init; }
    /// <summary>Gets the widget's index in the page annotation array.</summary>
    public required int AnnotationIndex { get; init; }
    /// <summary>Gets the indirect-object number, or zero for a direct widget.</summary>
    public required int ObjectNumber { get; init; }
    /// <summary>Gets the indirect-object generation, or zero for a direct widget.</summary>
    public required int Generation { get; init; }
    /// <summary>Gets the fully qualified field name.</summary>
    public required string FieldName { get; init; }
    /// <summary>Gets the effective user-facing field description.</summary>
    public string Tooltip { get; init; } = string.Empty;
    /// <summary>Gets the words drawn on a push button, from the widget's /MK, or an empty string.</summary>
    public string Caption { get; init; } = string.Empty;
    /// <summary>Gets the effective export mapping name.</summary>
    public string MappingName { get; init; } = string.Empty;
    /// <summary>Gets the effective field type.</summary>
    public required PdfFormFieldKind FieldKind { get; init; }
    /// <summary>Gets the effective field flags.</summary>
    public required long Flags { get; init; }
    /// <summary>Gets the widget annotation flags controlling screen and print visibility.</summary>
    public long AnnotationFlags { get; init; }
    /// <summary>Gets the effective current value.</summary>
    public required string Value { get; init; }
    /// <summary>Gets every effective current value for a multi-select choice field.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];
    /// <summary>Gets the effective value restored when the field is reset.</summary>
    public string DefaultValue { get; init; } = string.Empty;
    /// <summary>Gets every effective reset value for a multi-select choice field.</summary>
    public IReadOnlyList<string> DefaultValues { get; init; } = [];
    /// <summary>Gets the effective default appearance string.</summary>
    public required string DefaultAppearance { get; init; }
    /// <summary>Gets the PostScript name, without a subset tag, of the embedded font the widget's normal
    /// appearance draws with, or an empty string when it uses only standard fonts or has none.</summary>
    public string AppearanceFontName { get; init; } = string.Empty;
    /// <summary>Gets whether the field's /DS default style underlines its value (CSS text-decoration).</summary>
    public bool Underline { get; init; }
    /// <summary>Gets whether the field's /DS default style strikes its value through (CSS text-decoration).</summary>
    public bool StrikeThrough { get; init; }
    /// <summary>Gets whether the widget's /MK says it has no background (an empty /BG array).</summary>
    public bool MarkedTransparent { get; init; }
    /// <summary>Gets the effective horizontal text or choice alignment.</summary>
    public PdfTextFieldAlignment Alignment { get; init; }
    /// <summary>Gets the widget background color, or null when none is defined.</summary>
    public PdfRgbColor? BackgroundColor { get; init; }
    /// <summary>Gets the widget border color, or null when none is defined.</summary>
    public PdfRgbColor? BorderColor { get; init; }
    /// <summary>Gets the widget border width in points, from /BS /W or a legacy /Border array; 1 by default.</summary>
    public double BorderWidth { get; init; } = 1;
    /// <summary>Gets the widget border style from /BS /S; solid by default.</summary>
    public Authoring.PdfFormFieldBorderStyle BorderStyle { get; init; }
    /// <summary>Gets the effective maximum text length, or zero when unspecified.</summary>
    public required int MaximumLength { get; init; }
    /// <summary>Gets the widget's button on-state name, including the leading slash.</summary>
    public required string OnValue { get; init; }
    /// <summary>Gets whether the widget defines an activation action.</summary>
    public required bool HasAction { get; init; }
    /// <summary>Gets whether the widget defines an appearance state.</summary>
    public required bool HasAppearanceState { get; init; }
    /// <summary>Gets the effective choice options.</summary>
    public required IReadOnlyList<PdfFormChoiceInfo> Options { get; init; }
    /// <summary>Gets the normalized widget rectangle's left coordinate.</summary>
    public required double Left { get; init; }
    /// <summary>Gets the normalized widget rectangle's bottom coordinate.</summary>
    public required double Bottom { get; init; }
    /// <summary>Gets the normalized widget rectangle's right coordinate.</summary>
    public required double Right { get; init; }
    /// <summary>Gets the normalized widget rectangle's top coordinate.</summary>
    public required double Top { get; init; }
    /// <summary>Gets the effective rendered page-box left coordinate.</summary>
    public required double PageBoxLeft { get; init; }
    /// <summary>Gets the effective rendered page-box bottom coordinate.</summary>
    public required double PageBoxBottom { get; init; }
    /// <summary>Gets the effective rendered page-box width.</summary>
    public required double PageBoxWidth { get; init; }
    /// <summary>Gets the effective rendered page-box height.</summary>
    public required double PageBoxHeight { get; init; }
    /// <summary>Gets the normalized clockwise page rotation.</summary>
    public required int PageRotation { get; init; }
}
