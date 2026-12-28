using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace KillerPdf.Engine;

/// <summary>Builds the tree of XML that came out of a file. The depth is limited, because the time a tree takes grows with the
/// square of its depth and walking a very deep one overflows the stack. The apps compile this file too.</summary>
internal static class BoundedXml
{
    /// <summary>Far deeper than any form, book or document nests, and shallow enough to walk.</summary>
    internal const int MaximumDepth = 256;

    /// <exception cref="XmlException">The XML is malformed or nests deeper than <paramref name="maximumDepth"/>.</exception>
    internal static XDocument Load(XmlReader reader, LoadOptions options = LoadOptions.None, int maximumDepth = MaximumDepth)
    {
        using var limited = new DepthLimitedReader(reader, maximumDepth);
        return XDocument.Load(limited, options);
    }

    /// <summary>Reads a stream that has no reader of its own. Document types are refused.</summary>
    internal static XDocument Load(Stream stream, LoadOptions options = LoadOptions.None)
    {
        using var reader = XmlReader.Create(stream, Settings(options));
        return Load(reader, options);
    }

    internal static XDocument Parse(string text, LoadOptions options = LoadOptions.None)
    {
        using var reader = XmlReader.Create(new StringReader(text), Settings(options));
        return Load(reader, options);
    }

    // Whitespace between elements goes unless it is asked for, as XDocument does with a stream of its own.
    private static XmlReaderSettings Settings(LoadOptions options) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
        IgnoreWhitespace = (options & LoadOptions.PreserveWhitespace) == 0
    };

    /// <summary>Hands everything on and stops at the first node that is too deep.</summary>
    private sealed class DepthLimitedReader(XmlReader inner, int maximumDepth) : XmlReader
    {
        public override bool Read()
        {
            if (!inner.Read()) return false;
            if (inner.Depth > maximumDepth) throw new XmlException($"The XML nests deeper than {maximumDepth} levels.");
            return true;
        }

        public override int AttributeCount => inner.AttributeCount;
        public override string BaseURI => inner.BaseURI;
        public override int Depth => inner.Depth;
        public override bool EOF => inner.EOF;
        public override bool IsEmptyElement => inner.IsEmptyElement;
        public override string LocalName => inner.LocalName;
        public override string NamespaceURI => inner.NamespaceURI;
        public override XmlNameTable NameTable => inner.NameTable;
        public override XmlNodeType NodeType => inner.NodeType;
        public override string Prefix => inner.Prefix;
        public override ReadState ReadState => inner.ReadState;
        public override string Value => inner.Value;
        public override string GetAttribute(int i) => inner.GetAttribute(i);
        public override string? GetAttribute(string name) => inner.GetAttribute(name);
        public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);
        public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);
        public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);
        public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);
        public override bool MoveToElement() => inner.MoveToElement();
        public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
        public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();
        public override bool ReadAttributeValue() => inner.ReadAttributeValue();
        public override void ResolveEntity() => inner.ResolveEntity();
    }
}
