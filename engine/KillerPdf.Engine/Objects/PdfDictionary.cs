using System.Collections;

namespace KillerPdf.Engine.Objects;

/// <summary>An immutable PDF dictionary with unique name keys and non-null object values.</summary>
public sealed class PdfDictionary : PdfObject, IReadOnlyDictionary<PdfName, PdfObject>
{
    // Almost every dictionary in a PDF has a handful of keys, and a long document has hundreds of
    // thousands of them. Up to this many entries live in one array searched in order, which costs
    // far less memory than a hash table and is as fast at this size; larger ones use a hash table.
    internal const int SmallLimit = 8;

    private readonly KeyValuePair<PdfName, PdfObject>[]? _small;
    private readonly Dictionary<PdfName, PdfObject>? _large;

    /// <summary>Creates a dictionary from unique name and object pairs.</summary>
    public PdfDictionary(IEnumerable<KeyValuePair<PdfName, PdfObject>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var builder = new Builder();
        foreach ((PdfName key, PdfObject value) in entries)
        {
            if (key is null)
                throw new ArgumentException(
                    "A PDF dictionary cannot contain a null key.", nameof(entries));
            if (value is null)
                throw new ArgumentException(
                    "A PDF dictionary cannot contain a null object reference; use PdfNull.Instance.",
                    nameof(entries));
            if (!builder.TryAdd(key, value))
                throw new ArgumentException($"The dictionary contains the duplicate key {key}.", nameof(entries));
        }
        (_small, _large) = builder.Finish();
    }

    private PdfDictionary(KeyValuePair<PdfName, PdfObject>[]? small, Dictionary<PdfName, PdfObject>? large)
    {
        _small = small;
        _large = large;
    }

    /// <summary>Gets the number of entries.</summary>
    public int Count => _small?.Length ?? _large!.Count;
    /// <inheritdoc/>
    public IEnumerable<PdfName> Keys => _small is { } small ? small.Select(entry => entry.Key) : _large!.Keys;
    /// <inheritdoc/>
    public IEnumerable<PdfObject> Values => _small is { } small ? small.Select(entry => entry.Value) : _large!.Values;
    /// <inheritdoc/>
    public PdfObject this[PdfName key] => TryGetValue(key, out PdfObject value) ? value
        : throw new KeyNotFoundException($"The PDF dictionary has no {key} entry.");

    /// <inheritdoc/>
    public bool ContainsKey(PdfName key) => TryGetValue(key, out _);

    /// <inheritdoc/>
    public bool TryGetValue(PdfName key, out PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_small is { } small)
        {
            int index = IndexOf(small, small.Length, key);
            value = index >= 0 ? small[index].Value : null!;
            return index >= 0;
        }
        return _large!.TryGetValue(key, out value!);
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<PdfName, PdfObject>> GetEnumerator() =>
        _small is { } small ? ((IEnumerable<KeyValuePair<PdfName, PdfObject>>)small).GetEnumerator()
            : _large!.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static int IndexOf(KeyValuePair<PdfName, PdfObject>[] entries, int count, PdfName key)
    {
        for (int index = 0; index < count; index++)
            if (ReferenceEquals(entries[index].Key, key) || entries[index].Key.Equals(key)) return index;
        return -1;
    }

    /// <summary>
    /// Collects a dictionary's entries in order. A repeated key is refused by <see cref="TryAdd"/>
    /// and replaced in place by <see cref="Set"/>, as a hash table would keep it.
    /// </summary>
    internal struct Builder
    {
        private KeyValuePair<PdfName, PdfObject>[]? _entries;
        private int _count;
        private Dictionary<PdfName, PdfObject>? _large;
        private readonly bool _borrowed;

        /// <summary>Collects into a caller's reusable array of <see cref="SmallLimit"/> slots, copied out when built.</summary>
        internal Builder(KeyValuePair<PdfName, PdfObject>[] scratch)
        {
            if (scratch.Length != SmallLimit) throw new ArgumentException("The scratch array has the wrong size.", nameof(scratch));
            _entries = scratch;
            _borrowed = true;
        }

        internal bool TryAdd(PdfName key, PdfObject value)
        {
            if (_large is not null) return _large.TryAdd(key, value);
            if (_entries is not null && IndexOf(_entries, _count, key) >= 0) return false;
            if (_count == SmallLimit)
            {
                _large = new Dictionary<PdfName, PdfObject>(SmallLimit * 2);
                for (int index = 0; index < _count; index++) _large.Add(_entries![index].Key, _entries[index].Value);
                _large.Add(key, value);
                if (_borrowed) Array.Clear(_entries!);
                _entries = null;
                return true;
            }
            _entries ??= new KeyValuePair<PdfName, PdfObject>[SmallLimit];
            _entries[_count++] = new(key, value);
            return true;
        }

        internal void Set(PdfName key, PdfObject value)
        {
            if (_large is not null) { _large[key] = value; return; }
            int index = _entries is null ? -1 : IndexOf(_entries, _count, key);
            if (index >= 0) _entries![index] = new(key, value);
            else TryAdd(key, value);
        }

        internal readonly (KeyValuePair<PdfName, PdfObject>[]? Small, Dictionary<PdfName, PdfObject>? Large) Finish()
        {
            if (_large is not null) return (null, _large);
            if (_count == 0) return ([], null);
            return (_count == _entries!.Length && !_borrowed ? _entries : _entries[.._count], null);
        }

        internal readonly PdfDictionary Build()
        {
            var (small, large) = Finish();
            return new PdfDictionary(small, large);
        }
    }
}
