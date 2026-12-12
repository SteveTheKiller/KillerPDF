using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using KillerPdf.Engine.CrossReference;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Syntax;
using KillerPdf.Engine.Signing;

namespace KillerPdf.Engine.Writing;

/// <summary>Produces a deterministic full rewrite of the current merged document revision.</summary>
public static class PdfDocumentWriter
{
    private const int MaximumObjectsPerObjectStream = 100;
    private static readonly PdfName TypeName = new("Type"u8);
    private static readonly PdfName XRefName = new("XRef"u8);
    private static readonly PdfName ObjStmName = new("ObjStm"u8);
    private static readonly PdfName SizeName = new("Size"u8);
    private static readonly PdfName RootName = new("Root"u8);
    private static readonly PdfName InfoName = new("Info"u8);
    private static readonly PdfName IdName = new("ID"u8);
    private static readonly PdfName VersionName = new("Version"u8);
    private static readonly PdfName EncryptName = new("Encrypt"u8);
    private static readonly PdfName MetadataName = new("Metadata"u8);
    private static readonly PdfName WName = new("W"u8);
    private static readonly PdfName LengthName = new("Length"u8);
    private static readonly PdfName NName = new("N"u8);
    private static readonly PdfName FirstName = new("First"u8);
    private static readonly PdfName FilterName = new("Filter"u8);
    private static readonly PdfName FlateDecodeName = new("FlateDecode"u8);
    private static readonly PdfName LinearizedName = new("Linearized"u8);
    private static readonly PdfName LinearizedLengthName = new("L"u8);
    private static readonly PdfName LinearizedHintsName = new("H"u8);
    private static readonly PdfName LinearizedFirstPageName = new("O"u8);
    private static readonly PdfName LinearizedEndName = new("E"u8);
    private static readonly PdfName LinearizedPageCountName = new("N"u8);
    private static readonly PdfName LinearizedXrefName = new("T"u8);
    private static readonly PdfName PrevName = new("Prev"u8);
    private static readonly PdfName XRefStmName = new("XRefStm"u8);
    private static readonly PdfName IndexName = new("Index"u8);
    private static readonly PdfName DecodeParmsName = new("DecodeParms"u8);
    private static readonly PdfName DlName = new("DL"u8);
    private static readonly PdfName ExternalFileName = new("F"u8);
    private static readonly PdfName DocChecksumName = new("DocChecksum"u8);
    private static readonly HashSet<PdfName> StructuralTrailerNames =
    [
        SizeName, PrevName, XRefStmName, RootName, InfoName, IdName, EncryptName,
        TypeName, WName, IndexName, LengthName, FilterName, DecodeParmsName, DlName,
        DocChecksumName
    ];

    /// <summary>Performs a deterministic full rewrite using the selected preservation policies.</summary>
    public static byte[] Write(
        PdfDocument document, PdfDocumentWriteOptions? options = null) =>
        WriteWithReport(document, options).Bytes;

    internal static IReadOnlyList<PdfReferenceRepair> FindReferenceRepairs(PdfDocument document)
    {
        document.PreparePageStructureForWriting();
        return Array.AsReadOnly(new RewriteContext(document, dropUnreadable: true).Repairs.ToArray());
    }

    /// <summary>Rewrites a document and returns its reference normalization records.</summary>
    public static PdfDocumentWriteResult WriteWithReport(
        PdfDocument document, PdfDocumentWriteOptions? options = null) =>
        WriteWithReport(document, options, dropUnreadable: false);

    // The optimizer normalizes a document as the viewer read it before planning, so there an entry that
    // cannot be read is a repair. Anywhere else the write may be reading a reopened revision in a stricter
    // mode than the source, where content the viewer showed can look unreadable, so it stays a refusal.
    internal static PdfDocumentWriteResult WriteWithReport(
        PdfDocument document, PdfDocumentWriteOptions? options, bool dropUnreadable)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.PreparePageStructureForWriting();
        options ??= new PdfDocumentWriteOptions();
        if (!Enum.IsDefined(options.MetadataPolicy))
            throw new ArgumentOutOfRangeException(nameof(options),
                "The metadata policy is not defined.");
        if (!Enum.IsDefined(options.CrossReferenceFormat))
            throw new ArgumentOutOfRangeException(nameof(options),
                "The cross-reference format is not defined.");
        PdfVersion outputVersion = options.TargetVersion ?? document.Header.Version;
        if (!PdfVersion.IsDefined(outputVersion.Major, outputVersion.Minor))
            throw new ArgumentOutOfRangeException(nameof(options),
                "The target PDF version is not defined.");
        if (outputVersion.CompareTo(document.Header.Version) < 0)
            throw new NotSupportedException("A full rewrite cannot downgrade the source PDF version without feature analysis.");
        if (document.IsEncrypted && !document.IsDecrypted)
            throw new InvalidOperationException(
                "An encrypted PDF must be opened with a password before it can be rewritten.");
        if (document.PasswordAuthenticationRole == PdfPasswordAuthenticationRole.User
            && !options.ForRestrictedViewing
            && (document.DeclaredPermissions is not PdfDocumentPermissions permissions
                || !permissions.AllowDocumentModification))
            throw new InvalidOperationException(
                "The PDF user password does not permit a full document rewrite.");
        if (!document.CrossReferences.TryGetTrailerValue(RootName, out PdfObject root))
            throw new InvalidOperationException("A full rewrite requires a trailer /Root reference.");
        if (root is not PdfIndirectReference rootReference)
            throw new InvalidOperationException(
                "A full rewrite requires trailer /Root to be an indirect reference.");
        if (ResolveValue(document, rootReference,
                "The trailer /Root value") is not PdfDictionary rootCatalog
            || !rootCatalog.TryGetValue(TypeName, out PdfObject rootType)
            || ResolveValue(document, rootType,
                "The catalog /Type value") is not PdfName rootTypeName
            || rootTypeName.ValueAsLatin1() != "Catalog")
            throw new InvalidOperationException(
                "A full rewrite requires trailer /Root to resolve to a catalog dictionary.");
        bool hasCertification =
            PdfSignatureReader.ReadCertificationPermission(document).HasValue;
        // A repairing rewrite drops a field the form lists twice, so it reads that field once.
        bool hasSignedFields = PdfSignatureReader.Read(document, options.ReplaceDanglingReferences)
            .Any(signature => signature.IsSigned);
        bool hasUsageRights = HasUsageRights(document, rootCatalog);
        // Removing encryption writes the copy a protected form opens from, not a stand-in for it, so
        // usage rights do not stop that write. A save from the copy still meets them.
        string? rewriteRefusal = hasCertification || hasSignedFields
            ? PdfRewriteRefusal.SignedMessage
            : hasUsageRights && !options.RemoveEncryption
                ? PdfRewriteRefusal.UsageRightsMessage
                : null;
        Dictionary<int, PdfObject>? signatureReplacements = null;
        if (options.AllowSignatureInvalidation && (hasCertification || hasSignedFields || hasUsageRights))
        {
            if (!options.ReplaceDanglingReferences)
            {
                byte[] cleared = PdfSignatureInvalidationWriter.ClearSignatureValues(document);
                return WriteWithReport(PdfDocument.Open(cleared), options, dropUnreadable);
            }
            signatureReplacements = [];
            PdfSignatureInvalidationWriter.RewriteSignatureValues(document,
                (number, value) => signatureReplacements[number] = value);
        }
        if (options.ReplaceDanglingReferences && !options.AllowSignatureInvalidation
            && rewriteRefusal is not null)
            throw new InvalidOperationException(rewriteRefusal);
        if (options.ReplaceDanglingReferences)
            foreach ((int number, PdfObject replacement) in PdfRepeatedFieldRepair.FindReplacements(document))
            {
                signatureReplacements ??= [];
                signatureReplacements.TryAdd(number, replacement);
            }
        RewriteContext? context = options.ReplaceDanglingReferences
            ? new RewriteContext(document, signatureReplacements, dropUnreadable, options.OmitNullEntries) : null;
        if (context is not null && context.Trailer.TryGetValue(RootName, out PdfObject outputRoot))
            root = outputRoot;
        PdfDictionary sourceTrailer = context?.Trailer ?? document.CrossReferences.MergedTrailer;
        if (options.MetadataPolicy == PdfMetadataPolicy.Preserve
            && sourceTrailer.TryGetValue(InfoName, out PdfObject info))
        {
            if (info is not PdfIndirectReference infoReference)
                throw new InvalidOperationException(
                    "A full rewrite requires trailer /Info to be an indirect reference.");
            if (ResolveValue(document, infoReference,
                    "The trailer /Info value", context) is PdfDictionary informationDictionary)
                ValidateDocumentInformationGraph(document, informationDictionary, context);
        }
        bool outputIsEncrypted = document.IsEncrypted && !options.RemoveEncryption;
        bool preservesIdentifiers = options.PreserveDocumentIdentifiers || outputIsEncrypted;
        bool hasIdentifiers = document.CrossReferences.TryGetTrailerValue(
            IdName, out PdfObject identifiers);
        if (preservesIdentifiers && hasIdentifiers
            && (identifiers is not PdfArray identifierArray
                || identifierArray.Count != 2
                || identifierArray.Any(item => item is not PdfString)))
            throw new InvalidOperationException(
                "A full rewrite requires trailer /ID to be an array of two strings.");
        if (outputIsEncrypted && !hasIdentifiers)
            throw new InvalidOperationException(
                "An encrypted full rewrite requires trailer /ID document identifiers.");
        ValidateApplicationTrailerGraphs(document, context);
        if (!options.AllowSignatureInvalidation && rewriteRefusal is not null)
            throw new InvalidOperationException(rewriteRefusal);
        PdfVersion effectiveOutputVersion = EffectiveVersion(document, root, outputVersion);
        if (options.UseObjectStreams && options.CrossReferenceFormat != PdfCrossReferenceFormat.Stream)
            throw new InvalidOperationException("Object streams require the cross-reference-stream format.");
        if (options.CompressStructuralStreams
            && options.CrossReferenceFormat != PdfCrossReferenceFormat.Stream)
            throw new InvalidOperationException(
                "Structural-stream compression requires the cross-reference-stream format.");

