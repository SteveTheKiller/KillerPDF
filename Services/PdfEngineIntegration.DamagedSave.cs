using System;
using System.IO;
using System.Linq;
using KillerPdf.Engine.Syntax;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;
using KillerPdf.Engine.Signing;
using KillerPdf.Engine.Writing;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Filters;

namespace KillerPDF.Services;

/// <summary>What a damaged file carries that a rewrite would silently destroy.</summary>
internal enum DamagedSaveRefusal { Encrypted, Signed, Certified, UsageRights }

/// <summary>
/// Raised instead of rewriting a damaged file that is encrypted, signed, certified or carries
/// usage rights. The text comes from the string table when the app is running and falls back to
/// English for the command line, so the Save failed dialog shows one plain sentence.
/// </summary>
internal sealed class DamagedSaveRefusedException : InvalidOperationException
{
    internal DamagedSaveRefusedException(DamagedSaveRefusal reason) : base(TextFor(reason))
        => Reason = reason;

    internal DamagedSaveRefusal Reason { get; }

    private static string TextFor(DamagedSaveRefusal reason)
    {
        (string key, string english) = reason switch
        {
            DamagedSaveRefusal.Encrypted => ("Str_Save_DamagedEncrypted",
                "This PDF is damaged and password protected, so KillerPDF cannot repair or save it. The original file has not been changed."),
            DamagedSaveRefusal.Signed => ("Str_Save_DamagedSigned",
                "This PDF is damaged and carries a digital signature. Saving would break the signature, so the file was not changed."),
            DamagedSaveRefusal.Certified => ("Str_Save_DamagedCertified",
                "This PDF is damaged and certified by its author. Saving would break the certification, so the file was not changed."),
            _ => ("Str_Save_DamagedUsageRights",
                "This PDF is damaged and carries Reader usage rights. Saving would break them, so the file was not changed.")
        };
        return System.Windows.Application.Current?.TryFindResource(key) as string ?? english;
    }
}

internal static partial class PdfEngineIntegration
{
    /// <summary>
    /// Reports whether a file carries a signed signature field or catalog permissions such as
    /// Reader usage rights, which saving clears.
    /// </summary>
    internal static bool HasSignedSignatures(string path) => SignedUnder(path, null);

    /// <summary>The same answer for a tab's own file, read under the tab's protection.</summary>
    internal static bool HasSignedSignatures(string path, OpenedProtection protection) => SignedUnder(path, protection);

