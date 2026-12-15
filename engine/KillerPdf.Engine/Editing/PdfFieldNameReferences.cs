using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Editing;

/// <summary>
/// Points everything that names a form field by text at the field's new name: scripts, reset, submit and hide
/// actions, and the field list of a signature lock.
/// </summary>
internal sealed class PdfFieldNameReferences(
    PdfDocument source, IReadOnlyDictionary<string, string> renamed, PdfObjectGraphImporter importer)
{
    private static readonly PdfName ScriptName = new("JS"u8);
    private static readonly PdfName ActionTypeName = new("S"u8);
    private static readonly PdfName FieldsName = new("Fields"u8);
    private static readonly PdfName TargetName = new("T"u8);
    private static readonly PdfName LockActionName = new("Action"u8);

    /// <summary>Returns the dictionary with its field names replaced, or the same one when it names none.</summary>
    internal PdfDictionary Rewrite(PdfDictionary dictionary)
    {
        PdfName? key = null;
        PdfObject? replacement = null;
        if (dictionary.TryGetValue(ScriptName, out PdfObject? script))
            (key, replacement) = (ScriptName, Script(script));
        else if (dictionary.TryGetValue(FieldsName, out PdfObject? fields) && NamesFields(dictionary))
            (key, replacement) = (FieldsName, Names(fields));
        else if (dictionary.TryGetValue(TargetName, out PdfObject? target) && NameOf(dictionary, ActionTypeName) == "Hide")
            (key, replacement) = (TargetName, Names(target));
        return key is null || replacement is null ? dictionary : new PdfDictionary(dictionary.Select(entry =>
            entry.Key.Equals(key) ? new KeyValuePair<PdfName, PdfObject>(key, replacement) : entry));
    }

    private bool NamesFields(PdfDictionary dictionary) =>
        NameOf(dictionary, ActionTypeName) is "ResetForm" or "SubmitForm"
        || NameOf(dictionary, LockActionName) is "All" or "Include" or "Exclude";

    private string? NameOf(PdfDictionary dictionary, PdfName key) =>
        dictionary.TryGetValue(key, out PdfObject? value)
            ? (importer.ResolveImportedSourceValue(value) as PdfName)?.ValueAsLatin1() : null;

    private PdfObject? Names(PdfObject value)
    {
        PdfObject resolved = importer.ResolveImportedSourceValue(value);
        if (resolved is PdfString name) return Renamed(name);
        if (resolved is not PdfArray names) return null;
        // An array held in an object of its own comes back from the source, so its references still need importing.
        bool fromSource = !ReferenceEquals(resolved, value);
        bool changed = false;
        PdfObject[] items = [.. names.Select(item =>
        {
            PdfObject text = fromSource && item is PdfIndirectReference
                ? importer.ResolveSourceValue(item) : importer.ResolveImportedSourceValue(item);
            if (text is PdfString field && Renamed(field) is PdfString replacement)
            {
                changed = true;
                return replacement;
            }
            return fromSource ? importer.Import(item) : item;
        })];
        return changed ? new PdfArray(items) : null;
    }

    private PdfString? Renamed(PdfString value) =>
        Decode(value.Bytes.Span) is string name && renamed.TryGetValue(name, out string? replacement)
            ? Text(replacement) : null;

    private PdfString? Script(PdfObject value)
    {
        string? script = importer.ResolveImportedSourceValue(value) switch
        {
            PdfString text => Decode(text.Bytes.Span),
            PdfStream stream => ScriptStream(stream),
            _ => null
        };
        if (script is null) return null;
        string rewritten = RewriteScript(script, renamed);
        return ReferenceEquals(rewritten, script) ? null : Text(rewritten);
    }

    // A script that cannot be read cannot run either, so it is copied as it is instead of stopping the merge.
    private string? ScriptStream(PdfStream stream)
    {
        try { return Decode(source.DecodeStream(stream)); }
        catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException) { return null; }
    }

    internal static string? Decode(ReadOnlySpan<byte> value)
    {
        try { return PdfUnicodeEncoding.DecodeTextString(value, "A field name"); }
        catch (InvalidOperationException) { return null; }
    }

    internal static PdfString Text(string value) =>
        new([0xFE, 0xFF, .. PdfUnicodeEncoding.EncodeBigEndian(value)], PdfStringForm.Hexadecimal);

    private sealed class Frame(string? call)
    {
        internal string? Call { get; } = call;
        internal int Argument { get; set; }
    }

    /// <summary>
    /// Replaces field names written as whole string literals in the calls that take them. A name a script puts
    /// together at run time cannot be known here and stays as it is.
    /// </summary>
    internal static string RewriteScript(string script, IReadOnlyDictionary<string, string> renamed)
    {
        var output = new StringBuilder();
        var frames = new Stack<Frame>();
        string? word = null;
        char last = '\0';
        int copied = 0, position = 0;
        while (position < script.Length)
        {
            char current = script[position];
            char next = position + 1 < script.Length ? script[position + 1] : '\0';
            if (char.IsWhiteSpace(current)) { position++; continue; }
            if (current == '/' && next == '/')
            {
                int end = script.AsSpan(position).IndexOfAny('\r', '\n');
                position = end < 0 ? script.Length : position + end;
                continue;
            }
            if (current == '/' && next == '*')
            {
                int end = script.IndexOf("*/", position + 2, StringComparison.Ordinal);
                position = end < 0 ? script.Length : end + 2;
                continue;
            }
            if (current is '"' or '\'')
            {
                int start = position + 1, end = LiteralEnd(script, start, current);
                if (end < 0) break;
                string literal = script[start..end];
                int after = end + 1;
                while (after < script.Length && char.IsWhiteSpace(script[after])) after++;
                bool whole = last != '+' && (after >= script.Length || script[after] != '+');
                // The name is looked up as the script means it, and the new one is written back escaped for the same quote.
                if (whole && TakesFieldName(frames, out bool list) && Replacement(Unescape(literal), list) is string replacement)
                {
                    output.Append(script, copied, start - copied).Append(Escape(replacement, current));
                    copied = end;
                }
                position = end + 1;
                (word, last) = (null, '"');
                continue;
            }
            // A slash where a value is expected starts a pattern, and a quote inside one starts no string.
            if (current == '/' && "\0(,=:[!&|?{};".Contains(last))
            {
                position = PatternEnd(script, position + 1);
                (word, last) = (null, '/');
                continue;
            }
            if (char.IsLetterOrDigit(current) || current is '_' or '$')
            {
                int start = position;
                while (position < script.Length && (char.IsLetterOrDigit(script[position]) || script[position] is '_' or '$'))
                    position++;
                (word, last) = (script[start..position], 'a');
                continue;
            }
            if (current is '(' or '[' or '{') frames.Push(new Frame(current == '(' ? word : current.ToString()));
            else if (current is ')' or ']' or '}') frames.TryPop(out _);
            else if (current == ',' && frames.TryPeek(out Frame? open)) open.Argument++;
            (word, last) = (null, current);
            position++;
        }
        return copied == 0 ? script : output.Append(script, copied, script.Length - copied).ToString();

        string? Replacement(string literal, bool list)
        {
            if (renamed.TryGetValue(literal, out string? whole)) return whole;
            if (!list || !literal.Contains(',')) return null;
            bool changed = false;
            string[] parts = [.. literal.Split(',').Select(part =>
            {
                string name = part.Trim();
                if (name.Length == 0 || !renamed.TryGetValue(name, out string? to)) return part;
                changed = true;
                return part.Replace(name, to, StringComparison.Ordinal);
            })];
            return changed ? string.Join(',', parts) : null;
        }
    }

    private static string Unescape(string literal)
    {
        if (!literal.Contains('\\')) return literal;
        var text = new StringBuilder(literal.Length);
        for (int i = 0; i < literal.Length; i++)
        {
            if (literal[i] != '\\' || i + 1 >= literal.Length) { text.Append(literal[i]); continue; }
            char escaped = literal[++i];
            if (escaped == 'u' && i + 4 < literal.Length
                && int.TryParse(literal.AsSpan(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
            {
                text.Append((char)code);
                i += 4;
                continue;
            }
            text.Append(escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', 'v' => '\v', '0' => '\0', _ => escaped });
        }
        return text.ToString();
    }

    private static string Escape(string name, char quote)
    {
        var text = new StringBuilder(name.Length);
        foreach (char c in name)
            text.Append(c switch
            {
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                _ when c == quote => "\\" + quote,
                _ => c.ToString()
            });
        return text.ToString();
    }

    // The nearest call around the literal decides. Brackets, braces and Array() only hold its arguments.
    private static bool TakesFieldName(Stack<Frame> frames, out bool list)
    {
        list = false;
        bool inArray = false;
        foreach (Frame frame in frames)
            switch (frame.Call)
            {
                case "[" or "Array":
                    inArray = true;
                    break;
                case "{" or null:
                    break;
                case "getField" or "removeField" or "resetForm":
                    return true;
                case "submitForm":
                    return inArray;
                case "AFSimple_Calculate":
                    list = true;
                    return frame.Argument == 1;
                default:
                    return false;
            }
        return false;
    }

    private static int LiteralEnd(string script, int position, char quote)
    {
        for (; position < script.Length; position++)
            if (script[position] == '\\') position++;
            else if (script[position] == quote) return position;
        return -1;
    }

    private static int PatternEnd(string script, int position)
    {
        bool set = false;
        for (; position < script.Length; position++)
            switch (script[position])
            {
                case '\\': position++; break;
                case '[': set = true; break;
                case ']': set = false; break;
                case '/' when !set: return position + 1;
                case '\r' or '\n': return position;
            }
        return script.Length;
    }
}