        List<WritableObject> objects = context?.Objects ?? ReadCurrentObjects(document);
        if (options.DeduplicatePageResources)
            DeduplicatePageResources(document, objects, context);
        if (options.CompressUnfilteredStreams)
        {
            HashSet<(int ObjectNumber, int Generation)> metadataIdentities =
                CatalogMetadataIdentities(root, objects);
            CompressUnfilteredStreams(objects, metadataIdentities);
        }
        if (options.RemoveEncryption
            && document.CrossReferences.TryGetTrailerValue(EncryptName, out PdfObject encryptionValue))
        {
            HashSet<(int ObjectNumber, int Generation)> encryptionObjects = [.. ResolveChain(
                document, encryptionValue, "The trailer /Encrypt value").Identities];
            objects.RemoveAll(item => encryptionObjects.Contains((item.ObjectNumber, item.Generation)));
        }
        root = RemoveCatalogMetadata(document, root, objects, options.MetadataPolicy, context);
        RemoveDocumentInformationObject(document, root, objects, options.MetadataPolicy, context);
        ValidateCatalogGraph(root, objects);
        ValidateOutputTrailerGraphs(document, objects, options, context);
        ValidateWritableObjectGraphs(objects);
        if (options.PruneUnreachableObjects)
            PruneUnreachableObjects(document, root, objects, options, context);
        int maximumObjectNumber = Math.Max(
            Math.Max(
                objects.Select(item => item.ObjectNumber).DefaultIfEmpty(0).Max(),
                document.CrossReferences.Values
                    .Where(entry => entry.Type == PdfCrossReferenceEntryType.Free)
                    .Select(entry => entry.ObjectNumber).DefaultIfEmpty(0).Max()),
            DeclaredSparseHighWater(document));
        if (maximumObjectNumber == int.MaxValue)
            throw new NotSupportedException("The PDF object-number range is too large to rewrite.");

        // A rewrite is usually close to the source size, so start there instead of growing
        // the buffer through repeated large copies.
        using var output = new MemoryStream(
            (int)Math.Min(document.Source.Length + 65_536L, Array.MaxLength));
        WriteAscii(output, $"%PDF-{outputVersion}\n");
        output.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        IReadOnlySet<int> encryptionBootstrapObjectNumbers = outputIsEncrypted
            ? document.EncryptionBootstrapObjectNumbers
            : new HashSet<int>();
        List<WritableObject> packed = options.UseObjectStreams
            ? [.. objects.Where(item => item.Generation == 0 && item.Value is not PdfStream
                && !encryptionBootstrapObjectNumbers.Contains(item.ObjectNumber))]
            : [];
        var packedNumbers = packed.Select(item => item.ObjectNumber).ToHashSet();
        int objectStreamCount = packed.Count == 0
            ? 0 : (packed.Count - 1) / MaximumObjectsPerObjectStream + 1;
        if (maximumObjectNumber > int.MaxValue - objectStreamCount - 1)
            throw new NotSupportedException(
                "The PDF object-number range has no room for structural streams.");
        List<ObjectStreamChunk> objectStreams = [.. packed.Chunk(MaximumObjectsPerObjectStream)
            .Select((items, index) => new ObjectStreamChunk(
                checked(maximumObjectNumber + index + 1), items))];
        int xrefObjectNumber = checked(maximumObjectNumber + objectStreams.Count + 1);

        var offsets = new List<WrittenOffset>(objects.Count);
        foreach (WritableObject item in objects.Where(item => !packedNumbers.Contains(item.ObjectNumber)))
        {
            int offset = checked((int)output.Position);
            offsets.Add(new WrittenOffset(item.ObjectNumber, item.Generation, offset));
            PdfObject value = outputIsEncrypted
                ? document.EncryptObject(item.ObjectNumber, item.Value)
                : item.Value;
            PdfObjectWriter.Write(
                output,
                new PdfIndirectObject(item.ObjectNumber, item.Generation, value, offset));
        }
        foreach (ObjectStreamChunk chunk in objectStreams)
        {
            int offset = checked((int)output.Position);
            offsets.Add(new WrittenOffset(chunk.ObjectNumber, 0, offset));
            PdfStream objectStream = BuildObjectStream(
                chunk.Objects, options.CompressStructuralStreams);
            PdfObjectWriter.Write(output, new PdfIndirectObject(chunk.ObjectNumber, 0,
                outputIsEncrypted
                    ? document.EncryptObject(chunk.ObjectNumber, objectStream)
                    : objectStream, offset));
        }

