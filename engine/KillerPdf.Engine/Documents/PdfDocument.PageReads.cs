namespace KillerPdf.Engine.Documents;

public sealed partial class PdfDocument
{
    // The page tree and the page information read from it, read once per document and shared.
    // Opening a long document used to walk its whole tree about seven times. A page-tree repair
    // or a reset of the object cache bumps the version, so nothing read before it is reused.
    // The slots are swapped without a lock: a tree read can run under the object-resolution
    // lock (PreparePageStructureForWriting), and two threads racing only read the tree twice.
    private sealed record PageReadSlot<T>(int Version, T Value);

    private int _pageStructureVersion;
    private PageReadSlot<PdfPageTree>? _pageTree;
    private PageReadSlot<PdfPageTree>? _cycleTolerantPageTree;
    private PageReadSlot<IReadOnlyList<PdfPageInformation>>? _pageInformation;
    private PageReadSlot<IReadOnlyList<PdfPageBoxInformation>>? _pageBoxes;

    internal void InvalidatePageReads() => Interlocked.Increment(ref _pageStructureVersion);

    internal PdfPageTree CachedPageTree(bool allowCycleRecovery, Func<PdfPageTree> read) => allowCycleRecovery
        ? ReadOnce(ref _cycleTolerantPageTree, read)
        : ReadOnce(ref _pageTree, read);

    internal IReadOnlyList<PdfPageInformation> CachedPageInformation(Func<IReadOnlyList<PdfPageInformation>> read) =>
        ReadOnce(ref _pageInformation, read);

    internal IReadOnlyList<PdfPageBoxInformation> CachedPageBoxes(Func<IReadOnlyList<PdfPageBoxInformation>> read) =>
        ReadOnce(ref _pageBoxes, read);

    /// <summary>Every page's boxes when they were already read and are still current, else null.</summary>
    internal IReadOnlyList<PdfPageBoxInformation>? PeekCachedPageBoxes() =>
        Volatile.Read(ref _pageBoxes) is { } cached && cached.Version == Volatile.Read(ref _pageStructureVersion)
            ? cached.Value : null;

    /// <summary>Whether the whole page tree was already read and is still current.</summary>
    internal bool HasCachedPageTree => Volatile.Read(ref _cycleTolerantPageTree) is { } cached
        && cached.Version == Volatile.Read(ref _pageStructureVersion);

    private T ReadOnce<T>(ref PageReadSlot<T>? slot, Func<T> read)
    {
        PageReadSlot<T>? cached = Volatile.Read(ref slot);
        int version = Volatile.Read(ref _pageStructureVersion);
        if (cached is not null && cached.Version == version) return cached.Value;
        T value = read();
        // Stored under the version the read began from: if another thread repaired the tree or reset
        // the objects meanwhile, the next call reads again. A repair the read made itself runs once,
        // so it costs one more read.
        Volatile.Write(ref slot, new PageReadSlot<T>(version, value));
        return value;
    }
}
