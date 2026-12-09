using System.Text;

namespace KillerPdf.Engine.Objects;

/// <summary>A PDF name, stored as its decoded bytes rather than assuming a text encoding.</summary>
public sealed class PdfName : PdfObject, IEquatable<PdfName>
{
    private readonly byte[] _bytes;

    /// <summary>Creates a name from its decoded byte representation.</summary>
    public PdfName(ReadOnlySpan<byte> bytes) => _bytes = bytes.ToArray();

    // Names nearly every page, resource and stream dictionary repeats. A parsed name that matches
    // one shares it instead of allocating its own copy; the list is fixed, so nothing accumulates.
    private static readonly PdfName[][] WellKnownByLength = BuildWellKnown(
        "Type", "Subtype", "Page", "Pages", "Parent", "Kids", "Count", "MediaBox", "CropBox", "Rotate",
        "Resources", "Contents", "Annots", "Font", "XObject", "ExtGState", "ProcSet", "ColorSpace",
        "Pattern", "Shading", "Properties", "PDF", "Text", "ImageB", "ImageC", "ImageI", "Length",
        "Filter", "DecodeParms", "FlateDecode", "DCTDecode", "Image", "Form", "BBox", "Matrix", "Width",
        "Height", "BitsPerComponent", "DeviceRGB", "DeviceGray", "DeviceCMYK", "BaseFont", "Encoding",
        "FirstChar", "LastChar", "Widths", "FontDescriptor", "ToUnicode", "WinAnsiEncoding", "Type1",
        "TrueType", "Type0", "Annot", "Rect", "Border", "Link", "Widget", "P", "F", "S", "N", "D", "R",
        "Group", "Transparency", "CS", "I", "K", "Name", "Dest", "A", "URI", "AP", "MK", "DA", "FT", "T",
        "V", "Ff", "StructParents", "Tabs", "BleedBox", "TrimBox", "ArtBox", "UserUnit", "Metadata", "XML",
        "GS0", "GS1", "F1", "F2", "F3", "Im0", "Im1", "Fm0", "CA", "ca", "BM", "Normal", "SMask", "Decode");

    private static PdfName[][] BuildWellKnown(params string[] names)
    {
        var byLength = new List<PdfName>[names.Max(name => name.Length) + 1];
        foreach (string name in names.Distinct(StringComparer.Ordinal))
            (byLength[name.Length] ??= []).Add(new PdfName(Encoding.ASCII.GetBytes(name)));
        return [.. byLength.Select(bucket => bucket?.ToArray() ?? [])];
    }

    /// <summary>A name with these decoded bytes, shared when it is one of the common names.</summary>
    internal static PdfName FromParsed(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < WellKnownByLength.Length)
            foreach (PdfName known in WellKnownByLength[bytes.Length])
                if (bytes.SequenceEqual(known._bytes)) return known;
        return new PdfName(bytes);
    }

    /// <summary>Gets the decoded name bytes.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>Decodes the name bytes using the PDF-compatible Latin-1 mapping.</summary>
    public string ValueAsLatin1() => Encoding.Latin1.GetString(_bytes);

    /// <inheritdoc/>
    public bool Equals(PdfName? other) =>
        other is not null && _bytes.AsSpan().SequenceEqual(other._bytes);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PdfName);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public override string ToString() => "/" + ValueAsLatin1();
}