        int xrefOffset = checked((int)output.Position);
        if (options.CrossReferenceFormat == PdfCrossReferenceFormat.Stream)
        {
            if (effectiveOutputVersion.CompareTo(new PdfVersion(1, 5)) < 0)
                throw new InvalidOperationException("Cross-reference streams require PDF 1.5 or later.");
            WriteCrossReferenceStream(output, document, offsets,
                xrefObjectNumber, xrefOffset, root, options,
                objectStreams, context);
        }
        else
        {
            WriteClassicCrossReferenceTable(
                output, document, offsets, maximumObjectNumber + 1);

            output.Write("trailer\n"u8);
            PdfObjectWriter.Write(output, BuildTrailer(document, maximumObjectNumber + 1, root, options, context));
            output.WriteByte((byte)'\n');
        }
        output.Write("startxref\n"u8);
        WriteAscii(output, xrefOffset.ToString(CultureInfo.InvariantCulture));
        output.Write("\n%%EOF\n"u8);
        return new PdfDocumentWriteResult(output.ToArray(), context?.Repairs ?? []);
    }

    // Any entry in the catalog's /Perms is a certification or Reader usage rights. Each is a signature
    // over the file's bytes, so a rewrite ends it as it ends a signature in a form field.
    private static bool HasUsageRights(PdfDocument document, PdfDictionary catalog)
    {
        if (!catalog.TryGetValue(new PdfName("Perms"u8), out PdfObject permissions)) return false;
        try { return ResolveValue(document, permissions, "The catalog /Perms value") is PdfDictionary { Count: > 0 }; }
        catch (Exception error) when (PdfReaderDamage.Is(error)) { return false; }
    }

    private static void WriteClassicCrossReferenceTable(
        Stream output, PdfDocument document,
        IReadOnlyList<WrittenOffset> offsets, int size)
    {
        var occupied = offsets.ToDictionary(item => item.ObjectNumber);
        int highWater = size - 1;
        IEnumerable<int> inheritedFree = document.CrossReferences.Values
            .Where(entry => entry.Type == PdfCrossReferenceEntryType.Free)
            .Select(entry => entry.ObjectNumber);
        int[] numbers = size <= PdfCrossReferenceReader.MaximumEntriesPerSection
            ? [.. Enumerable.Range(0, size)]
            : [.. occupied.Keys.Concat(inheritedFree).Append(0)
                .Concat(highWater > 0 && !occupied.ContainsKey(highWater)
                    ? [highWater] : [])
                .Distinct().Order()];
        if (numbers.Length > PdfCrossReferenceReader.MaximumEntriesPerSection)
            throw new NotSupportedException(
                "The rewritten cross-reference section contains too many entries.");
        int[] free = [.. numbers.Where(number => number != 0
            && !occupied.ContainsKey(number))];
        var nextFree = free.Select((number, index) => new
            {
                Number = number,
                Next = index + 1 < free.Length ? free[index + 1] : 0
            })
            .ToDictionary(item => item.Number, item => item.Next);
        output.Write("xref\n"u8);
        for (int start = 0; start < numbers.Length;)
        {
            int end = start + 1;
            while (end < numbers.Length && numbers[end] == numbers[end - 1] + 1)
                end++;
            WriteAscii(output, $"{numbers[start]} {end - start}\n");
            for (int index = start; index < end; index++)
            {
                int number = numbers[index];
                if (number == 0)
                    WriteAscii(output, $"{free.FirstOrDefault():0000000000} 65535 f \n");
                else if (occupied.TryGetValue(number, out WrittenOffset? item))
                    WriteAscii(output,
                        $"{item.Offset:0000000000} {item.Generation:00000} n \n");
                else
                    WriteAscii(output,
                        $"{nextFree[number]:0000000000} {FreeGeneration(document, number):00000} f \n");
            }
            start = end;
        }
    }

    private static void WriteCrossReferenceStream(Stream output, PdfDocument document,
        IReadOnlyList<WrittenOffset> offsets, int objectNumber, int xrefOffset,
        PdfObject root, PdfDocumentWriteOptions options,
        IReadOnlyList<ObjectStreamChunk> objectStreams, RewriteContext? context = null)
    {
        int size = checked(objectNumber + 1);
        var occupied = new HashSet<int> { objectNumber };
        occupied.UnionWith(offsets.Select(item => item.ObjectNumber));
        foreach (ObjectStreamChunk chunk in objectStreams)
            occupied.UnionWith(chunk.Objects.Select(item => item.ObjectNumber));
        int highWater = objectNumber - objectStreams.Count - 1;
        IEnumerable<int> inheritedFree = document.CrossReferences.Values
            .Where(entry => entry.Type == PdfCrossReferenceEntryType.Free)
            .Select(entry => entry.ObjectNumber);
        int[] numbers = size <= PdfCrossReferenceReader.MaximumEntriesPerSection
            ? [.. Enumerable.Range(0, size)]
            : [.. occupied.Concat(inheritedFree).Append(0)
                .Concat(highWater > 0 && !occupied.Contains(highWater)
                    ? [highWater] : [])
                .Distinct().Order()];
        if (numbers.Length > PdfCrossReferenceReader.MaximumEntriesPerSection)
            throw new NotSupportedException(
                "The rewritten cross-reference stream contains too many entries.");
        var rows = new byte[checked(numbers.Length * 9)];
        int[] free = [.. numbers.Where(number => number != 0
            && !occupied.Contains(number))];
        var offsetsByNumber = offsets.ToDictionary(item => item.ObjectNumber);
        var compressedByNumber = objectStreams.SelectMany(chunk =>
            chunk.Objects.Select((item, index) => new
            {
                item.ObjectNumber,
                StreamNumber = chunk.ObjectNumber,
                Index = index
            })).ToDictionary(item => item.ObjectNumber);
        int freeCursor = 0;
        for (int index = 0; index < numbers.Length; index++)
        {
            int number = numbers[index];
            if (number == 0)
                WriteXrefRow(rows, index, 0, free.FirstOrDefault(), 65535);
            else if (!occupied.Contains(number))
            {
                WriteXrefRow(rows, index, 0,
                    freeCursor + 1 < free.Length ? free[freeCursor + 1] : 0,
                    FreeGeneration(document, number));
                freeCursor++;
            }
            else if (number == objectNumber)
                WriteXrefRow(rows, index, 1, xrefOffset, 0);
            else if (compressedByNumber.TryGetValue(number, out var compressed))
                WriteXrefRow(rows, index, 2, compressed.StreamNumber, compressed.Index);
            else
            {
                WrittenOffset item = offsetsByNumber[number];
                WriteXrefRow(rows, index, 1, item.Offset, item.Generation);
            }
        }

        var entries = BuildTrailer(document, size, root, options, context).ToList();
        entries.Add(new(TypeName, XRefName));
        entries.Add(new(WName, new PdfArray([
            new PdfInteger(1), new PdfInteger(4), new PdfInteger(4)])));
        entries.Add(new(IndexName, BuildIndexRanges(numbers)));
        entries.Add(new(LengthName, new PdfInteger(rows.Length)));
        byte[] encodedRows = options.CompressStructuralStreams ? Compress(rows) : rows;
        if (options.CompressStructuralStreams)
            entries.Add(new(FilterName, FlateDecodeName));
        entries.RemoveAll(entry => entry.Key.Equals(LengthName));
        entries.Add(new(LengthName, new PdfInteger(encodedRows.Length)));
        var stream = new PdfStream(new PdfDictionary(entries), encodedRows);
        PdfObjectWriter.Write(output,
            new PdfIndirectObject(objectNumber, 0, stream, xrefOffset));
    }

    private static PdfStream BuildObjectStream(
        IReadOnlyList<WritableObject> objects, bool compress)
    {
        using var body = new MemoryStream();
        var offsets = new int[objects.Count];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index] = checked((int)body.Position);
            PdfObjectWriter.Write(body, objects[index].Value);
            body.WriteByte((byte)'\n');
        }
        using var header = new MemoryStream();
        for (int index = 0; index < objects.Count; index++)
            WriteAscii(header, $"{objects[index].ObjectNumber} {offsets[index]} ");
        int first = checked((int)header.Length);
        header.Write(body.GetBuffer(), 0, checked((int)body.Length));
        byte[] data = header.ToArray();
        var entries = new List<KeyValuePair<PdfName, PdfObject>>
        {
            new(TypeName, ObjStmName),
            new(NName, new PdfInteger(objects.Count)),
            new(FirstName, new PdfInteger(first))
        };
        if (compress)
        {
            data = Compress(data);
            entries.Add(new(FilterName, FlateDecodeName));
        }
        return new PdfStream(new PdfDictionary(entries), data);
    }

    private static byte[] Compress(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }

    private static void WriteXrefRow(byte[] rows, int objectNumber, byte type, int field1, int field2)
    {
        int offset = checked(objectNumber * 9);
        rows[offset] = type;
        rows[offset + 1] = (byte)(field1 >> 24);
        rows[offset + 2] = (byte)(field1 >> 16);
        rows[offset + 3] = (byte)(field1 >> 8);
        rows[offset + 4] = (byte)field1;
        rows[offset + 5] = (byte)(field2 >> 24);
        rows[offset + 6] = (byte)(field2 >> 16);
        rows[offset + 7] = (byte)(field2 >> 8);
        rows[offset + 8] = (byte)field2;
    }

    private static PdfArray BuildIndexRanges(int[] numbers)
    {
        var ranges = new List<PdfObject>();
        for (int start = 0; start < numbers.Length;)
        {
            int end = start + 1;
            while (end < numbers.Length && numbers[end] == numbers[end - 1] + 1)
                end++;
            ranges.Add(new PdfInteger(numbers[start]));
            ranges.Add(new PdfInteger(end - start));
            start = end;
        }
        return new PdfArray(ranges);
    }

    private static int FreeGeneration(PdfDocument document, int objectNumber)
    {
        if (!document.CrossReferences.TryGetValue(objectNumber, out PdfCrossReferenceEntry entry))
            return 0;
        return entry.Type switch
        {
            PdfCrossReferenceEntryType.Free => entry.Field2,
            PdfCrossReferenceEntryType.InUse => Math.Min(65_535, checked(entry.Field2 + 1)),
            PdfCrossReferenceEntryType.Compressed => 1,
            _ => 0
        };
    }

    private static int DeclaredSparseHighWater(PdfDocument document)
    {
        if (!document.CrossReferences.TryGetTrailerValue(SizeName, out PdfObject sizeValue)
            || sizeValue is not PdfInteger size
            || size.Value is <= 1 or > int.MaxValue)
            return 0;
        int high = checked((int)size.Value - 1);
        if (!document.CrossReferences.TryGetValue(high, out PdfCrossReferenceEntry entry))
            return high;
        if (entry.Type is PdfCrossReferenceEntryType.Free or PdfCrossReferenceEntryType.Null)
            return high;
        try { return IsObsoleteStructuralObject(document, document.Resolve(high)) ? 0 : high; }
        catch (Exception error) when (PdfReaderDamage.Is(error)) { return high; }
    }

    private static List<WritableObject> ReadCurrentObjects(PdfDocument document)
    {
        var result = new List<WritableObject>();
        foreach (PdfCrossReferenceEntry entry in document.CrossReferences.Values
                     .Where(entry => entry.Type is PdfCrossReferenceEntryType.InUse or PdfCrossReferenceEntryType.Compressed)
                     .OrderBy(entry => entry.ObjectNumber))
        {
            PdfObject value = document.Resolve(entry.ObjectNumber);
            if (IsObsoleteStructuralObject(document, value))
                continue;
            int generation = entry.Type == PdfCrossReferenceEntryType.InUse ? entry.Field2 : 0;
            result.Add(new WritableObject(entry.ObjectNumber, generation, value));
        }
        return result;
    }

    internal static int CountUnreachableObjects(PdfDocument document)
        => UnreachableObjectNumbers(document).Count;

    internal static IReadOnlyList<int> UnreachableObjectNumbers(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.CrossReferences.TryGetTrailerValue(RootName, out PdfObject root))
            throw new InvalidOperationException("A full rewrite requires a trailer /Root reference.");
        List<WritableObject> objects = ReadCurrentObjects(document);
        int[] originalNumbers = [.. objects.Select(item => item.ObjectNumber)];
        PruneUnreachableObjects(document, root, objects, new PdfDocumentWriteOptions());
        HashSet<int> retained = [.. objects.Select(item => item.ObjectNumber)];
        return Array.AsReadOnly(originalNumbers.Where(number => !retained.Contains(number))
            .OrderBy(number => number).ToArray());
    }

    internal static int CountCompressibleStreams(PdfDocument document)
        => CompressibleStreamObjectNumbers(document).Count;

    internal static IReadOnlyList<int> CompressibleStreamObjectNumbers(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfObject root = document.CrossReferences.TryGetTrailerValue(RootName, out PdfObject value)
            ? ResolveValue(document, value, "The trailer /Root value")
            : throw new InvalidOperationException("A full rewrite requires a trailer /Root reference.");
        PdfDictionary catalog = root as PdfDictionary
            ?? throw new InvalidOperationException("The trailer /Root value is not a catalog dictionary.");
        HashSet<(int ObjectNumber, int Generation)> metadataIdentities =
            CatalogMetadataIdentities(document, catalog);
        return Array.AsReadOnly(ReadCurrentObjects(document)
            .Where(item => TryCompressStream(item.Value,
                metadataIdentities.Contains((item.ObjectNumber, item.Generation)), out _))
            .Select(item => item.ObjectNumber).OrderBy(number => number).ToArray());
    }

    private static HashSet<(int ObjectNumber, int Generation)> CatalogMetadataIdentities(
        PdfDocument document, PdfDictionary catalog)
    {
        if (!catalog.TryGetValue(MetadataName, out PdfObject metadataValue))
            return [];
        return [.. ResolveChain(document, metadataValue,
            "The catalog /Metadata value").Identities];
    }

    private static HashSet<(int ObjectNumber, int Generation)> CatalogMetadataIdentities(
        PdfObject root, IReadOnlyList<WritableObject> objects)
    {
        var current = objects.ToDictionary(item => (item.ObjectNumber, item.Generation), item => item.Value);
        if (Resolve(root, out _) is not PdfDictionary catalog
            || !catalog.TryGetValue(MetadataName, out PdfObject metadata)) return [];
        Resolve(metadata, out HashSet<(int ObjectNumber, int Generation)> identities);
        return identities;

        PdfObject Resolve(PdfObject value, out HashSet<(int ObjectNumber, int Generation)> visited)
        {
            visited = [];
            for (int depth = 0; value is PdfIndirectReference reference; depth++)
            {
                if (depth >= 32)
                    throw new InvalidOperationException("The catalog /Metadata value is too deeply indirect.");
                var identity = (reference.ObjectNumber, reference.Generation);
                if (!visited.Add(identity))
                    throw new InvalidOperationException("The catalog /Metadata value contains an indirect-reference cycle.");
                if (!current.TryGetValue(identity, out PdfObject? resolved))
                    throw new InvalidOperationException(
                        "The catalog /Metadata value contains a reference to an object omitted from the full rewrite.");
                value = resolved;
            }
            return value;
        }
    }

    internal static int CountDuplicatePageResourceObjects(
        PdfDocument document, PdfResourceFingerprints? fingerprints = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        List<WritableObject> objects = ReadCurrentObjects(document);
        int originalCount = objects.Count;
        DeduplicatePageResources(document, objects, fingerprints: fingerprints);
        return originalCount - objects.Count;
    }

    // An optional-content group is known by its object: /OCProperties lists and switches it by
    // reference, so two with the same dictionary are still two layers. A membership dictionary is
    // kept apart with them.
    internal static bool IsOptionalContent(PdfObject value, Func<PdfObject, PdfObject> resolve) =>
        value is PdfDictionary dictionary && dictionary.TryGetValue(TypeName, out PdfObject type)
        && resolve(type) is PdfName name && name.ValueAsLatin1() is "OCG" or "OCMD";

    // Merging two resources can make the resources that name them identical in turn, such as images
    // that differ only in which copy of a color space they use, so this repeats until a pass finds
    // nothing. Each pass removes at least one object, so it ends.
    private static void DeduplicatePageResources(
        PdfDocument document, List<WritableObject> objects, RewriteContext? context = null,
        PdfResourceFingerprints? fingerprints = null)
    {
        fingerprints ??= new PdfResourceFingerprints();
        var merged = new Dictionary<(int ObjectNumber, int Generation),
            (int ObjectNumber, int Generation)>();
        while (DeduplicatePageResourcesOnce(document, objects, context, merged, fingerprints)) { }
    }

    private static bool DeduplicatePageResourcesOnce(
        PdfDocument document, List<WritableObject> objects, RewriteContext? context,
        Dictionary<(int ObjectNumber, int Generation), (int ObjectNumber, int Generation)> merged,
        PdfResourceFingerprints fingerprints)
    {
        string[] categories =
        [
            "Font", "XObject", "ColorSpace", "ExtGState", "Shading", "Pattern", "Properties"
        ];
        var canonical = new Dictionary<string, (int ObjectNumber, int Generation)>(
            StringComparer.Ordinal);
        var replacements = new Dictionary<(int ObjectNumber, int Generation),
            (int ObjectNumber, int Generation)>();
        // Fingerprints read the objects as earlier passes rewrote them, because the page entries
        // below still name the objects as the source document does.
        var current = new Dictionary<(int ObjectNumber, int Generation), PdfObject>();
        foreach (WritableObject item in objects)
            current[(item.ObjectNumber, item.Generation)] = item.Value;
        foreach (PdfPageTreeEntry page in PdfPageTree.Read(document).Pages)
        {
            if (!page.InheritedValues.TryGetValue(new PdfName("Resources"u8),
                    out PdfObject? resourcesValue)
                || ResolveValue(document, context?.Container(resourcesValue) ?? resourcesValue,
                    "A page /Resources value", context) is not PdfDictionary resources)
                continue;
            foreach (string category in categories)
            {
                PdfName categoryName = new(Encoding.ASCII.GetBytes(category));
                if (!resources.TryGetValue(categoryName, out PdfObject? categoryValue)
                    || ResolveValue(document, categoryValue,
                        $"A page /Resources /{category} value", context) is not PdfDictionary entries)
                    continue;
                foreach (PdfObject value in entries.Values)
                {
                    if (value is not PdfIndirectReference reference) continue;
                    var identity = (reference.ObjectNumber, reference.Generation);
                    while (merged.TryGetValue(identity, out var survivor)) identity = survivor;
                    if (replacements.ContainsKey(identity)) continue;
                    PdfObject resource = current.TryGetValue(identity, out PdfObject? rewritten) ? rewritten
                        : context?.Resolve(reference) ?? document.Resolve(reference);
                    if (IsOptionalContent(resource, item =>
                            ResolveValue(document, item, "A page /Resources /Type value", context)))
                        continue;
                    // The key is the object's bytes alone. One object can be listed under several
                    // categories, and a key per category would let it survive in one and merge away
                    // in another, leaving what merged into it pointing at a removed object.
                    string key = fingerprints.Of(resource);
                    if (canonical.TryGetValue(key, out var retained)
                        && retained != identity)
                        replacements[identity] = retained;
                    else
                        canonical[key] = identity;
                }
            }
        }
        foreach (var identity in replacements.Keys.Where(identity =>
                     (context?.Trailer ?? document.CrossReferences.MergedTrailer).Any(entry =>
                         ReferencesObject(entry.Value, identity))).ToArray())
            replacements.Remove(identity);
        if (replacements.Count == 0) return false;
        for (int index = 0; index < objects.Count; index++)
            objects[index] = objects[index] with
            {
                Value = RewriteReferences(objects[index].Value, replacements)
            };
        objects.RemoveAll(item => replacements.ContainsKey(
            (item.ObjectNumber, item.Generation)));
        foreach (var (identity, survivor) in replacements) merged[identity] = survivor;
        return true;
    }

    // A resource entry can be a stream, such as an image XObject or a shading pattern.
    // A stream has no direct serialization, so its identity comes from its dictionary
    // together with a digest of the payload rather than from writing the object itself.
    // /Length is left out: the digest covers it, and an indirect one names a different object
    // in each copy of a stream that is written with the same number.
    internal static string ResourceFingerprint(PdfObject value) => value is PdfStream stream
        ? Convert.ToHexString(PdfObjectWriter.Write(new PdfDictionary(stream.Dictionary
                .Where(entry => !entry.Key.Equals(new PdfName("Length"u8)))))) + ":"
            + Convert.ToHexString(SHA256.HashData(stream.EncodedData.Span))
        : Convert.ToHexString(PdfObjectWriter.Write(value));

    private static PdfObject RewriteReferences(PdfObject value,
        IReadOnlyDictionary<(int ObjectNumber, int Generation),
            (int ObjectNumber, int Generation)> replacements)
    {
        if (value is PdfIndirectReference reference
            && replacements.TryGetValue((reference.ObjectNumber, reference.Generation),
                out var replacement))
            return new PdfIndirectReference(replacement.ObjectNumber, replacement.Generation);
        if (value is PdfArray array)
        {
            PdfObject[] items = [.. array.Select(item => RewriteReferences(item, replacements))];
            return items.Where((item, index) => !ReferenceEquals(item, array[index])).Any()
                ? new PdfArray(items) : array;
        }
        PdfDictionary? dictionary = value switch
        {
            PdfDictionary directDictionary => directDictionary,
            PdfStream stream => stream.Dictionary,
            _ => null
        };
        if (dictionary is null) return value;
        KeyValuePair<PdfName, PdfObject>[] entries = [.. dictionary.Select(entry =>
            new KeyValuePair<PdfName, PdfObject>(entry.Key,
                RewriteReferences(entry.Value, replacements)))];
        if (!entries.Where((entry, index) =>
                !ReferenceEquals(entry.Value, dictionary.ElementAt(index).Value)).Any())
            return value;
        var rewritten = new PdfDictionary(entries);
        return value is PdfStream streamValue
            ? new PdfStream(rewritten, streamValue.EncodedData.Span) : rewritten;
    }

    private static void CompressUnfilteredStreams(
        List<WritableObject> objects,
        IReadOnlySet<(int ObjectNumber, int Generation)> metadataIdentities)
    {
        for (int index = 0; index < objects.Count; index++)
        {
            WritableObject item = objects[index];
            bool isCatalogMetadata = metadataIdentities.Contains(
                (item.ObjectNumber, item.Generation));
            if (TryCompressStream(item.Value, isCatalogMetadata,
                    out PdfStream compressed))
                objects[index] = objects[index] with { Value = compressed };
        }
    }

    private static bool TryCompressStream(
        PdfObject value, bool isCatalogMetadata, out PdfStream compressed)
    {
        compressed = null!;
        if (value is not PdfStream stream
            || isCatalogMetadata
            || stream.Dictionary.TryGetValue(TypeName, out PdfObject typeValue)
                && typeValue is PdfName typeName && typeName.Equals(MetadataName)
            || stream.EncodedData.Length == 0
            || stream.Dictionary.ContainsKey(FilterName)
            || stream.Dictionary.ContainsKey(DecodeParmsName)
            || stream.Dictionary.ContainsKey(ExternalFileName))
            return false;
        byte[] data = Compress(stream.EncodedData.Span);
        if (data.Length >= stream.EncodedData.Length) return false;
        var entries = stream.Dictionary
            .Where(entry => !entry.Key.Equals(LengthName)).ToList();
        entries.Add(new(FilterName, FlateDecodeName));
        entries.Add(new(LengthName, new PdfInteger(data.Length)));
        compressed = new PdfStream(new PdfDictionary(entries), data);
        return true;
    }

    private static void PruneUnreachableObjects(
        PdfDocument document, PdfObject root, List<WritableObject> objects,
        PdfDocumentWriteOptions options, RewriteContext? context = null)
    {
        Dictionary<(int ObjectNumber, int Generation), PdfObject> currentObjects =
            objects.ToDictionary(
                item => (item.ObjectNumber, item.Generation), item => item.Value);
        var reachable = new HashSet<(int ObjectNumber, int Generation)>();
        PdfDictionary trailer = BuildTrailer(document, 1, root, options, context);
        // The object writer replaces every stream /Length with the direct byte count, so an
        // indirect length integer is not reachable from the output and must not be kept.
        WalkGraph(trailer, reference =>
        {
            var identity = (reference.ObjectNumber, reference.Generation);
            if (!reachable.Add(identity)) return null;
            return currentObjects.TryGetValue(identity, out PdfObject? referenced)
                ? referenced
                : throw new InvalidOperationException(
                    "The output object graph contains a stale indirect reference.");
        }, 256, "The output object graph is too deeply nested to prune safely.",
            skipStreamLength: true);
        objects.RemoveAll(item => !reachable.Contains(
            (item.ObjectNumber, item.Generation)));
    }

    // Walks a graph with an explicit stack so the length of a /Next or /Parent chain costs
    // heap, not call depth. The follow callback returns the object to descend into, or null
    // for a reference already seen, which keeps a cyclic or huge graph finite. Only direct
    // nesting inside one object is bounded by maximumDirectDepth.
    private static void WalkGraph(
        PdfObject start, Func<PdfIndirectReference, PdfObject?> follow,
        int maximumDirectDepth, string tooDeepMessage, bool skipStreamLength = false)
    {
        var pending = new Stack<(PdfObject Value, int Depth)>();
        pending.Push((start, 0));
        var children = new List<PdfObject>();
        while (pending.Count > 0)
        {
            (PdfObject value, int depth) = pending.Pop();
            if (depth > maximumDirectDepth)
                throw new NotSupportedException(tooDeepMessage);
            if (value is PdfIndirectReference reference)
            {
                PdfObject? referenced = follow(reference);
                if (referenced is not null) pending.Push((referenced, 0));
                continue;
            }
            children.Clear();
            if (value is PdfArray array)
                children.AddRange(array);
            else
            {
                PdfDictionary? dictionary = value switch
                {
                    PdfDictionary directDictionary => directDictionary,
                    PdfStream stream => stream.Dictionary,
                    _ => null
                };
                if (dictionary is null) continue;
                bool isStream = value is PdfStream;
                foreach (KeyValuePair<PdfName, PdfObject> entry in dictionary)
                    if (!(skipStreamLength && isStream && entry.Key.Equals(LengthName)))
                        children.Add(entry.Value);
            }
            // Pushed in reverse so entries are visited in document order.
            for (int index = children.Count - 1; index >= 0; index--)
                pending.Push((children[index], depth + 1));
        }
    }

    private static void RemoveDocumentInformationObject(
        PdfDocument document, PdfObject _, List<WritableObject> objects,
        PdfMetadataPolicy policy, RewriteContext? context = null)
    {
        PdfDictionary sourceTrailer = context?.Trailer ?? document.CrossReferences.MergedTrailer;
        if (policy == PdfMetadataPolicy.Preserve
            || !sourceTrailer.TryGetValue(InfoName, out PdfObject infoValue)
            || infoValue is not PdfIndirectReference infoReference)
            return;
        ResolvedChain infoChain = ResolveChain(
            document, infoReference, "The trailer /Info value", context);
        var infoIdentities = infoChain.Identities.ToHashSet();
        foreach (PdfName protectedName in new[] { RootName, EncryptName })
        {
            if (!sourceTrailer.TryGetValue(protectedName, out PdfObject protectedValue))
                continue;
            ResolvedChain protectedChain = ResolveChain(document, protectedValue,
                $"The trailer /{protectedName.ValueAsLatin1()} value", context);
            if (protectedChain.Identities.Any(infoIdentities.Contains))
                return;
        }
        if (objects.Any(item => !infoIdentities.Contains(
                    (item.ObjectNumber, item.Generation))
                && infoIdentities.Any(identity => ReferencesObject(item.Value, identity)))
            || sourceTrailer.Any(entry => !entry.Key.Equals(InfoName)
                && infoIdentities.Any(identity => ReferencesObject(entry.Value, identity))))
            throw new NotSupportedException(
                "The document information object is shared outside trailer /Info and cannot be removed safely.");
        objects.RemoveAll(item => infoIdentities.Contains(
            (item.ObjectNumber, item.Generation)));
    }

    private static PdfObject RemoveCatalogMetadata(
        PdfDocument document, PdfObject root, List<WritableObject> objects,
        PdfMetadataPolicy policy, RewriteContext? context = null)
    {
        if (policy != PdfMetadataPolicy.RemoveDocumentInformationAndXmp)
            return root;
        ResolvedChain rootChain = ResolveChain(
            document, root, "The trailer /Root value", context);
        PdfDictionary catalog = rootChain.Value as PdfDictionary
            ?? throw new InvalidOperationException(
                "The trailer /Root value is not a catalog dictionary.");
        if (!catalog.TryGetValue(MetadataName, out PdfObject metadataValue))
            return root;
        var replacement = new PdfDictionary(catalog.Where(entry =>
            !entry.Key.Equals(MetadataName)));
        if (metadataValue is PdfIndirectReference metadataReference)
        {
            ResolvedChain metadataChain = ResolveChain(
                document, metadataReference, "The catalog /Metadata value", context);
            var metadataIdentities = metadataChain.Identities.ToHashSet();
            var catalogIdentity = rootChain.FinalReference is PdfIndirectReference catalogReference
                ? (catalogReference.ObjectNumber, catalogReference.Generation)
                : ((int ObjectNumber, int Generation)?)null;
            if (catalogIdentity.HasValue && metadataIdentities.Contains(catalogIdentity.Value))
                throw new NotSupportedException(
                    "The catalog metadata reference points to the catalog and cannot be removed safely.");
            if (metadataIdentities.Any(identity => ReferencesObject(replacement, identity))
                || objects.Any(item => !metadataIdentities.Contains(
                        (item.ObjectNumber, item.Generation))
                    && (!catalogIdentity.HasValue
                        || (item.ObjectNumber, item.Generation) != catalogIdentity.Value)
                    && metadataIdentities.Any(identity => ReferencesObject(item.Value, identity)))
                || (context?.Trailer ?? document.CrossReferences.MergedTrailer).Any(entry => !entry.Key.Equals(RootName)
                    && metadataIdentities.Any(identity => ReferencesObject(entry.Value, identity))))
                throw new NotSupportedException(
                    "The catalog metadata object is shared and cannot be removed safely.");
            objects.RemoveAll(item => metadataIdentities.Contains(
                (item.ObjectNumber, item.Generation)));
        }
        if (rootChain.FinalReference is not PdfIndirectReference reference)
            return replacement;
        int index = objects.FindIndex(item =>
            (item.ObjectNumber, item.Generation) ==
            (reference.ObjectNumber, reference.Generation));
        if (index < 0)
            throw new InvalidOperationException("The catalog object is unavailable for metadata removal.");
        objects[index] = objects[index] with { Value = replacement };
        return root;
    }

    private static bool ReferencesObject(PdfObject value,
        (int ObjectNumber, int Generation) identity) => value switch
    {
        PdfIndirectReference reference =>
            (reference.ObjectNumber, reference.Generation) == identity,
        PdfArray array => array.Any(item => ReferencesObject(item, identity)),
        PdfDictionary dictionary =>
            dictionary.Any(entry => ReferencesObject(entry.Value, identity)),
        PdfStream stream => ReferencesObject(stream.Dictionary, identity),
        _ => false
    };

    private static bool IsObsoleteStructuralObject(PdfDocument document, PdfObject value)
    {
        if (value is PdfDictionary dictionary
            && new[] { LinearizedName, LinearizedLengthName, LinearizedHintsName,
                LinearizedFirstPageName, LinearizedEndName, LinearizedPageCountName,
                LinearizedXrefName }.All(dictionary.ContainsKey))
            return true;
        if (value is not PdfStream stream
            || !stream.Dictionary.TryGetValue(TypeName, out PdfObject type)
            || ResolveValue(document, type,
                "A structural stream /Type value") is not PdfName name)
            return false;
        return name.Equals(XRefName) || name.Equals(ObjStmName);
    }

    private static PdfVersion EffectiveVersion(
        PdfDocument document, PdfObject rootValue, PdfVersion headerVersion)
    {
        PdfObject root = ResolveValue(document, rootValue,
            "The catalog root value");
        if (root is not PdfDictionary catalog
            || !catalog.TryGetValue(VersionName, out PdfObject versionValue))
            return headerVersion;
        PdfObject resolvedVersion = ResolveValue(document, versionValue,
            "The catalog /Version value");
        if (resolvedVersion is not PdfName versionName)
            return headerVersion;
        string text = versionName.ValueAsLatin1();
        if (text.Length != 3 || text[1] != '.'
            || text[0] is < '0' or > '9' || text[2] is < '0' or > '9')
            return headerVersion;
        int major = text[0] - '0';
        int minor = text[2] - '0';
        if (!PdfVersion.IsDefined(major, minor))
            return headerVersion;
        PdfVersion declared = new(major, minor);
        return declared.CompareTo(headerVersion) > 0 ? declared : headerVersion;
    }

    private static PdfObject ResolveValue(
        PdfDocument document, PdfObject value, string description, RewriteContext? context = null)
        => ResolveChain(document, value, description, context).Value;

    private static ResolvedChain ResolveChain(
        PdfDocument document, PdfObject value, string description, RewriteContext? context = null)
    {
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        var identities = new List<(int ObjectNumber, int Generation)>();
        PdfIndirectReference? finalReference = null;
        for (int depth = 0; value is PdfIndirectReference reference; depth++)
        {
            if (depth >= 32)
                throw new InvalidOperationException(
                    $"{description} is too deeply indirect.");
            var identity = (reference.ObjectNumber, reference.Generation);
            if (!visited.Add(identity))
                throw new InvalidOperationException(
                    $"{description} contains an indirect-reference cycle.");
            identities.Add(identity);
            finalReference = reference;
            value = context?.Resolve(reference) ?? document.Resolve(reference);
        }
        return new ResolvedChain(value, identities, finalReference);
    }

    private static PdfDictionary BuildTrailer(
        PdfDocument document,
        int size,
        PdfObject root,
        PdfDocumentWriteOptions options, RewriteContext? context = null)
    {
        var entries = new List<KeyValuePair<PdfName, PdfObject>>
        {
            new(SizeName, new PdfInteger(size)),
            new(RootName, root)
        };
        PdfDictionary sourceTrailer = context?.Trailer ?? document.CrossReferences.MergedTrailer;
        foreach ((PdfName name, PdfObject value) in sourceTrailer)
            if (!StructuralTrailerNames.Contains(name))
                entries.Add(new KeyValuePair<PdfName, PdfObject>(name, value));
        if (options.MetadataPolicy == PdfMetadataPolicy.Preserve
            && sourceTrailer.TryGetValue(InfoName, out PdfObject info)
            && info is PdfIndirectReference
            && ResolveValue(document, info, "The trailer /Info value", context) is PdfDictionary)
            entries.Add(new KeyValuePair<PdfName, PdfObject>(InfoName, info));
        if (options.PreserveDocumentIdentifiers)
            AddInherited(document, entries, IdName);
        if (document.IsEncrypted && !options.RemoveEncryption)
        {
            if (!entries.Any(entry => entry.Key.Equals(IdName)))
                AddInherited(document, entries, IdName);
            AddInherited(document, entries, EncryptName);
        }
        return new PdfDictionary(entries);
    }

    private static void AddInherited(
        PdfDocument document,
        List<KeyValuePair<PdfName, PdfObject>> entries,
        PdfName name)
    {
        if (document.CrossReferences.TryGetTrailerValue(name, out PdfObject value))
            entries.Add(new KeyValuePair<PdfName, PdfObject>(name, value));
    }

    private static void ValidateApplicationTrailerGraphs(PdfDocument document, RewriteContext? context = null)
    {
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        foreach ((PdfName name, PdfObject value) in context?.Trailer ?? document.CrossReferences.MergedTrailer)
            if (!StructuralTrailerNames.Contains(name))
                Validate(value, $"Trailer /{name.ValueAsLatin1()} value", 0,
                    maximumDepth: 64);

        void Validate(
            PdfObject value, string description, int _, int maximumDepth)
            => WalkGraph(value, reference =>
            {
                if (!IsLive(reference))
                    throw new InvalidOperationException(
                        $"{description} contains a stale indirect reference.");
                return visited.Add((reference.ObjectNumber, reference.Generation))
                    ? context?.Resolve(reference) ?? document.Resolve(reference) : null;
            }, maximumDepth, "A preserved trailer graph is too deeply nested.");

        bool IsLive(PdfIndirectReference reference)
        {
            if (!document.CrossReferences.TryGetValue(
                    reference.ObjectNumber, out PdfCrossReferenceEntry entry))
                return false;
            return entry.Type switch
            {
                PdfCrossReferenceEntryType.InUse => entry.Field2 == reference.Generation,
                PdfCrossReferenceEntryType.Compressed => reference.Generation == 0,
                _ => false
            };
        }
    }

    private static void ValidateCatalogGraph(
        PdfObject root, IReadOnlyList<WritableObject> objects)
    {
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        Dictionary<(int ObjectNumber, int Generation), PdfObject> currentObjects =
            objects.ToDictionary(
                item => (item.ObjectNumber, item.Generation), item => item.Value);
        WalkGraph(root, reference =>
        {
            if (!IsLive(reference))
                throw new InvalidOperationException(
                    "Trailer /Root value contains a stale indirect reference.");
            return visited.Add((reference.ObjectNumber, reference.Generation))
                ? currentObjects[(reference.ObjectNumber, reference.Generation)] : null;
        }, 256, "The preserved catalog graph is too deeply nested.");

        bool IsLive(PdfIndirectReference reference)
            => currentObjects.ContainsKey(
                (reference.ObjectNumber, reference.Generation));
    }

    private static void ValidateOutputTrailerGraphs(
        PdfDocument document, IReadOnlyList<WritableObject> objects,
        PdfDocumentWriteOptions options, RewriteContext? context = null)
    {
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        Dictionary<(int ObjectNumber, int Generation), PdfObject> currentObjects =
            objects.ToDictionary(
                item => (item.ObjectNumber, item.Generation), item => item.Value);
        PdfDictionary sourceTrailer = context?.Trailer ?? document.CrossReferences.MergedTrailer;
        foreach ((PdfName name, PdfObject value) in sourceTrailer)
            if (!StructuralTrailerNames.Contains(name))
                Validate(value, $"Trailer /{name.ValueAsLatin1()} value", 0);
        if (options.MetadataPolicy == PdfMetadataPolicy.Preserve
            && sourceTrailer.TryGetValue(InfoName, out PdfObject info)
            && info is PdfIndirectReference infoReference
            && (currentObjects.TryGetValue(
                (infoReference.ObjectNumber, infoReference.Generation),
                out PdfObject? information)
                && information is PdfDictionary
                || context is not null && ResolveValue(document, infoReference,
                    "The trailer /Info value", context) is PdfDictionary))
            Validate(info, "Trailer /Info value", 0);
        if (document.IsEncrypted && !options.RemoveEncryption
            && document.CrossReferences.TryGetTrailerValue(
                EncryptName, out PdfObject encryption))
            Validate(encryption, "Trailer /Encrypt value", 0);

        void Validate(PdfObject value, string description, int _)
            => WalkGraph(value, reference =>
            {
                var identity = (reference.ObjectNumber, reference.Generation);
                if (!currentObjects.TryGetValue(identity, out PdfObject? resolved))
                    throw new InvalidOperationException(
                        $"{description} contains a reference to an object omitted from the full rewrite.");
                return visited.Add(identity) ? resolved : null;
            }, 64, "A preserved trailer graph is too deeply nested.");
    }

    private static void ValidateWritableObjectGraphs(
        IReadOnlyList<WritableObject> objects)
    {
        Dictionary<(int ObjectNumber, int Generation), PdfObject> currentObjects =
            objects.ToDictionary(
                item => (item.ObjectNumber, item.Generation), item => item.Value);
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        foreach (WritableObject item in objects)
            Validate(item.Value,
                $"Object {item.ObjectNumber} {item.Generation}", 0);

        void Validate(PdfObject value, string description, int _)
            => WalkGraph(value, reference =>
            {
                var identity = (reference.ObjectNumber, reference.Generation);
                if (!currentObjects.TryGetValue(identity, out PdfObject? resolved))
                    throw new InvalidOperationException(
                        $"{description} contains a reference to an object omitted from the full rewrite.");
                return visited.Add(identity) ? resolved : null;
            }, 256, "A writable object graph is too deeply nested.");
    }

    private static void ValidateDocumentInformation(
        PdfDictionary information, Func<PdfObject, PdfObject> resolve)
    {
        foreach (string key in new[]
            { "Title", "Author", "Subject", "Keywords", "Creator", "Producer",
              "CreationDate", "ModDate" })
            if (information.TryGetValue(new PdfName(Encoding.ASCII.GetBytes(key)),
                    out PdfObject value)
                && resolve(value) is not PdfString)
                throw new InvalidOperationException(
                    $"Trailer /Info /{key} value is not a string.");
        foreach (string key in new[] { "CreationDate", "ModDate" })
        {
            PdfName name = new(Encoding.ASCII.GetBytes(key));
            if (information.TryGetValue(name, out PdfObject value)
                && resolve(value) is PdfString date && !PdfDateStringValidator.IsValid(date))
                throw new InvalidOperationException(
                    $"Trailer /Info /{key} value is not a valid PDF date string.");
        }
        PdfName trappedName = new("Trapped"u8);
        if (!information.TryGetValue(trappedName, out PdfObject trapped)) return;
        string state = (resolve(trapped) as PdfName)?.ValueAsLatin1()
            ?? throw new InvalidOperationException(
                "Trailer /Info /Trapped value is not a name.");
        if (state is not ("True" or "False" or "Unknown"))
            throw new InvalidOperationException(
                $"Trailer /Info /Trapped value /{state} is not defined.");
    }

    private static void ValidateDocumentInformationGraph(
        PdfDocument document, PdfDictionary information, RewriteContext? context = null)
    {
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        WalkGraph(information, reference =>
        {
            if (!document.CrossReferences.TryGetValue(reference.ObjectNumber,
                    out PdfCrossReferenceEntry entry)
                || entry.Type == PdfCrossReferenceEntryType.InUse
                    && entry.Field2 != reference.Generation
                || entry.Type == PdfCrossReferenceEntryType.Compressed
                    && reference.Generation != 0
                || entry.Type is not (PdfCrossReferenceEntryType.InUse
                    or PdfCrossReferenceEntryType.Compressed))
                throw new InvalidOperationException(
                    "Trailer /Info value contains a stale indirect reference.");
            return visited.Add((reference.ObjectNumber, reference.Generation))
                ? context?.Resolve(reference) ?? document.Resolve(reference) : null;
        }, 64, "The preserved document-information graph is too deeply nested.");
    }

    private static void WriteAscii(Stream output, string value)
    {
        foreach (char character in value)
            output.WriteByte(checked((byte)character));
    }

    private sealed class RewriteContext
    {
        private readonly Dictionary<(int Number, int Generation), PdfObject> _source = [];
        private readonly Dictionary<PdfObject, PdfObject> _containers = new(ReferenceEqualityComparer.Instance);
        internal List<WritableObject> Objects { get; } = [];
        internal List<PdfReferenceRepair> Repairs { get; } = [];
        internal PdfDictionary Trailer { get; }

        internal RewriteContext(PdfDocument document,
            IReadOnlyDictionary<int, PdfObject>? replacements = null, bool dropUnreadable = false,
            bool omitNullEntries = false)
        {
            // An entry that points at the wrong place still reads as in use, so every entry is read
            // before any reference is normalized. One that cannot be read leaves the output as a
            // recorded repair, and what names it is repaired like any other reference to nothing.
            var unreadable = new HashSet<int>();
            // Content that recovery finds behind a reference the table does not honor keeps a number of its own.
            var recovered = new Dictionary<(int Number, int Generation), PdfIndirectReference>();
            int highestNumber = document.CrossReferences.Keys.DefaultIfEmpty(0).Max();
            if (document.CrossReferences.MergedTrailer.TryGetValue(SizeName, out PdfObject sizeValue)
                && sizeValue is PdfInteger declaredSize && declaredSize.Value is > 0 and <= int.MaxValue)
                highestNumber = Math.Max(highestNumber, (int)declaredSize.Value - 1);
            int recoveryDepth = 0;
            var readable = new List<(int ObjectNumber, int Generation, PdfObject Original)>();
            foreach (PdfCrossReferenceEntry entry in document.CrossReferences.Values
                .Where(entry => entry.Type is PdfCrossReferenceEntryType.InUse or PdfCrossReferenceEntryType.Compressed)
                .OrderBy(entry => entry.ObjectNumber))
            {
                int generation = entry.Type == PdfCrossReferenceEntryType.InUse ? entry.Field2 : 0;
                try { readable.Add((entry.ObjectNumber, generation, document.Resolve(entry.ObjectNumber))); }
                catch (Exception error) when (dropUnreadable && PdfReaderDamage.Is(error))
                {
                    unreadable.Add(entry.ObjectNumber);
                    Repairs.Add(new(entry.ObjectNumber, generation, "", entry.ObjectNumber, generation,
                        PdfReferenceRepairReason.Missing, PdfReferenceRepairAction.ReplaceWithNull));
                }
            }
            foreach ((int objectNumber, int generation, PdfObject original) in readable)
            {
                if (IsObsoleteStructuralObject(document, original))
                {
                    _source.Add((objectNumber, generation), original);
                    continue;
                }
                PdfObject replacement = replacements?.GetValueOrDefault(objectNumber) ?? original;
                // Normalize builds a repair path for every key and index it visits. Almost no object
                // holds a dangling reference, so a cheap scan decides first and the paths are only
                // built for objects that will record a repair.
                PdfObject normalized = ContainsNullReference(replacement, 0)
                    ? Normalize(replacement, objectNumber, generation, "", 0)
                    : replacement;
                if (!ReferenceEquals(original, normalized)) _containers[original] = normalized;
                _source.Add((objectNumber, generation), normalized);
                Objects.Add(new WritableObject(objectNumber, generation, normalized));
            }
            var trailer = new List<KeyValuePair<PdfName, PdfObject>>();
            foreach (var entry in document.CrossReferences.MergedTrailer)
            {
                if (entry.Key.Equals(RootName) || entry.Key.Equals(EncryptName) || entry.Key.Equals(IdName))
                {
                    // A catalog the table does not list is the one the viewer opens, so it is kept too.
                    bool unlisted = entry.Key.Equals(RootName) && IsNullReference(entry.Value, out _);
                    trailer.Add(unlisted && KeepRecovered(entry.Value) is { } keptRoot ? new(entry.Key, keptRoot) : entry);
                    continue;
                }
                string path = Encoding.Latin1.GetString(PdfObjectWriter.Write(entry.Key));
                if (IsNullReference(entry.Value, out PdfReferenceRepairReason reason))
                {
                    if (KeepRecovered(entry.Value) is { } kept) trailer.Add(new(entry.Key, kept));
                    else Record(entry.Value, null, null, path, reason, PdfReferenceRepairAction.RemoveDictionaryEntry);
                    continue;
                }
                trailer.Add(new(entry.Key, Normalize(entry.Value, null, null, path, 0)));
            }
            Trailer = new PdfDictionary(trailer);

            PdfObject Normalize(PdfObject value, int? owner, int? generation, string path, int depth)
            {
                if (depth > 256)
                    throw new NotSupportedException("The reference normalization graph is too deeply nested.");
                if (IsNullReference(value, out PdfReferenceRepairReason reason))
                {
                    if (KeepRecovered(value) is { } kept) return kept;
                    Record(value, owner, generation, path, reason, PdfReferenceRepairAction.ReplaceWithNull);
                    return PdfNull.Instance;
                }
                if (value is PdfArray array)
                {
                    PdfObject[] items = array.Select((item, index) =>
                        Normalize(item, owner, generation, path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]", depth + 1)).ToArray();
                    return items.Where((item, index) => !ReferenceEquals(item, array[index])).Any()
                        ? Remember(value, new PdfArray(items)) : value;
                }
                if (value is PdfStream stream)
                {
                    var streamDictionary = (PdfDictionary)Normalize(stream.Dictionary, owner, generation, path, depth + 1);
                    return ReferenceEquals(streamDictionary, stream.Dictionary) ? value
                        : Remember(value, PdfStream.FromOwnedData(streamDictionary, stream.EncodedData));
                }
                if (value is not PdfDictionary dictionary) return value;
                var entries = new List<KeyValuePair<PdfName, PdfObject>>();
                bool changed = false;
                foreach (var entry in dictionary)
                {
                    string child = path + Encoding.Latin1.GetString(PdfObjectWriter.Write(entry.Key));
                    if (IsNullReference(entry.Value, out reason))
                    {
                        if (KeepRecovered(entry.Value) is { } kept) entries.Add(new(entry.Key, kept));
                        else Record(entry.Value, owner, generation, child, reason, PdfReferenceRepairAction.RemoveDictionaryEntry);
                        changed = true;
                    }
                    else
                    {
                        PdfObject normalized = Normalize(entry.Value, owner, generation, child, depth + 1);
                        changed |= !ReferenceEquals(normalized, entry.Value);
                        entries.Add(new(entry.Key, normalized));
                    }
                }
                return changed ? Remember(value, new PdfDictionary(entries)) : value;
            }

            // Visits the same nodes in the same order as Normalize and applies the same depth limit,
            // so it throws exactly where Normalize would and returns false only when Normalize
            // would return the object unchanged.
            bool ContainsNullReference(PdfObject value, int depth)
            {
                if (depth > 256)
                    throw new NotSupportedException("The reference normalization graph is too deeply nested.");
                if (IsNullReference(value, out _)) return true;
                if (value is PdfArray array)
                {
                    foreach (PdfObject item in array)
                        if (ContainsNullReference(item, depth + 1)) return true;
                    return false;
                }
                if (value is PdfStream stream) return ContainsNullReference(stream.Dictionary, depth + 1);
                if (value is not PdfDictionary dictionary) return false;
                foreach (var entry in dictionary)
                {
                    if (IsNullReference(entry.Value, out _)) return true;
                    if (ContainsNullReference(entry.Value, depth + 1)) return true;
                }
                return false;
            }

            PdfObject Remember(PdfObject original, PdfObject normalized)
            {
                _containers[original] = normalized;
                return normalized;
            }

            bool IsNullReference(PdfObject value, out PdfReferenceRepairReason reason)
            {
                reason = PdfReferenceRepairReason.Missing;
                if (value is not PdfIndirectReference reference) return false;
                if (unreadable.Contains(reference.ObjectNumber)) return true;
                if (document.CrossReferences.TryGetValue(reference.ObjectNumber, out PdfCrossReferenceEntry entry))
                {
                    if (entry.Type is PdfCrossReferenceEntryType.InUse or PdfCrossReferenceEntryType.Compressed)
                    {
                        int current = entry.Type == PdfCrossReferenceEntryType.InUse ? entry.Field2 : 0;
                        if (reference.Generation == current)
                            return omitNullEntries && document.Resolve(reference) is PdfNull;
                        reason = PdfReferenceRepairReason.StaleGeneration;
                    }
                    else reason = PdfReferenceRepairReason.Free;
                }
                return true;
            }

            // What the viewer shows behind a reference the table does not honor, or null when it shows
            // nothing. The object the table lists under another generation is that object. Content the
            // table does not list at all is written under a number past every listed one, so a rewrite
            // keeps what recovery found rather than erasing it.
            PdfIndirectReference? KeepRecovered(PdfObject value)
            {
                if (value is not PdfIndirectReference reference || !document.UsesCompatibilityRecovery
                    || unreadable.Contains(reference.ObjectNumber)) return null;
                var key = (reference.ObjectNumber, reference.Generation);
                if (recovered.TryGetValue(key, out PdfIndirectReference? known)) return known;
                PdfObject content = document.Resolve(reference);
                if (content is PdfNull) return null;
                if (document.CrossReferences.TryGetValue(reference.ObjectNumber, out PdfCrossReferenceEntry entry)
                    && entry.Type is PdfCrossReferenceEntryType.InUse or PdfCrossReferenceEntryType.Compressed
                    && ReferenceEquals(content, document.Resolve(reference.ObjectNumber)))
                    return recovered[key] = new PdfIndirectReference(reference.ObjectNumber,
                        entry.Type == PdfCrossReferenceEntryType.InUse ? entry.Field2 : 0);
                if (recoveryDepth >= 256)
                    throw new NotSupportedException("The reference normalization graph is too deeply nested.");
                int number = checked(++highestNumber);
                var keptReference = recovered[key] = new PdfIndirectReference(number, 0);
                recoveryDepth++;
                PdfObject normalized = ContainsNullReference(content, 0)
                    ? Normalize(content, number, 0, "", 0) : content;
                recoveryDepth--;
                if (!ReferenceEquals(content, normalized)) _containers[content] = normalized;
                _source.Add((number, 0), normalized);
                Objects.Add(new WritableObject(number, 0, normalized));
                return keptReference;
            }

            void Record(PdfObject value, int? owner, int? generation, string path,
                PdfReferenceRepairReason reason, PdfReferenceRepairAction action)
            {
                var reference = (PdfIndirectReference)value;
                Repairs.Add(new(owner, generation, path, reference.ObjectNumber, reference.Generation, reason, action));
            }
        }

        internal PdfObject Resolve(PdfIndirectReference reference) =>
            _source.TryGetValue((reference.ObjectNumber, reference.Generation), out PdfObject? value)
                ? value : throw new InvalidOperationException("The normalized source graph contains a stale reference.");

        internal PdfObject Container(PdfObject value) => _containers.GetValueOrDefault(value, value);
    }

    private sealed record WritableObject(int ObjectNumber, int Generation, PdfObject Value);
    private sealed record WrittenOffset(int ObjectNumber, int Generation, int Offset);
    private sealed record ObjectStreamChunk(int ObjectNumber, IReadOnlyList<WritableObject> Objects);
    private sealed record ResolvedChain(
        PdfObject Value,
        IReadOnlyList<(int ObjectNumber, int Generation)> Identities,
        PdfIndirectReference? FinalReference);
}

/// <summary>Remembers resource fingerprints by object, so a resource many pages list is read only once.</summary>
internal sealed class PdfResourceFingerprints
{
    private readonly Dictionary<PdfObject, string> _known = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets how many fingerprints were worked out rather than remembered.</summary>
    internal int Computed => _known.Count;

    /// <summary>Gets the fingerprint of a resolved resource.</summary>
    internal string Of(PdfObject value)
    {
        if (!_known.TryGetValue(value, out string? fingerprint))
            _known[value] = fingerprint = PdfDocumentWriter.ResourceFingerprint(value);
        return fingerprint;
    }
}