    private static bool SignedUnder(string path, OpenedProtection? protection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] source = File.ReadAllBytes(path);
        // A damaged signed file still carries its signature, so it is read the way the viewer reads it.
        PdfDocument document = OpenForReading(source, protection);
        return ReadsAsSigned(document, source) || FindCatalogPermissions(document, source) is not null;
    }

    /// <summary>The same answer for a file that needs a password, read with that password. A password
    /// that opens nothing answers false, so the caller's own open reports it.</summary>
    internal static bool HasSignedSignatures(string path, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(password);
        byte[] source = File.ReadAllBytes(path);
        PdfDocument document;
        try { document = PdfDocument.OpenWithCompatibilityRecovery(source, password); }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
        return ReadsAsSigned(document, source) || FindCatalogPermissions(document, source) is not null;
    }

    /// <summary>Decides the open of a file whose user password opened it and whose strip failed: true
    /// sends it read-only to the encrypted original under its key, false to a viewing copy. Only a
    /// signed field or a certification makes the writer refuse the viewing copy; Reader usage rights
    /// alone do not, so a Reader-extended form keeps the viewing copy.</summary>
    internal static bool OpensWhereItLies(string path, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(password);
        byte[] source = File.ReadAllBytes(path);
        PdfDocument document;
        try { document = PdfDocument.OpenWithCompatibilityRecovery(source, password); }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
        return ReadsAsSigned(document, source) || FindCatalogPermissions(document, source) == DamagedSaveRefusal.Certified;
    }

    /// <summary>
    /// Refuses a damaged file a rewrite would strip, for the routes that write a new file without
    /// passing through <see cref="RepairHarmlessSaveArtifacts"/>. A healthy file passes, and so
    /// does one that cannot be read at all, which the caller's own open reports.
    /// </summary>
    internal static void ThrowIfDamagedProtected(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] source = File.ReadAllBytes(path);
        PdfDocument recovered;
        try
        {
            _ = PdfDocument.Open(source);
            return;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { }
        try { recovered = PdfDocument.OpenWithCompatibilityRecovery(source); }
        catch (Exception error) when (error is not OutOfMemoryException) { return; }
        if (FindProtectedContent(recovered, source) is DamagedSaveRefusal refusal)
            throw new DamagedSaveRefusedException(refusal);
    }

    // Damage that only one object carries passes the strict open and stops whichever operation first reads that
    // object. The viewer shows such a file without complaint, so an operation must not fail on it. Everything that
    // works on a user's PDF goes through one of the members below. Work that can run again is retried on a mended
    // copy, which costs a healthy file nothing. A copy handed to steps that cannot be retried is read in full first.

    /// <summary>
    /// Runs an edit on a working copy. When damage in the file stops it, <paramref name="restore"/> writes the copy
    /// again as it was, the copy is mended, and the edit runs once more. A signed, certified, usage-rights or
    /// encrypted file is never mended, so its edit fails as it did. The edit can run twice and must start afresh.
    /// What the edit removed leaves the file with it, and the result tells when it could not.
    /// </summary>
    internal static PdfRemovalOutcome EditWorkingCopy(string path, Action<string> restore, Action<string> edit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(restore);
        ArgumentNullException.ThrowIfNull(edit);
        try { return EditAndFinish(path, edit); }
        catch (Exception error) when (IsParserDamage(error))
        {
            // The damage stays the reason the edit failed, even when the copy cannot be written again.
            try { restore(path); }
            catch (Exception restoreError) when (restoreError is not OutOfMemoryException)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            }
            if (!TryMendWorkingCopy(path)) throw;
            return EditAndFinish(path, edit);
        }
    }

    /// <summary>Runs an edit on a file and takes what it removed or replaced out of the file's earlier revisions, so
    /// nobody can read it there. An edit that only added something leaves the file as it wrote it.</summary>
    internal static PdfRemovalOutcome EditAndFinish(string path, Action<string> edit)
    {
        byte[] before = File.ReadAllBytes(path);
        edit(path);
        PdfRemovalOutcome outcome = PdfRevisionConsolidation.FinishEdit(before, File.ReadAllBytes(path), null, out byte[] finished);
        if (outcome == PdfRemovalOutcome.Gone) ReplaceWithBuiltResult(path, finished);
        return outcome;
    }

    /// <summary>Whether saving this working copy from the window takes out what an edit had to leave in it. That save
    /// clears the signatures first, so a signed file loses it too.</summary>
    internal static bool SaveDropsRemovedContent(string path)
    {
        try
        {
            return PdfRevisionConsolidation.TryConsolidate(PdfSignatureInvalidationWriter.ClearSignatureValues(
                PdfDocument.Open(File.ReadAllBytes(path))), null, out _);
        }
        // The edit is done by now, so what stops this check only means the person is told.
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    /// <summary>Runs work that builds something new from a user's PDF, and runs it once more on mended bytes when
    /// damage in the file stops it.</summary>
    internal static T ReadMendingDamage<T>(byte[] source, Func<byte[], T> work)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(work);
        try { return work(source); }
        catch (Exception error) when (IsParserDamage(error))
        {
            byte[] mended = MendBytes(source);
            if (ReferenceEquals(mended, source)) throw;
            return work(mended);
        }
    }

    /// <summary>The bytes to hand to work that reports damage record by record instead of throwing: the same array
    /// when every object reads, else a mended copy.</summary>
    internal static byte[] MendedSource(byte[] source) => EveryObjectReads(source) ? source : MendBytes(source);

    /// <summary>Whether signing this file would sign a mended copy of it instead of its bytes as they are, so the
    /// signer can be told first. A healthy file, and one that is protected and so never mended, sign as they are.</summary>
    internal static bool SigningMends(string path)
    {
        byte[] source = File.ReadAllBytes(path);
        return !ReferenceEquals(MendedSource(source), source);
    }

    /// <summary>Mends a temporary copy some object of which does not read. A healthy copy keeps its bytes, and so
    /// does a protected one.</summary>
    internal static void MendDamagedCopy(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!EveryObjectReads(File.ReadAllBytes(path))) TryMendWorkingCopy(path);
    }

    // The same array comes back when the file is protected or recovery cannot rewrite it.
    private static byte[] MendBytes(byte[] source)
    {
        string path = WorkingCopies.Create("mend");
        try
        {
            File.WriteAllBytes(path, source);
            return TryMendWorkingCopy(path) ? File.ReadAllBytes(path) : source;
        }
        finally { File.Delete(path); }
    }

    private static bool TryMendWorkingCopy(string path, bool throwaway = false)
    {
        try { return TryNormalizeDamagedCopy(path, File.ReadAllBytes(path), throwaway); }
        catch (DamagedSaveRefusedException) { return false; }
    }

    // Reads every object the document reaches, strictly. Objects nothing points at are left out, because damage in
    // them stops no operation. An encrypted file answers true: it cannot be read here, and it is never mended.
    private static bool EveryObjectReads(ReadOnlyMemory<byte> source)
    {
        try { ReadEveryObject(PdfDocument.Open(source)); return true; }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    private static void ReadEveryObject(PdfDocument document, Action<PdfDictionary>? visit = null)
    {
        if (document.IsEncrypted) return;
        var seen = new HashSet<(int, int)>();
        var pending = new Stack<PdfObject>();
        pending.Push(document.Trailer);
        while (pending.TryPop(out PdfObject? value))
        {
            switch (value)
            {
                case PdfIndirectReference reference:
                    if (seen.Add((reference.ObjectNumber, reference.Generation))) pending.Push(document.Resolve(reference));
                    break;
                case PdfStream stream:
                    pending.Push(stream.Dictionary);
                    break;
                case PdfDictionary dictionary:
                    visit?.Invoke(dictionary);
                    foreach (var entry in dictionary) pending.Push(entry.Value);
                    break;
                case PdfArray array:
                    foreach (PdfObject item in array) pending.Push(item);
                    break;
            }
        }
    }

    // Copies pages out of one or more PDFs. The first try opens them as it always has. When damage stops it, every
    // source is read in full on the second try, and one with an object that does not read opens through recovery.
    // The sources are only read, so a signed one is as usable here as any other.
    private static T CopyFromPageSources<T>(Func<Func<ReadOnlyMemory<byte>, PdfDocument>, T> copy)
    {
        try { return copy(OpenPageSource); }
        catch (Exception error) when (IsParserDamage(error)) { return copy(OpenCheckedPageSource); }
    }

    private static PdfDocument OpenCheckedPageSource(ReadOnlyMemory<byte> source)
    {
        PdfDocument document = OpenPageSource(source);
        try { ReadEveryObject(document); return document; }
        catch (Exception strict) when (IsImportFailure(strict)) { return RecoverPageSource(source, strict); }
    }

    // Recovery reads an object it cannot parse as null, and the page copy refuses an entry of the wrong type where an
    // entry that is not there is fine. Such a source is read from a copy without those entries. It is only read, so
    // the signatures the copy loses are lost nowhere else.
    private static PdfDocument WithoutNullEntries(PdfDocument recovered)
    {
        try
        {
            if (recovered.IsEncrypted || !NamesNullObject(recovered)) return recovered;
            return PdfDocument.Open(PdfDocumentWriter.Write(recovered, new PdfDocumentWriteOptions
            {
                ReplaceDanglingReferences = true,
                OmitNullEntries = true,
                AllowSignatureInvalidation = true
            }));
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return recovered; }
    }

    private static bool NamesNullObject(PdfDocument document)
    {
        bool found = false;
        ReadEveryObject(document, dictionary => found = found || dictionary.Any(entry =>
            entry.Value is PdfIndirectReference reference && document.Resolve(reference) is PdfNull));
        return found;
    }

    /// <summary>
    /// Repairs empty outlines and invalid direct crop boxes after serialization. The copy is also mended when any
    /// object in it does not read, unless <paramref name="everyObject"/> is false because the edit that follows
    /// goes through <see cref="EditWorkingCopy"/>.
    /// </summary>
    internal static void RepairHarmlessSaveArtifacts(string path, bool everyObject = true) =>
        RepairSerializedCopy(path, false, everyObject);

    /// <summary>
    /// Readies a temporary copy that feeds a print job or an export and is then deleted. Its output
    /// never stands in for the document, so a damaged signed, certified or usage-rights copy is
    /// normalized instead of refused. An encrypted one is still refused, as its pages cannot be read.
    /// </summary>
    internal static void PrepareThrowawayCopy(string path) => RepairSerializedCopy(path, true, true);

    private static void RepairSerializedCopy(string path, bool throwaway, bool everyObject)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] original = File.ReadAllBytes(path);
        byte[] result;
        // The strict open reads only the trailer, so damage in the catalog or page tree, such as a
        // key named twice (#559), first surfaces when the repair walks them. Both count as damage.
        try { result = PdfSaveSanitizer.RepairHarmlessArtifacts(PdfDocument.Open(original)); }
        catch (Exception error) when (error is not (OutOfMemoryException or DamagedSaveRefusedException))
        {
            if (!TryNormalizeDamagedCopy(path, original, throwaway)) throw;
            original = File.ReadAllBytes(path);
            result = PdfSaveSanitizer.RepairHarmlessArtifacts(PdfDocument.Open(original));
            everyObject = false;
        }
        // The repair walks the catalog and page tree only. A protected copy with damage elsewhere saved before this
        // check existed, so it is left as it is instead of refused.
        if (everyObject && !EveryObjectReads(original) && TryMendWorkingCopy(path, throwaway))
        {
            original = File.ReadAllBytes(path);
            result = PdfSaveSanitizer.RepairHarmlessArtifacts(PdfDocument.Open(original));
        }
        if (result.AsSpan().SequenceEqual(original)) return;
        ReplaceWithBuiltResult(path, result);
    }

    // The viewer opens damaged files through recovery and keeps their bytes, so every way out of
    // the app meets them here. Only this working copy changes: the file is rewritten at save time,
    // never at open. A damaged file with usage rights, a certification, a signature or encryption
    // is refused before anything is written, so the save fails and the original file stays.
    private static bool TryNormalizeDamagedCopy(string path, byte[] source, bool throwaway)
        => TryNormalizeDamagedCopy(path, source,
            recovered => PdfDocumentWriter.Write(recovered, new PdfDocumentWriteOptions
            {
                ReplaceDanglingReferences = true,
                OmitNullEntries = true,
                AllowSignatureInvalidation = throwaway
            }),
            copy => RebuildDocument(copy, copy), throwaway);

    // The writer and the rebuild are parameters so a test can make the writer refuse.
    internal static bool TryNormalizeDamagedCopy(string path, byte[] source,
        Func<PdfDocument, byte[]> write, Action<string> rebuild, bool throwaway = false)
    {
        try
        {
            PdfDocument recovered = PdfDocument.OpenWithCompatibilityRecovery(source);
            if (FindProtectedContent(recovered, source) is DamagedSaveRefusal refusal
                && (!throwaway || refusal == DamagedSaveRefusal.Encrypted))
                throw new DamagedSaveRefusedException(refusal);
            try
            {
                byte[] rewritten = write(recovered);
                // The repair step after this reads the page tree strictly and the rewrite keeps a
                // wrong /Count, so a rewrite that step cannot read goes to the rebuild, which fixes it.
                _ = PdfSaveSanitizer.RepairHarmlessArtifacts(PdfDocument.Open(rewritten));
                ReplaceWithBuiltResult(path, rewritten);
                return true;
            }
            catch (Exception error) when (error is not (OutOfMemoryException or DamagedSaveRefusedException))
            {
                // The rebuild drops signatures and encryption exactly as the writer refused to, so a
                // refusal for either is final. Only an ordinary rewrite failure reaches the rebuild.
                if (WriterProtectedContentRefusal(error) is DamagedSaveRefusal writerRefusal)
                    throw new DamagedSaveRefusedException(writerRefusal);
                rebuild(path);
                // The same walk the rewrite had to pass, so a rebuild the repair cannot read fails here and
                // the caller reports the original error.
                _ = PdfSaveSanitizer.RepairHarmlessArtifacts(PdfDocument.Open(File.ReadAllBytes(path)));
                return true;
            }
        }
        catch (DamagedSaveRefusedException) { throw; }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    // What a rewrite of the recovered file would silently destroy, or null when there is none.
    // Recovery can lose the very entries that say so, so the raw bytes count as evidence too: the
    // encryption dictionary survives a lost trailer, and so does a signature dictionary. They come
    // before the reader because the reader throws on the malformed forms damaged files have.
    private static DamagedSaveRefusal? FindProtectedContent(PdfDocument recovered, ReadOnlyMemory<byte> source)
    {
        ReadOnlySpan<byte> bytes = source.Span;
        if (recovered.IsEncrypted || (PdfSecurityIndicators.NamesEncryption(source) && (HidesEncryption(source) || !ReadsAsPlainText(recovered))))
            return DamagedSaveRefusal.Encrypted;
        if (bytes.IndexOf("/DocMDP"u8) >= 0) return DamagedSaveRefusal.Certified;
        if (bytes.IndexOf("/UR3"u8) >= 0) return DamagedSaveRefusal.UsageRights;
        if (bytes.IndexOf("/ByteRange"u8) >= 0) return DamagedSaveRefusal.Signed;
        if (ReadsAsSigned(recovered, bytes)) return DamagedSaveRefusal.Signed;
        return FindCatalogPermissions(recovered, bytes);
    }

    // A reader failure is no answer about a file whose bytes name a signature: the form around the
    // signature can be malformed while the signature itself is sound.
    private static bool ReadsAsSigned(PdfDocument document, ReadOnlySpan<byte> bytes)
    {
        try { return PdfSignatureReader.Read(document).Any(signature => signature.IsSigned); }
        catch (Exception error) when (error is not OutOfMemoryException) { return NamesSignature(bytes); }
    }

    // A signature dictionary is never inside an object stream, because /ByteRange has to point at
    // its /Contents in the file itself, so what it names can be found in the raw bytes. The other
    // adbe.pkcs7 subfilters, s3 to s5, belong to public-key encryption and say nothing here.
    private static bool NamesSignature(ReadOnlySpan<byte> bytes)
    {
        return bytes.IndexOf("/ByteRange"u8) >= 0 || bytes.IndexOf("/SigFlags"u8) >= 0
            || bytes.IndexOf("/Adobe.PPK"u8) >= 0 || bytes.IndexOf("/adbe.pkcs7.detached"u8) >= 0
            || bytes.IndexOf("/adbe.pkcs7.sha1"u8) >= 0 || bytes.IndexOf("/ETSI."u8) >= 0;
    }

    // Streams and strings are encrypted separately, so a file can lose the one and keep the other.
    private static bool ReadsAsPlainText(PdfDocument recovered) =>
        HasReadablePages(recovered) && !HasEncryptedDates(recovered);

    // A PDF date is plain text, so the document's own dates show whether its strings still are
    // ciphertext. A file without them gives no evidence either way.
    private static bool HasEncryptedDates(PdfDocument recovered)
    {
        try
        {
            if (!recovered.CrossReferences.TryGetTrailerValue(new PdfName("Info"u8), out PdfObject info)
                || ResolveObject(recovered, info) is not PdfDictionary information)
                return false;
            return IsEncryptedDate(recovered, information, new PdfName("CreationDate"u8))
                || IsEncryptedDate(recovered, information, new PdfName("ModDate"u8));
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    private static bool IsEncryptedDate(PdfDocument recovered, PdfDictionary information, PdfName key)
    {
        if (!information.TryGetValue(key, out PdfObject value)
            || ResolveObject(recovered, value) is not PdfString date)
            return false;
        ReadOnlySpan<byte> bytes = date.Bytes.Span;
        return !bytes.StartsWith<byte>([0xFE, 0xFF]) && bytes.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E);
    }

    // Whether the first page with any content reads as page operators. Ciphertext either fails to
    // decode or reads as long runs of high bytes, and a file with nothing to test proves nothing.
    private static bool HasReadablePages(PdfDocument recovered)
    {
        try
        {
            // Keep structural recovery, including repaired page trees, while requiring original
            // content bytes to parse without discarding malformed tokens.
            _ = new PdfPageContentReader(recovered);
            foreach (IReadOnlyList<PdfContentInstruction> instructions in new PlaintextContentProbe(recovered).ReadPages())
            {
                if (instructions.Count == 0) continue;
                return instructions.Count(instruction => PdfContentOperators.IsKnown(instruction.Operator)) * 2
                    > instructions.Count;
            }
            return false;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    // This proof uses existing strict engine decoders without changing the viewer's recovery mode.
    private sealed class PlaintextContentProbe(PdfDocument document)
    {
        private static readonly PdfDictionary Empty = new([]);
        private static PdfName Key(string name) => new(System.Text.Encoding.ASCII.GetBytes(name));

        internal IEnumerable<IReadOnlyList<PdfContentInstruction>> ReadPages()
        {
            if (!document.CrossReferences.TryGetTrailerValue(Key("Root"), out PdfObject catalogValue)
                || Resolve(catalogValue) is not PdfDictionary catalog
                || !catalog.TryGetValue(Key("Pages"), out PdfObject root))
                throw new FormatException("The recovered catalog has no page tree.");
            var pending = new Stack<(PdfObject Node, PdfDictionary Resources, int Depth)>();
            var visited = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
            pending.Push((root, Empty, 0));
            int pages = 0, nodes = 0;
            while (pending.TryPop(out var item))
            {
                if (item.Depth >= 256 || ++nodes > 2_000_000)
                    throw new FormatException("The page proof exceeds its traversal limit.");
                PdfDictionary node = Resolve(item.Node) switch
                {
                    PdfDictionary dictionary => dictionary,
                    PdfStream stream => stream.Dictionary,
                    PdfNull => Empty,
                    _ => throw new FormatException("A page-tree node is not a dictionary.")
                };
                if (ReferenceEquals(node, Empty) || !visited.Add(node)) continue;
                PdfDictionary resources = node.TryGetValue(Key("Resources"), out PdfObject resourceValue)
                    ? Resolve(resourceValue) as PdfDictionary ?? Empty : item.Resources;
                // Compatibility page structure identifies branches by Kids, independently of Count.
                if (node.TryGetValue(Key("Kids"), out PdfObject children))
                {
                    if (Resolve(children) is not PdfArray kids) throw new FormatException("Page Kids is not an array.");
                    if (kids.Count > 2_000_000 - nodes - pending.Count)
                        throw new FormatException("The page proof exceeds its traversal limit.");
                    for (int index = kids.Count - 1; index >= 0; index--)
                        pending.Push((kids[index], resources, item.Depth + 1));
                    continue;
                }
                if (++pages > 1_000_000) throw new FormatException("The page proof exceeds its page limit.");
                if (!node.TryGetValue(Key("Contents"), out PdfObject content)) continue;
                PdfObject resolved = Resolve(content);
                IEnumerable<PdfObject> streams = resolved is PdfArray array ? array : [resolved];
                using var bytes = new MemoryStream();
                foreach (PdfObject value in streams)
                {
                    PdfObject streamValue = Resolve(value);
                    if (streamValue is PdfNull) continue;
                    if (streamValue is not PdfStream stream) throw new FormatException("Page content is not a stream.");
                    byte[] decoded = PdfStreamDecoder.Decode(stream, document.Resolve, PdfContentStreamReader.MaximumSourceBytes);
                    if (bytes.Length + decoded.Length + 1 > PdfContentStreamReader.MaximumSourceBytes)
                        throw new FormatException("The page proof exceeds its content limit.");
                    bytes.Write(decoded);
                    bytes.WriteByte((byte)'\n');
                }
                byte[] source = bytes.ToArray();
                IReadOnlyList<PdfContentInstruction> instructions = PdfContentStreamReader.Read(source,
                    resolveColorComponents: name => ColorComponents(name, resources, 0), compatibilityRecovery: false);
                ValidateComments(source, instructions);
                yield return instructions;
            }
        }

        private static void ValidateComments(ReadOnlyMemory<byte> source, IReadOnlyList<PdfContentInstruction> instructions)
        {
            var images = instructions.Where(instruction => instruction.Operator == "BI")
                .ToDictionary(instruction => instruction.Offset,
                    instruction => instruction.InlineImageData.GetValueOrDefault().Length);
            var tokenizer = new PdfTokenizer(source);
            while (true)
            {
                PdfToken token = Next();
                if (token.Kind == PdfTokenKind.EndOfInput) return;
                if (!images.TryGetValue(token.Offset, out int imageBytes)) continue;
                do
                {
                    token = Next();
                    if (token.Kind == PdfTokenKind.EndOfInput) throw new FormatException("Inline image has no ID marker.");
                }
                while (token.Kind != PdfTokenKind.Keyword || token.ValueAsLatin1() != "ID");
                int start = tokenizer.Position;
                if (start >= source.Length) throw new FormatException("Inline image has no data.");
                int data = start + 1;
                if (source.Span[start] == 13 && data < source.Length && source.Span[data] == 10) data++;
                if (imageBytes > source.Length - data) throw new FormatException("Inline image exceeds its source.");
                // The strict content reader established the exact image boundary. Its sample bytes
                // are binary data, and percent signs there never begin lexical comments.
                tokenizer = new PdfTokenizer(source, data + imageBytes);
            }

            PdfToken Next()
            {
                int before = tokenizer.Position;
                PdfToken token;
                try { token = tokenizer.Read(); }
                catch (PdfSyntaxException error) when (
                    error.Message.StartsWith("Malformed numeric token", StringComparison.Ordinal)
                    && error.Offset >= before && error.Offset < tokenizer.Position)
                {
                    // The strict content parser already accepted this number using its content
                    // grammar. This walk needs only the token span to locate preceding comments.
                    int length = tokenizer.Position - error.Offset;
                    token = new PdfToken(PdfTokenKind.Real, error.Offset, length, source.Slice(error.Offset, length));
                }
                ReadOnlySpan<byte> trivia = source.Span[before..token.Offset];
                for (int index = 0; index < trivia.Length; index++)
                {
                    if (trivia[index] != '%') continue;
                    while (++index < trivia.Length && trivia[index] is not (10 or 13))
                    {
                        byte value = trivia[index];
                        // Text comments may use any language or Latin-1 bytes. Non-text controls
                        // in an actual comment cannot provide affirmative plaintext evidence.
                        if (value == 0x7F || value < 0x20 && value is not (0 or 9 or 12))
                            throw new FormatException("A page comment contains non-text control bytes.");
                    }
                }
                return token;
            }
        }

        private PdfObject Resolve(PdfObject value)
        {
            var seen = new HashSet<(int, int)>();
            for (int depth = 0; value is PdfIndirectReference reference; depth++)
            {
                if (depth >= 32 || !seen.Add((reference.ObjectNumber, reference.Generation)))
                    throw new FormatException("The page proof contains an indirect-reference cycle or exceeds its depth limit.");
                value = document.Resolve(reference);
            }
            return value;
        }

        private int? ColorComponents(PdfObject value, PdfDictionary resources, int depth)
        {
            if (depth >= 32) throw new FormatException("Color space nesting limit exceeded.");
            value = Resolve(value);
            if (value is PdfName name)
            {
                int? standard = name.ValueAsLatin1() switch
                {
                    "DeviceGray" or "G" => 1,
                    "DeviceRGB" or "RGB" => 3,
                    "DeviceCMYK" or "CMYK" => 4,
                    _ => null
                };
                if (standard.HasValue) return standard;
                if (!resources.TryGetValue(Key("ColorSpace"), out PdfObject spacesValue)
                    || Resolve(spacesValue) is not PdfDictionary spaces
                    || !spaces.TryGetValue(name, out PdfObject named)) return null;
                return ColorComponents(named, resources, depth + 1);
            }
            if (value is not PdfArray array || array.Count == 0 || Resolve(array[0]) is not PdfName family) return null;
            return family.ValueAsLatin1() switch
            {
                "CalGray" or "Indexed" or "I" or "Separation" => 1,
                "CalRGB" or "Lab" => 3,
                "DeviceN" when array.Count > 1 && Resolve(array[1]) is PdfArray names => names.Count,
                "ICCBased" when array.Count > 1 && Resolve(array[1]) is PdfStream profile
                    && profile.Dictionary.TryGetValue(Key("N"), out PdfObject count) => Resolve(count) switch
                    {
                        PdfInteger integer => checked((int)integer.Value),
                        PdfReal real => checked((int)real.Value),
                        _ => throw new FormatException("The color profile component count is not numeric.")
                    },
                _ => null
            };
        }
    }

    // Any catalog /Perms entry is a certification (DocMDP) or Reader usage rights (UR, UR3), and
    // either one stops being valid the moment the file is rewritten.
    private static DamagedSaveRefusal? FindCatalogPermissions(PdfDocument recovered, ReadOnlySpan<byte> bytes)
    {
        try
        {
            if (!recovered.CrossReferences.TryGetTrailerValue(new PdfName("Root"u8), out PdfObject root)
                || ResolveObject(recovered, root) is not PdfDictionary catalog
                || !catalog.TryGetValue(new PdfName("Perms"u8), out PdfObject permissionsValue))
                return null;
            if (ResolveObject(recovered, permissionsValue) is not PdfDictionary permissions)
                return DamagedSaveRefusal.UsageRights;
            if (permissions.ContainsKey(new PdfName("DocMDP"u8))) return DamagedSaveRefusal.Certified;
            return permissions.Count > 0 ? DamagedSaveRefusal.UsageRights : null;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return NamesSignature(bytes) ? DamagedSaveRefusal.Signed : null;
        }
    }

    private static PdfObject ResolveObject(PdfDocument document, PdfObject value) =>
        value is PdfIndirectReference reference ? document.Resolve(reference) : value;

    // The writer's own refusals to rewrite a signed or protected document, by their wording.
    private static DamagedSaveRefusal? WriterProtectedContentRefusal(Exception error)
    {
        if (error is not InvalidOperationException) return null;
        if (error.Message.StartsWith("A full rewrite invalidates existing signatures", StringComparison.Ordinal))
            return DamagedSaveRefusal.Signed;
        if (error.Message.StartsWith("An encrypted PDF must be opened with a password", StringComparison.Ordinal)
            || error.Message.StartsWith("The PDF user password does not permit", StringComparison.Ordinal))
            return DamagedSaveRefusal.Encrypted;
        return null;
    }

    /// <summary>
    /// True when the bytes name an /Encrypt entry but even recovery reads the file as unprotected
    /// and it does not read as plain text, because the trailer that held the entry is gone and the
    /// pages or strings are ciphertext. A file that reads plainly only has a leftover entry.
    /// </summary>
    internal static bool HidesEncryption(ReadOnlyMemory<byte> source)
    {
        if (!PdfSecurityIndicators.NamesEncryption(source)) return false;
        try
        {
            _ = PdfDocument.Open(source);
            return false;
        }
        // The strict read already judged the pages, and more carefully than recovery can.
        catch (PdfLostEncryptionException) { return true; }
        catch (Exception error) when (error is not OutOfMemoryException) { }
        try
        {
            PdfDocument recovered = PdfDocument.OpenWithCompatibilityRecovery(source);
            return !recovered.IsEncrypted && !ReadsAsPlainText(recovered);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    /// <summary>Lifts an owner restriction. A source with no encryption cannot prove the password,
    /// so unlocking refuses it rather than accepting anything.</summary>
    internal static void UnlockWithPassword(string sourcePath, string destinationPath, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        PdfDocument document = PdfDocument.OpenWithCompatibilityRecovery(File.ReadAllBytes(sourcePath));
        if (!document.IsEncrypted)
            throw new InvalidOperationException("The unlock source carries no encryption.");
        RemoveEncryption(sourcePath, destinationPath, password);
    }

    /// <summary>Writes a decrypted copy for reading a PDF its user password may not edit. The caller
    /// opens it read-only; only the owner password makes the document editable.</summary>
    internal static void WriteViewingCopy(string sourcePath, string destinationPath, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(password);
        PdfDocument document = PdfDocument.OpenWithCompatibilityRecovery(
            File.ReadAllBytes(sourcePath), password);
        ReplaceWithBuiltResult(destinationPath, PdfDocumentWriter.Write(document,
            new PdfDocumentWriteOptions { RemoveEncryption = true, ForRestrictedViewing = true }));
    }

    /// <summary>Writes a finished plain document under encryption held from the file it came from,
    /// and proves the result opens under that encryption before anything is published from it.</summary>
    internal static void WriteUnderEncryption(string plainPath, string destinationPath,
        KillerPdf.Engine.Security.PdfEncryptionSnapshot encryption)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plainPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(encryption);
        PdfDocument plain = PdfDocument.OpenWithCompatibilityRecovery(File.ReadAllBytes(plainPath));
        byte[] result = PdfDocumentEncryptionWriter.EncryptUnder(plain, encryption);
        if (PdfPageInformation.Read(PdfDocument.OpenWithEncryption(result, encryption)).Count
            != PdfPageInformation.Read(plain).Count)
            throw new InvalidOperationException("The encrypted copy does not read back as the document.");
        ReplaceWithBuiltResult(destinationPath, result);
    }

    /// <summary>Writes a decrypted viewing copy from bytes that open under held encryption.</summary>
    internal static void WriteViewingCopy(string sourcePath, string destinationPath,
        KillerPdf.Engine.Security.PdfEncryptionSnapshot encryption)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        PdfDocument document = PdfDocument.OpenWithEncryption(File.ReadAllBytes(sourcePath), encryption);
        ReplaceWithBuiltResult(destinationPath, PdfDocumentWriter.Write(document,
            new PdfDocumentWriteOptions { RemoveEncryption = true, ForRestrictedViewing = true }));
    }

    /// <summary>Writes a decrypted copy of an authenticated document for a job that throws it away,
    /// such as a print. The copy feeds no save, so a user role that may not edit and a signature the
    /// rewrite invalidates do not stop it: the print copy clears its signatures anyway.</summary>
    internal static void WritePlainThrowawayCopy(PdfDocument authenticated, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(authenticated);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        if (!authenticated.IsDecrypted)
            throw new InvalidOperationException("This encrypted PDF requires a password.");
        ReplaceWithBuiltResult(destinationPath, PdfDocumentWriter.Write(authenticated, new PdfDocumentWriteOptions
        {
            RemoveEncryption = true,
            ForRestrictedViewing = true,
            AllowSignatureInvalidation = true,
            ReplaceDanglingReferences = true
        }));
    }

    /// <summary>Authenticates and fully rewrites a PDF without password encryption.</summary>
    internal static void RemoveEncryption(
        string sourcePath, string destinationPath, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(password);
        byte[] source = File.ReadAllBytes(sourcePath);
        PdfDocument document = PdfDocument.OpenWithCompatibilityRecovery(source, password);
        // Without the trailer's /Encrypt the pages are ciphertext, and writing them out would
        // produce a file that has no encryption and cannot be decrypted.
        if (!document.IsEncrypted && HidesEncryption(source))
            throw new DamagedSaveRefusedException(DamagedSaveRefusal.Encrypted);
        byte[] result = PdfDocumentWriter.Write(document,
            new PdfDocumentWriteOptions { RemoveEncryption = true });
        ReplaceWithBuiltResult(destinationPath, result);
    }

    /// <summary>Attempts owner-only encryption removal through the engine.</summary>
    internal static bool TryRemoveEncryptionWithoutPassword(
        string sourcePath, string destinationPath)
    {
        try
        {
            RemoveEncryption(sourcePath, destinationPath, string.Empty);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }
}
