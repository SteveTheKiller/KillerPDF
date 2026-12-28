using KillerPdf.Engine.CrossReference;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;

namespace KillerPdf.Engine.Writing;

/// <summary>What became of the content an edit removed.</summary>
public enum PdfRemovalOutcome
{
    /// <summary>The edit removed nothing, so the file is as the edit wrote it.</summary>
    NothingRemoved,
    /// <summary>The file was folded into one revision, and the removed content is no longer in it.</summary>
    Gone,
    /// <summary>The removed content is still in an earlier revision, because the file is signed or cannot be rewritten.</summary>
    StillInside
}

public static partial class PdfRevisionConsolidation
{
    /// <summary>
    /// Finishes an edit that was appended to a document. When it removed or replaced something, the revisions are
    /// folded into one so the old content does not stay readable. An edit that only added something keeps its bytes.
    /// </summary>
    /// <param name="before">The document the edit started from.</param>
    /// <param name="after">The document the edit wrote.</param>
    /// <param name="password">The password that opens both, or null when they need none.</param>
    /// <param name="finished">The bytes to keep.</param>
    public static PdfRemovalOutcome FinishEdit(byte[] before, byte[] after, string? password, out byte[] finished)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        finished = after;
        // A file that does not start with the old one was written anew, without its earlier revisions.
        if (after.Length <= before.Length || !after.AsSpan(0, before.Length).SequenceEqual(before))
            return PdfRemovalOutcome.NothingRemoved;
        bool lost;
        try { lost = RemovedContent(Open(before, password), Open(after, password)); }
        catch (Exception error) when (IsRefusal(error)) { lost = true; }
        if (!lost) return PdfRemovalOutcome.NothingRemoved;
        return TryConsolidate(after, password, out finished) ? PdfRemovalOutcome.Gone : PdfRemovalOutcome.StillInside;
    }

    /// <summary>
    /// Whether an edit appended to a document removed or replaced content that its earlier revision still holds.
    /// Yes when the two cannot be compared.
    /// </summary>
    /// <param name="before">The document the edit started from.</param>
    /// <param name="after">The document the edit wrote.</param>
    public static bool RemovedContent(PdfDocument before, PdfDocument after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        try { return new LostContent(before, after).Any(); }
        catch (Exception error) when (IsRefusal(error)) { return true; }
    }

    // A document that only limits what may be done with it opens with an empty password.
    private static PdfDocument Open(byte[] data, string? password)
    {
        PdfDocument document = password is null ? PdfDocument.Open(data) : PdfDocument.Open(data, password);
        if (password is null && !document.IsDecrypted) document.Authenticate(string.Empty);
        return document;
    }

    // Compares only the objects the edit replaced or freed. Numbers and dates do not count, so turning, moving
    // or adding pages keeps the file as it is.
    private sealed class LostContent(PdfDocument before, PdfDocument after)
    {
        private const int MaximumFormBytes = 1 << 20;
        private static readonly PdfName RootName = new("Root"u8), InfoName = new("Info"u8), EncryptName = new("Encrypt"u8),
            RectName = new("Rect"u8);
        private readonly HashSet<string> kept = new(StringComparer.Ordinal);

        internal bool Any()
        {
            var old = new HashSet<string>(StringComparer.Ordinal);
            var references = new HashSet<int>();
            foreach (PdfCrossReferenceEntry entry in after.CrossReferences.Values)
                if (Present(entry) && (!before.CrossReferences.TryGetValue(entry.ObjectNumber, out PdfCrossReferenceEntry was) || was != entry))
                    Collect(after, after.Resolve(entry.ObjectNumber), kept, null, 0);
            foreach (PdfCrossReferenceEntry entry in before.CrossReferences.Values)
            {
                if (!Present(entry)) continue;
                bool found = after.CrossReferences.TryGetValue(entry.ObjectNumber, out PdfCrossReferenceEntry now) && Present(now);
                if (!found) references.Add(entry.ObjectNumber);
                else if (now != entry) Collect(before, before.Resolve(entry.ObjectNumber), old, references, 0);
            }
            foreach (PdfName key in new[] { RootName, InfoName })
                if (before.CrossReferences.TryGetTrailerValue(key, out PdfObject value)) Collect(before, value, old, references, 0);
            if (old.Except(kept).Any()) return true;
            if (references.Count == 0) return false;

            // An object nothing in the edited file leads to any more was removed, unless it holds nothing of its own.
            HashSet<int> reachable = Reachable();
            var pending = new Stack<int>(references);
            var visited = new HashSet<int>();
            while (pending.TryPop(out int number))
            {
                if (!visited.Add(number) || reachable.Contains(number)
                    || !before.CrossReferences.TryGetValue(number, out PdfCrossReferenceEntry entry) || !Present(entry)) continue;
                PdfObject value = before.Resolve(number);
                if (value is PdfStream form && IsBlankForm(before, form)) continue;
                if (value is PdfStream stream && !IsStructural(stream)
                    || value is PdfDictionary mark && mark.ContainsKey(RectName) || IsNamed(value, "Type", "Page")) return true;
                var inside = new HashSet<string>(StringComparer.Ordinal);
                var more = new HashSet<int>();
                Collect(before, value, inside, more, 0);
                if (inside.Except(kept).Any()) return true;
                foreach (int next in more) pending.Push(next);
            }
            return false;
        }

        private static bool Present(PdfCrossReferenceEntry entry) =>
            entry.Type is PdfCrossReferenceEntryType.InUse or PdfCrossReferenceEntryType.Compressed;

        // Text, streams, a field's chosen value and dictionaries that stand in an array, such as a drawn mark.
        private static void Collect(PdfDocument document, PdfObject value, HashSet<string> found, HashSet<int>? numbers, int depth)
        {
            if (depth > PdfObjectWriter.MaximumNestingDepth) throw new FormatException("The object nesting limit was exceeded.");
            switch (value)
            {
                case PdfString text when text.Bytes.Length > 0:
                    found.Add("s" + Convert.ToHexString(text.Bytes.Span));
                    break;
                case PdfIndirectReference reference:
                    numbers?.Add(reference.ObjectNumber);
                    break;
                case PdfStream stream when !IsStructural(stream):
                    if (!IsBlankForm(document, stream)) found.Add("d" + Hash(stream.EncodedData.Span));
                    Collect(document, stream.Dictionary, found, numbers, depth + 1);
                    break;
                case PdfDictionary dictionary:
                    foreach (KeyValuePair<PdfName, PdfObject> entry in dictionary)
                    {
                        string key = entry.Key.ValueAsLatin1();
                        if (key is "ModDate" or "CreationDate" or "M" or "Parent" or "P") continue;
                        if (key is "V" or "AS" && entry.Value is PdfName choice && choice.ValueAsLatin1() != "Off")
                            found.Add("n" + choice.ValueAsLatin1());
                        Collect(document, entry.Value, found, numbers, depth + 1);
                    }
                    break;
                case PdfArray array:
                    foreach (PdfObject item in array)
                    {
                        if (item is PdfDictionary) found.Add("o" + Hash(PdfObjectWriter.Write(item)));
                        Collect(document, item, found, numbers, depth + 1);
                    }
                    break;
            }
        }

        private static string Hash(ReadOnlySpan<byte> data) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));

        private static bool IsStructural(PdfStream stream) => IsNamed(stream, "Type", "XRef") || IsNamed(stream, "Type", "ObjStm");

        private static bool IsNamed(PdfObject value, string key, string name)
        {
            PdfDictionary? dictionary = value as PdfDictionary ?? (value as PdfStream)?.Dictionary;
            return dictionary is not null && dictionary.TryGetValue(new PdfName(System.Text.Encoding.ASCII.GetBytes(key)), out PdfObject found)
                && found is PdfName actual && actual.ValueAsLatin1() == name;
        }

        // The picture of an empty field shows a frame at most. Filling the field in removes nothing.
        private static bool IsBlankForm(PdfDocument document, PdfStream stream)
        {
            if (!IsNamed(stream, "Subtype", "Form") || stream.EncodedData.Length > MaximumFormBytes) return false;
            try
            {
                return !PdfContentStreamReader.Read(document.DecodeStream(stream, MaximumFormBytes)).Any(instruction =>
                    instruction.Operator is "Do" or "BI" or "sh" or "c" or "v" or "y"
                    || instruction.Operator is "Tj" or "TJ" or "'" or "\"" && instruction.Operands.Any(HasText));
            }
            catch (Exception error) when (error is FormatException or NotSupportedException or InvalidDataException
                or InvalidOperationException or Filters.PdfFilterException) { return false; }

            static bool HasText(PdfObject operand) => operand switch
            {
                PdfString text => text.Bytes.Span.IndexOfAnyExcept((byte)' ') >= 0,
                PdfArray items => items.Any(HasText),
                _ => false
            };
        }

        private HashSet<int> Reachable()
        {
            var found = new HashSet<int>();
            var pending = new Stack<PdfObject>();
            foreach (PdfName key in new[] { RootName, InfoName, EncryptName })
                if (after.CrossReferences.TryGetTrailerValue(key, out PdfObject value)) pending.Push(value);
            while (pending.TryPop(out PdfObject? value))
                switch (value)
                {
                    case PdfIndirectReference reference when found.Add(reference.ObjectNumber):
                        pending.Push(after.Resolve(reference));
                        break;
                    case PdfStream stream:
                        pending.Push(stream.Dictionary);
                        break;
                    case PdfDictionary dictionary:
                        foreach (PdfObject item in dictionary.Values) pending.Push(item);
                        break;
                    case PdfArray array:
                        foreach (PdfObject item in array) pending.Push(item);
                        break;
                }
            return found;
        }
    }
}
