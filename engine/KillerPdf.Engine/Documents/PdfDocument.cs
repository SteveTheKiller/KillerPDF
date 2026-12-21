using System.Globalization;
using KillerPdf.Engine.CrossReference;
using KillerPdf.Engine.Filters;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;
using KillerPdf.Engine.Syntax;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Writing;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace KillerPdf.Engine.Documents;

/// <summary>
/// A parsed PDF file whose indirect objects are loaded lazily through its merged cross-reference
/// table. Compressed objects are decoded and cached by object stream.
/// Concurrent readers share synchronized lazy object loading and cached object identities.
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>Maximum number of compressed members accepted in one object stream.</summary>
    public const int MaximumObjectsPerObjectStream = 1_000_000;
    private const int MaximumCachedAbsentObjectHeaders = 4096;

    private static readonly PdfName TypeName = new("Type"u8);
    private static readonly PdfName ObjectStreamTypeName = new("ObjStm"u8);
    private static readonly PdfName ObjectCountName = new("N"u8);
    private static readonly PdfName FirstObjectOffsetName = new("First"u8);

    private readonly ReadOnlyMemory<byte> _source;
    private readonly bool _compatibilityRecovery;
    // Sibling renderers share this document. Keep lazy caches and the recursion set under
    // one reentrant lock so concurrent loads cannot be mistaken for reference cycles.
    private readonly Lock _objectResolutionSync = new();
    private readonly Dictionary<int, PdfObject> _objects = [];
    private readonly Dictionary<int, ObjectStreamContents> _objectStreams = [];
    // Object streams recovery already failed to read. Each lookup into one used to decode and
    // parse it again, so a file with many entries in a broken stream cost one full inflate apiece.
    private readonly HashSet<int> _brokenObjectStreams = [];
    private const int MaximumResolveDepth = 64;
    private readonly HashSet<int> _resolving = [];
    private readonly HashSet<(int Number, int Generation)> _absentObjectHeaders = [];
    private PdfStandardSecurityHandler? _security;
    private PdfDictionary? _securityDictionary;
    private PdfStandardSecurityHandler? _unencryptedPageGuard;
    private bool _checkedPageEncryption;
    private int? _encryptionObjectNumber;
    private Exception? _lastReadFailure;
    private HashSet<int> _encryptionBootstrapObjectNumbers = [];

    private PdfDocument(ReadOnlyMemory<byte> source, PdfCrossReferenceTable crossReferences,
        bool compatibilityRecovery = false)
    {
        _source = source;
        CrossReferences = crossReferences;
        _compatibilityRecovery = compatibilityRecovery;
    }

    /// <summary>Gets the merged cross-reference revision table.</summary>
    public PdfCrossReferenceTable CrossReferences { get; private set; }
    /// <summary>Gets the parsed PDF header.</summary>
    public PdfHeader Header => CrossReferences.Header;
    /// <summary>Gets the newest revision trailer dictionary.</summary>
    public PdfDictionary Trailer => CrossReferences.LatestTrailer;
    internal ReadOnlyMemory<byte> Source => _source;
    internal bool UsesCompatibilityRecovery => _compatibilityRecovery;

    // Objects are read when something first asks for them, so in an operation over several documents
    // this tells which one a failure came from.
    internal bool RaisedWhileReading(Exception failure)
    {
        for (Exception? current = failure; current is not null; current = current.InnerException)
            if (ReferenceEquals(current, _lastReadFailure)) return true;
        return false;
    }

    internal byte[] DecodeStream(PdfStream stream,
        int maximumDecodedBytes = PdfStreamDecoder.DefaultMaximumDecodedBytes)
    {
        _unencryptedPageGuard?.EnsureUnencryptedStream(stream, Resolve);
        return _compatibilityRecovery
            ? PdfStreamDecoder.DecodeWithCompatibilityRecovery(
                stream, Resolve, maximumDecodedBytes)
            : PdfStreamDecoder.Decode(stream, Resolve, maximumDecodedBytes);
    }
    internal Stream OpenContentStream(PdfStream stream, int maximumBufferedBytes)
    {
        _unencryptedPageGuard?.EnsureUnencryptedStream(stream, Resolve);
        return PdfStreamDecoder.OpenContentStream(stream, Resolve,
            maximumBufferedBytes, _compatibilityRecovery);
    }

    internal byte[] DecodeImageSamples(PdfStream stream, int maximumDecodedBytes, int expectedBytes)
    {
        _unencryptedPageGuard?.EnsureUnencryptedStream(stream, Resolve);
        return PdfStreamDecoder.DecodeImageSamples(stream, Resolve, maximumDecodedBytes,
            expectedBytes, _compatibilityRecovery);
    }

    internal byte[] DecodeFontStream(PdfStream stream, int expectedBytes)
    {
        _unencryptedPageGuard?.EnsureUnencryptedStream(stream, Resolve);
        return PdfStreamDecoder.DecodeKnownLengthStream(stream, Resolve, 32 * 1024 * 1024,
            expectedBytes, _compatibilityRecovery, 16 * 1024);
    }

    internal JpegDecodedImage DecodeJpegImage(
        PdfStream stream, int maximumDecodedBytes, int reduction,
        IPdfJpegDecoder? jpegDecoder = null)
    {
        _unencryptedPageGuard?.EnsureUnencryptedStream(stream, Resolve);
        return PdfStreamDecoder.DecodeJpegImage(
            stream, Resolve, maximumDecodedBytes, reduction, _compatibilityRecovery,
            jpegDecoder);
    }
    /// <summary>Gets whether the document declares an encryption security handler.</summary>
    public bool IsEncrypted => CrossReferences.TryGetTrailerValue(new PdfName("Encrypt"u8), out _);
    /// <summary>Gets whether encrypted objects are available in decrypted form.</summary>
    public bool IsDecrypted => !IsEncrypted || _security is not null;
    /// <summary>
    /// Gets whether the document is authenticated or its default page strings and streams
    /// are unencrypted. Explicitly encrypted streams and embedded files can still require authentication.
    /// </summary>
    public bool CanReadPageContent
    {
        get
        {
            using var scope = _objectResolutionSync.EnterScope();
            if (IsDecrypted) return true;
            if (!_checkedPageEncryption)
            {
                _checkedPageEncryption = true;
                try
                {
                    CrossReferences.TryGetTrailerValue(new PdfName("Encrypt"u8), out PdfObject? value);
                    PdfDictionary encryption = ResolveEncryptionValue(value!, out _);
                    _unencryptedPageGuard = PdfStandardSecurityHandler.CreateUnencryptedPageGuard(
                        ResolveEncryptionDependencies(encryption));
                }
                catch (Exception exception) when (exception is InvalidOperationException
                    or NotSupportedException or FormatException)
                {
                    return false;
                }
            }
            return _unencryptedPageGuard is not null;
        }
    }
    /// <summary>
    /// The password role that authenticated this document, or <see cref="PdfPasswordAuthenticationRole.None"/>
    /// when the document is unencrypted or has not been authenticated.
    /// </summary>
    public PdfPasswordAuthenticationRole PasswordAuthenticationRole =>
        _security?.AuthenticationRole ?? PdfPasswordAuthenticationRole.None;
    /// <summary>Gets whether compatibility opening authenticated an unnormalized Unicode password.</summary>
    public bool RecoveredUnnormalizedPassword => _security?.RecoveredUnnormalizedPassword ?? false;
    /// <summary>
    /// The authenticated Standard Security permission flags, or <see langword="null"/> when the
    /// document is unencrypted or has not been authenticated.
    /// </summary>
    public PdfDocumentPermissions? DeclaredPermissions => _security?.Permissions;

    /// <summary>
    /// Takes what this authenticated document needs to be written again under its own encryption, or
    /// null when it carries no encryption or has not been authenticated.
    /// </summary>
    public PdfEncryptionSnapshot? CaptureEncryption()
    {
        if (_security is null || _securityDictionary is null) return null;
        PdfArray? identifiers = CrossReferences.TryGetTrailerValue(new PdfName("ID"u8), out PdfObject? value)
            ? value as PdfArray : null;
        return new PdfEncryptionSnapshot(_security, _securityDictionary, identifiers, Header.Version,
            _compatibilityRecovery);
    }

    /// <summary>Authenticates this parsed document in place, so one parse serves the password check
    /// and the read that follows. Throws when the password opens nothing.</summary>
    public void Authenticate(string password) => AuthenticatePassword(this, password);

    /// <summary>
    /// Opens bytes under encryption held from an earlier authentication, with no password. The bytes
    /// must carry the same encryption the snapshot was taken from.
    /// </summary>
    public static PdfDocument OpenWithEncryption(ReadOnlyMemory<byte> source, PdfEncryptionSnapshot encryption)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        PdfDocument document = OpenWithCompatibilityRecovery(source);
        if (!document.CrossReferences.TryGetTrailerValue(new PdfName("Encrypt"u8), out PdfObject? value))
            throw new InvalidOperationException("The PDF carries no encryption.");
        PdfDictionary dictionary = document.ResolveEncryptionValue(value, out int? number);
        if (!SameEncryptionKeyMaterial(dictionary, encryption.Dictionary))
            throw new InvalidOperationException("The PDF is not encrypted the way it was when it opened.");
        document._encryptionObjectNumber = number;
        document._security = encryption.Handler;
        document._securityDictionary = encryption.Dictionary;
        document._objects.Clear();
        document._objectStreams.Clear();
        document._brokenObjectStreams.Clear();
        document.InvalidatePageReads();
        return document;
    }

    private static bool SameEncryptionKeyMaterial(PdfDictionary left, PdfDictionary right)
    {
        foreach (PdfName name in new[] { new PdfName("O"u8), new PdfName("U"u8), new PdfName("Recipients"u8) })
        {
            bool inLeft = left.TryGetValue(name, out PdfObject? first);
            bool inRight = right.TryGetValue(name, out PdfObject? second);
            if (inLeft != inRight) return false;
            if (inLeft && !PdfObjectWriter.Write(first!).AsSpan().SequenceEqual(PdfObjectWriter.Write(second!)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Reads the permissions the Standard security handler declares without authenticating, since
    /// they are stored in the clear. Returns null for a document with no encryption or with another handler.
    /// </summary>
    public PdfDocumentPermissions? ReadDeclaredPermissionsWithoutPassword()
    {
        if (!CrossReferences.TryGetTrailerValue(new PdfName("Encrypt"u8), out PdfObject? encryptionValue))
            return null;
        PdfDictionary encryption = ResolveEncryptionValue(encryptionValue, out _);
        return PdfStandardSecurityHandler.ReadDeclaredPermissions(encryption, _compatibilityRecovery);
    }
    internal int? EncryptionObjectNumber => _encryptionObjectNumber;
    internal IReadOnlySet<int> EncryptionBootstrapObjectNumbers =>
        _encryptionBootstrapObjectNumbers;
    internal PdfObject EncryptObject(
        int objectNumber, PdfObject value,
        Func<PdfIndirectReference, PdfObject>? resolve = null) =>
        _security is not null && objectNumber != _encryptionObjectNumber
            ? _security.Encrypt(value, objectNumber,
                CrossReferences.TryGetValue(objectNumber, out PdfCrossReferenceEntry entry)
                    && entry.Type == PdfCrossReferenceEntryType.InUse ? entry.Field2 : 0,
                resolve ?? Resolve)
            : value;

    /// <summary>Opens and validates an unencrypted PDF from memory.</summary>
    public static PdfDocument Open(ReadOnlyMemory<byte> source) =>
        // Own the bytes so lazy resolution cannot observe caller mutations after validation.
        OpenOwned(source.ToArray());

    private static PdfDocument OpenOwned(byte[] ownedSource)
    {
        var document = new PdfDocument(ownedSource, PdfCrossReferenceTable.Read(ownedSource));
        if (!document.IsEncrypted && PdfSecurityIndicators.NamesSecurityHandler(ownedSource) && document.PagesReadAsCiphertext())
            throw new PdfLostEncryptionException();
        return document;
    }

    // The first page with content decides. Ciphertext fails to decode, reads as runs of high bytes that
    // are no content operator, or reads as nothing at all when it begins with a percent sign, because a
    // comment runs to the end of its line; then binary bytes follow the sign. A page of whitespace or
    // of authored comments, or a file with no page content, proves nothing. The caller asks only when
    // the bytes name a security handler.
    private bool PagesReadAsCiphertext()
    {
        try
        {
            var reader = new PdfPageContentReader(this);
            for (int pageIndex = 0; pageIndex < reader.PageCount; pageIndex++)
            {
                IReadOnlyList<PdfContentInstruction> instructions = reader.ReadInstructions(pageIndex);
                if (instructions.Count != 0)
                    return instructions.Count(instruction => PdfContentOperators.IsKnown(instruction.Operator)) * 2
                        <= instructions.Count;
                if (reader.HidesBinaryInAComment(pageIndex)) return true;
            }
            return false;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return true; }
    }

    /// <summary>
    /// Opens a PDF using bounded compatibility recoveries for malformed files accepted by
    /// mainstream viewers. Strict parsing remains the default through <see cref="Open(ReadOnlyMemory{byte})"/>.
    /// </summary>
    public static PdfDocument OpenWithCompatibilityRecovery(ReadOnlyMemory<byte> source)
    {
        byte[] ownedSource = source.ToArray();
        return new PdfDocument(ownedSource,
            PdfCrossReferenceTable.Read(ownedSource, compatibilityRecovery: true),
            compatibilityRecovery: true);
    }

    /// <summary>Opens and authenticates a password-encrypted PDF.</summary>
    public static PdfDocument Open(ReadOnlyMemory<byte> source, string password)
    {
        PdfDocument document = Open(source);
        return AuthenticatePassword(document, password);
    }

    /// <summary>
    /// Opens and authenticates a password-encrypted PDF using bounded compatibility recoveries.
    /// </summary>
    public static PdfDocument OpenWithCompatibilityRecovery(
        ReadOnlyMemory<byte> source, string password)
    {
        PdfDocument document = OpenWithCompatibilityRecovery(source);
        return AuthenticatePassword(document, password);
    }

    /// <summary>
    /// Opens the remaining bytes of a readable stream into document-owned memory.
    /// The stream remains open and is consumed from its current position.
    /// </summary>
    public static PdfDocument Open(Stream source) => OpenOwned(ReadSource(source));

    /// <summary>
    /// Opens the remaining stream bytes using bounded compatibility recovery.
    /// The document owns its bytes; the caller retains ownership of the stream.
    /// </summary>
    public static PdfDocument OpenWithCompatibilityRecovery(Stream source)
    {
        byte[] ownedSource = ReadSource(source);
        return new PdfDocument(ownedSource,
            PdfCrossReferenceTable.Read(ownedSource, compatibilityRecovery: true),
            compatibilityRecovery: true);
    }

    /// <summary>Opens and authenticates the remaining stream bytes, leaving the stream open.</summary>
    public static PdfDocument Open(Stream source, string password) =>
        AuthenticatePassword(Open(source), password);

    /// <summary>
    /// Opens and authenticates the remaining stream bytes using compatibility recovery,
    /// leaving the stream open.
    /// </summary>
    public static PdfDocument OpenWithCompatibilityRecovery(Stream source, string password) =>
        AuthenticatePassword(OpenWithCompatibilityRecovery(source), password);

    private static byte[] ReadSource(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead) throw new ArgumentException("The PDF source must be readable.", nameof(source));
        if (source.CanSeek)
        {
            long remaining = source.Length - source.Position;
            if (remaining < 0 || remaining > Array.MaxLength)
                throw new IOException("The PDF source length is outside the supported in-memory range.");
            byte[] bytes = new byte[(int)remaining];
            source.ReadExactly(bytes);
            return bytes;
        }

        using var output = new MemoryStream();
        byte[] buffer = new byte[81_920];
        int read;
        while ((read = source.Read(buffer)) != 0)
        {
            if (output.Length + read > Array.MaxLength)
                throw new IOException("The PDF source length is outside the supported in-memory range.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static PdfDocument AuthenticatePassword(PdfDocument document, string password)
    {
        if (!document.CrossReferences.TryGetTrailerValue(
                new PdfName("Encrypt"u8), out PdfObject? encryptionValue))
            return document;
        PdfDictionary encryption = document.ResolveEncryptionValue(
            encryptionValue, out int? encryptionObjectNumber);
        document._encryptionObjectNumber = encryptionObjectNumber;
        ReadOnlyMemory<byte> permanentIdentifier = ReadOnlyMemory<byte>.Empty;
        if (document.CrossReferences.TryGetTrailerValue(new PdfName("ID"u8), out PdfObject? idValue)
            && idValue is PdfArray { Count: > 0 } identifiers
            && identifiers[0] is PdfString identifier)
            permanentIdentifier = identifier.Bytes;
        PdfDictionary resolved = document.ResolveEncryptionDependencies(encryption);
        document._security = PdfStandardSecurityHandler.Create(
            resolved, password, permanentIdentifier, document._compatibilityRecovery);
        document._securityDictionary = resolved;
        document._objects.Clear();
        document._objectStreams.Clear();
        document._brokenObjectStreams.Clear();
        document.InvalidatePageReads();
        return document;
    }

    /// <summary>Opens and authenticates a certificate-recipient encrypted PDF.</summary>
    public static PdfDocument Open(ReadOnlyMemory<byte> source, X509Certificate2 recipient)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        PdfDocument document = Open(source);
        return AuthenticateCertificate(document, recipient);
    }

    /// <summary>
    /// Opens and authenticates a certificate-recipient encrypted PDF using bounded
    /// compatibility recoveries.
    /// </summary>
    public static PdfDocument OpenWithCompatibilityRecovery(
        ReadOnlyMemory<byte> source, X509Certificate2 recipient)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        PdfDocument document = OpenWithCompatibilityRecovery(source);
        return AuthenticateCertificate(document, recipient);
    }

    /// <summary>
    /// As above, with the recipient's private key held outside the certificate, such as on a smart card that decrypts
    /// but never gives the key up. <paramref name="recipientKey"/> is asked only once a recipient block addressed to the
    /// certificate is found, since getting a card's key can ask for its PIN. The caller owns the key it returns and
    /// disposes it after this call; the engine never disposes it.
    /// </summary>
    public static PdfDocument OpenWithCompatibilityRecovery(
        ReadOnlyMemory<byte> source, X509Certificate2 recipient, Func<RSA?> recipientKey)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(recipientKey);
        PdfDocument document = OpenWithCompatibilityRecovery(source);
        return AuthenticateCertificate(document, recipient, recipientKey);
    }

    private static PdfDocument AuthenticateCertificate(
        PdfDocument document, X509Certificate2 recipient, Func<RSA?>? recipientKey = null)
    {
        if (!document.CrossReferences.TryGetTrailerValue(
                new PdfName("Encrypt"u8), out PdfObject? encryptionValue))
            return document;
        PdfDictionary encryption = document.ResolveEncryptionValue(
            encryptionValue, out int? encryptionObjectNumber);
        document._encryptionObjectNumber = encryptionObjectNumber;
        PdfDictionary resolved = document.ResolveEncryptionDependencies(encryption);
        document._security = PdfStandardSecurityHandler.CreateCertificate(resolved, recipient, recipientKey);
        document._securityDictionary = resolved;
        document._objects.Clear();
        document._objectStreams.Clear();
        document._brokenObjectStreams.Clear();
        document.InvalidatePageReads();
        return document;
    }

    private PdfDictionary ResolveEncryptionValue(
        PdfObject encryptionValue, out int? encryptionObjectNumber)
    {
        if (encryptionValue is PdfDictionary direct && _compatibilityRecovery)
        {
            encryptionObjectNumber = null;
            _encryptionBootstrapObjectNumbers = [];
            return direct;
        }
        PdfIndirectReference encryptionReference = encryptionValue as PdfIndirectReference
            ?? throw new InvalidOperationException("The trailer /Encrypt value is not indirect.");
        (PdfDictionary dictionary, int objectNumber) =
            ResolveEncryptionDictionary(encryptionReference);
        encryptionObjectNumber = objectNumber;
        return dictionary;
    }

    private PdfDictionary ResolveEncryptionDependencies(PdfDictionary encryption)
    {
        if (!encryption.TryGetValue(new PdfName("CF"u8), out PdfObject? filtersValue))
            return encryption;
        PdfObject resolved = filtersValue is PdfIndirectReference filtersReference
            ? Resolve(filtersReference) : filtersValue;
        if (resolved is not PdfDictionary filters)
            throw new InvalidOperationException(
                "The encryption /CF reference does not resolve to a dictionary.");
        var resolvedFilters = new PdfDictionary(filters.Select(entry =>
            entry.Value is PdfIndirectReference reference
                ? new KeyValuePair<PdfName, PdfObject>(entry.Key, Resolve(reference))
                : entry));
        return new PdfDictionary(encryption.Select(entry =>
            entry.Key.Equals(new PdfName("CF"u8))
                ? new KeyValuePair<PdfName, PdfObject>(entry.Key, resolvedFilters)
                : entry));
    }

    private (PdfDictionary Dictionary, int ObjectNumber) ResolveEncryptionDictionary(
        PdfIndirectReference reference)
    {
        PdfObject value = reference;
        int dictionaryObjectNumber = reference.ObjectNumber;
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        for (int depth = 0; value is PdfIndirectReference current; depth++)
        {
            if (depth >= 32)
                throw new InvalidOperationException(
                    "The trailer /Encrypt indirect chain is too deep.");
            if (!visited.Add((current.ObjectNumber, current.Generation)))
                throw new InvalidOperationException(
                    "The trailer /Encrypt indirect chain contains a cycle.");
            dictionaryObjectNumber = current.ObjectNumber;
            value = Resolve(current);
        }
        _encryptionBootstrapObjectNumbers = [.. visited.Select(identity => identity.ObjectNumber)];
        return value is PdfDictionary dictionary
            ? (dictionary, dictionaryObjectNumber)
            : throw new InvalidOperationException(
                "The trailer /Encrypt value is not a dictionary.");
    }

    /// <summary>
    /// Resolves the current cross-reference entry for an object number. Free, absent, and
    /// future xref entry types resolve to the PDF null object.
    /// </summary>
    public PdfObject Resolve(int objectNumber)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(objectNumber);
        if (!CrossReferences.TryGetValue(objectNumber, out PdfCrossReferenceEntry entry))
            return PdfNull.Instance;
        return ResolveEntry(entry);
    }

    /// <summary>
    /// Resolves an indirect reference. A stale generation number resolves to null as required
    /// for a reference that no longer identifies the current in-use object.
    /// </summary>
    public PdfObject Resolve(PdfIndirectReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!CrossReferences.TryGetValue(reference.ObjectNumber, out PdfCrossReferenceEntry entry))
            return ResolveMissingReference(reference);
        if (_compatibilityRecovery
            && entry.Type is PdfCrossReferenceEntryType.Free or PdfCrossReferenceEntryType.Null)
            // A higher free generation records deletion. An object-zero sentinel under
            // another number in a table without object zero is a known malformed layout.
            return entry.Type == PdfCrossReferenceEntryType.Free && entry.Field2 > reference.Generation
                && (entry.Field2 != 65_535 || CrossReferences.AllSections.Any(section => section.ContainsKey(0)))
                ? PdfNull.Instance : ResolveMissingReference(reference);

        int currentGeneration = entry.Type == PdfCrossReferenceEntryType.InUse ? entry.Field2 : 0;
        if (entry.Type is PdfCrossReferenceEntryType.InUse or PdfCrossReferenceEntryType.Compressed
            && reference.Generation != currentGeneration)
        {
            if (!_compatibilityRecovery) return PdfNull.Instance;
            // Mainstream viewers resolve by object number when the generation disagrees,
            // preferring an object whose header matches the reference exactly.
            PdfObject exact = ResolveMissingReference(reference);
            if (exact is not PdfNull) return exact;
        }
        return ResolveEntry(entry);
    }

    private PdfObject ResolveMissingReference(PdfIndirectReference reference)
    {
        if (!_compatibilityRecovery)
            return PdfNull.Instance;

        using var scope = _objectResolutionSync.EnterScope();
        var identity = (reference.ObjectNumber, reference.Generation);
        if (_absentObjectHeaders.Contains(identity)) return PdfNull.Instance;

        byte[] header = Encoding.ASCII.GetBytes(
            $"{reference.ObjectNumber} {reference.Generation} obj");
        ReadOnlySpan<byte> source = _source.Span;
        var candidates = new List<int>();
        int searchStart = 0;
        while (searchStart + header.Length <= source.Length)
        {
            int relative = source[searchStart..].IndexOf(header);
            if (relative < 0)
                break;
            int candidate = searchStart + relative;
            if ((candidate == 0 || IsObjectBoundary(source[candidate - 1]))
                && (candidate + header.Length == source.Length
                    || IsObjectBoundary(source[candidate + header.Length])))
                candidates.Add(candidate);
            searchStart = candidate + 1;
        }

        // Missing headers cannot appear later in the owned immutable source. Parse failures
        // remain retryable because authentication and page recovery can change resolution.
        if (candidates.Count == 0 && _absentObjectHeaders.Count < MaximumCachedAbsentObjectHeaders)
            _absentObjectHeaders.Add(identity);

        for (int index = candidates.Count - 1; index >= 0; index--)
        {
            var recovered = new PdfCrossReferenceEntry(
                reference.ObjectNumber, PdfCrossReferenceEntryType.InUse,
                candidates[index], reference.Generation);
            try
            {
                return ResolveEntry(recovered);
            }
            catch (PdfSyntaxException)
            {
            }
        }
        return PdfNull.Instance;
    }

    private PdfObject ResolveEntry(PdfCrossReferenceEntry entry)
    {
        using var scope = _objectResolutionSync.EnterScope();
        if (entry.Type is PdfCrossReferenceEntryType.Free or PdfCrossReferenceEntryType.Null)
            return PdfNull.Instance;
        if (_objects.TryGetValue(entry.ObjectNumber, out PdfObject? cached))
        {
            if (cached is PdfStream cachedStream && _unencryptedPageGuard is not null)
            {
                if (!_resolving.Add(entry.ObjectNumber))
                    throw Error($"Resolving object {entry.ObjectNumber} forms a cycle", EntryOffset(entry));
                try { _unencryptedPageGuard.EnsureUnencryptedStream(cachedStream, Resolve); }
                finally { _resolving.Remove(entry.ObjectNumber); }
            }
            return cached;
        }
        if (!_resolving.Add(entry.ObjectNumber))
            throw Error($"Resolving object {entry.ObjectNumber} forms a cycle", EntryOffset(entry));

        try
        {
            // Parsing one object only reads another for a stream's /Length or its object stream, so
            // real files stay shallow, and a chain of them would otherwise overflow the stack.
            if (_resolving.Count > MaximumResolveDepth)
                throw Error($"Resolving object {entry.ObjectNumber} is too deeply nested", EntryOffset(entry));
            PdfObject value = entry.Type switch
            {
                PdfCrossReferenceEntryType.InUse => ReadIndirectObject(entry),
                PdfCrossReferenceEntryType.Compressed => ReadCompressedObject(entry),
                _ => PdfNull.Instance
            };
            if (value is PdfStream stream)
                _unencryptedPageGuard?.EnsureUnencryptedStream(stream, Resolve);
            _objects.Add(entry.ObjectNumber, value);
            return value;
        }
        catch (Exception failure)
        {
            _lastReadFailure = failure;
            throw;
        }
        finally
        {
            _resolving.Remove(entry.ObjectNumber);
        }
    }

    private PdfObject ReadIndirectObject(PdfCrossReferenceEntry entry)
    {
        int offset = checked((int)entry.Field1);
        PdfIndirectObject indirect;
        try
        {
            indirect = ParseIndirectObject(offset);
        }
        catch (PdfSyntaxException) when (_compatibilityRecovery)
        {
            int? recoveredOffset = FindIndirectObjectOffset(entry, offset);
            if (recoveredOffset is null) return PdfNull.Instance;
            indirect = ParseIndirectObject(recoveredOffset.Value);
        }
        if (_compatibilityRecovery
            && (indirect.ObjectNumber != entry.ObjectNumber || indirect.Generation != entry.Field2))
        {
            int? matchingOffset = FindIndirectObjectOffset(entry, offset);
            if (matchingOffset is null)
            {
                // The object number matches but the generation does not. Mainstream viewers
                // use the object that is actually at the offset.
                if (indirect.ObjectNumber == entry.ObjectNumber)
                    return _security is not null && entry.ObjectNumber != _encryptionObjectNumber
                        ? _security.Decrypt(indirect.Value, entry.ObjectNumber,
                            indirect.Generation, Resolve)
                        : indirect.Value;
                return PdfNull.Instance;
            }
            indirect = ParseIndirectObject(matchingOffset.Value);
        }
        if (indirect.ObjectNumber != entry.ObjectNumber || indirect.Generation != entry.Field2)
        {
            throw Error(
                $"Cross-reference entry {entry.ObjectNumber} {entry.Field2} points to " +
                $"object {indirect.ObjectNumber} {indirect.Generation}",
                checked((int)entry.Field1));
        }
        return _security is not null && entry.ObjectNumber != _encryptionObjectNumber
            ? _security.Decrypt(
                indirect.Value, entry.ObjectNumber, entry.Field2, Resolve)
            : indirect.Value;

        PdfIndirectObject ParseIndirectObject(int objectOffset) =>
            new PdfObjectParser(_source, objectOffset,
                ResolveStreamLength, _compatibilityRecovery)
            { ShareOwnedStreamData = true }.ParseIndirectObject();
    }

    private int? FindIndirectObjectOffset(PdfCrossReferenceEntry entry, int offset)
    {
        byte[] header = Encoding.ASCII.GetBytes(
            $"{entry.ObjectNumber} {entry.Field2} obj");
        ReadOnlySpan<byte> source = _source.Span;
        int? closest = null;
        long closestDistance = long.MaxValue;
        int searchStart = 0;
        while (searchStart + header.Length <= source.Length)
        {
            int relative = source[searchStart..].IndexOf(header);
            if (relative < 0) break;
            int candidate = searchStart + relative;
            if ((candidate == 0 || IsObjectBoundary(source[candidate - 1]))
                && (candidate + header.Length == source.Length
                    || IsObjectBoundary(source[candidate + header.Length])))
            {
                long distance = Math.Abs((long)candidate - offset);
                if (distance < closestDistance)
                {
                    closest = candidate;
                    closestDistance = distance;
                }
            }
            searchStart = candidate + 1;
        }
        return closest;
    }

    private static bool IsObjectBoundary(byte value) =>
        value is 0 or 9 or 10 or 12 or 13 or 32
            or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']'
            or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    private long ResolveStreamLength(PdfIndirectReference reference)
    {
        PdfObject value = reference;
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        for (int depth = 0; value is PdfIndirectReference current; depth++)
        {
            if (depth >= 32)
                throw Error(
                    $"Stream Length reference {reference.ObjectNumber} {reference.Generation} is too deeply indirect",
                    0);
            if (!visited.Add((current.ObjectNumber, current.Generation)))
                throw Error(
                    $"Stream Length reference {reference.ObjectNumber} {reference.Generation} contains an indirect-reference cycle",
                    0);
            value = Resolve(current);
        }
        if (value is not PdfInteger integer)
            throw Error($"Stream Length reference {reference.ObjectNumber} {reference.Generation} is not an integer", 0);
        return integer.Value;
    }

    private PdfObject ReadCompressedObject(PdfCrossReferenceEntry entry)
    {
        int streamNumber = checked((int)entry.Field1);
        ObjectStreamContents contents;
        if (_compatibilityRecovery && _brokenObjectStreams.Contains(streamNumber))
            return PdfNull.Instance;
        try
        {
            contents = ReadObjectStream(streamNumber);
        }
        catch (Exception exception) when (_compatibilityRecovery
            && exception is PdfSyntaxException or FormatException or PdfFilterException)
        {
            // An unreadable object stream loses its objects, as in mainstream viewers, rather
            // than making the whole document unusable.
            _brokenObjectStreams.Add(streamNumber);
            return PdfNull.Instance;
        }
        if (_compatibilityRecovery && contents.ObjectsByNumber is not null
            && contents.ObjectsByNumber.TryGetValue(entry.ObjectNumber, out PdfObject? recovered))
            return recovered;
        if (entry.Field2 < 0 || entry.Field2 >= contents.OrderedObjects.Count)
            throw Error($"Compressed object {entry.ObjectNumber} has an invalid object-stream index", streamNumber);

        ObjectStreamItem item = contents.OrderedObjects[entry.Field2];
        if (item.ObjectNumber != entry.ObjectNumber)
        {
            throw Error(
                $"Object-stream index {entry.Field2} names object {item.ObjectNumber}, not {entry.ObjectNumber}",
                streamNumber);
        }
        return item.Value;
    }

    private ObjectStreamContents ReadObjectStream(int streamNumber)
    {
        if (_objectStreams.TryGetValue(streamNumber, out ObjectStreamContents? cached))
            return cached;
        if (!CrossReferences.TryGetValue(streamNumber, out PdfCrossReferenceEntry entry)
            || entry.Type != PdfCrossReferenceEntryType.InUse)
            throw Error($"Object stream {streamNumber} is not an uncompressed in-use object", streamNumber);
        if (entry.Field2 != 0)
            throw Error($"Object stream {streamNumber} must have generation 0", EntryOffset(entry));

        PdfObject resolved = ResolveEntry(entry);
        if (resolved is not PdfStream stream)
            throw Error($"Object stream {streamNumber} does not contain a stream", EntryOffset(entry));
        RequireObjectStreamDictionary(stream.Dictionary, EntryOffset(entry));

        int objectCount = RequiredNonNegativeInt(stream.Dictionary, ObjectCountName, EntryOffset(entry));
        if (objectCount > MaximumObjectsPerObjectStream)
            throw Error(
                $"An object stream cannot contain more than {MaximumObjectsPerObjectStream:N0} objects",
                EntryOffset(entry));
        int firstObjectOffset = RequiredNonNegativeInt(stream.Dictionary, FirstObjectOffsetName, EntryOffset(entry));
        byte[] decoded = DecodeStream(stream);
        if (firstObjectOffset > decoded.Length)
            throw Error("Object stream /First points beyond the decoded stream", EntryOffset(entry));

        List<ObjectHeader> headers = ReadObjectHeaders(decoded, objectCount, firstObjectOffset, EntryOffset(entry));
        // Only a header that the current table does not point at needs the older registrations,
        // and collecting them scans every revision, so it waits until such a header appears.
        HashSet<(int ObjectNumber, int Index)>? registeredHeaders = null;
        var items = new List<ObjectStreamItem>(objectCount);
        var objectNumbers = new HashSet<int>();
        bool recoveredIndexes = false;
        for (int index = 0; index < headers.Count; index++)
        {
            ObjectHeader header = headers[index];
            if (!objectNumbers.Add(header.ObjectNumber))
                throw Error($"Object stream contains object {header.ObjectNumber} more than once", EntryOffset(entry));
            if (header.ObjectNumber == streamNumber)
                throw Error(
                    $"Object stream {streamNumber} cannot contain itself",
                    EntryOffset(entry));
            if (!CrossReferences.TryGetValue(header.ObjectNumber,
                    out PdfCrossReferenceEntry compressedEntry))
                throw Error(
                    $"Object stream header entry {index} for object {header.ObjectNumber} " +
                    "has no cross-reference entry",
                    EntryOffset(entry));
            bool isCurrent = compressedEntry.Type == PdfCrossReferenceEntryType.Compressed
                && compressedEntry.Field1 == streamNumber;
            recoveredIndexes |= isCurrent && compressedEntry.Field2 != index;
            if (isCurrent && compressedEntry.Field2 != index && !_compatibilityRecovery)
                throw Error(
                    $"Object stream header entry {index} for object {header.ObjectNumber} " +
                    "does not match its compressed cross-reference entry",
                    EntryOffset(entry));
            bool wasRegistered = isCurrent
                || (registeredHeaders ??= CrossReferences.RegisteredHeadersForCurrentObjectStream(streamNumber))
                    .Contains((header.ObjectNumber, index));
            if (!wasRegistered)
                throw Error(
                    $"Object stream header entry {index} for object {header.ObjectNumber} " +
                    "does not match any compressed cross-reference entry",
                    EntryOffset(entry));

            int start = checked(firstObjectOffset + header.RelativeOffset);
            int end = index + 1 < headers.Count
                ? checked(firstObjectOffset + headers[index + 1].RelativeOffset)
                : decoded.Length;
            if (start >= end || end > decoded.Length)
                throw Error("Object stream offsets do not define non-empty objects in ascending order", EntryOffset(entry));

            PdfObject value = isCurrent
                ? new PdfObjectParser(decoded.AsMemory(start, end - start),
                    allowDuplicateDictionaryKeys: _compatibilityRecovery).ParseSingleObject()
                : PdfNull.Instance;
            items.Add(new ObjectStreamItem(header.ObjectNumber, value));
        }

        var contents = new ObjectStreamContents(items, recoveredIndexes
            ? items.ToDictionary(item => item.ObjectNumber, item => item.Value) : null);
        _objectStreams.Add(streamNumber, contents);
        return contents;
    }

    internal static List<ObjectHeader> ReadObjectHeaders(
        byte[] decoded,
        int objectCount,
        int firstObjectOffset,
        int sourceOffset)
    {
        var tokenizer = new PdfTokenizer(decoded.AsMemory(0, firstObjectOffset));
        var headers = new List<ObjectHeader>(objectCount);
        int previousOffset = -1;
        for (int index = 0; index < objectCount; index++)
        {
            int objectNumber = RequiredHeaderInteger(tokenizer.Read(), "object number", sourceOffset);
            int relativeOffset = RequiredHeaderInteger(tokenizer.Read(), "object offset", sourceOffset);
            if (objectNumber == 0)
                throw Error("Object stream object numbers must be greater than zero", sourceOffset);
            if (relativeOffset <= previousOffset || relativeOffset >= decoded.Length - firstObjectOffset)
                throw Error("Object stream offsets must be ascending and point inside the object data", sourceOffset);
            previousOffset = relativeOffset;
            headers.Add(new ObjectHeader(objectNumber, relativeOffset));
        }

        PdfToken trailing = tokenizer.Read();
        if (trailing.Kind != PdfTokenKind.EndOfInput)
            throw Error("Object stream header contains more entries than /N declares", sourceOffset);
        return headers;
    }

    private void RequireObjectStreamDictionary(PdfDictionary dictionary, int offset)
    {
        if (!dictionary.TryGetValue(TypeName, out PdfObject type)
            || ResolveObjectStreamScalar(type, "Object stream /Type") is not PdfName name
            || !name.Equals(ObjectStreamTypeName))
            throw Error("A compressed object must be stored in a /Type /ObjStm stream", offset);
    }

    private int RequiredNonNegativeInt(PdfDictionary dictionary, PdfName name, int offset)
    {
        if (!dictionary.TryGetValue(name, out PdfObject value)
            || ResolveObjectStreamScalar(value,
                $"Object stream {name}") is not PdfInteger integer
            || integer.Value is < 0 or > int.MaxValue)
            throw Error($"Object stream {name} must be a non-negative 32-bit integer", offset);
        return (int)integer.Value;
    }

    private PdfObject ResolveObjectStreamScalar(PdfObject value, string description)
    {
        var visited = new HashSet<(int ObjectNumber, int Generation)>();
        for (int depth = 0; value is PdfIndirectReference reference; depth++)
        {
            if (depth >= 32)
                throw Error($"{description} is too deeply indirect", 0);
            if (!visited.Add((reference.ObjectNumber, reference.Generation)))
                throw Error($"{description} contains an indirect-reference cycle", 0);
            value = Resolve(reference);
        }
        return value;
    }

    private static int RequiredHeaderInteger(PdfToken token, string description, int sourceOffset)
    {
        if (token.Kind != PdfTokenKind.Integer
            || !int.TryParse(token.Value.Span, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            || value < 0)
            throw Error($"Object stream header {description} must be a non-negative integer", sourceOffset);
        return value;
    }

    private static int EntryOffset(PdfCrossReferenceEntry entry) =>
        entry.Type == PdfCrossReferenceEntryType.InUse ? checked((int)entry.Field1) : 0;

    private static PdfSyntaxException Error(string message, int offset) => new(message, Math.Max(offset, 0));

    internal readonly record struct ObjectHeader(int ObjectNumber, int RelativeOffset);
    private sealed record ObjectStreamItem(int ObjectNumber, PdfObject Value);
    private sealed record ObjectStreamContents(
        IReadOnlyList<ObjectStreamItem> OrderedObjects,
        IReadOnlyDictionary<int, PdfObject>? ObjectsByNumber);
}
