using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Filters;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;
using KillerPdf.Engine.Syntax;

namespace KillerPdf.Engine.Rendering;

/// <summary>Renders PDF page content through the engine-owned CPU raster pipeline.</summary>
public sealed partial class PdfPageRenderer
{
    private const int MaximumTilingCells = 100_000;
    // Above this many cells in a pattern's box, the cells under painted pixels are found first.
    private const int CoveredTilingCellsFrom = 1_024;
    private const long MaximumDecodedImageCacheBytes = 64L * 1024 * 1024;
    private const long MaximumInRenderImageCacheBytes = 96L * 1024 * 1024;
    private const long MaximumFlattenedGlyphCacheBytes = 16L * 1024 * 1024;
    private const long MaximumRenderedPageCacheBytes = 64L * 1024 * 1024;
    private const int MaximumMeshVerticesPerRow = 65_536;
    // Nested content runs one page may start: form invocations plus tiling cells. A full
    // 100,000-cell pattern fill or a CAD symbol drawn thousands of times fits many times over.
    private const long MaximumNestedContentRuns = 2_000_000;
    // An image's converted plane holds at most this many cells; larger images are averaged down.
    private const long MaximumImagePlaneCells = 4_000_000L;
    // A 600 dpi scan of an A4 page.
    private const long MaximumScanPlaneCells = 36_000_000L;
    private const int MaximumIsolatedGroupTilePixels = 2 * 1024 * 1024;
    private const int MaximumTransparencyTileWidth = 4096;
    private static readonly ArrayPool<byte> RasterBuffers = PdfScratchBuffers.Bytes;
    private static readonly ArrayPool<int> RowRunBuffers = ArrayPool<int>.Shared;
    private readonly PdfDocument _document;
    private readonly IPdfJpegDecoder? _jpegDecoder;
    private readonly bool _pdf20BlendEndpoints;
    private readonly PdfPageContentReader _content;
    private readonly IReadOnlyList<PdfPageInformation> _pages;
    private readonly IReadOnlyList<PdfPageBoxInformation> _boxes;
    private readonly PdfPageTree _tree;
    private readonly IPdfFontResolver? _fontResolver;
    private readonly IReadOnlyList<PdfDictionary> _pageResources;
    private readonly HashSet<int> _recoveredPageResources = [];
    private readonly IReadOnlySet<int> _hiddenOptionalContentGroups;
    private readonly IReadOnlySet<int> _printHiddenOptionalContentGroups;
    private readonly BoundedCache<int, (IReadOnlyList<PdfContentInstruction> Instructions,
        IReadOnlySet<string> Diagnostics)> _instructionCache;
    private readonly BoundedCache<PdfName, PdfDictionary> _recoveredFontCache = new(14);
    // Type 3 encodings are rebuilt per text operator otherwise; the table is a pure function
    // of the font dictionary and is never modified after it is built.
    private readonly BoundedCache<PdfDictionary, string[]> _type3EncodingCache =
        new(64, ReferenceEqualityComparer.Instance);
    private readonly BoundedCache<PdfStream, ParsedStream> _streamInstructionCache;
    private readonly BoundedCache<RenderCacheKey, PdfRenderedPage> _renderCache = new(
        16, maximumWeight: MaximumRenderedPageCacheBytes,
        weight: page => page.Pixels.Length);
    // These caches are initialized from a shared instance when the caller supplies one, so
    // renderers on the same document can reuse parsed content, decoded images, glyph masks,
    // flattened glyph outlines, and parsed fonts.
    private readonly BoundedCache<PdfDictionary, PdfExtractionFont> _fontCache;
    private readonly BoundedCache<PdfGlyphOutline, IReadOnlyList<Point[]>> _glyphPathCache;
    private readonly BoundedCache<ImageCacheKey, DecodedImage> _imageCache;
    // A d1 glyph is a shape painted in the text's current color, so ISO 32000-2 9.6.4 has the
    // color operators inside it ignored. The filtered program is kept per glyph stream.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<PdfStream,
        IReadOnlyList<PdfContentInstruction>> _uncoloredGlyphs = new(ReferenceEqualityComparer.Instance);
    private static readonly HashSet<string> GlyphColorOperators =
        ["g", "G", "rg", "RG", "k", "K", "cs", "CS", "sc", "SC", "scn", "SCN"];

    private IReadOnlyList<PdfContentInstruction> UncoloredGlyph(PdfStream glyph,
        IReadOnlyList<PdfContentInstruction> instructions) =>
        instructions.Count > 0 && instructions[0].Operator == "d1"
            ? _uncoloredGlyphs.GetOrAdd(glyph, _ =>
                [.. instructions.Where(instruction => !GlyphColorOperators.Contains(instruction.Operator))])
            : instructions;

    private static BoundedCache<PdfDictionary, PdfExtractionFont> CreateFontCache() =>
        new(256, ReferenceEqualityComparer.Instance);
    private static BoundedCache<int, (IReadOnlyList<PdfContentInstruction> Instructions,
        IReadOnlySet<string> Diagnostics)> CreateInstructionCache() => new(32);
    private static BoundedCache<PdfStream, ParsedStream> CreateStreamInstructionCache() => new(
        512, ReferenceEqualityComparer.Instance,
        PdfContentStreamReader.MaximumSourceBytes, parsed => parsed.SourceBytes);
    private static BoundedCache<PdfGlyphOutline, IReadOnlyList<Point[]>> CreateGlyphPathCache() =>
        new(4096, ReferenceEqualityComparer.Instance,
            MaximumFlattenedGlyphCacheBytes,
            paths => paths.Sum(path => (long)path.Length * sizeof(double) * 2));
    private static BoundedCache<ImageCacheKey, DecodedImage> CreateImageCache() =>
        new(64, maximumWeight: MaximumInRenderImageCacheBytes,
            weight: image => image.Samples.LongLength + (image.Alpha?.LongLength ?? 0));

    /// <summary>
    /// Caches that can be reused across several <see cref="PdfPageRenderer"/> instances that
    /// open the same immutable document. Sharing lets sibling renderers (viewer, sidebar
    /// thumbnails, print preview, export) skip parsing the same content, decoding the same
    /// image, reading the same color profile, and rasterizing the same glyph mask on every
    /// renderer. The cached entries remain bounded, so total memory does not grow with the
    /// number of renderers.
    /// </summary>
    public sealed class SharedCache
    {
        internal readonly BoundedCache<PdfDictionary, PdfExtractionFont> FontCache;
        internal readonly BoundedCache<int, (IReadOnlyList<PdfContentInstruction> Instructions,
            IReadOnlySet<string> Diagnostics)> InstructionCache;
        internal readonly BoundedCache<PdfStream, ParsedStream> StreamInstructionCache;
        internal readonly BoundedCache<PdfGlyphOutline, IReadOnlyList<Point[]>> GlyphPathCache;
        internal readonly BoundedCache<ImageCacheKey, DecodedImage> ImageCache;
        internal readonly BoundedCache<GlyphMaskKey, GlyphMask?> GlyphMaskCache;
        internal readonly BoundedCache<GlyphMaskKey, GlyphGeometry?> GlyphGeometryCache;
        internal readonly BoundedCache<PdfObject, (PdfColorTransform? Transform, int Bytes)> ColorProfileCache;
        internal readonly BoundedCache<string, byte[]> IccBytesCache;

        /// <summary>Creates a fresh shared cache with the engine's default per-cache limits.</summary>
        public SharedCache()
        {
            FontCache = CreateFontCache();
            InstructionCache = CreateInstructionCache();
            StreamInstructionCache = CreateStreamInstructionCache();
            GlyphPathCache = CreateGlyphPathCache();
            ImageCache = CreateImageCache();
            GlyphMaskCache = CreateGlyphMaskCache();
            GlyphGeometryCache = CreateGlyphGeometryCache();
            ColorProfileCache = CreateColorProfileCache();
            IccBytesCache = CreateIccBytesCache();
        }
    }

    /// <summary>Creates a renderer for an immutable document.</summary>
    public PdfPageRenderer(PdfDocument document, IPdfFontResolver? fontResolver = null)
        : this(document, fontResolver, sharedCache: null) { }

    /// <summary>
    /// Creates a renderer for an immutable document, optionally reusing parsed-content,
    /// decoded-image, color-profile, and glyph caches held by <paramref name="sharedCache"/>.
    /// Passing the same instance to multiple renderers for the same document avoids repeated setup work.
    /// </summary>
    public PdfPageRenderer(PdfDocument document, IPdfFontResolver? fontResolver,
        SharedCache? sharedCache)
        : this(document, fontResolver, sharedCache, jpegDecoder: null) { }

    /// <summary>Creates a renderer with an optional compatible JPEG decoder.</summary>
    public PdfPageRenderer(PdfDocument document, IPdfFontResolver? fontResolver,
        SharedCache? sharedCache, IPdfJpegDecoder? jpegDecoder)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _jpegDecoder = jpegDecoder;
        _pdf20BlendEndpoints = UsesCorrectedBlendEndpoints(document);
        _outputProfiles = new Lazy<(PdfColorTransform? Transform, bool Unavailable)>[4];
        for (int intent = 0; intent < _outputProfiles.Length; intent++)
        {
            int selected = intent;
            _outputProfiles[intent] = new(() => ReadOutputProfile(selected));
        }
        if (!document.CanReadPageContent)
            throw new InvalidOperationException("Authenticate the document before rendering pages.");
        _content = new PdfPageContentReader(document);
        _fontResolver = fontResolver;
        _tree = PdfPageTree.Read(document, allowCycleRecovery: true);
        _pages = PdfPageInformation.Read(document);
        _boxes = PdfPageBoxInformation.Read(document);
        _pageResources = [.. Enumerable.Range(0, _pages.Count).Select(PageResources)];
        PdfOptionalContentInfo optionalContent = PdfOptionalContentReader.Read(_document);
        _hiddenOptionalContentGroups = optionalContent.Groups
            .Where(group => !optionalContent.ViewVisibleGroupObjectNumbers.Contains(group.ObjectNumber))
            .Select(group => group.ObjectNumber).ToHashSet();
        _printHiddenOptionalContentGroups = optionalContent.Groups
            .Where(group => !(group.IsVisibleWhenPrinting ?? group.IsInitiallyVisible))
            .Select(group => group.ObjectNumber).ToHashSet();
        _fontCache = sharedCache?.FontCache ?? CreateFontCache();
        _instructionCache = sharedCache?.InstructionCache ?? CreateInstructionCache();
        _streamInstructionCache = sharedCache?.StreamInstructionCache
            ?? CreateStreamInstructionCache();
        _glyphPathCache = sharedCache?.GlyphPathCache ?? CreateGlyphPathCache();
        _imageCache = sharedCache?.ImageCache ?? CreateImageCache();
        _glyphMaskCache = sharedCache?.GlyphMaskCache ?? CreateGlyphMaskCache();
        _glyphGeometryCache = sharedCache?.GlyphGeometryCache ?? CreateGlyphGeometryCache();
        _colorProfiles = sharedCache?.ColorProfileCache ?? CreateColorProfileCache();
        _iccBytes = sharedCache?.IccBytesCache ?? CreateIccBytesCache();
    }

    private static bool UsesCorrectedBlendEndpoints(PdfDocument document)
    {
        if (document.Header.Version.CompareTo(PdfVersion.Pdf20) >= 0) return true;
        if (!document.Trailer.TryGetValue(new PdfName("Root"u8), out PdfObject root)) return false;
        if (root is PdfIndirectReference rootReference) root = document.Resolve(rootReference);
        if (root is not PdfDictionary catalog) return false;
        bool pdf17 = document.Header.Version.CompareTo(PdfVersion.Pdf17) >= 0;
        if (catalog.TryGetValue(new PdfName("Version"u8), out PdfObject version))
        {
            if (version is PdfIndirectReference versionReference) version = document.Resolve(versionReference);
            if (version is PdfName name)
            {
                string declared = name.ValueAsLatin1();
                if (declared is "2.0" or "2.1" or "2.2" or "2.3" or "2.4"
                    or "2.5" or "2.6" or "2.7" or "2.8" or "2.9") return true;
                pdf17 |= declared == "1.7";
            }
        }
        if (!pdf17 || !catalog.TryGetValue(new PdfName("Extensions"u8), out PdfObject extensions))
            return false;
        try
        {
            PdfObject ResolveValue(PdfObject value) => value is PdfIndirectReference reference
                ? document.Resolve(reference) : value;
            // Adobe's cumulative PDF 1.7 extension level 5 introduced the same
            // ColorDodge and ColorBurn endpoint correction later adopted by PDF 2.0.
            return ResolveValue(extensions) is PdfDictionary dictionary
                && dictionary.TryGetValue(new PdfName("ADBE"u8), out PdfObject adobe)
                && ResolveValue(adobe) is PdfDictionary extension
                && extension.TryGetValue(new PdfName("BaseVersion"u8), out PdfObject baseVersion)
                && ResolveValue(baseVersion) is PdfName { } baseName && baseName.ValueAsLatin1() == "1.7"
                && extension.TryGetValue(new PdfName("ExtensionLevel"u8), out PdfObject level)
                && ResolveValue(level) is PdfInteger { Value: >= 5 };
        }
        catch (Exception exception) when (exception is FormatException or InvalidDataException
            or PdfFilterException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Renders the currently supported page operators into BGRA32 pixels.</summary>
    public PdfRenderedPage Render(int pageIndex, PdfRenderOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (pageIndex < 0 || pageIndex >= _pages.Count)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        cancellationToken.ThrowIfCancellationRequested();
        if (options.Proof is { Enabled: true })
            throw new NotSupportedException("Printer proof output is not implemented for byte rendering.");
        if (!options.CacheResult || options.SeparationPlate is not null)
            return RenderUncached(pageIndex, options, cancellationToken);
        var key = new RenderCacheKey(pageIndex, options.Width, options.Height,
            options.TransparentBackground, options.IncludeAnnotations,
            options.IncludeFormFields, options.IncludeRedactionMarks,
            options.IncludeMeasurementAnnotations, options.ForPrinting,
            options.IncludePushButtonFields, options.IncludeSignedSignatureFields,
            options.WorkingCmykProfile.ContentSha256);
        return _renderCache.GetOrAdd(key,
            _ => RenderUncached(pageIndex, options, cancellationToken));
    }

    /// <summary>Renders into caller-owned BGRA32 storage and returns page diagnostics without caching pixels.</summary>
    /// <remarks>The destination must hold Width * Height * 4 bytes. Cancellation can leave partial pixels.</remarks>
    public IReadOnlyList<string> RenderInto(int pageIndex, PdfRenderOptions options, byte[] destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(destination);
        if (pageIndex < 0 || pageIndex >= _pages.Count)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (destination.Length < checked(options.Width * options.Height * 4))
            throw new ArgumentException("The destination is too small for the rendered page.", nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();
        return RenderUncached(pageIndex, options, cancellationToken, destination).Diagnostics;
    }

    /// <summary>Renders a pixel region using the full page's pixel grid and geometry.</summary>
    public PdfRenderedPage RenderRegion(int pageIndex, PdfRenderOptions options,
        int left, int top, int width, int height, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (pageIndex < 0 || pageIndex >= _pages.Count)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (left < 0 || top < 0 || width <= 0 || height <= 0
            || (long)left + width > options.Width || (long)top + height > options.Height)
            throw new ArgumentOutOfRangeException(nameof(width), "The region must fit inside the page raster.");
        cancellationToken.ThrowIfCancellationRequested();
        return RenderUncached(pageIndex, options, cancellationToken,
            region: (left, top, left + width, top + height));
    }

    /// <summary>Renders a pixel region into caller-owned, tightly packed BGRA32 storage.</summary>
    /// <remarks>
    /// Geometry and sampling use the full page's pixel grid. The destination must hold
    /// width * height * 4 bytes. Extra bytes are untouched. Pixels are never cached, and
    /// cancellation can leave partial pixels in the caller's buffer.
    /// </remarks>
    public IReadOnlyList<string> RenderRegionInto(int pageIndex, PdfRenderOptions options,
        int left, int top, int width, int height, byte[] destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(destination);
        if (pageIndex < 0 || pageIndex >= _pages.Count)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (left < 0 || top < 0 || width <= 0 || height <= 0
            || (long)left + width > options.Width || (long)top + height > options.Height)
            throw new ArgumentOutOfRangeException(nameof(width), "The region must fit inside the page raster.");
        if (destination.Length < checked(width * height * 4))
            throw new ArgumentException("The destination is too small for the rendered region.", nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();
        return RenderUncached(pageIndex, options, cancellationToken, destination,
            (left, top, left + width, top + height)).Diagnostics;
    }

    // Repairs made while reading the document or page tree. They describe the file, not
    // the paint operations, so they never limit which render path can draw the page.
    private HashSet<string> DocumentRecoveryDiagnostics(int pageIndex)
    {
        var diagnostics = new HashSet<string>(_document.RecoveryDiagnostics);
        if (_document.RecoveredUnnormalizedPassword)
            diagnostics.Add("The supplied password authenticated a legacy unnormalized Unicode password hash.");
        if (_tree.RecoveredCycle) diagnostics.Add("A cyclic page-tree reference was omitted.");
        if (_recoveredPageResources.Contains(pageIndex))
            diagnostics.Add("Invalid page resources were treated as empty.");
        return diagnostics;
    }

    private PdfRenderedPage RenderUncached(int pageIndex, PdfRenderOptions options,
        CancellationToken cancellationToken, byte[]? destination = null,
        (int Left, int Top, int Right, int Bottom)? region = null, float[]? preciseRgb = null,
        PreciseCmykWorkingSpace? preciseCmyk = null, float[]? preciseProcess = null,
        PreciseProcessPlan? preciseProcessPlan = null, float[]? composedInk = null,
        long composedSpotPlateBudget = long.MaxValue)
    {
        // composedInk receives the composed ink of a byte render in encoded sRGB floats; the caller proofs it.
        if (preciseRgb is null && composedInk is null && options.Proof is { Enabled: true })
            throw new NotSupportedException("Printer proof output is not implemented for byte rendering.");
        using PageGlyphMaskScope pageGlyphMasks = EnterPageGlyphMasks();
        // Untagged process inks display through this render's working CMYK profile, including
        // on parallel row workers, which inherit the scope.
        using PdfCmykDisplayTable.Scope workingCmyk = PdfCmykDisplayTable.Use(options.WorkingCmykProfile);
        var (Left, Top, Right, Bottom) = region ?? (Left: 0, Top: 0, Right: options.Width, Bottom: options.Height);
        int rasterWidth = Right - Left, rasterHeight = Bottom - Top;
        using FunctionWork.Scope functionWork = FunctionWork.Enter(
            (long)rasterWidth * rasterHeight, FunctionWorkLimit, cancellationToken);
        bool pageHasGroup = _tree.Pages[pageIndex].Dictionary.TryGetValue(Name("Group"), out _);
        // Compositing an RGB or gray page group on a transparent backdrop and imposing it on
        // the paper afterward only changes the result when something blends against that
        // backdrop. Pages that paint with Normal blending composite identically straight onto
        // white, and the opaque paths are much faster there, so they keep the white backdrop.
        // Native CMYK groups blend in ink space, where the paper matters even for Normal paint.
        bool cmykGroup = pageHasGroup
            && CmykGroup(_tree.Pages[pageIndex].Dictionary, _pageResources[pageIndex], false);
        bool isolatePageGroup = pageHasGroup && options.SeparationPlate is null
            && (cmykGroup
                ? CmykGroup(_tree.Pages[pageIndex].Dictionary, _pageResources[pageIndex], false,
                    nativeOnly: true)
                : PageBlendsAgainstBackdrop(pageIndex, options, cancellationToken));
        byte background = options.TransparentBackground || isolatePageGroup ? (byte)0 : (byte)255;
        var pixels = new RasterSurface(destination ?? GC.AllocateUninitializedArray<byte>(
            checked(rasterWidth * rasterHeight * 4)), Left, Top, rasterWidth, rasterHeight,
            _pdf20BlendEndpoints) { PreciseRgb = preciseRgb, PreciseCmyk = preciseRgb is null ? null : preciseCmyk,
                PreciseProcess = preciseProcess, PreciseProcessPlan = preciseProcessPlan };
        cancellationToken.ThrowIfCancellationRequested();
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(
            pixels.Data.AsSpan(0, pixels.Length))
            .Fill(0x00FFFFFFu | (uint)background << 24);
        if (preciseRgb is not null)
            for (int offset = 0; offset < preciseRgb.Length; offset += 4)
            {
                if ((offset & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                preciseRgb[offset] = preciseRgb[offset + 1] = preciseRgb[offset + 2] = 1;
                preciseRgb[offset + 3] = background / 255f;
            }

        PdfPageInformation page = _pages[pageIndex];
        PdfPageBoxBounds crop = _boxes[pageIndex].CropBox;
        bool quarterTurn = page.Rotation is 90 or 270;
        double displayWidth = quarterTurn ? page.Height : page.Width;
        double displayHeight = quarterTurn ? page.Width : page.Height;
        double scaleX = options.Width / displayWidth;
        double scaleY = options.Height / displayHeight;
        var frame = new RasterFrame(options.Width, options.Height, scaleX, scaleY);
        var strokePools = new StrokeBatch.Pools();
        Matrix normalize = new(1, 0, 0, 1,
            -Math.Max(crop.Left, page.Left), -Math.Max(crop.Bottom, page.Bottom));
        Matrix rotate = page.Rotation switch
        {
            90 => new Matrix(0, -1, 1, 0, 0, page.Width),
            180 => new Matrix(-1, 0, 0, -1, page.Width, page.Height),
            270 => new Matrix(0, 1, -1, 0, page.Height, 0),
            _ => Matrix.Identity
        };
        var initialState = new GraphicsState(normalize.Then(rotate), Color.Black, Color.Black,
            1, 1, 1, RendererLineCap.Butt, RendererLineJoin.Miter, 10,
            Array.AsReadOnly(Array.Empty<double>()), 0, RendererBlendMode.Normal, region.HasValue
                ? [new ClipRegion(CoverageMask.Rectangle(Left, Top, Right, Bottom), storageBounds: true)] : [],
            false, null, null, false, null, null,
            new ImageColorSpace(1, null), new ImageColorSpace(1, null), null, null);
        var diagnostics = DocumentRecoveryDiagnostics(pageIndex);
        // Diagnostics repeat once, so the images left out are listed on their own, with where they would have gone.
        var undrawnImages = new List<(int Left, int Top, int Right, int Bottom)>();
        var activeForms = new HashSet<PdfStream>();
        long preciseGroupStorage = 0;
        // Float renders count group pixel arrays and graphics-state soft-mask storage beside the
        // frame's own 36 bytes a pixel against the frame budget. What a page's masks and groups need
        // depends on its content, not on the caller's request, so a page whose masks or groups do
        // not fit is refused like any other page the float path cannot draw, and callers fall back
        // to the byte render as they do for unsupported content.
        long preciseRootStorage = checked((long)rasterWidth * rasterHeight * (preciseProcess is null ? 36 : 52));
        long preciseMaskStorage = 0;
        Action<long>? chargePreciseMask = preciseRgb is null ? null : bytes =>
        {
            if (bytes > 0 && checked(preciseRootStorage + preciseGroupStorage
                + Interlocked.Read(ref preciseMaskStorage) + bytes) > options.PixelByteLimit)
                throw new NotSupportedException("The high-precision soft masks exceed the combined pixel storage limit.");
            Interlocked.Add(ref preciseMaskStorage, bytes);
        };
        int recoveredFormExpansions = 0;
        int deepFormExpansions = 0;
        // Every nested content run (a Form XObject or one tiling pattern cell) counts here whatever
        // its depth, so content that fans out without a cycle or deep nesting still has a ceiling.
        long nestedContentRuns = 0;
        var activePatterns = new HashSet<PdfStream>();
        IReadOnlySet<int> hiddenOptionalContentGroups = options.ForPrinting
            ? _printHiddenOptionalContentGroups : _hiddenOptionalContentGroups;
        PdfDictionary pageResources = _pageResources[pageIndex];
        PdfColorTransform? outputProfile = pageHasGroup ? null : OutputProfile(null);
        PdfColorTransform? pageProfile = ReadGroupProfile(_tree.Pages[pageIndex].Dictionary, pageResources, diagnostics);
        bool considerRgbSpotShadow = false;
        if (options.SeparationPlate is not null || composedInk is not null)
        {
            // A plate preview draws everything as ink so each process channel and named
            // colorant can be read back on its own. An overprint proof composes the same inks.
            PdfColorTransform? inkProfile = outputProfile
                ?? (CmykGroup(_tree.Pages[pageIndex].Dictionary, pageResources, false) ? pageProfile : null);
            // A proof reads RGB, gray and ICC paint into the ink through the document's output intent, also
            // on a page with a transparency group, and otherwise through the working CMYK profile.
            if (composedInk is not null) inkProfile ??= OutputProfile(null) ?? preciseCmyk?.InkTransform;
            pixels.EnableInk(Color.White, profile: inkProfile);
            pixels.TrackSpotUnits = options.SeparationPlate is not null;
            pixels.SpotPlateBudget = composedSpotPlateBudget;
        }
        else if (outputProfile is not null)
        {
            if (preciseRgb is null)
                pixels.EnableInk(Color.White, profile: outputProfile);
        }
        else if (CmykGroup(_tree.Pages[pageIndex].Dictionary, pageResources, false))
            pixels.EnableInk(Color.White, profile: pageProfile);
        else if (pageProfile is { Components: 1 or 3 }) pixels.EnableRgb(Color.White, pageProfile);
        else if (!pageHasGroup)
            considerRgbSpotShadow = true;
        RasterSurface pageSurface = pixels;
        int previousParallelism = _rowParallelism;
        int previousJpeg2000PaintParallelism = _jpeg2000PaintParallelism;
        _rowParallelism = Math.Max(1, options.MaximumParallelism);
        _jpeg2000PaintParallelism = Math.Max(1, options.Jpeg2000PaintParallelism);
        try
        {
            if (preciseRgb is null && considerRgbSpotShadow && RequiresRgbSpotShadow(pageIndex, pageResources,
                _tree.Pages[pageIndex].Dictionary, diagnostics, cancellationToken))
                pixels.EnableRgbSpotShadow();
            ImageColorSpace initialGray = ReadColorSpace(Name("DeviceGray"), pageResources, 0, diagnostics: diagnostics).ForDestination(pixels);
            if (initialGray.IsDefault)
            {
                Color initialColor = initialGray.InitialPaint(out double[]? initialComponents);
                initialState = initialState with
                {
                    Fill = initialColor, Stroke = initialColor,
                    FillColorSpace = initialGray, StrokeColorSpace = initialGray,
                    FillComponents = initialComponents, StrokeComponents = initialComponents
                };
            }
            Process(ReadInstructions(pageIndex, diagnostics, cancellationToken),
                pageResources, initialState, 0);
            RenderAppearances();
            if (options.SeparationPlate is string plate) pixels.ExtractPlate(plate, cancellationToken);
            else if (composedInk is not null) pixels.ConvertInkToPrecise(composedInk, preciseCmyk!, cancellationToken, ComposedInkConversionObserver);
            else pixels.ConvertToBgra(cancellationToken);
            float[]? imposedPrecise = preciseRgb ?? composedInk;
            if (isolatePageGroup && !options.TransparentBackground)
            {
                // The completed page group is imposed on the medium with Normal blending.
                for (int offset = 0; offset < pixels.Length; offset += 4)
                {
                    if ((offset & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    if (imposedPrecise is not null)
                    {
                        float preciseAlpha = imposedPrecise[offset + 3];
                        for (int channel = 0; channel < 3; channel++)
                            imposedPrecise[offset + channel] = imposedPrecise[offset + channel] * preciseAlpha + (1 - preciseAlpha);
                        imposedPrecise[offset + 3] = 1;
                    }
                    int alpha = pixels.Data[offset + 3];
                    for (int channel = 0; channel < 3; channel++)
                        pixels.Data[offset + channel] = (byte)((pixels.Data[offset + channel] * alpha
                            + 255 * (255 - alpha) + 127) / 255);
                    pixels.Data[offset + 3] = 255;
                }
            }
            return new PdfRenderedPage(rasterWidth, rasterHeight, pixels.Data, diagnostics) { UndrawnImages = undrawnImages };
        }
        finally
        {
            _rowParallelism = previousParallelism;
            _jpeg2000PaintParallelism = previousJpeg2000PaintParallelism;
            pageSurface.ReleaseInk();
            _imageCache.RemoveAboveWeight(MaximumDecodedImageCacheBytes);
        }

        void Process(IEnumerable<PdfContentInstruction> instructions,
            PdfDictionary resources, GraphicsState initial, int depth,
            bool beginKnockoutObjects = true)
        {
            if (depth > 32) throw new FormatException("Form XObject nesting limit exceeded.");
            if (depth > 0 && ++nestedContentRuns > MaximumNestedContentRuns)
                throw new FormatException("Nested content work limit exceeded.");
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new InsufficientExecutionStackException(
                    "Nested PDF rendering exceeds the available execution stack.");
            ProcessCore(instructions, resources, initial, depth, beginKnockoutObjects);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void ProcessCore(IEnumerable<PdfContentInstruction> instructions,
            PdfDictionary resources, GraphicsState initial, int depth,
            bool beginKnockoutObjects)
        {
            using var clipScratch = new ClipScratchScope();
            using var opaqueFills = new OpaqueFillSequence(pixels, frame, cancellationToken);
            using var preciseMasks = new PreciseMaskScope();
            // Disposed first, so a run still pending at the end of the stream is painted while
            // its clips are alive.
            using var strokeBatch = new StrokeBatch(pixels, frame, _rowParallelism, strokePools, cancellationToken);
            clipScratch.PendingFills = opaqueFills;
            clipScratch.PendingStrokes = strokeBatch;
            GraphicsState state = RebindNamedColors(initial, pixels);
            ImageColorSpace? deviceGray = null, deviceRgb = null, deviceCmyk = null;
            ImageColorSpace DeviceSpace(int components)
            {
                ImageColorSpace? space = components switch { 1 => deviceGray, 3 => deviceRgb, _ => deviceCmyk };
                if (space is not null && space.BlackPointCompensationEnabled == state.BlackPointCompensation
                    && (!(space.HasIccSource || state.BlackPointCompensation) || space.Intent == state.RenderingIntent)) return space;
                string name = components switch { 1 => "DeviceGray", 3 => "DeviceRGB", _ => "DeviceCMYK" };
                space = ReadColorSpace(Name(name), resources, 0, diagnostics: diagnostics, intent: state.RenderingIntent);
                space = space.ForDestination(pixels, state.BlackPointCompensation, diagnostics);
                if (components == 1) deviceGray = space;
                else if (components == 3) deviceRgb = space;
                else deviceCmyk = space;
                return space;
            }
            var stack = new Stack<(GraphicsState Graphics, PdfDictionary? Font,
                PdfExtractionFont? ExtractionFont, double FontSize,
                double CharacterSpacing, double WordSpacing, double HorizontalScale,
                double Leading, double Rise, int RenderingMode, int ClipMark)>();
            var path = new List<List<Point>>();
            var freeSubpaths = new Stack<List<Point>>();
            List<Point>? subpath = null;
            var visibilityStack = new Stack<bool>();
            bool contentVisible = true;
            int compatibilityDepth = 0;
            byte[]? textClipCoverage = null;
            byte[]? textClipMask = null;
            bool? pendingClipEvenOdd = null;
            Matrix textMatrix = Matrix.Identity, textLineMatrix = Matrix.Identity;
            PdfDictionary? textFont = null;
            PdfExtractionFont? extractionFont = null;
            double textSize = 0, characterSpacing = 0, wordSpacing = 0;
            double horizontalScale = 1, textLeading = 0, textRise = 0;
            int textRenderingMode = 0;
            foreach (PdfContentInstruction instruction in instructions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (pixels.PreciseRgb is not null && options.Proof is { Enabled: true }
                    && !PreciseProofOperationSupported(instruction.Operator)
                    && !(pixels.PreciseProcess is not null && instruction.Operator is "k" or "K"))
                    throw new NotSupportedException($"Printer proof operator {instruction.Operator} is not implemented.");
                if (pixels.PreciseRgb is not null && !PreciseOperationSupported(instruction.Operator))
                    throw new NotSupportedException($"High-precision operator {instruction.Operator} is not implemented.");
                using var inputProfile = pixels.PrepareInput(state.RenderingIntent);
                IReadOnlyList<PdfObject> values = instruction.Operands;
                double N(int index) => instruction.TryGetNumber(index, out double number)
                    ? number : Number(values[index]);
                if (instruction.Operator is "BMC" or "BDC")
                {
                    visibilityStack.Push(contentVisible);
                    if (instruction.Operator == "BDC")
                        contentVisible &= OptionalContentVisible(values, resources, hiddenOptionalContentGroups);
                    continue;
                }
                if (instruction.Operator == "EMC")
                {
                    contentVisible = visibilityStack.Count > 0
                        ? visibilityStack.Pop() : contentVisible;
                    continue;
                }
                if (!contentVisible) continue;
                if (strokeBatch.HasPending && !StrokeBatch.Keeps(instruction.Operator)) strokeBatch.Flush();
                if (IsPaintingOperation(instruction)
                    && (instruction.Operator is not ("f" or "F" or "f*") || state.Knockout is not null))
                    opaqueFills.Flush();
                if (beginKnockoutObjects && IsPaintingOperation(instruction))
                    state.Knockout?.BeginObject();
                switch (instruction.Operator)
                {
                case "q":
                    stack.Push((state, textFont, extractionFont, textSize,
                        characterSpacing, wordSpacing, horizontalScale, textLeading,
                        textRise, textRenderingMode, clipScratch.Save()));
                    break;
                case "Q":
                    if (stack.Count > 0)
                    {
                        int clipMark;
                        (state, textFont, extractionFont, textSize, characterSpacing,
                            wordSpacing, horizontalScale, textLeading, textRise,
                            textRenderingMode, clipMark) = stack.Pop();
                        clipScratch.Restore(clipMark);
                        preciseMasks.Restore(stack.Count);
                    }
                    // The current path is not part of the graphics state, so a restore leaves it alone.
                    break;
                case "cm" when values.Count == 6:
                    if (_document.UsesCompatibilityRecovery
                        && values.Any(value => value is not (PdfInteger or PdfReal)))
                    {
                        diagnostics.Add("An invalid transformation operation was ignored.");
                        break;
                    }
                    state = state with
                    {
                        Transform = new Matrix(N(0), N(1), N(2), N(3), N(4), N(5)).Then(state.Transform)
                    };
                    break;
                case "g" when values.Count == 1:
                case "rg" when values.Count == 3:
                case "k" when values.Count == 4:
                    ImageColorSpace deviceFill = DeviceSpace(values.Count);
                    state = state with
                    {
                        Fill = ReadDevicePaint(deviceFill, values, out double[]? deviceFillComponents),
                        FillColorSpace = deviceFill,
                        FillComponents = deviceFillComponents,
                        FillOperands = values,
                        FillPatternSpace = false,
                        FillPatternBase = null,
                        FillPattern = null
                    };
                    break;
                case "scn" when state.FillPatternSpace && values.Count > 0
                    && values[^1] is PdfName fillPatternName:
                    if (!TryGetPattern(resources, fillPatternName,
                        out PatternPaint? fillPattern, out int paintType)
                        || fillPattern!.Shading is not null && values.Count != 1
                        || fillPattern.Tiling is not null && paintType == 1 && values.Count != 1
                        || fillPattern.Tiling is not null && paintType == 2
                            && (state.FillPatternBase is null
                            || values.Count != state.FillPatternBase.Components + 1))
                    {
                        diagnostics.Add("Pattern rendering is not implemented.");
                        break;
                    }
                    Color? baseColor = fillPattern.Tiling is not null && paintType == 2
                        ? state.FillPatternBase!.Convert(values.Take(values.Count - 1)
                            .Select(value => Number(Resolve(value))).ToArray())
                        : null;
                    state = state with
                    {
                        FillPattern = fillPattern with { BaseColor = baseColor },
                        FillOperands = state.FillPatternBase is not null ? values : null
                    };
                    break;
                case "cs" when values.Count == 1:
                    if (TryReadPatternColorSpace(values[0], resources,
                        out ImageColorSpace? fillPatternBase, diagnostics: diagnostics, intent: state.RenderingIntent))
                    {
                        state = state with
                        {
                            FillPatternSpace = true,
                            Fill = Color.NonPainting,
                            FillComponents = null,
                            FillOperands = null,
                            FillColorSpace = null,
                            FillPatternBase = fillPatternBase?.ForDestination(pixels, state.BlackPointCompensation, diagnostics),
                            FillPattern = null
                        };
                    }
                    else
                    {
                        ImageColorSpace fillSpace;
                        try
                        {
                            fillSpace = ReadColorSpace(values[0], resources, 0,
                                diagnostics: diagnostics, intent: state.RenderingIntent)
                                .ForDestination(pixels, state.BlackPointCompensation, diagnostics);
                        }
                        catch (Exception exception) when (_document.UsesCompatibilityRecovery
                            && (exception is NotSupportedException or FormatException))
                        {
                            diagnostics.Add(exception is FunctionWorkException ? exception.Message
                                : "An invalid fill color space was replaced with DeviceGray.");
                            fillSpace = new ImageColorSpace(1, null)
                                .ForDestination(pixels, state.BlackPointCompensation, diagnostics);
                        }
                        if (pixels.PreciseRgb is not null && !fillSpace.DoesNotPaint
                            && (fillSpace.HasProcessColorants || fillSpace.ContainsSpotColorants || fillSpace.MultiConverter is not null))
                            throw new NotSupportedException("High-precision named-color rendering is not implemented.");
                        state = state with
                        {
                            FillColorSpace = fillSpace,
                            Fill = ReadInitialPaint(fillSpace, diagnostics, out double[]? initialFill),
                            FillComponents = initialFill,
                            FillOperands = null,
                            FillPatternSpace = false,
                            FillPatternBase = null,
                            FillPattern = null
                        };
                    }
                    break;
                case "sc" or "scn" when !state.FillPatternSpace
                    && state.FillColorSpace is not null:
                    state = state with
                    {
                        Fill = ReadPaintColor(state.FillColorSpace, values, state.Fill, diagnostics,
                            state.FillComponents, out double[]? fillComponents),
                        FillComponents = fillComponents,
                        FillOperands = values.Count >= state.FillColorSpace.Components ? values : state.FillOperands
                    };
                    break;
                case "G" when values.Count == 1:
                case "RG" when values.Count == 3:
                case "K" when values.Count == 4:
                    ImageColorSpace deviceStroke = DeviceSpace(values.Count);
                    state = state with
                    {
                        Stroke = ReadDevicePaint(deviceStroke, values, out double[]? deviceStrokeComponents),
                        StrokeColorSpace = deviceStroke,
                        StrokeComponents = deviceStrokeComponents,
                        StrokeOperands = values,
                        StrokePatternSpace = false,
                        StrokePatternBase = null,
                        StrokePattern = null
                    };
                    break;
                case "CS" when values.Count == 1:
                    if (TryReadPatternColorSpace(values[0], resources,
                        out ImageColorSpace? strokePatternBase, diagnostics: diagnostics, intent: state.RenderingIntent))
                    {
                        state = state with
                        {
                            StrokePatternSpace = true,
                            Stroke = Color.NonPainting,
                            StrokeComponents = null,
                            StrokeOperands = null,
                            StrokeColorSpace = null,
                            StrokePatternBase = strokePatternBase?.ForDestination(pixels, state.BlackPointCompensation, diagnostics),
                            StrokePattern = null
                        };
                    }
                    else
                    {
                        ImageColorSpace strokeSpace;
                        try
                        {
                            strokeSpace = ReadColorSpace(values[0], resources, 0,
                                diagnostics: diagnostics, intent: state.RenderingIntent)
                                .ForDestination(pixels, state.BlackPointCompensation, diagnostics);
                        }
                        catch (Exception exception) when (_document.UsesCompatibilityRecovery
                            && (exception is NotSupportedException or FormatException))
                        {
                            diagnostics.Add(exception is FunctionWorkException ? exception.Message
                                : "An invalid stroke color space was replaced with DeviceGray.");
                            strokeSpace = new ImageColorSpace(1, null)
                                .ForDestination(pixels, state.BlackPointCompensation, diagnostics);
                        }
                        if (pixels.PreciseRgb is not null && !strokeSpace.DoesNotPaint
                            && (strokeSpace.HasProcessColorants || strokeSpace.ContainsSpotColorants || strokeSpace.MultiConverter is not null))
                            throw new NotSupportedException("High-precision named-color rendering is not implemented.");
                        state = state with
                        {
                            StrokeColorSpace = strokeSpace,
                            Stroke = ReadInitialPaint(strokeSpace, diagnostics, out double[]? initialStroke),
                            StrokeComponents = initialStroke,
                            StrokeOperands = null,
                            StrokePatternSpace = false,
                            StrokePatternBase = null,
                            StrokePattern = null
                        };
                    }
                    break;
                case "SC" or "SCN" when !state.StrokePatternSpace
                    && state.StrokeColorSpace is not null:
                    state = state with
                    {
                        Stroke = ReadPaintColor(state.StrokeColorSpace, values, state.Stroke, diagnostics,
                            state.StrokeComponents, out double[]? strokeComponents),
                        StrokeComponents = strokeComponents,
                        StrokeOperands = values.Count >= state.StrokeColorSpace.Components ? values : state.StrokeOperands
                    };
                    break;
                case "SCN" when state.StrokePatternSpace && values.Count > 0
                    && values[^1] is PdfName strokePatternName:
                    if (!TryGetPattern(resources, strokePatternName,
                        out PatternPaint? strokePattern, out int strokePaintType)
                        || strokePattern!.Shading is not null && values.Count != 1
                        || strokePattern.Tiling is not null && strokePaintType == 1
                            && values.Count != 1
                        || strokePattern.Tiling is not null && strokePaintType == 2
                            && (state.StrokePatternBase is null
                            || values.Count != state.StrokePatternBase.Components + 1))
                    {
                        diagnostics.Add("Pattern rendering is not implemented.");
                        break;
                    }
                    Color? strokeBaseColor = strokePattern.Tiling is not null
                        && strokePaintType == 2
                        ? state.StrokePatternBase!.Convert(values.Take(values.Count - 1)
                            .Select(value => Number(Resolve(value))).ToArray())
                        : null;
                    state = state with
                    {
                        StrokePattern = strokePattern with { BaseColor = strokeBaseColor },
                        StrokeOperands = state.StrokePatternBase is not null ? values : null
                    };
                    break;
                case "w" when values.Count == 1:
                    state = state with { LineWidth = Math.Max(0, N(0)) };
                    break;
                case "J" when values.Count == 1:
                    if (_document.UsesCompatibilityRecovery
                        && (values[0] is not (PdfInteger or PdfReal)
                            || !double.IsFinite(N(0)) || N(0) != Math.Truncate(N(0))
                            || N(0) is < 0 or > 2))
                    {
                        diagnostics.Add("An invalid line-cap operation was ignored.");
                        break;
                    }
                    double capValue = N(0);
                    if (capValue != Math.Truncate(capValue) || capValue is < 0 or > 2)
                        throw new FormatException("A line cap style is invalid.");
                    state = state with { LineCap = (RendererLineCap)(int)capValue };
                    break;
                case "j" when values.Count == 1:
                    if (_document.UsesCompatibilityRecovery
                        && (values[0] is not (PdfInteger or PdfReal)
                            || !double.IsFinite(N(0)) || N(0) != Math.Truncate(N(0))
                            || N(0) is < 0 or > 2))
                    {
                        diagnostics.Add("An invalid line-join operation was ignored.");
                        break;
                    }
                    double joinValue = N(0);
                    if (joinValue != Math.Truncate(joinValue) || joinValue is < 0 or > 2)
                        throw new FormatException("A line join style is invalid.");
                    state = state with { LineJoin = (RendererLineJoin)(int)joinValue };
                    break;
                case "M" when values.Count == 1:
                    if (_document.UsesCompatibilityRecovery
                        && (values[0] is not (PdfInteger or PdfReal)
                            || !double.IsFinite(N(0)) || N(0) < 1))
                    {
                        diagnostics.Add("An invalid miter-limit operation was ignored.");
                        break;
                    }
                    double miterLimit = N(0);
                    if (!double.IsFinite(miterLimit) || miterLimit < 1)
                        throw new FormatException("A miter limit is invalid.");
                    state = state with { MiterLimit = miterLimit };
                    break;
                case "d" when values.Count == 2 && Resolve(values[0]) is PdfArray dashArray:
                    double[] dashPattern = [.. dashArray.Select(item => Number(Resolve(item)))];
                    double dashPhase = Number(Resolve(values[1]));
                    if (dashPattern.Any(length => !double.IsFinite(length) || length < 0)
                        || dashPattern.Length > 0 && dashPattern.All(length => length == 0)
                        || !double.IsFinite(dashPhase))
                    {
                        if (_document.UsesCompatibilityRecovery)
                        {
                            diagnostics.Add("An invalid line-dash operation was ignored.");
                            break;
                        }
                        throw new FormatException("A line dash pattern is invalid.");
                    }
                    if (dashPhase < 0 && dashPattern.Length > 0)
                    {
                        double cycle = dashPattern.Sum()
                            * (dashPattern.Length % 2 == 0 ? 1 : 2);
                        dashPhase = (dashPhase % cycle + cycle) % cycle;
                    }
                    state = state with
                    {
                        DashPattern = Array.AsReadOnly(dashPattern),
                        DashPhase = dashPhase
                    };
                    break;
                case "gs" when values.Count == 1 && values[0] is PdfName stateName:
                    if (TryGetGraphicsState(resources, stateName, out double? fillAlpha,
                        out double? strokeAlpha, out RendererBlendMode? blendMode,
                        out bool unsupportedBlend, out PdfObject? softMaskValue,
                        out PdfObject? graphicsFontValue, out PdfDictionary? strokeSettings))
                    {
                        if (pixels.PreciseRgb is not null && !PreciseGraphicsStateSupported(strokeSettings!,
                            allowProcessOverprint: pixels.PreciseProcess is not null))
                            throw new NotSupportedException("This high-precision graphics state is not implemented.");
                        if (softMaskValue is not null) opaqueFills.Flush();
                        state = ApplyGraphicsStrokeSettings(state, strokeSettings!, diagnostics);
                        state = ApplyOverprintSettings(state, strokeSettings!);
                        if (strokeSettings!.TryGetValue(Name("RI"), out PdfObject? intentValue) && Resolve(intentValue) is PdfName graphicsIntent)
                            state = ApplyRenderingIntent(state, ReadRenderingIntent(graphicsIntent), pixels, diagnostics);
                        if (strokeSettings.TryGetValue(Name("UseBlackPtComp"), out PdfObject? blackPointValue))
                        {
                            bool compensate = ReadBlackPointPolicy(Resolve(blackPointValue), diagnostics);
                            if (compensate != state.BlackPointCompensation) opaqueFills.Flush();
                            state = ApplyRenderingIntent(state, state.RenderingIntent, pixels, diagnostics, compensate);
                        }
                        state = state with
                        {
                            FillAlpha = fillAlpha ?? state.FillAlpha,
                            StrokeAlpha = strokeAlpha ?? state.StrokeAlpha,
                            // ISO 32000 paints a blend mode the reader does not recognise as Normal.
                            BlendMode = unsupportedBlend ? RendererBlendMode.Normal : blendMode ?? state.BlendMode,
                            AlphaIsShape = strokeSettings.TryGetValue(Name("AIS"), out PdfObject? alphaShapeValue)
                                && Resolve(alphaShapeValue) is PdfBoolean alphaShape
                                    ? alphaShape.Value : state.AlphaIsShape,
                            GraphicsSoftMask = softMaskValue is null
                                ? state.GraphicsSoftMask
                                : ReadGraphicsSoftMask(softMaskValue, resources, state, depth),
                            Transfer = ReadTransfer(strokeSettings, state.Transfer, pixels, diagnostics)
                        };
                        if (softMaskValue is not null && chargePreciseMask is not null)
                            preciseMasks.Replace(state.GraphicsSoftMask, stack.Count);
                        if (graphicsFontValue is not null)
                        {
                            PdfArray font = ResolveArray(graphicsFontValue, 2, "A graphics-state font");
                            PdfDictionary dictionary = Resolve(font[0]) as PdfDictionary
                                ?? throw new FormatException("A graphics-state font dictionary is invalid.");
                            double size = Number(Resolve(font[1]));
                            if (!double.IsFinite(size))
                                throw new FormatException("A graphics-state font size is invalid.");
                            textFont = dictionary;
                            textSize = size;
                            extractionFont = null;
                        }
                    }
                    if (unsupportedBlend)
                        diagnostics.Add("Transparency blend-mode rendering is not implemented.");
                    break;
                case "m" when values.Count == 2:
                    subpath = BeginSubpath(state.Transform.Apply(N(0), N(1)));
                    break;
                case "l" when values.Count == 2 && subpath is not null:
                    subpath.Add(state.Transform.Apply(N(0), N(1)));
                    break;
                case "c" when values.Count == 6 && subpath is { Count: > 0 }:
                    AddCubic(subpath, subpath[^1],
                        state.Transform.Apply(N(0), N(1)),
                        state.Transform.Apply(N(2), N(3)),
                        state.Transform.Apply(N(4), N(5)));
                    break;
                case "v" when values.Count == 4 && subpath is { Count: > 0 }:
                    AddCubic(subpath, subpath[^1], subpath[^1],
                        state.Transform.Apply(N(0), N(1)),
                        state.Transform.Apply(N(2), N(3)));
                    break;
                case "y" when values.Count == 4 && subpath is { Count: > 0 }:
                    Point end = state.Transform.Apply(N(2), N(3));
                    AddCubic(subpath, subpath[^1],
                        state.Transform.Apply(N(0), N(1)), end, end);
                    break;
                case "h" when subpath is { Count: > 1 }:
                    subpath.Add(subpath[0]);
                    break;
                case "h":
                    break;
                case "W":
                    pendingClipEvenOdd = false;
                    break;
                case "W*":
                    pendingClipEvenOdd = true;
                    break;
                case "re" when values.Count == 4:
                    double x = N(0), y = N(1);
                    double w = N(2), h = N(3);
                    subpath = BeginSubpath(state.Transform.Apply(x, y));
                    subpath.Add(state.Transform.Apply(x + w, y));
                    subpath.Add(state.Transform.Apply(x + w, y + h));
                    subpath.Add(state.Transform.Apply(x, y + h));
                    subpath.Add(state.Transform.Apply(x, y));
                    break;
                case "f" or "F" or "f*" when path.Count > 0:
                    PaintFill(path, instruction.Operator == "f*", combineOpaque: true);
                    state = ApplyPendingClip(state, path, ref pendingClipEvenOdd, frame);
                    ClearPath();
                    break;
                case "S" or "s" when path.Count > 0:
                    if (instruction.Operator == "s" && subpath is { Count: > 1 }) subpath.Add(subpath[0]);
                    PaintStroke(path, batchable: true);
                    state = ApplyPendingClip(state, path, ref pendingClipEvenOdd, frame);
                    ClearPath();
                    break;
                case "B" or "B*" or "b" or "b*" when path.Count > 0:
                    if (instruction.Operator[0] == 'b' && subpath is { Count: > 1 })
                        subpath.Add(subpath[0]);
                    PaintFill(path, instruction.Operator.EndsWith('*'));
                    PaintStroke(path);
                    state = ApplyPendingClip(state, path, ref pendingClipEvenOdd, frame);
                    ClearPath();
                    break;
                case "f" or "F" or "f*" or "S" or "s" or "B" or "B*" or "b" or "b*":
                    state = ApplyPendingClip(state, path, ref pendingClipEvenOdd, frame);
                    ClearPath();
                    break;
                case "n":
                    state = ApplyPendingClip(state, path, ref pendingClipEvenOdd, frame);
                    ClearPath();
                    break;
                case "BT":
                    textMatrix = textLineMatrix = Matrix.Identity;
                    textClipCoverage = null;
                    textClipMask = null;
                    break;
                case "ET":
                    if (textClipCoverage is not null || textClipMask is not null)
                    {
                        CoverageMask mask = textClipCoverage is null
                            ? CoverageMask.Empty
                            : CoverageMask.FromPageBuffer(textClipCoverage, options.Width,
                                options.Height);
                        if (textClipMask is not null)
                        {
                            CoverageMask type3 = CoverageMask.FromPageBuffer(textClipMask,
                                options.Width, options.Height, 4, 3);
                            mask = mask.IsEmpty ? type3 : UnionMasks(mask, type3, options.Width,
                                options.Height);
                        }
                        state = state with { Clips = AddClip(state.Clips, mask) };
                        textClipCoverage = null;
                        textClipMask = null;
                    }
                    break;
                case "Tf" when values.Count == 2 && values[0] is PdfName fontName:
                    if (_document.UsesCompatibilityRecovery
                        && values[1] is not (PdfInteger or PdfReal))
                    {
                        diagnostics.Add("An invalid font-selection operation was ignored.");
                        break;
                    }
                    textFont = ResolveFont(resources, fontName);
                    if (textFont is null)
                    {
                        textFont = RecoverFont(fontName);
                        if (textFont is not null)
                            diagnostics.Add(textFont[Name("BaseFont")].Equals(fontName)
                                ? $"Missing standard font resource /{fontName.ValueAsLatin1()} was recovered."
                                : $"Missing font resource /{fontName.ValueAsLatin1()} was replaced with Helvetica.");
                    }
                    extractionFont = null;
                    textSize = Number(values[1]);
                    break;
                case "Tf" when _document.UsesCompatibilityRecovery && values.Count == 1
                    && values[0] is PdfInteger or PdfReal:
                    if (resources.TryGetValue(Name("Font"), out PdfObject? soleFontsValue)
                        && Resolve(soleFontsValue) is PdfDictionary { Count: 1 } soleFonts
                        && Resolve(soleFonts.Values.First()) is PdfDictionary soleFont)
                    {
                        textFont = soleFont;
                        extractionFont = null;
                        textSize = Number(values[0]);
                        diagnostics.Add("Font selection without a name used the only page font resource.");
                    }
                    break;
                case "Tm" when values.Count == 6:
                    if (_document.UsesCompatibilityRecovery
                        && values.Any(value => value is not (PdfInteger or PdfReal)))
                    {
                        diagnostics.Add("An invalid text-matrix operation was ignored.");
                        break;
                    }
                    textMatrix = textLineMatrix = new Matrix(
                        N(0), N(1), N(2), N(3), N(4), N(5));
                    break;
                case "Td" or "TD" when values.Count == 2:
                    if (_document.UsesCompatibilityRecovery
                        && (values[0] is not (PdfInteger or PdfReal)
                            || values[1] is not (PdfInteger or PdfReal)))
                    {
                        diagnostics.Add("An invalid text-position operation was ignored.");
                        break;
                    }
                    double textX = N(0), textY = N(1);
                    if (instruction.Operator == "TD") textLeading = -textY;
                    textLineMatrix = new Matrix(1, 0, 0, 1, textX, textY)
                        .Then(textLineMatrix);
                    textMatrix = textLineMatrix;
                    break;
                case "T*":
                    textLineMatrix = new Matrix(1, 0, 0, 1, 0, -textLeading)
                        .Then(textLineMatrix);
                    textMatrix = textLineMatrix;
                    break;
                case "Tc" when values.Count == 1:
                    characterSpacing = N(0);
                    break;
                case "Tw" when values.Count == 1:
                    wordSpacing = N(0);
                    break;
                case "Tz" when values.Count == 1:
                    horizontalScale = N(0) / 100;
                    break;
                case "TL" when values.Count == 1:
                    textLeading = N(0);
                    break;
                case "Tr" when values.Count == 1:
                    textRenderingMode = (int)N(0);
                    break;
                case "Ts" when values.Count == 1:
                    textRise = N(0);
                    break;
                case "Tj" when values.Count == 1 && values[0] is PdfString text:
                    ShowText(text);
                    break;
                case "TJ" when values.Count == 1 && values[0] is PdfArray positionedText:
                    foreach (PdfObject item in positionedText)
                    {
                        PdfObject part = Resolve(item);
                        if (part is PdfString segment) ShowText(segment);
                        else if (part is PdfInteger or PdfReal)
                        {
                            double adjustment = -Number(part) / 1000 * textSize;
                            if (IsVerticalText()) AdvanceTextVector(0, adjustment);
                            else AdvanceText(adjustment * horizontalScale);
                        }
                    }
                    break;
                case "'" when values.Count == 1 && values[0] is PdfString nextLineText:
                    MoveToNextLine();
                    ShowText(nextLineText);
                    break;
                case "\"" when values.Count == 3 && values[2] is PdfString spacedText:
                    wordSpacing = Number(values[0]);
                    characterSpacing = Number(values[1]);
                    MoveToNextLine();
                    ShowText(spacedText);
                    break;
                case "Do" when values.Count == 1 && values[0] is PdfName xObjectName:
                    if (!TryGetXObject(resources, xObjectName, out PdfStream? xObject)
                        || xObject is null)
                        diagnostics.Add("An XObject resource could not be resolved.");
                    else if (xObject.Dictionary.TryGetValue(Name("OC"),
                        out PdfObject? optionalContent)
                        && !EvaluateOptionalContent(optionalContent,
                            hiddenOptionalContentGroups, 0))
                        break;
                    else if (pixels.PreciseRgb is not null && options.Proof is { Enabled: true }
                        && !(IsName(xObject.Dictionary, "Subtype", "Form")
                            && !xObject.Dictionary.ContainsKey(Name("Group")))
                        && !PreciseProofImageSupported(xObject, resources))
                        throw new NotSupportedException("This printer proof XObject or source image color space is not implemented.");
                    else if (IsName(xObject.Dictionary, "Subtype", "Image"))
                    {
                        if (state.FillPattern is not null && IsImageMask(xObject))
                            PaintPatternStencil(xObject, ownedInlineImage: false);
                        else if (!TryRenderImage(xObject, resources, state.Transform, state.Clips,
                            state.PaintFill, state.FillAlpha, state.BlendMode, state.GraphicsSoftMask,
                            state.Knockout, pixels, options.Width,
                            options.Height, scaleX, scaleY,
                            out string? imageDiagnostic, state.FillOverprint, diagnostics, state.RenderingIntent, state.AlphaIsShape,
                            cancellationToken: cancellationToken, blackPointCompensation: state.BlackPointCompensation,
                            transfer: state.Transfer))
                        {
                            undrawnImages.Add(UndrawnImageArea(state.Transform, options.Width, options.Height, scaleX, scaleY));
                            diagnostics.Add(imageDiagnostic
                                ?? "Image rendering is not implemented.");
                        }
                    }
                    else if (IsName(xObject.Dictionary, "Subtype", "Form"))
                    {
                        RenderForm(xObject, resources, state, depth);
                    }
                    else if (pixels.PreciseRgb is not null)
                        throw new NotSupportedException("The high-precision XObject type is not implemented.");
                    break;
                case "BI" when values.Count == 1 && values[0] is PdfDictionary inlineDictionary
                    && instruction.InlineImageData.HasValue:
                    var inlineImage = PdfStream.FromOwnedData(inlineDictionary,
                        instruction.InlineImageData.Value);
                    if (state.FillPattern is not null && IsImageMask(inlineImage))
                        PaintPatternStencil(inlineImage, ownedInlineImage: true);
                    else if (!TryRenderImage(inlineImage, resources, state.Transform, state.Clips,
                        state.PaintFill, state.FillAlpha, state.BlendMode, state.GraphicsSoftMask,
                        state.Knockout, pixels, options.Width,
                        options.Height, scaleX, scaleY,
                        out string? inlineDiagnostic, state.FillOverprint, diagnostics, state.RenderingIntent,
                        state.AlphaIsShape, ownedInlineImage: true, cancellationToken: cancellationToken,
                        blackPointCompensation: state.BlackPointCompensation, transfer: state.Transfer))
                    {
                        undrawnImages.Add(UndrawnImageArea(state.Transform, options.Width, options.Height, scaleX, scaleY));
                        diagnostics.Add(inlineDiagnostic
                            ?? "Inline-image rendering is not implemented.");
                    }
                    break;
                case "sh" when values.Count == 1 && values[0] is PdfName shadingName:
                    if (!TryRenderShading(resources, shadingName, state, pixels,
                        options.Width, options.Height, scaleX, scaleY, cancellationToken,
                        out string? shadingDiagnostic, diagnostics))
                    {
                        // The gradient fills its clip, so that is the area missing from the page.
                        undrawnImages.Add(GetRasterBounds(state.Clips, null, options.Width, options.Height, scaleX, scaleY));
                        diagnostics.Add(shadingDiagnostic
                            ?? "Shading rendering is not implemented.");
                    }
                    break;
                case "ri" when pixels.PreciseRgb is not null
                    && (values.Count != 1 || values[0] is not PdfName preciseIntent
                        || preciseIntent.ValueAsLatin1() is not ("Perceptual" or "RelativeColorimetric"
                            or "Saturation" or "AbsoluteColorimetric")):
                    throw new NotSupportedException("High-precision rendering intent must be a standard intent name.");
                case "ri" when values.Count == 1 && values[0] is PdfName intentName:
                    state = ApplyRenderingIntent(state, ReadRenderingIntent(intentName), pixels, diagnostics);
                    break;
                case "i" when values.Count == 1:
                case "MP" when values.Count == 1 && values[0] is PdfName:
                case "DP" when values.Count == 2 && values[0] is PdfName:
                case "d0" when values.Count == 2:
                case "d1" when values.Count == 6:
                    break;
                case "BX" when values.Count == 0:
                    compatibilityDepth++;
                    break;
                case "EX" when values.Count == 0:
                    if (compatibilityDepth > 0) compatibilityDepth--;
                    break;
                default:
                    if (compatibilityDepth == 0)
                        diagnostics.Add(
                            $"Rendering operator {instruction.Operator} is not implemented.");
                    break;
                }
            }

            List<Point> BeginSubpath(Point first)
            {
                List<Point> result = freeSubpaths.Count == 0
                    ? [] : freeSubpaths.Pop();
                result.Add(first);
                path.Add(result);
                return result;
            }

            void ClearPath()
            {
                foreach (List<Point> item in path)
                {
                    item.Clear();
                    freeSubpaths.Push(item);
                }
                path.Clear();
                subpath = null;
            }

            void PaintFill(IReadOnlyList<List<Point>> fillPath, bool evenOdd, bool combineOpaque = false)
            {
                ValidatePreciseProcessSource(pixels, state.FillColorSpace, state.RenderingIntent, state.BlackPointCompensation);
                if (combineOpaque && opaqueFills.TryPaint(fillPath, evenOdd, state)) return;
                opaqueFills.Flush();
                if (state.FillPattern is null)
                {
                    FillPaths(pixels, options.Width, options.Height,
                        scaleX, scaleY, fillPath, state.PaintFill, state.FillAlpha, evenOdd,
                        state.BlendMode, state.Clips, state.GraphicsSoftMask, state.Knockout,
                        cancellationToken, state.AlphaIsShape);
                    return;
                }
                var fillClip = new ClipRegion(ThinRectangle(fillPath, frame) ?? RasterizeFill(fillPath, evenOdd, frame));
                RenderPattern(state.FillPattern, fillPath, fillClip, resources, state, depth, state.FillAlpha);
            }

            bool IsImageMask(PdfStream image) =>
                image.Dictionary.TryGetValue(Name("ImageMask"), out PdfObject? maskValue)
                && Resolve(maskValue) is PdfBoolean { Value: true };

            // A stencil mask paints the fill color through its marked samples. When that color is
            // a pattern, the rasterized stencil becomes the clip the pattern is painted through.
            void PaintPatternStencil(PdfStream image, bool ownedInlineImage)
            {
                Point[] corners =
                [
                    state.Transform.Apply(0, 0), state.Transform.Apply(1, 0),
                    state.Transform.Apply(1, 1), state.Transform.Apply(0, 1)
                ];
                var bounds = GetRasterBounds(state.Clips, corners, options.Width, options.Height, scaleX, scaleY);
                int width = bounds.Right - bounds.Left, height = bounds.Bottom - bounds.Top;
                if (width <= 0 || height <= 0) return;
                RasterSurface stencil = RasterSurface.Rent(bounds);
                try
                {
                    stencil.Data.AsSpan(0, width * height * 4).Clear();
                    IReadOnlyList<ClipRegion> stencilClips = [.. state.Clips, new ClipRegion(
                        CoverageMask.Rectangle(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), storageBounds: true)];
                    if (!TryRenderImage(image, resources, state.Transform, stencilClips, Color.Black, 1,
                        RendererBlendMode.Normal, null, null, stencil, options.Width, options.Height,
                        scaleX, scaleY, out string? stencilDiagnostic, diagnostics: diagnostics,
                        ownedInlineImage: ownedInlineImage, cancellationToken: cancellationToken))
                    {
                        undrawnImages.Add(UndrawnImageArea(state.Transform, options.Width, options.Height, scaleX, scaleY));
                        diagnostics.Add(stencilDiagnostic ?? "Image rendering is not implemented.");
                        return;
                    }
                    var coverage = new byte[width * height];
                    for (int y = bounds.Top; y < bounds.Bottom; y++)
                        for (int x = bounds.Left; x < bounds.Right; x++)
                            coverage[(y - bounds.Top) * width + x - bounds.Left] = stencil.Alpha(stencil.Offset(x, y));
                    var stencilClip = new ClipRegion(new CoverageMask(
                        bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, coverage));
                    RenderPattern(state.FillPattern!, [new List<Point>([.. corners, corners[0]])],
                        stencilClip, resources, state, depth, state.FillAlpha);
                }
                finally
                {
                    stencil.Return();
                }
            }

            void PaintStroke(IReadOnlyList<List<Point>> strokePath, bool strokeAddsWeight = false,
                bool batchable = false)
            {
                ValidatePreciseProcessSource(pixels, state.StrokeColorSpace, state.RenderingIntent, state.BlackPointCompensation);
                double lineWidth = state.LineWidth * state.Transform.StrokeScale;
                IReadOnlyList<List<Point>>? paintedPath = state.DashPattern.Count == 0
                    ? strokePath : CreateDashedPaths(strokePath, state.Transform,
                        state.DashPattern, state.DashPhase, cancellationToken,
                        _document.UsesCompatibilityRecovery);
                if (paintedPath is null)
                {
                    diagnostics.Add("A line-dash pattern exceeded the expansion limit and was rendered as a solid stroke.");
                    paintedPath = strokePath;
                }
                // Only a lone S or s joins a run; anything else paints after the run.
                if (batchable && strokeBatch.TryAdd(pixels, paintedPath, state, lineWidth,
                        ownsPaths: !ReferenceEquals(paintedPath, strokePath))) return;
                strokeBatch.Flush();
                if (state.StrokePattern is null)
                {
                    StrokePaths(pixels, options.Width, options.Height,
                        scaleX, scaleY,
                        paintedPath, state.PaintStroke, state.StrokeAlpha, lineWidth,
                        state.LineCap, state.LineJoin, state.MiterLimit,
                        state.BlendMode, state.Clips, state.GraphicsSoftMask, state.Knockout,
                        cancellationToken, state.AlphaIsShape, state.StrokeAdjust, state.Transform,
                        strokeAddsWeight);
                    return;
                }
                var strokeClip = new ClipRegion(RasterizeStroke(paintedPath, lineWidth,
                    state.LineCap, state.LineJoin, state.MiterLimit, frame, strokeAdjust: state.StrokeAdjust,
                    userTransform: state.Transform, strokeAddsWeight: strokeAddsWeight));
                RenderPattern(state.StrokePattern, paintedPath, strokeClip,
                    resources, state, depth, state.StrokeAlpha);
            }

            void RenderPattern(PatternPaint paint,
                IReadOnlyList<List<Point>> paintPath, ClipRegion paintClip,
                PdfDictionary parentResources, GraphicsState parentState, int patternDepth, double objectAlpha)
            {
                if (paint.Shading is not null && paint.Parameters is null && paint.Background is null)
                {
                    RenderPatternContents(paint, paintPath, paintClip, parentResources,
                        parentState with { FillAlpha = objectAlpha }, patternDepth);
                    return;
                }
                // Evaluate the pattern's own transparency before applying the painted
                // object's transparency to the completed non-isolated group.
                GraphicsState contentState = initial with
                {
                    Clips = parentState.Clips,
                    FillAlpha = 1,
                    StrokeAlpha = 1,
                    BlendMode = RendererBlendMode.Normal,
                    GraphicsSoftMask = null,
                    Knockout = null
                };
                if (paint.Parameters is { } parameters)
                {
                    ReadGraphicsState(parameters, out double? fillAlpha, out _,
                        out RendererBlendMode? blendMode, out bool unsupportedBlend,
                        out PdfObject? softMask, out _);
                    contentState = ApplyOverprintSettings(contentState, parameters) with
                    {
                        Transform = paint.Matrix.Then(initial.Transform),
                        FillAlpha = fillAlpha ?? 1,
                        AlphaIsShape = parameters.TryGetValue(Name("AIS"), out PdfObject? patternAlphaShape)
                            && Resolve(patternAlphaShape) is PdfBoolean { Value: true },
                        BlendMode = blendMode ?? RendererBlendMode.Normal
                    };
                    if (parameters.TryGetValue(Name("RI"), out PdfObject? intent)
                        && Resolve(intent) is PdfName intentName)
                        contentState = ApplyRenderingIntent(contentState, ReadRenderingIntent(intentName), pixels, diagnostics);
                    if (softMask is not null)
                        contentState = contentState with
                        {
                            GraphicsSoftMask = ReadGraphicsSoftMask(softMask, parentResources, contentState, patternDepth)
                        };
                    if (unsupportedBlend) diagnostics.Add("Transparency blend-mode rendering is not implemented.");
                }
                if (paint.Background is null && objectAlpha >= 1 && parentState.GraphicsSoftMask is null && parentState.Knockout is null
                    && pixels.GroupShape is null
                    && parentState.BlendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
                {
                    RenderPatternContents(paint, paintPath, paintClip, parentResources, contentState, patternDepth);
                    return;
                }
                RasterSurface backdrop = pixels;
                var bounds = Within(GetRasterBounds(AddClip(parentState.Clips, paintClip.Mask), null,
                    options.Width, options.Height, scaleX, scaleY), backdrop);
                if (bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top) return;
                RasterSurface group = RasterSurface.Rent(bounds, backdrop.Ink is not null,
                    backdrop.BlendProfile, backdrop.Pdf20BlendEndpoints, backdrop.SpotLedger);
                try
                {
                    group.CopyFrom(backdrop);
                    parentState.Knockout?.CopyBackdropTo(group, cancellationToken);
                    group.TrackGroupAlpha();
                    bool trackShape = parentState.Knockout is not null || backdrop.GroupShape is not null;
                    if (trackShape) group.TrackGroupShape();
                    if (paint.Background is not null)
                        contentState = contentState with { Knockout = new KnockoutState(options.Width, bounds, group) };
                    pixels = group;
                    // Composite the pattern before applying the painted object's fractional edge.
                    // Clipping each member separately lets its background show through the shading.
                    ClipRegion contentClip = paint.Background is null ? paintClip
                        : new ClipRegion(CoverageMask.Rectangle(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
                    RenderPatternContents(paint, paintPath, contentClip, parentResources, contentState, patternDepth);
                    pixels = backdrop;
                    parentState.GraphicsSoftMask?.ForBounds(group.Left, group.Top, group.Right, group.Bottom);
                    Span<byte> immediateBackdrop = stackalloc byte[4];
                    for (int y = group.Top; y < group.Bottom; y++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        for (int x = group.Left; x < group.Right; x++)
                        {
                            if (!backdrop.Contains(x, y)) continue;
                            double coverage = paint.Background is null ? 1 : paintClip.Mask.At(x, y) / 255d;
                            if (coverage == 0) continue;
                            int offset = group.Offset(x, y);
                            double alpha = group.GroupAlpha![offset / 4] / 255d;
                            if (trackShape)
                            {
                                double outerAlpha = objectAlpha * (parentState.GraphicsSoftMask?.At(x, y) ?? 255) / 255d;
                                double shape = group.GroupShape![offset / 4] / 255d
                                    * coverage * (parentState.AlphaIsShape ? outerAlpha : 1);
                                if (shape == 0) continue;
                                int backdropOffset = backdrop.Offset(x, y);
                                backdrop.Data.AsSpan(backdropOffset, 4).CopyTo(immediateBackdrop);
                                byte immediateAlpha = backdrop.Alpha(backdropOffset);
                                byte immediateGroupAlpha = backdrop.GroupAlpha?[backdropOffset / 4] ?? 0;
                                parentState.Knockout?.RestorePixel(backdrop, x, y);
                                Color groupSource = alpha == 0 ? Color.Black
                                    : RemoveGroupBackdrop(group, offset, backdrop, backdropOffset, alpha);
                                immediateBackdrop.CopyTo(backdrop.Data.AsSpan(backdropOffset, 4));
                                backdrop.SetAlpha(backdropOffset, immediateAlpha);
                                backdrop.GroupAlpha?[backdropOffset / 4] = immediateGroupAlpha;
                                SetPixel(backdrop, options.Width, x, y, groupSource, alpha * outerAlpha * coverage,
                                    parentState.BlendMode, knockout: parentState.Knockout, shape: shape);
                                continue;
                            }
                            if (alpha == 0) continue;
                            Color source = RemoveGroupBackdrop(group, offset, backdrop, backdrop.Offset(x, y), alpha);
                            SetPixel(backdrop, options.Width, x, y, source, alpha * objectAlpha * coverage,
                                parentState.BlendMode, parentState.GraphicsSoftMask, parentState.Knockout);
                        }
                    }
                }
                finally
                {
                    pixels = backdrop;
                    group.Return();
                }
            }

            void RenderPatternContents(PatternPaint paint,
                IReadOnlyList<List<Point>> paintPath, ClipRegion paintClip,
                PdfDictionary parentResources, GraphicsState parentState, int patternDepth)
            {
                if (paint.Shading is not null)
                {
                    using var inputProfile = pixels.PrepareInput(parentState.RenderingIntent);
                    GraphicsState shadingState = parentState with
                    {
                        Transform = paint.Matrix.Then(initial.Transform),
                        Clips = AddClip(parentState.Clips, paintClip.Mask),
                        FillPatternSpace = false,
                        FillPatternBase = null,
                        FillPattern = null,
                        StrokePatternSpace = false,
                        StrokePatternBase = null,
                        StrokePattern = null
                    };
                    if (paint.Background is not null)
                    {
                        PdfDictionary shading = paint.Shading is PdfStream stream ? stream.Dictionary : (PdfDictionary)paint.Shading;
                        if (!shading.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
                            throw new FormatException("A shading background color space is missing.");
                        ImageColorSpace colorSpace = ReadColorSpace(colorSpaceValue, parentResources, 0,
                            diagnostics: diagnostics, intent: shadingState.RenderingIntent)
                            .ForDestination(pixels, shadingState.BlackPointCompensation, diagnostics);
                        double[] components = [.. ResolveArray(paint.Background, colorSpace.Components, "Shading background").Select(value => Number(Resolve(value)))];
                        if (components.Any(value => !double.IsFinite(value)))
                            throw new FormatException("A shading background component is invalid.");
                        Color background = OverprintColor(colorSpace.Convert(components), colorSpace,
                            shadingState.FillOverprint, 0);
                        // Background and shading are distinct objects in the implicit knockout group.
                        // Both see its initial backdrop, so their overlapping opacity does not accumulate.
                        shadingState.Knockout!.BeginObject();
                        PaintCoverage(pixels, options.Width, paintClip.Mask, background,
                            shadingState.FillAlpha, shadingState.BlendMode, parentState.Clips,
                            shadingState.GraphicsSoftMask, shadingState.Knockout, cancellationToken,
                            shadingState.AlphaIsShape);
                        shadingState.Knockout.BeginObject();
                    }
                    if (!TryRenderResolvedShading(paint.Shading, parentResources,
                        shadingState, pixels, options.Width, options.Height, scaleX, scaleY,
                        cancellationToken, out string? shadingDiagnostic, diagnostics))
                    {
                        // A gradient pattern that can't be drawn leaves the shape it fills empty.
                        undrawnImages.Add(GetRasterBounds([.. parentState.Clips, paintClip], null,
                            options.Width, options.Height, scaleX, scaleY));
                        if (shadingDiagnostic is not null) diagnostics.Add(shadingDiagnostic);
                    }
                    return;
                }

                PdfStream pattern = paint.Tiling!;
                // A pattern that paints with itself, directly or through another pattern, never
                // finishes, so the repeated use paints nothing and the rest of the page still draws.
                if (!activePatterns.Add(pattern))
                {
                    diagnostics.Add("Cyclic tiling pattern skipped.");
                    return;
                }
                try { RenderTilingCells(); }
                finally { activePatterns.Remove(pattern); }

                void RenderTilingCells()
                {
                PdfArray box = pattern.Dictionary.TryGetValue(Name("BBox"), out PdfObject? boxValue)
                    ? ResolveArray(boxValue, 4, "Tiling pattern bounding box")
                    : throw new FormatException("A tiling pattern has no bounding box.");
                double left = Number(Resolve(box[0])), bottom = Number(Resolve(box[1]));
                double right = Number(Resolve(box[2])), top = Number(Resolve(box[3]));
                double xStep = PatternStep(pattern.Dictionary, "XStep");
                double yStep = PatternStep(pattern.Dictionary, "YStep");
                Matrix patternMatrix = paint.Matrix;
                Matrix patternToPage = patternMatrix.Then(initial.Transform);
                if (!patternToPage.TryInverse(out Matrix pageToPattern)) return;
                Point[] patternBounds = [.. paintPath.SelectMany(points => points).Select(point => pageToPattern.Apply(point.X, point.Y))];
                if (patternBounds.Length == 0) return;
                double stepX = Math.Abs(xStep), stepY = Math.Abs(yStep);
                // Doubles until the limit is checked, since a tiny step can exceed the integer range.
                double firstCellX = Math.Floor((patternBounds.Min(point => point.X) - right) / stepX);
                double lastCellX = Math.Ceiling((patternBounds.Max(point => point.X) - left) / stepX);
                double firstCellY = Math.Floor((patternBounds.Min(point => point.Y) - top) / stepY);
                double lastCellY = Math.Ceiling((patternBounds.Max(point => point.Y) - bottom) / stepY);
                double cellsX = lastCellX - firstCellX + 1, cellsY = lastCellY - firstCellY + 1;
                if (cellsX <= 0 || cellsY <= 0) return;
                IReadOnlyList<ClipRegion> paintClips = AddClip(parentState.Clips, paintClip.Mask);
                if (paintClips[0].Mask.IsEmpty) return;
                List<(int X, int Y)>? cells = null;
                bool fitsLimit = cellsX * cellsY <= MaximumTilingCells && Math.Abs(firstCellX) <= int.MaxValue / 2
                    && Math.Abs(firstCellY) <= int.MaxValue / 2 && Math.Abs(lastCellX) <= int.MaxValue / 2
                    && Math.Abs(lastCellY) <= int.MaxValue / 2;
                // A box of many cells may be painted only along a thin frame or outline (issues 558
                // and 570), so only the cells under painted pixels are visited, the empty inside never.
                if (cellsX * cellsY > CoveredTilingCellsFrom)
                    cells = CoveredTilingCells(paintClips[0].Mask, pageToPattern,
                        Math.Min(left, right), Math.Min(bottom, top), Math.Max(left, right), Math.Max(bottom, top),
                        stepX, stepY, cancellationToken);
                if (cells is null && fitsLimit)
                {
                    cells = new List<(int X, int Y)>((int)(cellsX * cellsY));
                    for (int cellY = (int)firstCellY; cellY <= (int)lastCellY; cellY++)
                        for (int cellX = (int)firstCellX; cellX <= (int)lastCellX; cellX++)
                            cells.Add((cellX, cellY));
                }
                // Only an area truly filled with too many cells fails.
                if (cells is null) throw new FormatException("A tiling pattern requires too many cells.");
                PdfDictionary patternResources = pattern.Dictionary.TryGetValue(Name("Resources"),
                    out PdfObject? resourcesValue)
                    ? Resolve(resourcesValue) as PdfDictionary
                        ?? throw new FormatException("Tiling pattern resources are not a dictionary.")
                    : parentResources;
                IReadOnlyList<PdfContentInstruction> patternInstructions =
                    ReadStreamInstructions(pattern, cancellationToken);
                foreach ((int cellX, int cellY) in cells)
                    {
                        Matrix cell = new Matrix(1, 0, 0, 1,
                            cellX * stepX, cellY * stepY).Then(patternToPage);
                        Point[] cellBox =
                        [
                            cell.Apply(left, bottom), cell.Apply(right, bottom),
                            cell.Apply(right, top), cell.Apply(left, top),
                            cell.Apply(left, bottom)
                        ];
                        CoverageMask cellMask = RasterizeFill([cellBox], false, frame);
                        IReadOnlyList<ClipRegion> clips = AddClip(paintClips, cellMask);
                        if (clips[0].Mask.IsEmpty) continue;
                        GraphicsState cellState = parentState with
                        {
                            Transform = cell,
                            Clips = clips,
                            FillPatternSpace = false,
                            FillPatternBase = null,
                            FillPattern = null,
                            StrokePatternSpace = false,
                            StrokePatternBase = null,
                            StrokePattern = null
                        };
                        if (paint.BaseColor.HasValue)
                            cellState = cellState with
                            {
                                Fill = paint.BaseColor.Value,
                                Stroke = paint.BaseColor.Value
                            };
                        Process(patternInstructions, patternResources, cellState,
                            patternDepth + 1, beginKnockoutObjects: false);
                    }
                }
            }

            // Lists the cells whose box can reach a painted pixel, in row order, or null when
            // they pass the cell limit. Each pixel's square is mapped back to pattern space.
            List<(int X, int Y)>? CoveredTilingCells(CoverageMask mask, Matrix pageToPattern,
                double boxLeft, double boxBottom, double boxRight, double boxTop,
                double stepX, double stepY, CancellationToken token)
            {
                var found = new HashSet<(int X, int Y)>();
                for (int y = mask.Top; y < mask.Bottom; y++)
                {
                    token.ThrowIfCancellationRequested();
                    double pageTop = (frame.Height - y) / frame.ScaleY;
                    double pageBottom = (frame.Height - y - 1) / frame.ScaleY;
                    for (int x = mask.Left; x < mask.Right; x++)
                    {
                        if (mask.At(x, y) == 0) continue;
                        double pageLeft = x / frame.ScaleX, pageRight = (x + 1) / frame.ScaleX;
                        Point a = pageToPattern.Apply(pageLeft, pageBottom);
                        Point b = pageToPattern.Apply(pageRight, pageBottom);
                        Point c = pageToPattern.Apply(pageRight, pageTop);
                        Point d = pageToPattern.Apply(pageLeft, pageTop);
                        double minX = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
                        double maxX = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
                        double minY = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
                        double maxY = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
                        double fromX = Math.Floor((minX - boxRight) / stepX), toX = Math.Ceiling((maxX - boxLeft) / stepX);
                        double fromY = Math.Floor((minY - boxTop) / stepY), toY = Math.Ceiling((maxY - boxBottom) / stepY);
                        if (!((toX - fromX + 1) * (toY - fromY + 1) <= MaximumTilingCells)
                            || Math.Abs(fromX) > int.MaxValue / 2 || Math.Abs(toX) > int.MaxValue / 2
                            || Math.Abs(fromY) > int.MaxValue / 2 || Math.Abs(toY) > int.MaxValue / 2)
                            return null;
                        for (int cellY = (int)fromY; cellY <= (int)toY; cellY++)
                            for (int cellX = (int)fromX; cellX <= (int)toX; cellX++)
                                if (found.Add((cellX, cellY)) && found.Count > MaximumTilingCells)
                                    return null;
                    }
                }
                var ordered = found.ToList();
                ordered.Sort((first, second) => first.Y != second.Y
                    ? first.Y.CompareTo(second.Y) : first.X.CompareTo(second.X));
                return ordered;
            }

            double PatternStep(PdfDictionary dictionary, string key)
            {
                if (!dictionary.TryGetValue(Name(key), out PdfObject? value))
                    throw new FormatException($"A tiling pattern has no /{key} value.");
                double step = Number(Resolve(value));
                if (!double.IsFinite(step) || step == 0)
                    throw new FormatException($"A tiling pattern has an invalid /{key} value.");
                return step;
            }

            void MoveToNextLine()
            {
                textLineMatrix = new Matrix(1, 0, 0, 1, 0, -textLeading)
                    .Then(textLineMatrix);
                textMatrix = textLineMatrix;
            }

            void AdvanceText(double distance) => AdvanceTextVector(distance, 0);

            void AdvanceTextVector(double x, double y) =>
                textMatrix = new Matrix(1, 0, 0, 1, x, y).Then(textMatrix);

            PdfExtractionFont ReadCurrentFont()
            {
                try { return ReadFont(textFont!); }
                catch (FormatException) when (_document.UsesCompatibilityRecovery)
                {
                    PdfDictionary? recoveredFont = RecoverFont(Name("Helvetica"));
                    if (recoveredFont is null) throw;
                    textFont = recoveredFont;
                    diagnostics.Add("An invalid font dictionary was replaced with Helvetica.");
                    return ReadFont(recoveredFont);
                }
            }

            bool IsVerticalText()
            {
                if (textFont is null || NameValue(textFont, "Subtype") == "Type3")
                    return false;
                extractionFont ??= ReadCurrentFont();
                return extractionFont.IsVertical;
            }

            void ShowText(PdfString text)
            {
                if (textFont is null)
                {
                    if (textRenderingMode == 3)
                        return;
                    diagnostics.Add("Text rendering is not implemented.");
                    return;
                }
                if (textSize == 0) return;
                if (NameValue(textFont, "Subtype") != "Type3")
                {
                    ShowOutlineText(text);
                    return;
                }
                string[] encoding = _type3EncodingCache.GetOrAdd(textFont, ReadType3Encoding);
                PdfDictionary charProcs = textFont.TryGetValue(Name("CharProcs"),
                    out PdfObject? charProcsValue) && Resolve(charProcsValue) is PdfDictionary procs
                    ? procs : throw new FormatException("A Type 3 font has no CharProcs dictionary.");
                Matrix fontMatrix = textFont.TryGetValue(Name("FontMatrix"),
                    out PdfObject? fontMatrixValue)
                    ? Matrix.From(ResolveArray(fontMatrixValue, 6, "Type 3 font matrix"))
                    : new Matrix(0.001, 0, 0, 0.001, 0, 0);
                PdfDictionary fontResources = textFont.TryGetValue(Name("Resources"),
                    out PdfObject? fontResourcesValue)
                    ? Resolve(fontResourcesValue) as PdfDictionary
                        ?? throw new FormatException("Type 3 font resources are not a dictionary.")
                    : resources;
                bool paintsType3 = textRenderingMode is >= 0 and <= 2 or >= 4 and <= 6;
                bool clipsType3 = textRenderingMode is >= 4 and <= 7;
                if (textRenderingMode is < 0 or > 7)
                    diagnostics.Add("Text rendering is not implemented.");
                foreach (byte code in text.Bytes.Span)
                {
                    string glyphName = encoding[code];
                    if ((paintsType3 || clipsType3) && glyphName.Length > 0
                        && charProcs.TryGetValue(Name(glyphName), out PdfObject? glyphValue)
                        && Resolve(glyphValue) is PdfStream glyph)
                    {
                        Matrix textScale = new(textSize * horizontalScale, 0, 0,
                            textSize, 0, textRise);
                        GraphicsState glyphState = state with
                        {
                            Transform = fontMatrix.Then(textScale).Then(textMatrix)
                                .Then(state.Transform)
                        };
                        IReadOnlyList<PdfContentInstruction> glyphInstructions;
                        try { glyphInstructions = ReadStreamInstructions(glyph, cancellationToken); }
                        catch (PdfFilterException) when (_document.UsesCompatibilityRecovery)
                        {
                            diagnostics.Add("An undecodable Type 3 glyph was omitted.");
                            glyphInstructions = [];
                        }
                        glyphInstructions = UncoloredGlyph(glyph, glyphInstructions);
                        if (paintsType3)
                            Process(glyphInstructions, fontResources, glyphState, depth + 1,
                                beginKnockoutObjects: false);
                        if (clipsType3)
                        {
                            textClipMask ??= new byte[checked(options.Width * options.Height * 4)];
                            RasterSurface pagePixels = pixels;
                            try
                            {
                                pixels = new RasterSurface(textClipMask, 0, 0, options.Width, options.Height,
                                    pagePixels.Pdf20BlendEndpoints);
                                Process(glyphInstructions, fontResources, glyphState with
                                {
                                    FillAlpha = 1,
                                    StrokeAlpha = 1,
                                    BlendMode = RendererBlendMode.Normal,
                                    GraphicsSoftMask = null,
                                    Knockout = null
                                }, depth + 1, beginKnockoutObjects: false);
                            }
                            finally
                            {
                                pixels = pagePixels;
                            }
                        }
                    }
                    double width = Type3Width(textFont, code);
                    Point widthOrigin = fontMatrix.Apply(0, 0);
                    Point widthEnd = fontMatrix.Apply(width, 0);
                    double spacing = characterSpacing + (code == 32 ? wordSpacing : 0);
                    AdvanceTextVector(((widthEnd.X - widthOrigin.X) * textSize + spacing)
                        * horizontalScale, (widthEnd.Y - widthOrigin.Y) * textSize);
                }
            }

            void ShowOutlineText(PdfString text)
            {
                try
                {
                    extractionFont ??= ReadCurrentFont();
                    diagnostics.UnionWith(extractionFont.Diagnostics);
                    if (textRenderingMode is < 0 or > 7)
                    {
                        diagnostics.Add("Text rendering is not implemented.");
                        return;
                    }
                    IReadOnlyList<PdfDecodedCharacter> characters =
                        _document.UsesCompatibilityRecovery
                            ? extractionFont.DecodeWithCompatibilityRecovery(text.Bytes)
                            : extractionFont.Decode(text.Bytes);
                    foreach (PdfDecodedCharacter character in characters)
                    {
                        PdfVerticalGlyphMetrics vertical =
                            extractionFont.GetVerticalMetrics(character.Code);
                        double originX = extractionFont.IsVertical
                            ? -vertical.OriginX / 1000 * textSize * horizontalScale : 0;
                        double originY = extractionFont.IsVertical
                            ? -vertical.OriginY / 1000 * textSize : 0;
                        Matrix textScale = new(textSize * horizontalScale / 1000, 0, 0,
                            textSize / 1000, originX, originY + textRise);
                        Matrix glyphTransform = QuantizeGlyphOrigin(
                            textScale.Then(textMatrix).Then(state.Transform), frame);
                        PdfGlyphOutline? outline;
                        try { outline = extractionFont.GetGlyphOutline(character.Code); }
                        catch (TrueTypeOutlineReader.GlyphRecursionException)
                            when (_document.UsesCompatibilityRecovery)
                        {
                            diagnostics.Add("A cyclic or excessively nested text glyph was omitted.");
                            outline = new PdfGlyphOutline([]);
                        }
                        int paintMode = textRenderingMode % 4;
                        bool clipsText = textRenderingMode >= 4;
                        if ((paintMode != 3 || clipsText) && outline is not null)
                        {
                            CoverageMask? cachedFill = paintMode is 0 or 2 || clipsText
                                ? TryCachedGlyphFill(outline, glyphTransform, frame) : null;
                            IReadOnlyList<List<Point>>? glyphPaths = null;
                            // Synthetic bold paints fill and stroke in one paint. Up to two pixels
                            // wide the stroke is drawn with the fill as one widened glyph, because two
                            // antialiased layers count their overlap twice on edge pixels and small
                            // bold text came out heavier the further the page zoomed out.
                            List<List<Point>>? widenedGlyph = null;
                            // Only a stroke in the fill's own paint is synthetic bold and joins the fill as one shape.
                            // Any stroke over the letter's own fill keeps its true width, in any color, because a
                            // one-pixel floor on small text paints the whole letter in the outline color.
                            bool syntheticBold = paintMode == 2 && state.FillPattern is null && state.StrokePattern is null
                                && state.FillAlpha == state.StrokeAlpha && state.PaintFill == state.PaintStroke;
                            bool strokeOverFill = paintMode == 2;
                            if (syntheticBold && state.DashPattern.Count == 0)
                            {
                                double pageRadius = state.LineWidth * state.Transform.StrokeScale / 2;
                                double pixelRadius = pageRadius * frame.StrokeScale;
                                if (pixelRadius > 0 && pixelRadius <= 1)
                                    widenedGlyph = WidenGlyphOutline(
                                        glyphPaths ??= FlattenGlyphOutline(outline, glyphTransform),
                                        pageRadius, state.MiterLimit);
                            }
                            if (widenedGlyph is not null)
                                FillPaths(pixels, options.Width, options.Height, scaleX, scaleY,
                                    widenedGlyph, state.PaintFill, state.FillAlpha, false,
                                    state.BlendMode, state.Clips, state.GraphicsSoftMask,
                                    state.Knockout, cancellationToken, state.AlphaIsShape, glyph: true);
                            else if (paintMode is 0 or 2)
                            {
                                if (state.FillPattern is not null)
                                    PaintFill(glyphPaths ??= FlattenGlyphOutline(outline, glyphTransform), false);
                                else if (cachedFill is not null)
                                    PaintCoverage(pixels, options.Width,
                                        cachedFill, state.PaintFill, state.FillAlpha,
                                        state.BlendMode, state.Clips, state.GraphicsSoftMask,
                                        state.Knockout, cancellationToken, state.AlphaIsShape);
                                else
                                    FillPaths(pixels, options.Width,
                                        options.Height, scaleX, scaleY,
                                        glyphPaths ??= FlattenGlyphOutline(outline, glyphTransform),
                                        state.PaintFill, state.FillAlpha, false,
                                        state.BlendMode, state.Clips, state.GraphicsSoftMask,
                                        state.Knockout,
                                        cancellationToken, state.AlphaIsShape, glyph: true);
                            }
                            if (widenedGlyph is null && paintMode is 1 or 2)
                            {
                                if (state.StrokePattern is not null)
                                    PaintStroke(glyphPaths ??= FlattenGlyphOutline(outline, glyphTransform),
                                        strokeAddsWeight: strokeOverFill);
                                else StrokePaths(pixels, options.Width,
                                    options.Height, scaleX, scaleY,
                                    glyphPaths ??= FlattenGlyphOutline(outline, glyphTransform),
                                    state.PaintStroke, state.StrokeAlpha,
                                    state.LineWidth * state.Transform.StrokeScale,
                                    state.LineCap, state.LineJoin, state.MiterLimit,
                                    state.BlendMode, state.Clips, state.GraphicsSoftMask,
                                    state.Knockout,
                                    cancellationToken, state.AlphaIsShape, state.StrokeAdjust,
                                    strokeAddsWeight: strokeOverFill);
                            }
                            if (clipsText)
                            {
                                textClipCoverage ??= new byte[options.Width * options.Height];
                                if (cachedFill is not null)
                                    UnionInto(textClipCoverage, options.Width, cachedFill);
                                else
                                {
                                    CoverageMask glyphMask = RasterizeFill(
                                        glyphPaths ??= FlattenGlyphOutline(outline, glyphTransform),
                                        false, frame, rent: true);
                                    UnionInto(textClipCoverage, options.Width, glyphMask);
                                    glyphMask.Return();
                                }
                            }
                        }
                        else if ((paintMode != 3 || clipsText)
                            && extractionFont.GetWidth(character.Code) != 0)
                        {
                            diagnostics.Add("A text glyph outline is not implemented.");
                            diagnostics.Add($"Text outlines for font "
                                + $"{extractionFont.FontName} are not available.");
                        }
                        double spacing = characterSpacing
                            + (character.Code == 32 && character.ByteLength == 1 ? wordSpacing : 0);
                        if (extractionFont.IsVertical)
                            AdvanceTextVector(0, vertical.Advance / 1000 * textSize + spacing);
                        else
                            AdvanceText((extractionFont.GetWidth(character.Code) / 1000
                                * textSize + spacing) * horizontalScale);
                    }
                }
                catch (NotSupportedException)
                {
                    diagnostics.Add("Text rendering is not implemented.");
                }
            }

            GraphicsSoftMask? ReadGraphicsSoftMask(PdfObject value,
                PdfDictionary inheritedResources, GraphicsState currentState, int currentDepth)
            {
                PdfObject resolved = Resolve(value);
                if (resolved is PdfName name && name.ValueAsLatin1() == "None") return null;
                if (resolved is not PdfDictionary dictionary
                    || !dictionary.TryGetValue(Name("S"), out PdfObject? subtypeValue)
                    || Resolve(subtypeValue) is not PdfName subtype
                    || subtype.ValueAsLatin1() is not ("Alpha" or "Luminosity")
                    || !dictionary.TryGetValue(Name("G"), out PdfObject? groupValue)
                    || Resolve(groupValue) is not PdfStream group
                    || !IsName(group.Dictionary, "Subtype", "Form"))
                {
                    diagnostics.Add("Graphics-state soft-mask rendering is not implemented.");
                    return null;
                }

                Point[]? maskBounds = null;
                if (group.Dictionary.TryGetValue(Name("BBox"), out PdfObject? boundsValue))
                {
                    PdfArray box = ResolveArray(boundsValue, 4, "Soft-mask group bounding box");
                    Matrix transform = group.Dictionary.TryGetValue(Name("Matrix"), out PdfObject? matrixValue)
                        ? Matrix.From(ResolveArray(matrixValue, 6, "Soft-mask group matrix"))
                            .Then(currentState.Transform)
                        : currentState.Transform;
                    double x0 = Number(Resolve(box[0])), y0 = Number(Resolve(box[1]));
                    double x1 = Number(Resolve(box[2])), y1 = Number(Resolve(box[3]));
                    maskBounds = [transform.Apply(x0, y0), transform.Apply(x1, y0),
                        transform.Apply(x1, y1), transform.Apply(x0, y1)];
                }
                (int fullLeft, int fullTop, int fullRight, int fullBottom) = GetRasterBounds(
                    currentState.Clips, maskBounds, options.Width, options.Height, scaleX, scaleY);
                bool luminosity = subtype.ValueAsLatin1() == "Luminosity";
                bool deviceLuminosity = true;
                Color backdrop = luminosity ? ReadBackdrop(dictionary, group, out deviceLuminosity) : Color.White;
                double Luminosity(Color color)
                {
                    if (!deviceLuminosity && color.Connection is { } connection)
                        return Math.Clamp(connection.Y, 0, 1);
                    if (deviceLuminosity && color.Ink is uint ink) color = InkLuminosityColor(ink);
                    return (0.3 * color.Red + 0.59 * color.Green + 0.11 * color.Blue) / 255d;
                }
                Func<double, Color>? transfer = null;
                if (dictionary.TryGetValue(Name("TR"), out PdfObject? transferValue))
                {
                    PdfObject resolvedTransfer = Resolve(transferValue);
                    if (resolvedTransfer is not PdfName transferName
                        || transferName.ValueAsLatin1() != "Identity")
                        transfer = ReadColorFunction(transferValue,
                            new ImageColorSpace(1, null), "soft-mask transfer function");
                }
                byte ConvertSample(double sample) => transfer is null
                    ? (byte)Math.Round(sample * 255) : transfer(sample).Red;
                byte outside = fullRight - fullLeft == options.Width && fullBottom - fullTop == options.Height
                    ? (byte)0 : ConvertSample(luminosity
                        ? Luminosity(backdrop)
                        : 0);
                // The mask group renders lazily, over the region of the paint that first
                // consults it (see GraphicsSoftMask). Pixels the region excludes are ones the
                // paint never reads, and the region clip bounds every inner paint to the
                // surface, so the pixels inside it match a full-bounds render exactly.
                return new GraphicsSoftMask(fullLeft, fullTop, fullRight, fullBottom, outside, RenderRegion,
                    chargePreciseMask);

                (byte[]? Samples, byte Constant) RenderRegion(
                    int maskLeft, int maskTop, int maskRight, int maskBottom)
                {
                    int maskWidth = maskRight - maskLeft;
                    int maskHeight = maskBottom - maskTop;
                    RasterSurface pagePixels = pixels;
                    RasterSurface maskPixels = RasterSurface.Rent((maskLeft, maskTop, maskRight, maskBottom),
                        pdf20BlendEndpoints: pagePixels.Pdf20BlendEndpoints);
                    GraphicsState regionState = currentState;
                    if (maskLeft != fullLeft || maskTop != fullTop || maskRight != fullRight || maskBottom != fullBottom)
                        regionState = regionState with
                        {
                            Clips = AddClip(currentState.Clips,
                                CoverageMask.Rectangle(maskLeft, maskTop, maskRight, maskBottom))
                        };
                    try
                    {
                        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(
                            maskPixels.Data.AsSpan(0, maskPixels.Length)).Fill(
                                backdrop.Blue | (uint)backdrop.Green << 8 | (uint)backdrop.Red << 16
                                | (luminosity ? 0xFF000000u : 0u));
                        PdfColorTransform? maskProfile = ReadGroupProfile(group.Dictionary, inheritedResources, diagnostics);
                        if (CmykGroup(group.Dictionary, inheritedResources, false)) maskPixels.EnableInk(backdrop,
                            profile: maskProfile);
                        else if (maskProfile is { Components: 1 or 3 }) maskPixels.EnableRgb(backdrop, maskProfile);
                        int sampleCount = checked(maskWidth * maskHeight);
                        byte[]? samples = null;
                        byte constant = 0;
                        bool plainRgbMask = maskPixels.Ink is null && maskPixels.RgbProfile is null;
                        bool plainInkMask = maskPixels.Ink is not null && maskPixels.InkProfile is null
                            && deviceLuminosity;
                        bool directMask = (plainRgbMask || plainInkMask) && transfer is null;
                        // A gray- or RGB-profiled mask stores samples in its group's space. Their
                        // weighted sum is the luminosity other renderers use; CIE luminance would
                        // darken gamma-encoded samples.
                        bool profileSampleMask = luminosity && maskPixels.Ink is null
                            && maskPixels.RgbProfile is { Components: 1 or 3 };
                        byte[] maskData = maskPixels.Data;
                        byte ConvertAt(int offset)
                        {
                            if (directMask)
                            {
                                // Plain RGB or unprofiled ink mask surface: read the bytes directly. The
                                // arithmetic is the same as the general path below, without per-pixel
                                // color objects. Ink pixels convert with InkColor's integer math.
                                if (!luminosity)
                                {
                                    // Alpha masks round-trip exactly: Round(a / 255 * 255) is a.
                                    return plainRgbMask ? maskData[offset + 3] : maskPixels.Alpha(offset);
                                }
                                if (plainRgbMask)
                                {
                                    return (byte)Math.Round((0.3 * maskData[offset + 2]
                                        + 0.59 * maskData[offset + 1] + 0.11 * maskData[offset]) / 255d * 255);
                                }
                                int light = 255 - maskData[offset + 3];
                                int red = ((255 - maskData[offset]) * light + 127) / 255;
                                int green = ((255 - maskData[offset + 1]) * light + 127) / 255;
                                int blue = ((255 - maskData[offset + 2]) * light + 127) / 255;
                                return (byte)Math.Round((0.3 * red + 0.59 * green + 0.11 * blue) / 255d * 255);
                            }
                            Color color = luminosity ? deviceLuminosity && maskPixels.Ink is not null
                                ? InkLuminosityColor(ReadInk(maskPixels.Ink, offset)) : maskPixels.ReadColor(offset) : default;
                            double sample = luminosity
                                ? profileSampleMask
                                    ? (0.3 * maskData[offset + 2] + 0.59 * maskData[offset + 1]
                                        + 0.11 * maskData[offset]) / 255d
                                    : Luminosity(color)
                                : maskPixels.Alpha(offset) / 255d;
                            return ConvertSample(sample);
                        }
                        // Pixels the group never paints keep the initial backdrop bytes, so their
                        // converted value is known before the group renders. Whole untouched rows
                        // and untouched pixels reuse it instead of repeating the conversion.
                        uint blankPixel = sampleCount > 0 ? ReadInk(maskData, 0) : 0;
                        byte blankAlpha = sampleCount > 0 ? maskPixels.Alpha(0) : (byte)0;
                        byte blankConverted = sampleCount > 0 ? ConvertAt(0) : (byte)0;
                        // Luminosity conversion depends only on the pixel's color bytes, so repeated
                        // values reuse a small direct-mapped table instead of converting again.
                        Span<ulong> recent = luminosity ? stackalloc ulong[4096] : [];
                        recent.Clear();
                        try
                        {
                            pixels = maskPixels;
                            RenderForm(group, inheritedResources,
                                regionState with
                                {
                                    FillAlpha = 1,
                                    StrokeAlpha = 1,
                                    BlendMode = RendererBlendMode.Normal,
                                    GraphicsSoftMask = null,
                                    Knockout = null
                                }, currentDepth);
                        }
                        finally
                        {
                            pixels = pagePixels;
                        }
                        for (int row = 0; row < maskHeight; row++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int rowIndex = row * maskWidth;
                            if (maskPixels.RowIsBlank(row, blankPixel, blankAlpha))
                            {
                                if (row == 0) constant = blankConverted;
                                if (samples is null && blankConverted != constant)
                                {
                                    // Every entry is written below, so the array need not be zeroed.
                                    samples = GC.AllocateUninitializedArray<byte>(sampleCount);
                                    samples.AsSpan(0, rowIndex).Fill(constant);
                                }
                                samples?.AsSpan(rowIndex, maskWidth).Fill(blankConverted);
                                continue;
                            }
                            for (int column = 0; column < maskWidth; column++)
                            {
                                int index = rowIndex + column;
                                int offset = index * 4;
                                byte converted;
                                if (maskPixels.PixelIsBlank(offset, blankPixel, blankAlpha)) converted = blankConverted;
                                else if (!luminosity) converted = ConvertAt(offset);
                                else
                                {
                                    uint key = ReadInk(maskData, offset);
                                    int slot = (int)((key * 2654435761u) >> 20);
                                    ulong entry = recent[slot];
                                    if ((entry & 0x100) != 0 && (uint)(entry >> 32) == key) converted = (byte)entry;
                                    else
                                    {
                                        converted = ConvertAt(offset);
                                        recent[slot] = ((ulong)key << 32) | 0x100 | converted;
                                    }
                                }
                                if (index == 0) constant = converted;
                                if (samples is null && converted != constant)
                                {
                                    samples = GC.AllocateUninitializedArray<byte>(sampleCount);
                                    samples.AsSpan(0, index).Fill(constant);
                                }
                                samples?[index] = converted;
                            }
                        }
                        return (samples, constant);
                    }
                    finally
                    {
                        pixels = pagePixels;
                        maskPixels.Return();
                    }
                }

                Color ReadBackdrop(PdfDictionary source, PdfStream maskGroup, out bool device)
                {
                    PdfDictionary groupResources = maskGroup.Dictionary.TryGetValue(
                        Name("Resources"), out PdfObject? resourcesValue)
                        ? Resolve(resourcesValue) as PdfDictionary
                            ?? throw new FormatException("Soft-mask group resources are not a dictionary.")
                        : inheritedResources;
                    ImageColorSpace colorSpace = maskGroup.Dictionary.TryGetValue(
                            Name("Group"), out PdfObject? attributesValue)
                        && Resolve(attributesValue) is PdfDictionary attributes
                        && attributes.TryGetValue(Name("CS"), out PdfObject? colorSpaceValue)
                            ? ReadColorSpace(colorSpaceValue, groupResources, 0, diagnostics: diagnostics)
                            : new ImageColorSpace(1, null);
                    device = !colorSpace.IsIccBased && colorSpace.Converter is null && colorSpace.MultiConverter is null;
                    if (!source.TryGetValue(Name("BC"), out PdfObject? backdropValue))
                        return colorSpace.Convert(new double[colorSpace.Components]);
                    PdfArray array = ResolveArray(backdropValue, colorSpace.Components,
                        "Soft-mask backdrop color");
                    return colorSpace.Convert([.. array.Select(item =>
                        Number(Resolve(item)))]);
                }
            }

        }

        void RenderForm(PdfStream form, PdfDictionary inheritedResources,
            GraphicsState parentState, int depth)
        {
            if (depth >= PdfPageContentReader.MaximumRecoveredFormDepth && ++deepFormExpansions > 1024)
                throw new FormatException("Nested Form XObject work limit exceeded.");
            bool addedForm = activeForms.Add(form);
            if (!addedForm)
            {
                if (!_document.UsesCompatibilityRecovery)
                    throw new FormatException("Cyclic Form XObject.");
                if (depth >= PdfPageContentReader.MaximumRecoveredFormDepth
                    || recoveredFormExpansions >= PdfPageContentReader.MaximumRecoveredFormExpansions)
                {
                    diagnostics.Add("Cyclic Form XObject expansion limit reached.");
                    return;
                }
                recoveredFormExpansions++;
            }
            try
            {
                IReadOnlyList<PdfContentInstruction> instructions =
                    ReadStreamInstructions(form, cancellationToken);
                if (_document.UsesCompatibilityRecovery && instructions.Count == 0) return;
                Matrix matrix = form.Dictionary.TryGetValue(Name("Matrix"), out PdfObject? value)
                    ? Matrix.From(ResolveArray(value, 6, "Form XObject matrix")) : Matrix.Identity;
                GraphicsState formState = parentState with
                {
                    Transform = matrix.Then(parentState.Transform)
                };
                Point[]? formBounds = null;
                if (form.Dictionary.TryGetValue(Name("BBox"), out PdfObject? boxValue))
                {
                    PdfArray box = ResolveArray(boxValue, 4, "Form XObject bounding box");
                    double left = Number(Resolve(box[0])), bottom = Number(Resolve(box[1]));
                    double right = Number(Resolve(box[2])), top = Number(Resolve(box[3]));
                    Point[] polygon =
                    [
                        formState.Transform.Apply(left, bottom),
                        formState.Transform.Apply(right, bottom),
                        formState.Transform.Apply(right, top),
                        formState.Transform.Apply(left, top)
                    ];
                    formBounds = polygon;
                    formState = formState with
                    {
                        Clips = AddClip(formState.Clips, RasterizeFill([polygon], false, frame))
                    };
                }
                PdfDictionary formResources = form.Dictionary.TryGetValue(
                    Name("Resources"), out PdfObject? resourceValue)
                    ? Resolve(resourceValue) as PdfDictionary
                        ?? throw new FormatException("Form XObject resources are not a dictionary.")
                    : inheritedResources;
                PdfDictionary? group = form.Dictionary.TryGetValue(Name("Group"),
                        out PdfObject? groupValue)
                    ? Resolve(groupValue) as PdfDictionary : null;
                bool transparencyGroup = group is not null
                    && IsName(group, "S", "Transparency");
                bool isolated = transparencyGroup
                    && group!.TryGetValue(Name("I"), out PdfObject? isolatedValue)
                    && Resolve(isolatedValue) is PdfBoolean { Value: true };
                bool knockout = transparencyGroup
                    && group!.TryGetValue(Name("K"), out PdfObject? knockoutValue)
                    && Resolve(knockoutValue) is PdfBoolean { Value: true };
                if (pixels.PreciseRgb is not null && form.Dictionary.ContainsKey(Name("Group")))
                {
                    if (!transparencyGroup || knockout || !IsName(group!, "CS", "DeviceRGB")
                        || ReadColorSpace(Name("DeviceRGB"), formResources, 0, diagnostics: diagnostics).IsDefault
                        || parentState.BlendMode is not (RendererBlendMode.Normal or RendererBlendMode.Compatible or RendererBlendMode.Multiply or RendererBlendMode.Screen)
                        || parentState.Knockout is not null
                        || pixels.HasProfile || pixels.GroupAlpha is not null || pixels.GroupShape is not null
                        || formState.Clips.Any(clip => clip.Mask.Coverage is not null))
                        throw new NotSupportedException("This high-precision form group is not implemented.");
                    RasterSurface parentPixels = pixels;
                    var bounds = Within(GetRasterBounds(formState.Clips, formBounds,
                        options.Width, options.Height, scaleX, scaleY), parentPixels);
                    int groupWidth = bounds.Right - bounds.Left, groupHeight = bounds.Bottom - bounds.Top;
                    if (groupWidth <= 0 || groupHeight <= 0) return;
                    bool trackAlpha = !isolated && (parentState.BlendMode is RendererBlendMode.Multiply or RendererBlendMode.Screen
                        || parentPixels.PreciseGroupAlpha is not null);
                    long storage = checked((long)groupWidth * groupHeight * (trackAlpha ? 24 : 20));
                    if (checked(preciseRootStorage + preciseGroupStorage + Interlocked.Read(ref preciseMaskStorage)
                        + storage) > options.PixelByteLimit)
                        throw new NotSupportedException("The high-precision groups exceed the combined pixel storage limit.");
                    preciseGroupStorage += storage;
                    RasterSurface? groupPixels = null;
                    try
                    {
                        int channels = checked(groupWidth * groupHeight * 4);
                        // Exact arrays keep this reservation independent of pooled bucket capacity.
                        groupPixels = new RasterSurface(GC.AllocateUninitializedArray<byte>(channels),
                            bounds.Left, bounds.Top, groupWidth, groupHeight, pixels.Pdf20BlendEndpoints)
                        {
                            PreciseRgb = new float[channels],
                            PreciseCmyk = parentPixels.PreciseCmyk,
                            PreciseGroupAlpha = trackAlpha ? new float[channels / 4] : null
                        };
                        if (!isolated)
                        {
                            for (int y = bounds.Top; y < bounds.Bottom; y++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                parentPixels.PreciseRgb!.AsSpan(parentPixels.Offset(bounds.Left, y), groupWidth * 4)
                                    .CopyTo(groupPixels.PreciseRgb.AsSpan(groupPixels.Offset(bounds.Left, y), groupWidth * 4));
                            }
                        }
                        pixels = groupPixels;
                        Process(instructions, formResources, formState with
                        {
                            FillAlpha = 1, StrokeAlpha = 1, BlendMode = RendererBlendMode.Normal,
                            GraphicsSoftMask = null, Knockout = null
                        }, depth + 1);
                        pixels = parentPixels;
                        float[] completed = groupPixels.PreciseRgb;
                        // The group composites as one object whose constant alpha is scaled by any
                        // graphics-state soft mask (11.4.8), as the byte path does per pixel.
                        GraphicsSoftMask? groupMask = parentState.GraphicsSoftMask?.ForBounds(
                            bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
                        for (int y = bounds.Top; y < bounds.Bottom; y++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            for (int x = bounds.Left; x < bounds.Right; x++)
                            {
                                int offset = groupPixels.Offset(x, y);
                                int parentOffset = parentPixels.Offset(x, y);
                                double outerAlpha = groupMask is null ? parentState.FillAlpha
                                    : Math.Clamp(parentState.FillAlpha, 0, 1) * groupMask.At(x, y) / 255d;
                                double objectAlpha = isolated ? completed[offset + 3]
                                    : groupPixels.PreciseGroupAlpha?[offset / 4] ?? 0;
                                AccumulatePreciseGroupAlpha(parentPixels, parentOffset,
                                    objectAlpha * outerAlpha);
                                if (!isolated)
                                {
                                    if (parentState.BlendMode == RendererBlendMode.Multiply)
                                        FloatRgbCompositor.MultiplyBackdrop(parentPixels.PreciseRgb!, parentOffset,
                                            completed, offset, objectAlpha, outerAlpha);
                                    else if (parentState.BlendMode == RendererBlendMode.Screen)
                                        FloatRgbCompositor.ScreenBackdrop(parentPixels.PreciseRgb!, parentOffset,
                                            completed, offset, objectAlpha, outerAlpha);
                                    else
                                        FloatRgbCompositor.InterpolateBackdrop(parentPixels.PreciseRgb!, parentOffset,
                                            completed, offset, outerAlpha);
                                    continue;
                                }
                                double alpha = completed[offset + 3] * outerAlpha;
                                if (alpha == 0) continue;
                                if (parentState.BlendMode == RendererBlendMode.Multiply)
                                    FloatRgbCompositor.Multiply(parentPixels.PreciseRgb!, parentPixels.Offset(x, y),
                                        completed[offset], completed[offset + 1], completed[offset + 2], alpha);
                                else if (parentState.BlendMode == RendererBlendMode.Screen)
                                    FloatRgbCompositor.Screen(parentPixels.PreciseRgb!, parentPixels.Offset(x, y),
                                        completed[offset], completed[offset + 1], completed[offset + 2], alpha);
                                else
                                    FloatRgbCompositor.SourceOver(parentPixels.PreciseRgb!, parentPixels.Offset(x, y),
                                        completed[offset], completed[offset + 1], completed[offset + 2], alpha);
                            }
                        }
                    }
                    finally
                    {
                        pixels = parentPixels;
                        if (groupPixels is not null)
                        {
                            groupPixels.PreciseRgb = null;
                            groupPixels.PreciseGroupAlpha = null;
                        }
                        preciseGroupStorage -= storage;
                    }
                    return;
                }
                bool multipleKnockoutObjects = knockout && !isolated
                    && instructions.Count(IsPaintingOperation) > 1;
                if (multipleKnockoutObjects
                    || (transparencyGroup && !isolated
                        && (parentState.Knockout is not null || pixels.GroupShape is not null)))
                {
                    (int Left, int Top, int Right, int Bottom) groupBounds = Within(GetRasterBounds(
                        formState.Clips, formBounds, options.Width, options.Height, scaleX, scaleY), pixels);
                    if (knockout && parentState.FillAlpha == 1 && parentState.GraphicsSoftMask is null
                        && parentState.Knockout is null
                        && parentState.BlendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
                    {
                        Process(instructions, formResources,
                            formState with
                            {
                                FillAlpha = 1,
                                StrokeAlpha = 1,
                                BlendMode = RendererBlendMode.Normal,
                                GraphicsSoftMask = null,
                                Knockout = new KnockoutState(
                                    options.Width, groupBounds, pixels)
                            }, depth + 1);
                        return;
                    }

                    RasterSurface nonisolatedPagePixels = pixels;
                    RasterSurface nonisolatedGroupPixels = RasterSurface.Rent(groupBounds,
                        pixels.Ink is not null, pixels.BlendProfile, pixels.Pdf20BlendEndpoints, pixels.SpotLedger);
                    try
                    {
                        nonisolatedGroupPixels.CopyFrom(nonisolatedPagePixels);
                        parentState.Knockout?.CopyBackdropTo(nonisolatedGroupPixels, cancellationToken);
                        nonisolatedGroupPixels.TrackGroupAlpha();
                        var groupKnockout = knockout ? new KnockoutState(
                            options.Width, groupBounds, nonisolatedGroupPixels) : null;
                        if (!knockout) nonisolatedGroupPixels.TrackGroupShape();
                        pixels = nonisolatedGroupPixels;
                        Process(instructions, formResources,
                            formState with
                            {
                                FillAlpha = 1,
                                StrokeAlpha = 1,
                                BlendMode = RendererBlendMode.Normal,
                                GraphicsSoftMask = null,
                                Knockout = groupKnockout
                            }, depth + 1);
                        pixels = nonisolatedPagePixels;
                        (int left, int top, int right, int bottom) = groupBounds;
                        parentState.GraphicsSoftMask?.ForBounds(left, top, right, bottom);
                        Span<byte> immediateBackdrop = stackalloc byte[4];
                        for (int y = top; y < bottom; y++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            for (int x = left; x < right; x++)
                            {
                                int offset = (y * options.Width + x) * 4;
                                if (groupKnockout is not null && !groupKnockout.WasTouched(offset)) continue;
                                offset = nonisolatedGroupPixels.Offset(x, y);
                                if (groupKnockout is null && nonisolatedGroupPixels.GroupShape![offset / 4] == 0) continue;
                                double alpha = nonisolatedGroupPixels.GroupAlpha![offset / 4] / 255d;
                                if (parentState.Knockout is not null || nonisolatedPagePixels.GroupShape is not null)
                                {
                                    double outerAlpha = parentState.FillAlpha
                                        * (parentState.GraphicsSoftMask?.At(x, y) ?? 255) / 255d;
                                    double shape = (groupKnockout?.ShapeAt(x, y)
                                        ?? nonisolatedGroupPixels.GroupShape![offset / 4] / 255d)
                                        * (parentState.AlphaIsShape ? outerAlpha : 1);
                                    if (shape == 0) continue;
                                    int pageOffset = nonisolatedPagePixels.Offset(x, y);
                                    nonisolatedPagePixels.Data.AsSpan(pageOffset, 4).CopyTo(immediateBackdrop);
                                    byte immediateAlpha = nonisolatedPagePixels.Alpha(pageOffset);
                                    byte immediateGroupAlpha = nonisolatedPagePixels.GroupAlpha?[pageOffset / 4] ?? 0;
                                    parentState.Knockout?.RestorePixel(nonisolatedPagePixels, x, y);
                                    Color groupSource = alpha == 0 ? Color.Black
                                        : RemoveGroupBackdrop(nonisolatedGroupPixels, offset,
                                            nonisolatedPagePixels, pageOffset, alpha);
                                    immediateBackdrop.CopyTo(nonisolatedPagePixels.Data.AsSpan(pageOffset, 4));
                                    nonisolatedPagePixels.SetAlpha(pageOffset, immediateAlpha);
                                    nonisolatedPagePixels.GroupAlpha?[pageOffset / 4] = immediateGroupAlpha;
                                    SetPixel(nonisolatedPagePixels, options.Width, x, y, groupSource,
                                        alpha * outerAlpha, parentState.BlendMode,
                                        knockout: parentState.Knockout, shape: shape);
                                    continue;
                                }
                                parentState.Knockout?.PreparePixel(nonisolatedPagePixels, x, y);
                                if (alpha == 0) continue;
                                Color source = RemoveGroupBackdrop(nonisolatedGroupPixels, offset,
                                    nonisolatedPagePixels, nonisolatedPagePixels.Offset(x, y), alpha);
                                SetPixel(nonisolatedPagePixels, options.Width, x, y,
                                    source, alpha * parentState.FillAlpha,
                                    parentState.BlendMode, parentState.GraphicsSoftMask, null);
                            }
                        }
                    }
                    finally
                    {
                        pixels = nonisolatedPagePixels;
                        nonisolatedGroupPixels.Return();
                    }
                    return;
                }
                if (transparencyGroup && !isolated && !knockout
                    && (parentState.BlendMode is not (RendererBlendMode.Normal or RendererBlendMode.Compatible)
                        || (pixels.GroupAlpha is not null
                            && (parentState.FillAlpha != 1 || parentState.GraphicsSoftMask is not null))))
                {
                    RasterSurface backdropPixels = pixels;
                    RasterSurface blendedGroupPixels = RasterSurface.Rent(Within(GetRasterBounds(
                        formState.Clips, formBounds, options.Width, options.Height, scaleX, scaleY), pixels),
                        pixels.Ink is not null, pixels.BlendProfile, pixels.Pdf20BlendEndpoints, pixels.SpotLedger);
                    try
                    {
                        blendedGroupPixels.CopyFrom(backdropPixels);
                        blendedGroupPixels.TrackGroupAlpha();
                        pixels = blendedGroupPixels;
                        Process(instructions, formResources, formState with
                        {
                            FillAlpha = 1,
                            StrokeAlpha = 1,
                            BlendMode = RendererBlendMode.Normal,
                            GraphicsSoftMask = null,
                            Knockout = null
                        }, depth + 1);
                        pixels = backdropPixels;
                        parentState.GraphicsSoftMask?.ForBounds(blendedGroupPixels.Left, blendedGroupPixels.Top,
                            blendedGroupPixels.Right, blendedGroupPixels.Bottom);
                        ForEachRow(blendedGroupPixels.Top, blendedGroupPixels.Bottom,
                            (long)(blendedGroupPixels.Right - blendedGroupPixels.Left)
                                * (blendedGroupPixels.Bottom - blendedGroupPixels.Top),
                            CompositeRows, null, cancellationToken);

                        void CompositeRows(int rowStart, int rowEnd)
                        {
                            for (int y = rowStart; y < rowEnd; y++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                for (int x = blendedGroupPixels.Left; x < blendedGroupPixels.Right; x++)
                                {
                                    int offset = blendedGroupPixels.Offset(x, y);
                                    double alpha = blendedGroupPixels.GroupAlpha![offset / 4] / 255d;
                                    if (alpha == 0) continue;
                                    Color source = RemoveGroupBackdrop(blendedGroupPixels, offset,
                                        backdropPixels, backdropPixels.Offset(x, y), alpha);
                                    SetPixel(backdropPixels, options.Width, x, y, source,
                                        alpha * parentState.FillAlpha, parentState.BlendMode,
                                        parentState.GraphicsSoftMask, parentState.Knockout);
                                }
                            }
                        }
                    }
                    finally
                    {
                        pixels = backdropPixels;
                        blendedGroupPixels.Return();
                    }
                    return;
                }
                if (transparencyGroup && !isolated && !knockout
                    && parentState.Knockout is null
                    && (parentState.GraphicsSoftMask is not null || parentState.FillAlpha != 1)
                    && parentState.BlendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
                {
                    // Outer opacity and masks apply to the completed group, not its individual objects.
                    // Keep the backdrop for internal blends, then interpolate premultiplied
                    // results once. This also preserves partially transparent backdrops.
                    RasterSurface backdropPixels = pixels;
                    (int Left, int Top, int Right, int Bottom) groupBounds = Within(GetRasterBounds(
                        formState.Clips, formBounds, options.Width, options.Height, scaleX, scaleY), pixels);
                    if (parentState.GraphicsSoftMask is { } mask
                        && !mask.TryNonzeroBounds(ref groupBounds, cancellationToken)) return;
                    RasterSurface maskedGroupPixels = RasterSurface.Rent(groupBounds,
                        pixels.Ink is not null, pixels.BlendProfile, pixels.Pdf20BlendEndpoints, pixels.SpotLedger);
                    try
                    {
                        maskedGroupPixels.CopyFrom(backdropPixels);
                        pixels = maskedGroupPixels;
                        Process(instructions, formResources, formState with
                        {
                            FillAlpha = 1,
                            StrokeAlpha = 1,
                            BlendMode = RendererBlendMode.Normal,
                            GraphicsSoftMask = null
                        }, depth + 1);
                        pixels = backdropPixels;
                        (int left, int top, int right, int bottom) = groupBounds;
                        parentState.GraphicsSoftMask?.ForBounds(left, top, right, bottom);
                        if (backdropPixels.Ink is null && maskedGroupPixels.Ink is null)
                        {
                            // Same interpolation as the general loop below, reading the RGB
                            // surfaces and the soft mask by row instead of per-pixel lookups.
                            byte[] backdropData = backdropPixels.Data;
                            byte[] groupData = maskedGroupPixels.Data;
                            GraphicsSoftMask? softMask = parentState.GraphicsSoftMask;
                            // The mask covers this group's bounds, so anything outside its
                            // materialized region is outside its full bounds.
                            bool maskIntersects = softMask is not null && left < softMask.FullRight
                                && right > softMask.FullLeft && top < softMask.FullBottom && bottom > softMask.FullTop;
                            byte[]? maskSamples = maskIntersects ? softMask!.Samples : null;
                            int maskLeft = maskIntersects ? softMask!.Left : 0, maskTop = maskIntersects ? softMask!.Top : 0;
                            int maskWidth = maskIntersects ? softMask!.Width : 0, maskHeight = maskIntersects ? softMask!.Height : 0;
                            byte maskConstant = maskIntersects ? softMask!.Constant : (byte)0, maskOutside = softMask?.Outside ?? 0;
                            double fillAlpha = parentState.FillAlpha;
                            for (int y = top; y < bottom; y++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                int backdropRow = backdropPixels.Offset(left, y);
                                int groupRow = maskedGroupPixels.Offset(left, y);
                                bool maskRowInside = softMask is not null
                                    && (uint)(y - maskTop) < (uint)maskHeight;
                                int maskRow = maskRowInside ? (y - maskTop) * maskWidth - maskLeft : 0;
                                for (int x = left; x < right; x++)
                                {
                                    int maskSample = softMask is null ? 255
                                        : !maskRowInside || (uint)(x - maskLeft) >= (uint)maskWidth
                                            ? maskOutside
                                            : maskSamples is null ? maskConstant : maskSamples[maskRow + x];
                                    double weight = fillAlpha * maskSample / 255d;
                                    if (weight <= 0) continue;
                                    int offset = backdropRow + (x - left) * 4;
                                    int groupOffset = groupRow + (x - left) * 4;
                                    if (weight >= 1 && groupData[groupOffset + 3] != 0)
                                    {
                                        // Full weight: the backdrop term is zero and the group
                                        // term divides out exactly, so the group pixel copies over.
                                        backdropData[offset] = groupData[groupOffset];
                                        backdropData[offset + 1] = groupData[groupOffset + 1];
                                        backdropData[offset + 2] = groupData[groupOffset + 2];
                                        backdropData[offset + 3] = groupData[groupOffset + 3];
                                        continue;
                                    }
                                    double backdropAlpha = backdropData[offset + 3] * (1 - weight);
                                    double groupAlpha = groupData[groupOffset + 3] * weight;
                                    double alpha = backdropAlpha + groupAlpha;
                                    if (alpha <= 0) continue;
                                    for (int channel = 0; channel < 3; channel++)
                                        backdropData[offset + channel] = (byte)Math.Round(
                                            (backdropData[offset + channel] * backdropAlpha
                                                + groupData[groupOffset + channel] * groupAlpha) / alpha);
                                    backdropData[offset + 3] = (byte)Math.Round(alpha);
                                }
                            }
                        }
                        else
                        for (int y = top; y < bottom; y++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            for (int x = left; x < right; x++)
                            {
                                double weight = parentState.FillAlpha
                                    * (parentState.GraphicsSoftMask?.At(x, y) ?? 255) / 255d;
                                if (weight <= 0) continue;
                                int offset = backdropPixels.Offset(x, y);
                                int groupOffset = maskedGroupPixels.Offset(x, y);
                                byte groupPixelAlpha = maskedGroupPixels.Alpha(groupOffset);
                                if (weight >= 1 && groupPixelAlpha != 0)
                                {
                                    // Full weight: the backdrop term is zero and the group term
                                    // divides out exactly, so the group pixel copies over.
                                    if (backdropPixels.Ink is not null)
                                    {
                                        WriteInk(backdropPixels.Ink, offset, ReadInk(maskedGroupPixels.Ink!, groupOffset));
                                        backdropPixels.SetAlpha(offset, groupPixelAlpha);
                                        continue;
                                    }
                                    backdropPixels[offset] = maskedGroupPixels[groupOffset];
                                    backdropPixels[offset + 1] = maskedGroupPixels[groupOffset + 1];
                                    backdropPixels[offset + 2] = maskedGroupPixels[groupOffset + 2];
                                    backdropPixels[offset + 3] = groupPixelAlpha;
                                    continue;
                                }
                                double backdropAlpha = backdropPixels.Alpha(offset) * (1 - weight);
                                double groupAlpha = groupPixelAlpha * weight;
                                double alpha = backdropAlpha + groupAlpha;
                                if (alpha <= 0) continue;
                                if (backdropPixels.Ink is not null)
                                {
                                    for (int channel = 0; channel < 4; channel++)
                                        backdropPixels.Ink[offset + channel] = (byte)Math.Round(
                                            (backdropPixels.Ink[offset + channel] * backdropAlpha
                                                + maskedGroupPixels.Ink![groupOffset + channel] * groupAlpha) / alpha);
                                    backdropPixels.SetAlpha(offset, (byte)Math.Round(alpha));
                                    continue;
                                }
                                for (int channel = 0; channel < 3; channel++)
                                    backdropPixels[offset + channel] = (byte)Math.Round(
                                        (backdropPixels[offset + channel] * backdropAlpha
                                            + maskedGroupPixels[groupOffset + channel] * groupAlpha) / alpha);
                                backdropPixels[offset + 3] = (byte)Math.Round(alpha);
                            }
                        }
                    }
                    finally
                    {
                        pixels = backdropPixels;
                        maskedGroupPixels.Return();
                    }
                    return;
                }
                if (!isolated)
                {
                    Process(instructions, formResources, formState, depth + 1,
                        beginKnockoutObjects: parentState.Knockout is null);
                    return;
                }

                RasterSurface pagePixels = pixels;
                (int Left, int Top, int Right, int Bottom) isolatedBounds = GetRasterBounds(
                    formState.Clips, formBounds, options.Width, options.Height, scaleX, scaleY);
                int isolatedWidth = isolatedBounds.Right - isolatedBounds.Left;
                int isolatedHeight = isolatedBounds.Bottom - isolatedBounds.Top;
                if (isolatedWidth <= 0 || isolatedHeight <= 0) return;
                bool renderInTiles = !_document.UsesCompatibilityRecovery
                    && (long)isolatedWidth * isolatedHeight > MaximumIsolatedGroupTilePixels;
                int tileWidth = renderInTiles
                    ? Math.Min(isolatedWidth, MaximumTransparencyTileWidth)
                    : isolatedWidth;
                int tileHeight = renderInTiles
                    ? Math.Max(1, MaximumIsolatedGroupTilePixels / tileWidth)
                    : isolatedHeight;
                int tileColumns = renderInTiles
                    ? (isolatedWidth + tileWidth - 1) / tileWidth : 1;
                int tileRows = renderInTiles
                    ? (isolatedHeight + tileHeight - 1) / tileHeight : 1;
                bool cmykGroup = CmykGroup(form.Dictionary, formResources, pixels.Ink is not null);
                PdfColorTransform? groupProfile = ReadGroupProfile(
                    form.Dictionary, formResources, diagnostics, pixels.BlendProfile);
                parentState.GraphicsSoftMask?.ForBounds(isolatedBounds.Left, isolatedBounds.Top,
                    isolatedBounds.Right, isolatedBounds.Bottom);
                for (int tileIndex = 0; tileIndex < tileColumns * tileRows; tileIndex++)
                {
                    int tileLeft = isolatedBounds.Left + tileIndex % tileColumns * tileWidth;
                    int tileTop = isolatedBounds.Top + tileIndex / tileColumns * tileHeight;
                    int tileRight = Math.Min(isolatedBounds.Right, tileLeft + tileWidth);
                    int tileBottom = Math.Min(isolatedBounds.Bottom, tileTop + tileHeight);
                    (int left, int top, int right, int bottom) = renderInTiles
                        ? (tileLeft, tileTop, tileRight, tileBottom) : isolatedBounds;
                    RasterSurface groupPixels = RasterSurface.Rent(
                        (left, top, right, bottom), cmykGroup, groupProfile,
                        pagePixels.Pdf20BlendEndpoints, pagePixels.SpotLedger);
                    try
                    {
                        Array.Clear(groupPixels.Data, 0, groupPixels.Length);
                        pixels = groupPixels;
                        var isolatedKnockout = knockout
                            ? new KnockoutState(options.Width, (left, top, right, bottom)) : null;
                        if (!knockout && (parentState.Knockout is not null || pagePixels.GroupShape is not null))
                            groupPixels.TrackGroupShape();
                        GraphicsState isolatedState = formState with
                        {
                            FillAlpha = 1,
                            StrokeAlpha = 1,
                            BlendMode = RendererBlendMode.Normal,
                            GraphicsSoftMask = null,
                            Knockout = isolatedKnockout
                        };
                        if (renderInTiles)
                            isolatedState = isolatedState with
                            {
                                Clips = AddClip(isolatedState.Clips,
                                    CoverageMask.Rectangle(left, top, right, bottom))
                            };
                        Process(instructions, formResources, isolatedState, depth + 1);
                        pixels = pagePixels;
                        using var compositeProfile = groupPixels.PrepareComposite(
                            pagePixels, parentState.RenderingIntent, diagnostics, parentState.BlackPointCompensation);
                    bool plainComposite = pagePixels.Ink is null && pagePixels.RgbProfile is null
                        && pagePixels.GroupShape is null
                        && pagePixels.GroupAlpha is null && groupPixels.Ink is null
                        && groupPixels.RgbProfile is null && parentState.GraphicsSoftMask is null
                        && parentState.Knockout is null
                        && parentState.BlendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
                    // Native ink groups whose ink is consumed unchanged by the page (ColorFromInk
                    // returns the ink itself) skip the per-pixel color object for opaque pixels.
                    bool inkComposite = pagePixels.Ink is not null && groupPixels.Ink is not null
                        && !pagePixels.HasSpotPlates && !groupPixels.HasSpotPlates
                        && pagePixels.GroupShape is null
                        && (groupPixels.InkProfile is null
                            || SameProfile(groupPixels.InkProfile, pagePixels.InkProfile))
                        && parentState.GraphicsSoftMask is null && parentState.Knockout is null
                        && parentState.BlendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
                        for (int y = top; y < bottom; y++)
                        {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (plainComposite)
                        {
                            // Same compositing as SetPixel for a plain RGB page: an opaque group
                            // pixel at full outer opacity replaces the page pixel outright, and
                            // every other pixel uses the ordinary RGB compositor directly.
                            byte[] groupData = groupPixels.Data;
                            byte[] pageData = pagePixels.Data;
                            int groupRow = groupPixels.Offset(left, y);
                            for (int x = left; x < right; x++)
                            {
                                int offset = groupRow + (x - left) * 4;
                                byte alpha = groupData[offset + 3];
                                if (alpha == 0 || !pagePixels.Contains(x, y)) continue;
                                var color = new Color(groupData[offset + 2], groupData[offset + 1], groupData[offset]);
                                if (color.DoesNotPaint) continue;
                                int pageOffset = pagePixels.Offset(x, y);
                                if (alpha == 255 && parentState.FillAlpha >= 1)
                                {
                                    pageData[pageOffset] = groupData[offset];
                                    pageData[pageOffset + 1] = groupData[offset + 1];
                                    pageData[pageOffset + 2] = groupData[offset + 2];
                                    pageData[pageOffset + 3] = 255;
                                    continue;
                                }
                                SetRgbPixel(pagePixels, pageOffset, color,
                                    Math.Clamp(alpha / 255d * parentState.FillAlpha, 0, 1),
                                    parentState.BlendMode);
                            }
                            continue;
                        }
                        for (int x = left; x < right; x++)
                        {
                            int offset = groupPixels.Offset(x, y);
                            byte alpha = groupPixels.Alpha(offset);
                            if ((parentState.Knockout is not null || pagePixels.GroupShape is not null)
                                && (isolatedKnockout is not null || groupPixels.GroupShape is not null))
                            {
                                double outerAlpha = parentState.FillAlpha
                                    * (parentState.GraphicsSoftMask?.At(x, y) ?? 255) / 255d;
                                double shape = (isolatedKnockout?.ShapeAt(x, y)
                                    ?? groupPixels.GroupShape![offset / 4] / 255d)
                                    * (parentState.AlphaIsShape ? outerAlpha : 1);
                                if (shape == 0) continue;
                                SetPixel(pagePixels, options.Width, x, y,
                                    alpha == 0 ? Color.Black : groupPixels.ReadColor(offset, pagePixels),
                                    alpha / 255d * outerAlpha, parentState.BlendMode,
                                    knockout: parentState.Knockout, shape: shape);
                                continue;
                            }
                            if (alpha == 0) continue;
                            if (inkComposite && alpha == 255 && parentState.FillAlpha == 1)
                            {
                                // Same as SetPixel for an opaque native ink pixel at full outer
                                // opacity: the ink is written unchanged with full alpha.
                                if (!pagePixels.Contains(x, y)) continue;
                                int pageOffset = pagePixels.Offset(x, y);
                                pagePixels.GroupAlpha?[pageOffset / 4] = 255;
                                WriteInk(pagePixels.Ink!, pageOffset, ReadInk(groupPixels.Ink!, offset));
                                pagePixels.SetAlpha(pageOffset, 255);
                                continue;
                            }
                            SetPixel(pagePixels, options.Width, x, y,
                                groupPixels.ReadColor(offset, pagePixels),
                                alpha / 255d * parentState.FillAlpha, parentState.BlendMode,
                                parentState.GraphicsSoftMask, parentState.Knockout);
                        }
                        }
                    }
                    finally
                    {
                        pixels = pagePixels;
                        groupPixels.Return();
                    }
                }
            }
            finally
            {
                if (addedForm) activeForms.Remove(form);
            }
        }

        static bool IsPaintingOperation(PdfContentInstruction instruction) =>
            instruction.Operator is "S" or "s" or "f" or "F" or "f*"
                or "B" or "B*" or "b" or "b*" or "Do" or "sh" or "BI"
                or "Tj" or "TJ" or "'" or "\"";

        void RenderAppearances()
        {
            PdfPageTreeEntry pageEntry = _tree.Pages[pageIndex];
            if (!pageEntry.Dictionary.TryGetValue(Name("Annots"), out PdfObject? annotationsValue)
                || Resolve(annotationsValue) is not PdfArray annotations)
                return;
            foreach (PdfObject annotationValue in annotations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (Resolve(annotationValue) is not PdfDictionary annotation) continue;
                    if (annotation.TryGetValue(Name("OC"), out PdfObject? optionalContent)
                        && !EvaluateOptionalContent(optionalContent,
                            hiddenOptionalContentGroups, 0)) continue;
                    bool widget = IsName(annotation, "Subtype", "Widget");
                    if (widget ? !(options.IncludeFormFields
                            || options.IncludeSignedSignatureFields && IsSignedSignatureWidget(annotation)
                            || options.IncludePushButtonFields && IsPushButtonWidget(annotation))
                        : !options.IncludeAnnotations) continue;
                    if (!options.IncludeRedactionMarks && IsName(annotation, "Subtype", "Redact")) continue;
                    if (!options.IncludeMeasurementAnnotations && IsMeasurementAnnotation(annotation)) continue;
                    // ISO 32000-2 12.5.3: a Hidden annotation is neither displayed nor printed,
                    // whatever its other flags say.
                    long flags = annotation.TryGetValue(Name("F"), out PdfObject? flagsValue)
                        && Resolve(flagsValue) is PdfInteger integerFlags ? integerFlags.Value : 0;
                    if ((flags & 2) != 0 || (options.ForPrinting
                        ? (flags & 4) == 0 : (flags & 32) != 0)) continue;
                    TryGetAppearance(annotation, out PdfStream? appearance);
                    if (widget)
                    {
                        try
                        {
                            appearance = RequestedFieldAppearance(annotation, appearance,
                                pageResources, diagnostics, cancellationToken);
                        }
                        catch (Exception error) when (_document.UsesCompatibilityRecovery
                            && error is FormatException or InvalidOperationException or NotSupportedException)
                        {
                            diagnostics.Add("Invalid form-field regeneration data retained the saved appearance.");
                        }
                    }
                    if (appearance is null && !widget)
                    {
                        appearance = SynthesizedAppearance(annotation);
                        if (appearance is not null)
                            RenderForm(appearance, pageResources, initialState, 0);
                        continue;
                    }
                    if (appearance is null) continue;
                    if (!annotation.TryGetValue(Name("Rect"), out PdfObject? rectangleValue)) continue;
                    PdfArray rectangle = ResolveArray(rectangleValue, 4, "Annotation rectangle");
                    double rectangleLeft = Number(Resolve(rectangle[0]));
                    double rectangleBottom = Number(Resolve(rectangle[1]));
                    double rectangleRight = Number(Resolve(rectangle[2]));
                    double rectangleTop = Number(Resolve(rectangle[3]));
                    if (rectangleLeft > rectangleRight)
                        (rectangleLeft, rectangleRight) = (rectangleRight, rectangleLeft);
                    if (rectangleBottom > rectangleTop)
                        (rectangleBottom, rectangleTop) = (rectangleTop, rectangleBottom);
                    if (!appearance.Dictionary.TryGetValue(Name("BBox"), out PdfObject? boundsValue))
                        continue;
                    PdfArray bounds = ResolveArray(boundsValue, 4, "Appearance bounding box");
                    double boundsLeft = Number(Resolve(bounds[0]));
                    double boundsBottom = Number(Resolve(bounds[1]));
                    double boundsRight = Number(Resolve(bounds[2]));
                    double boundsTop = Number(Resolve(bounds[3]));
                    Matrix appearanceMatrix = appearance.Dictionary.TryGetValue(
                        Name("Matrix"), out PdfObject? matrixValue)
                        ? Matrix.From(ResolveArray(matrixValue, 6, "Appearance matrix"))
                        : Matrix.Identity;
                    Point[] transformed =
                    [
                        appearanceMatrix.Apply(boundsLeft, boundsBottom),
                        appearanceMatrix.Apply(boundsRight, boundsBottom),
                        appearanceMatrix.Apply(boundsRight, boundsTop),
                        appearanceMatrix.Apply(boundsLeft, boundsTop)
                    ];
                    double left = transformed.Min(point => point.X);
                    double bottom = transformed.Min(point => point.Y);
                    double width = transformed.Max(point => point.X) - left;
                    double height = transformed.Max(point => point.Y) - bottom;
                    if (width <= 0 || height <= 0) continue;
                    double scaleWidth = (rectangleRight - rectangleLeft) / width;
                    double scaleHeight = (rectangleTop - rectangleBottom) / height;
                    var placement = new Matrix(scaleWidth, 0, 0, scaleHeight,
                        rectangleLeft - left * scaleWidth,
                        rectangleBottom - bottom * scaleHeight);
                    RenderForm(appearance, pageResources,
                        initialState with { Transform = placement.Then(initialState.Transform) }, 0);
                }
                catch (Exception error) when (_document.UsesCompatibilityRecovery
                    && error is FormatException or InvalidOperationException or NotSupportedException)
                {
                    diagnostics.Add("An invalid annotation was skipped.");
                }
            }
        }

        bool TryGetAppearance(PdfDictionary annotation, out PdfStream? appearance)
        {
            appearance = null;
            if (!annotation.TryGetValue(Name("AP"), out PdfObject? appearancesValue)
                || Resolve(appearancesValue) is not PdfDictionary appearances
                || !appearances.TryGetValue(Name("N"), out PdfObject? normalValue))
                return false;
            PdfObject normal = Resolve(normalValue);
            if (normal is PdfStream stream)
            {
                appearance = stream;
                return true;
            }
            if (normal is not PdfDictionary states) return false;
            if (annotation.TryGetValue(Name("AS"), out PdfObject? stateValue)
                && Resolve(stateValue) is PdfName stateName
                && states.TryGetValue(stateName, out PdfObject? selected)
                && Resolve(selected) is PdfStream selectedStream)
                appearance = selectedStream;
            return appearance is not null;
        }
    }

    private bool ResourcesContainNamedColorants(PdfDictionary resources)
    {
        if (!resources.TryGetValue(Name("ColorSpace"), out PdfObject? value)
            || Resolve(value) is not PdfDictionary spaces) return false;
        foreach (KeyValuePair<PdfName, PdfObject> entry in spaces)
            if (ContainsNamedColorants(entry.Value, 0)) return true;
        return false;
    }

    private bool ContainsNamedColorants(PdfObject value, int depth)
    {
        if (depth > 8 || Resolve(value) is not PdfArray array || array.Count == 0
            || Resolve(array[0]) is not PdfName family) return false;
        string name = family.ValueAsLatin1();
        if (name is "Separation" or "DeviceN") return true;
        return name == "Indexed" && array.Count > 1 && ContainsNamedColorants(array[1], depth + 1);
    }

    private bool RequiresRgbSpotShadow(int pageIndex, PdfDictionary resources, PdfDictionary page,
        HashSet<string> diagnostics, CancellationToken cancellationToken)
    {
        try
        {
            return ProbeRgbSpotShadow(pageIndex, resources, page, diagnostics, cancellationToken);
        }
        catch (Exception error) when (error is FormatException or PdfFilterException
            or NotSupportedException)
        {
            return false;
        }
    }

    private bool ProbeRgbSpotShadow(int pageIndex, PdfDictionary resources, PdfDictionary page,
        HashSet<string> diagnostics, CancellationToken cancellationToken)
    {
        if (!ResourcesContainNamedColorants(resources)
            || page.TryGetValue(Name("Annots"), out _)
            || resources.TryGetValue(Name("Pattern"), out _)
            || (resources.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue)
                && Resolve(colorSpaceValue) is PdfDictionary colorSpaces
                && colorSpaces.TryGetValue(Name("DefaultCMYK"), out _))
            || !resources.TryGetValue(Name("ExtGState"), out PdfObject? stateValue)
            || Resolve(stateValue) is not PdfDictionary states) return false;

        var namedImages = new HashSet<PdfName>();
        PdfDictionary? xObjects = null;
        if (resources.TryGetValue(Name("XObject"), out PdfObject? xObjectValue))
        {
            if (Resolve(xObjectValue) is not PdfDictionary images) return false;
            xObjects = images;
            foreach (KeyValuePair<PdfName, PdfObject> entry in images)
            {
                if (Resolve(entry.Value) is not PdfStream image
                    || !IsName(image.Dictionary, "Subtype", "Image")
                    || image.Dictionary.TryGetValue(Name("ImageMask"), out _)
                    || image.Dictionary.TryGetValue(Name("Mask"), out _)
                    || image.Dictionary.TryGetValue(Name("SMask"), out _)
                    || !image.Dictionary.TryGetValue(Name("ColorSpace"), out PdfObject? space)
                    || !TryRgbSpotImageColorSpace(space, resources, 0, out bool named)) return false;
                if (named) namedImages.Add(entry.Key);
            }
        }

        bool imageCompatible = true, vectorCompatible = true;
        foreach (KeyValuePair<PdfName, PdfObject> entry in states)
        {
            if (Resolve(entry.Value) is not PdfDictionary settings) return false;
            if (settings.TryGetValue(Name("SMask"), out PdfObject? mask)
                && (Resolve(mask) is not PdfName maskName
                    || maskName.ValueAsLatin1() != "None")) return false;
            if (settings.TryGetValue(Name("BM"), out PdfObject? blend)
                && (Resolve(blend) is not PdfName blendName
                    || blendName.ValueAsLatin1() is not ("Normal" or "Compatible"))) return false;
            if (settings.TryGetValue(Name("AIS"), out PdfObject? alphaShape)
                && Resolve(alphaShape) is PdfBoolean { Value: true }) return false;
            foreach (string key in new[] { "ca", "CA" })
            {
                if (!settings.TryGetValue(Name(key), out PdfObject? alpha)) continue;
                PdfObject resolved = Resolve(alpha);
                double value = Number(resolved);
                if (resolved is not PdfInteger and not PdfReal || !double.IsFinite(value)
                    || value < 0 || value > 1) return false;
                imageCompatible &= value == 1;
            }
        }

        IEnumerable<PdfContentInstruction> instructions = ReadInstructions(pageIndex, diagnostics,
            cancellationToken);
        if (instructions is not IReadOnlyList<PdfContentInstruction>) return false;

        bool fillOverprint = false, strokeOverprint = false, namedImageOverprint = false;
        bool namedFill = false, namedStroke = false, namedPaint = false, overprintedPaint = false;
        bool fillInk = false, strokeInk = false;
        double fillAlpha = 1, strokeAlpha = 1;
        var saved = new Stack<(bool FillOverprint, bool StrokeOverprint,
            bool NamedFill, bool NamedStroke, bool FillInk, bool StrokeInk,
            double FillAlpha, double StrokeAlpha)>();
        foreach (PdfContentInstruction instruction in instructions)
        {
            switch (instruction.Operator)
            {
                case "q":
                    saved.Push((fillOverprint, strokeOverprint, namedFill, namedStroke,
                        fillInk, strokeInk, fillAlpha, strokeAlpha));
                    break;
                case "Q":
                    if (!saved.TryPop(out var previous)) return false;
                    (fillOverprint, strokeOverprint, namedFill, namedStroke,
                        fillInk, strokeInk, fillAlpha, strokeAlpha) = previous;
                    break;
                case "gs":
                    if (instruction.Operands.Count != 1 || instruction.Operands[0] is not PdfName stateName
                        || !states.TryGetValue(stateName, out PdfObject? state)
                        || Resolve(state) is not PdfDictionary settings) return false;
                    if (settings.TryGetValue(Name("OP"), out PdfObject? strokeValue))
                    {
                        if (Resolve(strokeValue) is not PdfBoolean stroke) return false;
                        fillOverprint = strokeOverprint = stroke.Value;
                    }
                    if (settings.TryGetValue(Name("op"), out PdfObject? fillValue))
                    {
                        if (Resolve(fillValue) is not PdfBoolean fill) return false;
                        fillOverprint = fill.Value;
                    }
                    if (settings.TryGetValue(Name("ca"), out PdfObject? fillOpacity))
                        fillAlpha = Number(Resolve(fillOpacity));
                    if (settings.TryGetValue(Name("CA"), out PdfObject? strokeOpacity))
                        strokeAlpha = Number(Resolve(strokeOpacity));
                    break;
                case "cs":
                case "CS":
                    if (instruction.Operands.Count != 1 || instruction.Operands[0] is not PdfName paintSpace)
                    {
                        vectorCompatible = false;
                        break;
                    }
                    bool namedColor = false;
                    bool inkColor = paintSpace.ValueAsLatin1() == "DeviceCMYK"
                        || TryRgbSpotImageColorSpace(paintSpace, resources, 0, out namedColor);
                    if (!inkColor && paintSpace.ValueAsLatin1() is not ("DeviceGray" or "DeviceRGB"))
                        vectorCompatible = false;
                    if (instruction.Operator == "cs") (namedFill, fillInk) = (namedColor, inkColor);
                    else (namedStroke, strokeInk) = (namedColor, inkColor);
                    break;
                case "g":
                case "rg":
                case "k":
                    namedFill = false;
                    fillInk = instruction.Operator == "k";
                    break;
                case "G":
                case "RG":
                case "K":
                    namedStroke = false;
                    strokeInk = instruction.Operator == "K";
                    break;
                case "Do":
                    if (instruction.Operands.Count != 1 || instruction.Operands[0] is not PdfName imageName
                        || xObjects is null || !xObjects.TryGetValue(imageName, out _)) return false;
                    if (namedImages.Contains(imageName) && fillAlpha != 1) return false;
                    namedImageOverprint |= fillOverprint && namedImages.Contains(imageName);
                    break;
                case "BI":
                    return false;
            }
            bool fillPaint = instruction.Operator is "f" or "F" or "f*" or "B" or "B*"
                or "b" or "b*" or "Tj" or "TJ" or "'" or "\"";
            bool strokePaint = instruction.Operator is "S" or "s" or "B" or "B*" or "b" or "b*";
            bool textPaint = instruction.Operator is "Tj" or "TJ" or "'" or "\"";
            // Partial process paints retain named plates. Partial named paints need
            // their own tint-aware path and remain outside this preflight's scope.
            if (fillPaint && namedFill && fillAlpha != 1
                || (strokePaint || textPaint) && namedStroke && strokeAlpha != 1)
                vectorCompatible = false;
            // The vector extension models CMYK process and supported named inks.
            // Other process overprints keep their established RGB rendering path.
            if (fillPaint && fillOverprint && !fillInk
                || (strokePaint || textPaint) && strokeOverprint && !strokeInk)
                vectorCompatible = false;
            namedPaint |= fillPaint && namedFill || strokePaint && namedStroke;
            overprintedPaint |= fillPaint && fillOverprint || strokePaint && strokeOverprint;
        }
        return saved.Count == 0 && (imageCompatible && namedImageOverprint
            || vectorCompatible && namedPaint && overprintedPaint);
    }

    private bool TryRgbSpotImageColorSpace(PdfObject value, PdfDictionary resources, int depth,
        out bool named)
    {
        named = false;
        if (depth > 8) return false;
        if (Resolve(value) is PdfName name)
        {
            if (name.ValueAsLatin1() == "DeviceCMYK") return true;
            return resources.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaces)
                && Resolve(colorSpaces) is PdfDictionary spaces
                && spaces.TryGetValue(name, out PdfObject? resourceSpace)
                && TryRgbSpotImageColorSpace(resourceSpace, resources, depth + 1, out named);
        }
        if (Resolve(value) is not PdfArray array || array.Count == 0
            || Resolve(array[0]) is not PdfName family) return false;
        switch (family.ValueAsLatin1())
        {
            case "Indexed":
                return array.Count > 1
                    && TryRgbSpotImageColorSpace(array[1], resources, depth + 1, out named);
            case "Separation":
                if (array.Count != 4 || Resolve(array[1]) is not PdfName separation
                    || Resolve(array[2]) is not PdfName separationAlternate
                    || separationAlternate.ValueAsLatin1() != "DeviceCMYK") return false;
                if (separation.ValueAsLatin1() is "None" or "All") return false;
                named = IsNamedSpotColorant(separation.ValueAsLatin1());
                return true;
            case "DeviceN":
                if (array.Count is not (4 or 5) || Resolve(array[1]) is not PdfArray colorants
                    || colorants.Count is < 1 or > 32
                    || Resolve(array[2]) is not PdfName alternate
                    || alternate.ValueAsLatin1() != "DeviceCMYK") return false;
                var processNames = new HashSet<string>(StringComparer.Ordinal);
                int spotCount = 0;
                foreach (PdfObject colorant in colorants)
                {
                    if (Resolve(colorant) is not PdfName component) return false;
                    string componentName = component.ValueAsLatin1();
                    if (componentName is "None" or "All") return false;
                    if (IsNamedSpotColorant(componentName)) spotCount++;
                    else if (!processNames.Add(componentName)) return false;
                }
                if (spotCount != 1) return false;
                if (processNames.Count == 0 && colorants.Count != 1) return false;
                named = true;
                return true;
            default:
                return false;
        }
    }

    private static bool IsNamedSpotColorant(string name) =>
        name is not ("Cyan" or "Magenta" or "Yellow" or "Black" or "None" or "All");

    private static readonly double[] element = [0d, 1d];

    // This distinct empty list marks pages that exceeded the buffered content limit.
    private static readonly IReadOnlyList<PdfContentInstruction> StreamingInstructions =
        Array.AsReadOnly(Array.Empty<PdfContentInstruction>());

    private readonly BoundedCache<int, bool> _backdropBlendCache = new(64);

    // True when the page's content, the forms it draws or its painted annotation appearances
    // use a blend mode other than Normal or Compatible, or a knockout group, so the result
    // depends on whether the page group starts transparent or on the white paper. A page that
    // has to stream its content is treated as blending, because its instructions are not
    // retained for inspection.
    private bool PageBlendsAgainstBackdrop(int pageIndex, PdfRenderOptions options,
        CancellationToken cancellationToken)
    {
        bool annotations = options.IncludeAnnotations || options.IncludeFormFields;
        return _backdropBlendCache.GetOrAdd(pageIndex * 2 + (annotations ? 1 : 0), _ =>
        {
            IEnumerable<PdfContentInstruction> pageInstructions = ReadInstructions(pageIndex, [], cancellationToken);
            if (pageInstructions is not IReadOnlyList<PdfContentInstruction>) return true;
            var visited = new HashSet<PdfStream>();
            if (Blends(pageInstructions, _pageResources[pageIndex], 0)) return true;
            if (!annotations
                || !_tree.Pages[pageIndex].Dictionary.TryGetValue(Name("Annots"), out PdfObject? annotationsValue)
                || Resolve(annotationsValue) is not PdfArray annotationArray)
                return false;
            foreach (PdfObject annotationValue in annotationArray)
            {
                if (Resolve(annotationValue) is not PdfDictionary annotation
                    || !annotation.TryGetValue(Name("AP"), out PdfObject? appearancesValue)
                    || Resolve(appearancesValue) is not PdfDictionary appearances
                    || !appearances.TryGetValue(Name("N"), out PdfObject? normalValue))
                    continue;
                PdfObject normal = Resolve(normalValue);
                IEnumerable<PdfObject> streams = normal is PdfDictionary states ? states.Values : [normal];
                foreach (PdfObject streamValue in streams)
                    if (Resolve(streamValue) is PdfStream appearance
                        && FormBlends(appearance, _pageResources[pageIndex], 0))
                        return true;
            }
            return false;

            bool FormBlends(PdfStream form, PdfDictionary inheritedResources, int depth)
            {
                if (depth > PdfPageContentReader.MaximumRecoveredFormDepth || !visited.Add(form)) return false;
                if (form.Dictionary.TryGetValue(Name("Group"), out PdfObject? groupValue)
                    && Resolve(groupValue) is PdfDictionary group
                    && group.TryGetValue(Name("K"), out PdfObject? knockoutValue)
                    && Resolve(knockoutValue) is PdfBoolean { Value: true })
                    return true;
                PdfDictionary resources = form.Dictionary.TryGetValue(Name("Resources"), out PdfObject? resourcesValue)
                    && Resolve(resourcesValue) is PdfDictionary own ? own : inheritedResources;
                IReadOnlyList<PdfContentInstruction> instructions;
                try
                {
                    instructions = ReadStreamInstructions(form, cancellationToken);
                }
                catch (Exception error) when (error is FormatException or PdfFilterException)
                {
                    return false;
                }
                return Blends(instructions, resources, depth + 1);
            }

            bool Blends(IEnumerable<PdfContentInstruction> instructions, PdfDictionary resources, int depth)
            {
                foreach (PdfContentInstruction instruction in instructions)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    IReadOnlyList<PdfObject> values = instruction.Operands;
                    if (instruction.Operator == "gs" && values.Count == 1 && values[0] is PdfName stateName)
                    {
                        if (TryGetGraphicsState(resources, stateName, out double? _, out double? _,
                                out RendererBlendMode? blendMode, out bool unsupportedBlend,
                                out PdfObject? _, out PdfObject? graphicsFont, out PdfDictionary? _)
                            && (unsupportedBlend
                                || blendMode is not (null or RendererBlendMode.Normal or RendererBlendMode.Compatible)
                                || (graphicsFont is not null && Resolve(graphicsFont) is PdfArray { Count: 2 } fontArray
                                    && Resolve(fontArray[0]) is PdfDictionary font
                                    && IsName(font, "Subtype", "Type3"))))
                            return true;
                    }
                    // Patterns and Type3 glyphs execute drawing programs with their own
                    // graphics states. Keep their page group isolated conservatively.
                    else if (instruction.Operator is "scn" or "SCN"
                        && values.Count > 0 && values[^1] is PdfName)
                        return true;
                    else if (instruction.Operator == "Tf" && values.Count == 2
                        && values[0] is PdfName fontName
                        && ResolveFont(resources, fontName) is PdfDictionary selectedFont
                        && IsName(selectedFont, "Subtype", "Type3"))
                        return true;
                    else if (instruction.Operator == "Do" && values.Count == 1 && values[0] is PdfName xObjectName
                        && TryGetXObject(resources, xObjectName, out PdfStream? xObject) && xObject is not null
                        && IsName(xObject.Dictionary, "Subtype", "Form")
                        && FormBlends(xObject, resources, depth))
                        return true;
                }
                return false;
            }
        });
    }

    private IEnumerable<PdfContentInstruction> ReadInstructions(
        int pageIndex, HashSet<string> diagnostics, CancellationToken cancellationToken)
    {
        var parsed = _instructionCache.GetOrAdd(pageIndex, index =>
        {
            var recovered = new HashSet<string>();
            try
            {
                var instructions = _content.ReadInstructions(index, recovered, cancellationToken);
                return (instructions, recovered);
            }
            catch (PdfPageContentReader.ContentLimitExceededException)
            {
                // An immutable page that needs streaming will still need it on later renders.
                return (StreamingInstructions, new HashSet<string>());
            }
        });
        if (ReferenceEquals(parsed.Instructions, StreamingInstructions))
            return _content.EnumerateInstructions(pageIndex, diagnostics, cancellationToken);
        diagnostics.UnionWith(parsed.Diagnostics);
        return parsed.Instructions;
    }

    private PdfExtractionFont ReadFont(PdfDictionary font) =>
        _fontCache.GetOrAdd(font, value =>
            PdfFontResourceReader.Read(_document, value, _fontResolver));

    private IReadOnlyList<PdfContentInstruction> ReadStreamInstructions(
        PdfStream stream, CancellationToken cancellationToken) =>
        _streamInstructionCache.GetOrAdd(stream, value =>
        {
            byte[] bytes = _document.DecodeStream(value,
                PdfContentStreamReader.MaximumSourceBytes);
            return new ParsedStream(PdfContentStreamReader.Read(bytes,
                cancellationToken: cancellationToken,
                compatibilityRecovery: _document.UsesCompatibilityRecovery), bytes.Length);
        }).Instructions;

    private bool OptionalContentVisible(IReadOnlyList<PdfObject> operands, PdfDictionary currentResources,
        IReadOnlySet<int> hiddenOptionalContentGroups)
    {
        if (operands.Count != 2 || operands[0] is not PdfName tag
            || tag.ValueAsLatin1() != "OC") return true;
        PdfObject property = operands[1];
        if (property is PdfName propertyName)
        {
            if (!currentResources.TryGetValue(Name("Properties"), out PdfObject? propertiesValue)
                || Resolve(propertiesValue) is not PdfDictionary properties
                || !properties.TryGetValue(propertyName, out property)) return true;
        }
        return EvaluateOptionalContent(property, hiddenOptionalContentGroups, 0);
    }

    private bool EvaluateOptionalContent(PdfObject value,
        IReadOnlySet<int> hiddenOptionalContentGroups, int expressionDepth,
        HashSet<(int ObjectNumber, int Generation)>? activeReferences = null)
    {
        if (expressionDepth > 32)
            throw new FormatException(
                "An optional-content visibility expression is too deeply nested.");
        PdfIndirectReference? reference = value as PdfIndirectReference;
        activeReferences ??= [];
        if (reference is not null
            && !activeReferences.Add((reference.ObjectNumber, reference.Generation)))
        {
            if (_document.UsesCompatibilityRecovery) return true;
            throw new FormatException(
                "An optional-content visibility expression contains a reference cycle.");
        }
        try
        {
            PdfObject resolved = Resolve(value);
            if (resolved is not PdfDictionary dictionary) return true;
            string type = NameValue(dictionary, "Type");
            if (type == "OCG")
                return reference is null
                    || !hiddenOptionalContentGroups.Contains(reference.ObjectNumber);
            if (type != "OCMD") return true;
            if (dictionary.TryGetValue(Name("VE"), out PdfObject? expression))
                return EvaluateVisibilityExpression(expression,
                    hiddenOptionalContentGroups, expressionDepth + 1, activeReferences);
            if (!dictionary.TryGetValue(Name("OCGs"), out PdfObject? groupsValue))
                throw new FormatException(
                    "An optional-content membership dictionary has no /OCGs or /VE value.");
            PdfObject groups = Resolve(groupsValue);
            bool[] states = groups is PdfArray array
                ? [.. array.Select(group => EvaluateOptionalContent(group,
                    hiddenOptionalContentGroups, expressionDepth + 1, activeReferences))]
                : [EvaluateOptionalContent(groupsValue,
                    hiddenOptionalContentGroups, expressionDepth + 1, activeReferences)];
            if (states.Length == 0)
                throw new FormatException(
                    "An optional-content membership dictionary has an empty /OCGs array.");
            string policy = dictionary.TryGetValue(Name("P"), out PdfObject? policyValue)
                && Resolve(policyValue) is PdfName policyName
                ? policyName.ValueAsLatin1() : "AnyOn";
            return policy switch
            {
                "AllOn" => states.All(visible => visible),
                "AnyOn" => states.Any(visible => visible),
                "AnyOff" => states.Any(visible => !visible),
                "AllOff" => states.All(visible => !visible),
                _ => throw new FormatException(
                    $"Optional-content membership policy /{policy} is not defined.")
            };
        }
        finally
        {
            if (reference is not null)
                activeReferences.Remove((reference.ObjectNumber, reference.Generation));
        }
    }

    private bool EvaluateVisibilityExpression(PdfObject value,
        IReadOnlySet<int> hiddenOptionalContentGroups, int expressionDepth,
        HashSet<(int ObjectNumber, int Generation)> activeReferences)
    {
        if (expressionDepth > 32)
            throw new FormatException(
                "An optional-content visibility expression is too deeply nested.");
        PdfArray expression = Resolve(value) as PdfArray
            ?? throw new FormatException(
                "An optional-content visibility expression is not an array.");
        if (expression.Count < 2 || Resolve(expression[0]) is not PdfName operation)
            throw new FormatException(
                "An optional-content visibility expression has no operator and operands.");
        bool[] states = [.. expression.Skip(1).Select(item =>
            Resolve(item) is PdfArray
                ? EvaluateVisibilityExpression(item,
                    hiddenOptionalContentGroups, expressionDepth + 1, activeReferences)
                : EvaluateOptionalContent(item,
                    hiddenOptionalContentGroups, expressionDepth + 1, activeReferences))];
        return operation.ValueAsLatin1() switch
        {
            "And" => states.All(visible => visible),
            "Or" => states.Any(visible => visible),
            "Not" when states.Length == 1 => !states[0],
            _ => throw new FormatException(
                "An optional-content visibility expression has an invalid operation.")
        };
    }

    private PdfDictionary PageResources(int pageIndex)
    {
        PdfPageTreeEntry page = _tree.Pages[pageIndex];
        if (!page.InheritedValues.TryGetValue(Name("Resources"), out PdfObject? value))
            return new PdfDictionary([]);
        if (Resolve(value) is PdfDictionary resources) return resources;
        if (!_document.UsesCompatibilityRecovery)
            throw new FormatException("Page resources are not a dictionary.");
        _recoveredPageResources.Add(pageIndex);
        return new PdfDictionary([]);
    }

    private PdfDictionary? ResolveFont(PdfDictionary resources, PdfName resourceName) =>
        resources.TryGetValue(Name("Font"), out PdfObject? fontsValue)
        && Resolve(fontsValue) is PdfDictionary fonts
        && fonts.TryGetValue(resourceName, out PdfObject? fontValue)
        ? Resolve(fontValue) as PdfDictionary : null;

    private PdfDictionary? RecoverFont(PdfName resourceName)
    {
        if (!_document.UsesCompatibilityRecovery)
            return null;
        PdfName baseFont = resourceName.ValueAsLatin1() is ("Helvetica" or "Helvetica-Bold"
                or "Helvetica-Oblique" or "Helvetica-BoldOblique"
                or "Times-Roman" or "Times-Bold" or "Times-Italic" or "Times-BoldItalic"
                or "Courier" or "Courier-Bold" or "Courier-Oblique" or "Courier-BoldOblique"
                or "Symbol" or "ZapfDingbats") ? resourceName : Name("Helvetica");
        return _recoveredFontCache.GetOrAdd(resourceName, name =>
        {
            List<KeyValuePair<PdfName, PdfObject>> entries = [
                new(Name("Type"), Name("Font")),
                new(Name("Subtype"), Name("Type1")),
                new(Name("BaseFont"), baseFont)
            ];
            if (!baseFont.Equals(name))
                entries.Add(new(Name("Encoding"), Name("WinAnsiEncoding")));
            return new PdfDictionary(entries);
        });
    }

    private string[] ReadType3Encoding(PdfDictionary font)
    {
        PdfObject? value = font.TryGetValue(Name("Encoding"), out PdfObject? encodingValue)
            ? Resolve(encodingValue) : null;
        string baseEncoding = value is PdfName encodingName
            ? encodingName.ValueAsLatin1()
            : value is PdfDictionary dictionary
                && dictionary.TryGetValue(Name("BaseEncoding"), out PdfObject? baseValue)
                && Resolve(baseValue) is PdfName baseName
                ? baseName.ValueAsLatin1() : "StandardEncoding";
        string[] names = PdfFontTables.EncodingNames(baseEncoding)
            ?? [.. Enumerable.Repeat(string.Empty, 256)];
        if (value is PdfDictionary differencesDictionary
            && differencesDictionary.TryGetValue(Name("Differences"),
                out PdfObject? differencesValue)
            && Resolve(differencesValue) is PdfArray differences)
        {
            int code = -1;
            foreach (PdfObject item in differences)
            {
                PdfObject resolved = Resolve(item);
                if (resolved is PdfInteger number)
                    code = checked((int)number.Value);
                else if (resolved is PdfName name && code is >= 0 and < 256)
                    names[code++] = name.ValueAsLatin1();
                else throw new FormatException("A Type 3 font encoding is invalid.");
            }
        }
        return names;
    }

    private double Type3Width(PdfDictionary font, byte code)
    {
        int first = font.TryGetValue(Name("FirstChar"), out PdfObject? firstValue)
            && Resolve(firstValue) is PdfInteger firstInteger
            ? checked((int)firstInteger.Value) : 0;
        if (font.TryGetValue(Name("Widths"), out PdfObject? widthsValue)
            && Resolve(widthsValue) is PdfArray widths
            && code - first is int index && index >= 0 && index < widths.Count)
            return Number(Resolve(widths[index]));
        return 0;
    }

    private bool TryGetXObject(PdfDictionary resources, PdfName resourceName,
        out PdfStream? xObject)
    {
        xObject = resources.TryGetValue(Name("XObject"), out PdfObject? xObjectsValue)
            && Resolve(xObjectsValue) is PdfDictionary xObjects
            && xObjects.TryGetValue(resourceName, out PdfObject? value)
            && Resolve(value) is PdfStream stream ? stream : null;
        return xObject is not null;
    }

    private bool TryGetPattern(PdfDictionary resources, PdfName resourceName,
        out PatternPaint? pattern, out int paintType)
    {
        pattern = null;
        paintType = 0;
        if (!resources.TryGetValue(Name("Pattern"), out PdfObject? patternsValue)
            || Resolve(patternsValue) is not PdfDictionary patterns
            || !patterns.TryGetValue(resourceName, out PdfObject? value)) return false;
        PdfObject resolved = Resolve(value);
        PdfDictionary dictionary = resolved switch
        {
            PdfDictionary direct => direct,
            PdfStream stream => stream.Dictionary,
            _ => null!
        };
        if (dictionary is null
            || !dictionary.TryGetValue(Name("PatternType"), out PdfObject? typeValue)
            || Resolve(typeValue) is not PdfInteger type) return false;
        Matrix matrix = dictionary.TryGetValue(Name("Matrix"), out PdfObject? matrixValue)
            ? Matrix.From(ResolveArray(matrixValue, 6, "Pattern matrix"))
            : Matrix.Identity;
        if (type.Value == 2 && dictionary.TryGetValue(Name("Shading"),
                out PdfObject? shadingValue))
        {
            PdfObject shading = Resolve(shadingValue);
            if (shading is PdfDictionary or PdfStream)
            {
                PdfDictionary? parameters = dictionary.TryGetValue(Name("ExtGState"), out PdfObject? parameterValue)
                    ? Resolve(parameterValue) as PdfDictionary : null;
                PdfDictionary shadingDictionary = shading is PdfStream shadingStream ? shadingStream.Dictionary : (PdfDictionary)shading;
                shadingDictionary.TryGetValue(Name("Background"), out PdfObject? background);
                pattern = new PatternPaint(null, shading, matrix, null, parameters, background);
                return true;
            }
            return false;
        }
        if (type.Value != 1 || resolved is not PdfStream tiling
            || !dictionary.TryGetValue(Name("PaintType"), out PdfObject? paintValue)
            || Resolve(paintValue) is not PdfInteger { Value: 1 or 2 } paint) return false;
        paintType = checked((int)paint.Value);
        pattern = new PatternPaint(tiling, null, matrix, null);
        return true;
    }

    private long AssertInteger(PdfDictionary dictionary, string key) =>
        dictionary.TryGetValue(Name(key), out PdfObject? value)
            && Resolve(value) is PdfInteger integer
            ? integer.Value : throw new FormatException($"A /{key} integer is missing.");

    private bool TryRenderImage(PdfStream stream, PdfDictionary resources, Matrix transform,
        IReadOnlyList<ClipRegion> clips, Color stencilColor, double stencilAlpha,
        RendererBlendMode blendMode, GraphicsSoftMask? graphicsSoftMask,
        KnockoutState? knockout,
        RasterSurface target, int targetWidth, int targetHeight, double scaleX, double scaleY,
        out string? diagnostic, bool overprint = false, HashSet<string>? diagnostics = null, int renderingIntent = 1,
        bool alphaIsShape = false, bool ownedInlineImage = false,
        bool blackPointCompensation = false, byte[]? transfer = null,
        CancellationToken cancellationToken = default)
    {
        diagnostic = null;
        cancellationToken.ThrowIfCancellationRequested();
        // Cull before reading codec headers, allocating decoded samples, or opening soft masks.
        // Keep the zero-opacity exception used by PaintImage for ink and knockout surfaces.
        if ((stencilAlpha <= 0 && knockout is null && target.GroupShape is null
                && target.Ink is null && target.RgbProfile is null)
            || !ImageMayReachTarget(transform, clips, targetWidth, targetHeight, scaleX, scaleY))
            return true;
        if (_document.UsesCompatibilityRecovery
            && (!stream.Dictionary.TryGetValue(Name("Width"), out PdfObject? widthValue)
                || Resolve(widthValue) is not PdfInteger { Value: > 0 and <= int.MaxValue }
                || !stream.Dictionary.TryGetValue(Name("Height"), out PdfObject? heightValue)
                || Resolve(heightValue) is not PdfInteger { Value: > 0 and <= int.MaxValue }))
        {
            diagnostic = "An image with invalid pixel dimensions was skipped.";
            return false;
        }
        bool imageMask = stream.Dictionary.TryGetValue(Name("ImageMask"), out PdfObject? maskValue)
            && Resolve(maskValue) is PdfBoolean { Value: true };
        using var imageInputProfile = target.PrepareInput(imageMask ? renderingIntent
            : ReadRenderingIntent(stream.Dictionary, renderingIntent));
        int width = PositiveInteger(stream.Dictionary, "Width");
        int height = PositiveInteger(stream.Dictionary, "Height");
        bool jpeg2000 = IsSoleJpeg2000Filter(stream.Dictionary);
        bool jpeg = EndsWithDctFilter(stream.Dictionary);
        bool recoveredPng = _document.UsesCompatibilityRecovery
            && jpeg
            && PdfPngDecoder.HasSignature(stream.EncodedData.Span);
        jpeg &= !recoveredPng;
        int embeddedMaskMode = jpeg2000
            ? EmbeddedJpeg2000MaskMode(stream.Dictionary) : 0;
        Jpeg2000Shape? jpeg2000Shape = jpeg2000
            ? PdfJpeg2000Decoder.ReadShape(stream.EncodedData.Span) : null;
        int opacityChannel = jpeg2000Shape is Jpeg2000Shape channelShape
            ? PdfJpeg2000Decoder.ReadOpacityChannel(stream.EncodedData.Span, channelShape.Components) : -1;
        if (opacityChannel < 0 && embeddedMaskMode != 0)
            opacityChannel = jpeg2000Shape!.Value.Components - 1;
        int bits = imageMask ? 1
            : jpeg2000Shape?.Bits
                ?? PositiveInteger(stream.Dictionary, "BitsPerComponent");
        ImageColorSpace colorSpace;
        try
        {
            colorSpace = imageMask ? new ImageColorSpace(1, null)
                : stream.Dictionary.ContainsKey(Name("ColorSpace"))
                    ? ReadImageColorSpace(stream.Dictionary, resources, diagnostics, ReadRenderingIntent(stream.Dictionary, renderingIntent))
                    : InferJpeg2000ColorSpace(jpeg2000Shape, opacityChannel);
        }
        catch (PdfFilterException error)
        {
            diagnostic = CompressionDiagnostic(error);
            return false;
        }
        catch (NotSupportedException error)
        {
            diagnostic = error is FunctionWorkException ? error.Message
                : "The image color space or sample depth is not implemented.";
            return false;
        }
        if (!imageMask && blackPointCompensation) colorSpace = colorSpace.ForDestination(target, true, diagnostics);
        if (!imageMask && transfer is not null) colorSpace = WithTransfer(colorSpace, transfer);
        int components = colorSpace.Components;
        if (bits is not (1 or 2 or 4 or 8 or 16))
        {
            diagnostic = "The image color space or sample depth is not implemented.";
            return false;
        }
        byte[] samples;
        SoftMask? softMask = null;
        int sampleWidth = width, sampleHeight = height;
        double[]? preblendMatte = null;
        double[] decode;
        int[]? colorKeyMask = null;
        PdfStream? explicitMask = null;
        try
        {
            int encodedComponents = checked(components + (opacityChannel < 0 ? 0 : 1));
            if (jpeg2000Shape is Jpeg2000Shape shape
                && (shape.Width != width || shape.Height != height
                    || shape.Components != encodedComponents || shape.Bits != bits))
                throw new FormatException("JPEG 2000 image metadata does not match its codestream.");
            int resolutionLevel = jpeg2000Shape is Jpeg2000Shape jpxShape
                ? SelectJpeg2000ResolutionLevel(jpxShape, transform, scaleX, scaleY) : -1;
            int jpegReduction = jpeg
                ? SelectJpegReduction(width, height, transform, scaleX, scaleY) : 1;
            if (target.PreciseRgb is not null && jpegReduction != 1)
            {
                diagnostic = "Codec-reduced JPEG images are not implemented at high precision.";
                return false;
            }
            int cacheLevel = recoveredPng ? -2
                : jpeg ? -10 - jpegReduction
                : resolutionLevel;
            // Inline instructions create a fresh stream for each paint, so the cache cannot reuse it.
            DecodedImage decodedImage = ownedInlineImage ? DecodeImage()
                : _imageCache.GetOrAdd(new ImageCacheKey(stream, cacheLevel), _ => DecodeImage());
            samples = decodedImage.Samples;
            sampleWidth = decodedImage.Width;
            sampleHeight = decodedImage.Height;
            softMask = decodedImage.Alpha is null
                ? null : new SoftMask(decodedImage.Alpha, sampleWidth, sampleHeight);

            DecodedImage DecodeImage()
            {
                if (recoveredPng)
                {
                    PngDecodedImage decoded = PdfPngDecoder.Decode(
                        stream.EncodedData, PdfStreamDecoder.DefaultMaximumDecodedBytes);
                    if (decoded.Width != width || decoded.Height != height
                        || decoded.Components != components || decoded.Bits != bits)
                        throw new FormatException("PNG image metadata does not match its PDF dictionary.");
                    return new DecodedImage(decoded.Samples, decoded.Width,
                        decoded.Height, decoded.Alpha);
                }
                if (jpeg2000Shape is not null)
                {
                    Jpeg2000DecodedImage decoded = PdfJpeg2000Decoder.DecodeImage(
                        stream.EncodedData, PdfStreamDecoder.DefaultMaximumDecodedBytes,
                        resolutionLevel, _rowParallelism);
                    byte[] colors = decoded.Samples;
                    SoftMask? alpha = opacityChannel >= 0
                        ? SeparateEmbeddedJpeg2000Alpha(ref colors, decoded.Width,
                            decoded.Height, components, bits, opacityChannel, embeddedMaskMode != 0)
                        : null;
                    return new DecodedImage(colors, decoded.Width, decoded.Height, alpha?.Samples);
                }
                if (jpeg)
                {
                    JpegDecodedImage decoded = _document.DecodeJpegImage(
                        stream, PdfStreamDecoder.DefaultMaximumDecodedBytes, jpegReduction,
                        _jpegDecoder);
                    int expectedWidth = checked((width + jpegReduction - 1) / jpegReduction);
                    int expectedHeight = checked((height + jpegReduction - 1) / jpegReduction);
                    bool sizeMismatch = decoded.SourceWidth != width || decoded.SourceHeight != height
                        || decoded.Width != expectedWidth || decoded.Height != expectedHeight;
                    if (sizeMismatch && _document.UsesCompatibilityRecovery
                        && decoded.Components == encodedComponents && bits == 8)
                    {
                        // Common viewers trust the JPEG frame header over the image dictionary.
                        return new DecodedImage(decoded.Samples, decoded.Width, decoded.Height);
                    }
                    if (sizeMismatch || decoded.Components != encodedComponents || bits != 8)
                        throw new FormatException(
                            "JPEG image metadata does not match its PDF dictionary.");
                    return new DecodedImage(decoded.Samples, decoded.Width, decoded.Height);
                }
                int expected = RawImageLayout(width, height, encodedComponents, bits, out int rowBytes);
                int limit = _document.UsesCompatibilityRecovery
                    ? Math.Max(expected, PdfStreamDecoder.DefaultMaximumDecodedBytes)
                    : expected;
                // Inline instructions own their bytes, so unfiltered painting can reuse them.
                byte[] decodedSamples = ownedInlineImage
                    && !stream.Dictionary.ContainsKey(Name("Filter"))
                    && System.Runtime.InteropServices.MemoryMarshal.TryGetArray(
                        stream.EncodedData, out ArraySegment<byte> raw)
                    && raw.Offset == 0 && raw.Array is { } owned
                    && raw.Count == owned.Length && raw.Count <= limit
                        ? owned : _document.DecodeImageSamples(stream, limit, expected);
                int decodedHeight = height;
                if (_document.UsesCompatibilityRecovery && decodedSamples.Length > expected)
                    decodedSamples = decodedSamples[..expected];
                else if (_document.UsesCompatibilityRecovery && decodedSamples.Length > 0
                    && decodedSamples.Length < expected && decodedSamples.Length % rowBytes == 0)
                    decodedHeight = decodedSamples.Length / rowBytes;
                else if (_document.UsesCompatibilityRecovery && decodedSamples.Length > 0
                    && decodedSamples.Length < expected)
                {
                    // Truncated sample data: keep the whole rows that arrived and zero the rest,
                    // the way common viewers show a partially decoded image.
                    var padded = new byte[expected];
                    decodedSamples.CopyTo(padded, 0);
                    decodedSamples = padded;
                }
                else if (decodedSamples.Length != expected)
                    throw new FormatException("Image sample data has an invalid length.");
                return new DecodedImage(decodedSamples, width, decodedHeight);
            }
            bool ignoredSoftMask = false;
            try
            {
                softMask ??= ReadSoftMask(stream.Dictionary, resources, diagnostics,
                    transform, scaleX, scaleY, cancellationToken, precise: target.PreciseRgb is not null);
            }
            catch (NotSupportedException) when (_document.UsesCompatibilityRecovery)
            {
                ignoredSoftMask = true;
                diagnostics?.Add("An unsupported image soft mask was ignored; the base image was retained.");
            }
            if (softMask is null && !ignoredSoftMask
                && stream.Dictionary.TryGetValue(Name("Mask"), out PdfObject? colorKeyValue))
            {
                PdfObject resolvedMask = Resolve(colorKeyValue);
                if (resolvedMask is PdfStream maskStream && !imageMask)
                    explicitMask = maskStream;
                else if (resolvedMask is PdfArray colorKey
                    && colorKey.Count == components * 2 && !imageMask)
                    colorKeyMask = [.. colorKey.Select(item => Resolve(item) is PdfInteger integer
                            && integer.Value >= 0 && integer.Value <= (1 << bits) - 1
                            ? (int)integer.Value
                            : throw new FormatException("An image color-key mask range is invalid."))];
                else
                {
                    diagnostic = "Masked-image rendering is not implemented.";
                    return false;
                }
            }
            if (softMask is null && explicitMask is not null)
                softMask = ReadExplicitImageMask(explicitMask);
            decode = ReadImageDecode(stream.Dictionary, colorSpace, imageMask);
            // Every Indexed paint path reads raw samples as palette indices, so apply a
            // non-default Decode once here. Color-key masks compare raw samples and keep them.
            if (!imageMask && colorKeyMask is null && colorSpace.Palette is { } palette
                && components == 1 && bits <= 8 && stream.Dictionary.ContainsKey(Name("Decode"))
                && RemapIndexedSamples(samples, sampleWidth, sampleHeight, bits, decode,
                    palette.Length) is { } remapped)
            {
                samples = remapped;
                decode = colorSpace.DefaultDecode ?? [.. element];
            }
            if (embeddedMaskMode == 2)
                preblendMatte = ReadPreblendMatte(stream.Dictionary, colorSpace);
            else if (softMask is not null && stream.Dictionary.TryGetValue(Name("SMask"), out PdfObject? matteMaskValue)
                && Resolve(matteMaskValue) is PdfStream matteMask && matteMask.Dictionary.ContainsKey(Name("Matte")))
                preblendMatte = ReadPreblendMatte(matteMask.Dictionary, colorSpace);
        }
        catch (PdfFilterException error)
        {
            diagnostic = CompressionDiagnostic(error);
            return false;
        }
        catch (ImageLayoutSizeException)
        {
            diagnostic = "An image larger than the supported size was skipped.";
            return false;
        }
        catch (NotSupportedException)
        {
            diagnostic = explicitMask is null
                ? "The image soft mask is not implemented."
                : "Masked-image rendering is not implemented.";
            return false;
        }
        SoftMask? paintSoftMask = target.PreciseRgb is null && preblendMatte is null
            && softMask is { Bits: 8, DecodeStart: 0, DecodeEnd: 1 } opaqueMask
            && opaqueMask.Samples.AsSpan().IndexOfAnyExcept((byte)255) < 0
                ? null : softMask;
        try
        {
            PaintImage(target, targetWidth, targetHeight, scaleX, scaleY,
                transform, samples, sampleWidth, sampleHeight,
                components, bits, clips,
                imageMask, imageMask && StencilPaintsOne(stream.Dictionary), paintSoftMask, decode,
                colorKeyMask, colorSpace, stencilColor, stencilAlpha, blendMode,
                preblendMatte,
                softMask is not null || colorKeyMask is not null ? null : graphicsSoftMask, knockout, overprint, alphaIsShape,
                explicitMask is not null, jpeg2000Shape is not null,
                ReadImageInterpolation(stream.Dictionary), cancellationToken);
        }
        catch (Exception error) when (LeavesColorOut(error))
        {
            diagnostic = LeftOutNote(error);
            return false;
        }
        return true;
    }

    private sealed class ImageLayoutSizeException : Exception;

    private static int RawImageLayout(int width, int height, int components, int bits,
        out int rowBytes)
    {
        if (width <= 0 || height <= 0 || components <= 0 || bits <= 0)
            throw new ImageLayoutSizeException();
        // Keep the bit-row arithmetic representable for the sample readers as well as decoding.
        long rowSamples = (long)width * components;
        if (rowSamples > (int.MaxValue - 7) / bits)
            throw new ImageLayoutSizeException();
        rowBytes = (int)(rowSamples * bits + 7) / 8;
        if (height > int.MaxValue / rowBytes)
            throw new ImageLayoutSizeException();
        return rowBytes * height;
    }

    private static string CompressionDiagnostic(PdfFilterException error) =>
        $"The image compression filter is not implemented. {error.Message}";

    private static int SelectJpeg2000ResolutionLevel(
        Jpeg2000Shape shape, Matrix transform, double scaleX, double scaleY)
    {
        (int desiredWidth, int desiredHeight) = DesiredImageDimensions(
            transform, scaleX, scaleY);
        for (int level = 0; level < shape.ResolutionLevels; level++)
        {
            int reduction = shape.ResolutionLevels - 1 - level;
            int width = PdfJpeg2000Decoder.ReducedDimension(
                shape.XSize, shape.XOrigin, reduction);
            int height = PdfJpeg2000Decoder.ReducedDimension(
                shape.YSize, shape.YOrigin, reduction);
            if (width >= desiredWidth && height >= desiredHeight) return level;
        }
        return shape.ResolutionLevels - 1;
    }

    private static int SelectJpegReduction(
        int width, int height, Matrix transform, double scaleX, double scaleY)
    {
        (int desiredWidth, int desiredHeight) = DesiredImageDimensions(
            transform, scaleX, scaleY);
        ReadOnlySpan<int> reductions = [8, 4, 2];
        foreach (int reduction in reductions)
            if (checked((width + reduction - 1) / reduction) >= desiredWidth
                && checked((height + reduction - 1) / reduction) >= desiredHeight)
                return reduction;
        return 1;
    }

    private static (int Width, int Height) DesiredImageDimensions(
        Matrix transform, double scaleX, double scaleY)
    {
        Point[] corners =
        [
            transform.Apply(0, 0), transform.Apply(1, 0),
            transform.Apply(0, 1), transform.Apply(1, 1)
        ];
        return (
            Math.Max(1, (int)Math.Ceiling(
                (corners.Max(point => point.X) - corners.Min(point => point.X)) * scaleX)),
            Math.Max(1, (int)Math.Ceiling(
                (corners.Max(point => point.Y) - corners.Min(point => point.Y)) * scaleY)));
    }

    private int EmbeddedJpeg2000MaskMode(PdfDictionary dictionary)
    {
        if (!dictionary.TryGetValue(Name("SMaskInData"), out PdfObject? value)) return 0;
        if (Resolve(value) is not PdfInteger { Value: 0 or 1 or 2 } mode)
            throw new FormatException("An image /SMaskInData value is invalid.");
        return checked((int)mode.Value);
    }

    private bool IsSoleJpeg2000Filter(PdfDictionary dictionary)
    {
        if (!dictionary.TryGetValue(Name("Filter"), out PdfObject? value)) return false;
        PdfObject resolved = Resolve(value);
        if (resolved is PdfArray filters && filters.Count == 1) resolved = Resolve(filters[0]);
        return resolved is PdfName name && name.ValueAsLatin1() is "JPXDecode" or "JPX";
    }

    private bool EndsWithDctFilter(PdfDictionary dictionary)
    {
        if (!dictionary.TryGetValue(Name("Filter"), out PdfObject? value)) return false;
        PdfObject resolved = Resolve(value);
        if (resolved is PdfArray filters)
        {
            if (filters.Count == 0) return false;
            resolved = Resolve(filters[^1]);
        }
        return resolved is PdfName name && name.ValueAsLatin1() is "DCTDecode" or "DCT";
    }

    private static ImageColorSpace InferJpeg2000ColorSpace(
        Jpeg2000Shape? shape, int opacityChannel)
    {
        int components = shape?.Components - (opacityChannel < 0 ? 0 : 1) ?? 0;
        return components switch
        {
            1 => new ImageColorSpace(1, null),
            3 => new ImageColorSpace(3, null),
            4 => new ImageColorSpace(4, null),
            _ => throw new NotSupportedException()
        };
    }

    private static SoftMask? SeparateEmbeddedJpeg2000Alpha(
        ref byte[] samples, int width, int height, int components, int bits,
        int opacityChannel, bool useOpacity)
    {
        int encodedComponents = checked(components + 1);
        int sourceRowBytes = checked((width * encodedComponents * bits + 7) / 8);
        int colorRowBytes = checked((width * components * bits + 7) / 8);
        var colors = new byte[checked(colorRowBytes * height)];
        byte[]? alpha = useOpacity ? new byte[checked(width * height)] : null;
        uint maximum = (1u << bits) - 1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int sourcePixel = checked(y * sourceRowBytes * 8
                    + x * encodedComponents * bits);
                int colorPixel = checked(y * colorRowBytes * 8 + x * components * bits);
                for (int component = 0; component < components; component++)
                    WritePackedSample(colors, colorPixel + component * bits,
                        bits, ReadPackedSample(samples, sourcePixel
                            + (component < opacityChannel ? component : component + 1) * bits, bits));
                if (alpha is not null)
                {
                    uint opacity = ReadPackedSample(
                        samples, sourcePixel + opacityChannel * bits, bits);
                    alpha[y * width + x] = (byte)Math.Round(opacity / (double)maximum * 255);
                }
            }
        samples = colors;
        return alpha is null ? null : new SoftMask(alpha, width, height);
    }

    private double[] ReadPreblendMatte(PdfDictionary dictionary, ImageColorSpace colorSpace)
    {
        int components = (colorSpace.PaletteBase ?? colorSpace).Components;
        if (!dictionary.TryGetValue(Name("Matte"), out PdfObject? value)) return new double[components];
        PdfArray matte = ResolveArray(value, components, "Image matte array");
        return [.. matte.Select(item => Number(Resolve(item)))];
    }

    private ImageColorSpace ReadImageColorSpace(
        PdfDictionary dictionary, PdfDictionary resources, HashSet<string>? diagnostics, int intent)
    {
        if (!dictionary.TryGetValue(Name("ColorSpace"), out PdfObject? value))
            throw new NotSupportedException();
        return ReadColorSpace(value, resources, 0, diagnostics: diagnostics, intent: intent);
    }

    private bool TryReadPatternColorSpace(PdfObject value, PdfDictionary resources,
        out ImageColorSpace? baseSpace, int depth = 0, HashSet<string>? diagnostics = null, int intent = 1)
    {
        if (depth > 16) throw new FormatException("A pattern color-space reference is cyclic.");
        PdfObject resolved = Resolve(value);
        if (resolved is PdfName name)
        {
            if (name.ValueAsLatin1() == "Pattern")
            {
                baseSpace = null;
                return true;
            }
            if (resources.TryGetValue(Name("ColorSpace"), out PdfObject? spacesValue)
                && Resolve(spacesValue) is PdfDictionary spaces
                && spaces.TryGetValue(name, out PdfObject? namedValue))
                return TryReadPatternColorSpace(namedValue, resources, out baseSpace, depth + 1, diagnostics, intent);
        }
        else if (resolved is PdfArray { Count: 1 or 2 } array
            && Resolve(array[0]) is PdfName kind
            && kind.ValueAsLatin1() == "Pattern")
        {
            baseSpace = array.Count == 2 ? ReadColorSpace(array[1], resources, depth + 1, diagnostics: diagnostics, intent: intent) : null;
            return true;
        }
        baseSpace = null;
        return false;
    }

    private ImageColorSpace ReadColorSpace(
        PdfObject value, PdfDictionary resources, int depth, bool useDefaults = true,
        HashSet<string>? diagnostics = null, int intent = 1)
    {
        ImageColorSpace space = ReadColorSpaceCore(value, resources, depth, useDefaults, diagnostics, intent);
        return space.HasIccSource || space.Profile is PdfIccProfileTransform || space.PaletteBase?.HasIccSource == true
            ? space with { HasIccSource = true, Definition = value, SourceResources = resources, Intent = intent }
            : space.Intent == intent ? space : space with { Intent = intent };
    }

    private ImageColorSpace ReadColorSpaceCore(PdfObject value, PdfDictionary resources, int depth,
        bool useDefaults, HashSet<string>? diagnostics, int intent)
    {
        if (depth > 16) throw new FormatException("An image color-space reference is cyclic.");
        PdfObject resolved = Resolve(value);
        if (resolved is PdfArray { Count: 1 } deviceArray
            && Resolve(deviceArray[0]) is PdfName deviceName
            && deviceName.ValueAsLatin1() is "DeviceGray" or "DeviceRGB" or "DeviceCMYK")
            resolved = deviceName;
        if (resolved is PdfName name)
        {
            ImageColorSpace? standard = name.ValueAsLatin1() switch
            {
                "DeviceGray" or "G" => new ImageColorSpace(1, null),
                "DeviceRGB" or "RGB" => new ImageColorSpace(3, null),
                "DeviceCMYK" or "CMYK" => new ImageColorSpace(4, null,
                    Initial: InitialColor.BlackInk, IsDeviceCmyk: true),
                _ => null
            };
            if (standard is not null)
            {
                if (!useDefaults || !resources.TryGetValue(Name("ColorSpace"), out PdfObject? defaultsValue)
                    || Resolve(defaultsValue) is not PdfDictionary defaults) return BindDeviceProfile(standard, diagnostics, intent);
                string defaultName = standard.Components switch
                {
                    1 => "DefaultGray", 3 => "DefaultRGB", _ => "DefaultCMYK"
                };
                if (!defaults.TryGetValue(Name(defaultName), out PdfObject? replacement)) return BindDeviceProfile(standard, diagnostics, intent);
                try
                {
                    // A replacement's underlying device spaces do not reapply the defaults.
                    ImageColorSpace mapped = ReadColorSpace(replacement, resources, depth + 1, false, diagnostics, intent);
                    if (mapped.Components != standard.Components || mapped.Palette is not null || mapped.IsLab)
                        return BindDeviceProfile(standard, diagnostics, intent);
                    // Device samples retain their original ranges and initial component values.
                    return mapped with { DefaultDecode = null, Initial = standard.Initial,
                        IsDefault = true, IsDeviceCmyk = false };
                }
                catch (Exception exception) when (exception is NotSupportedException or FormatException)
                {
                    return BindDeviceProfile(standard, diagnostics, intent);
                }
            }
            if (!resources.TryGetValue(Name("ColorSpace"), out PdfObject? spacesValue)
                || Resolve(spacesValue) is not PdfDictionary spaces
                || !spaces.TryGetValue(name, out PdfObject? namedValue))
                throw new NotSupportedException();
            return ReadColorSpace(namedValue, resources, depth + 1, useDefaults, diagnostics, intent);
        }
        if (resolved is not PdfArray array || array.Count < 2
            || Resolve(array[0]) is not PdfName kind)
            throw new NotSupportedException();
        if (kind.ValueAsLatin1() == "ICCBased")
        {
            if (array.Count != 2 || Resolve(array[1]) is not PdfStream profile
                || !profile.Dictionary.TryGetValue(Name("N"), out PdfObject? countValue)
                || Resolve(countValue) is not PdfInteger count || count.Value is not (1 or 3 or 4))
                throw new FormatException("An ICCBased image color space is invalid.");
            PdfColorTransform? transform = ReadIccProfile(profile, intent);
            double[]? componentRange = profile.Dictionary.TryGetValue(Name("Range"), out _)
                ? ReadCieArray(profile.Dictionary, "Range", required: true, defaultValues: [], count: (int)count.Value * 2)
                : null;
            if (componentRange is not null)
            {
                bool unitRange = true;
                for (int index = 0; index < componentRange.Length; index += 2)
                {
                    double minimum = componentRange[index], maximum = componentRange[index + 1];
                    if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum > maximum)
                        throw new FormatException("An ICCBased component range is invalid.");
                    if (minimum != 0 || maximum != 1) unitRange = false;
                }
                if (unitRange) componentRange = null;
            }
            if (transform is not null && transform.Components == count.Value)
            {
                if (componentRange is null && transform is PdfIccProfileTransform { IsLabInput: true })
                    componentRange = [0, 1, 0, 1, 0, 1];
                return new ImageColorSpace((int)count.Value, null, DefaultDecode: componentRange,
                    Profile: transform, IsIccBased: true, ComponentRange: componentRange);
            }
            ImageColorSpace alternate = profile.Dictionary.TryGetValue(
                Name("Alternate"), out PdfObject? alternateValue)
                ? ReadColorSpace(alternateValue, resources, depth + 1, useDefaults, diagnostics, intent)
                : count.Value switch
                {
                    1 => new ImageColorSpace(1, null),
                    3 => new ImageColorSpace(3, null),
                    _ => new ImageColorSpace(4, null, Profile: OutputProfile(diagnostics, intent))
                };
            if (alternate.Components != count.Value || alternate.Palette is not null)
                throw new FormatException("An ICCBased image alternate has the wrong component count.");
            diagnostics?.Add("A source ICC profile could not be used; its alternate color space was used.");
            double[]? effectiveRange = componentRange;
            if (alternate.ComponentRange is { } alternateRange)
            {
                effectiveRange = new double[count.Value * 2];
                for (int index = 0; index < effectiveRange.Length; index++)
                    effectiveRange[index] = Math.Clamp(componentRange?[index] ?? index % 2,
                        alternateRange[index / 2 * 2], alternateRange[index / 2 * 2 + 1]);
            }
            else if (effectiveRange is null && (alternate.Converter is not null || alternate.MultiConverter is not null))
                effectiveRange = [.. Enumerable.Range(0, (int)count.Value * 2).Select(index => (double)(index % 2))];
            return alternate with { DefaultDecode = componentRange, ComponentRange = effectiveRange,
                Initial = InitialColor.Zero, HasIccSource = true, IsDeviceCmyk = false };
        }
        if (kind.ValueAsLatin1() == "CalGray")
        {
            if (array.Count != 2 || Resolve(array[1]) is not PdfDictionary parameters)
                throw new FormatException("A CalGray image color space is invalid.");
            double[] whitePoint = ReadCieArray(parameters, "WhitePoint", required: true,
                defaultValues: []);
            ValidateWhitePoint(whitePoint, "CalGray");
            double[] blackPoint = ReadAndValidateBlackPoint(parameters, "CalGray");
            double gamma = parameters.TryGetValue(Name("Gamma"), out PdfObject? gammaValue)
                ? Number(Resolve(gammaValue)) : 1;
            if (!double.IsFinite(gamma) || gamma <= 0)
                throw new FormatException("A CalGray image gamma value is invalid.");
            Func<double, double, double, Color> convertXyz = CreateXyzConverter(whitePoint);
            var gammaTable = new SampleGamma(gamma);
            return new ImageColorSpace(1, null, (gray, _, _, _) =>
            {
                double adjusted = gammaTable.Apply(gray);
                return convertXyz(whitePoint[0] * adjusted,
                    whitePoint[1] * adjusted, whitePoint[2] * adjusted);
            }, Profile: ReadCalibratedProfile(array, whitePoint, [gamma]),
                IsZeroBlackCalGray: blackPoint.All(value => value == 0));
        }
        if (kind.ValueAsLatin1() == "CalRGB")
        {
            if (array.Count != 2 || Resolve(array[1]) is not PdfDictionary parameters)
                throw new FormatException("A CalRGB image color space is invalid.");
            double[] whitePoint = ReadCieArray(parameters, "WhitePoint", required: true,
                defaultValues: []);
            ValidateWhitePoint(whitePoint, "CalRGB");
            ReadAndValidateBlackPoint(parameters, "CalRGB");
            double[] gamma = ReadCieArray(parameters, "Gamma", required: false,
                defaultValues: [1, 1, 1]);
            if (gamma.Any(value => !double.IsFinite(value) || value <= 0))
                throw new FormatException("A CalRGB image gamma array is invalid.");
            double[] matrix = ReadCieArray(parameters, "Matrix", required: false,
                defaultValues: [1, 0, 0, 0, 1, 0, 0, 0, 1], count: 9);
            if (matrix.Any(value => !double.IsFinite(value)))
                throw new FormatException("A CalRGB image matrix is invalid.");
            Func<double, double, double, Color> convertXyz = CreateXyzConverter(whitePoint);
            SampleGamma[] gammaTables = [new(gamma[0]), new(gamma[1]), new(gamma[2])];
            return new ImageColorSpace(3, null, (red, green, blue, _) =>
            {
                double a = gammaTables[0].Apply(red);
                double b = gammaTables[1].Apply(green);
                double c = gammaTables[2].Apply(blue);
                return convertXyz(matrix[0] * a + matrix[3] * b + matrix[6] * c,
                    matrix[1] * a + matrix[4] * b + matrix[7] * c,
                    matrix[2] * a + matrix[5] * b + matrix[8] * c);
            }, Profile: ReadCalibratedProfile(array, whitePoint, gamma, matrix));
        }
        if (kind.ValueAsLatin1() == "Lab")
        {
            if (array.Count != 2 || Resolve(array[1]) is not PdfDictionary parameters)
                throw new FormatException("A Lab image color space is invalid.");
            double[] whitePoint = ReadCieArray(parameters, "WhitePoint", required: true,
                defaultValues: []);
            ValidateWhitePoint(whitePoint, "Lab");
            ReadAndValidateBlackPoint(parameters, "Lab");
            double[] range = ReadCieArray(parameters, "Range", required: false,
                defaultValues: [-100, 100, -100, 100], count: 4);
            if (range.Any(value => !double.IsFinite(value))
                || range[0] >= range[1] || range[2] >= range[3])
                throw new FormatException("A Lab image range is invalid.");
            Func<double, double, double, Color> convertXyz = CreateXyzConverter(whitePoint);
            double[] componentRange = [0, 100, range[0], range[1], range[2], range[3]];
            return new ImageColorSpace(3, null, (lightness, a, b, _) =>
            {
                double fy = (lightness + 16) / 116;
                double fx = fy + a / 500;
                double fz = fy - b / 200;
                return convertXyz(whitePoint[0] * LabInverse(fx),
                    whitePoint[1] * LabInverse(fy), whitePoint[2] * LabInverse(fz));
            }, componentRange, ComponentRange: componentRange, IsLab: true);
        }
        if (kind.ValueAsLatin1() == "Separation")
        {
            if (array.Count != 4 || Resolve(array[1]) is not PdfName colorant
                || ReadColorSpace(array[2], resources, depth + 1, useDefaults, diagnostics, intent) is not { Palette: null } alternate)
                throw new FormatException("A Separation image color space is invalid.");
            Func<double, Color> tintTransform = ReadColorFunction(
                array[3], alternate, "Separation tint transform");
            int channel = ProcessChannel(colorant.ValueAsLatin1());
            if (colorant.ValueAsLatin1() == "All")
                return new ImageColorSpace(1, null, (tint, _, _, _) => Color.Gray(1 - tint),
                    RegistrationColor: true, Initial: InitialColor.FullTint);
            return new ImageColorSpace(1, null,
                (tint, _, _, _) => channel == -2
                    ? tintTransform(tint) with { SpotName = colorant.ValueAsLatin1(), SpotTint = tint }
                    : tintTransform(tint),
                ProcessChannels: channel >= 0 ? [channel] : null, SuppressPainting: channel == -1,
                Initial: InitialColor.FullTint, HasIccSource: alternate.HasIccSource,
                HasSpotColorants: channel == -2, BlackPointAlternate: alternate);
        }
        if (kind.ValueAsLatin1() == "DeviceN")
        {
            if (array.Count is not (4 or 5) || Resolve(array[1]) is not PdfArray names
                || names.Count is < 1 or > 32
                || names.Any(item => Resolve(item) is not PdfName))
                throw new FormatException("A DeviceN image color space is invalid.");
            ImageColorSpace alternate = ReadColorSpace(array[2], resources, depth + 1, useDefaults, diagnostics, intent);
            if (alternate.Palette is not null)
                throw new FormatException("A DeviceN image alternate color space is invalid.");
            Func<double[], Color> tintTransform = ReadMultidimensionalColorFunction(
                array[3], names.Count, alternate, "DeviceN tint transform");
            int[] channels = [.. names.Select(item => ProcessChannel(((PdfName)Resolve(item)).ValueAsLatin1()))];
            int activeChannels = channels.Count(channel => channel >= 0);
            bool supported = activeChannels > 0 && channels.All(channel => channel >= -1)
                && channels.Where(channel => channel >= 0).Distinct().Count() == activeChannels;
            int spotIndex = Array.IndexOf(channels, -2);
            // One spot among None colorants paints like a Separation of that spot, so it
            // overprints the process plates instead of knocking them out.
            string? singleSpot = spotIndex >= 0 && channels.Count(channel => channel == -2) == 1
                && channels.All(channel => channel is -1 or -2)
                ? ((PdfName)Resolve(names[spotIndex])).ValueAsLatin1() : null;
            string? spotName = spotIndex >= 0 ? ((PdfName)Resolve(names[spotIndex])).ValueAsLatin1() : null;
            ImageColorSpace? definedSpot = null;
            if (array.Count == 5 && alternate.IsLab && channels.Contains(-1)
                && spotName is not null && channels.Count(channel => channel == -2) == 1
                && activeChannels > 0
                && channels.Where(channel => channel >= 0).Distinct().Count() == activeChannels
                && Resolve(array[4]) is PdfDictionary attributes
                && attributes.TryGetValue(Name("Colorants"), out PdfObject? colorantsValue)
                && Resolve(colorantsValue) is PdfDictionary colorants
                && colorants.TryGetValue(Name(spotName), out PdfObject? spotDefinition))
            {
                ImageColorSpace candidate = ReadColorSpace(spotDefinition, resources,
                    depth + 1, useDefaults, diagnostics, intent);
                if (candidate.Components == 1 && candidate.HasSpotColorants
                    && candidate.Palette is null && candidate.Convert(1, 0, 0, 0).Ink is not null)
                    definedSpot = candidate;
            }
            bool mixedSpot = alternate.Components == 4 && spotIndex >= 0
                && channels.Count(channel => channel == -2) == 1 && activeChannels > 0
                && channels.All(channel => channel >= 0 || channel == -2)
                && channels.Where(channel => channel >= 0).Distinct().Count() == activeChannels
                || definedSpot is not null;
            ImageColorSpace? firstDefinedSpot = null, secondDefinedSpot = null;
            string? firstSpotName = null, secondSpotName = null;
            if (array.Count == 5 && alternate.Components == 4 && channels is [-2, -2])
            {
                firstSpotName = ((PdfName)Resolve(names[0])).ValueAsLatin1();
                secondSpotName = ((PdfName)Resolve(names[1])).ValueAsLatin1();
                if (firstSpotName != secondSpotName
                    && Resolve(array[4]) is PdfDictionary spotAttributes
                    && spotAttributes.TryGetValue(Name("Colorants"), out PdfObject? spotsValue)
                    && Resolve(spotsValue) is PdfDictionary spots
                    && spots.TryGetValue(Name(firstSpotName), out PdfObject? firstDefinition)
                    && spots.TryGetValue(Name(secondSpotName), out PdfObject? secondDefinition))
                {
                    ImageColorSpace first = ReadColorSpace(firstDefinition, resources,
                        depth + 1, useDefaults, diagnostics, intent);
                    ImageColorSpace second = ReadColorSpace(secondDefinition, resources,
                        depth + 1, useDefaults, diagnostics, intent);
                    if (first.Components == 1 && second.Components == 1
                        && first.Palette is null && second.Palette is null
                        && first.Convert(1, 0, 0, 0) is { Ink: not null, SpotName: var firstName }
                        && firstName == firstSpotName
                        && second.Convert(1, 0, 0, 0) is { Ink: not null, SpotName: var secondName }
                        && secondName == secondSpotName)
                    {
                        firstDefinedSpot = first;
                        secondDefinedSpot = second;
                    }
                }
            }
            // Two spots without colorant definitions take each spot's appearance from the tint
            // transform with the other colorant at zero, so they still paint as spot inks.
            bool derivedSpots = false;
            if (firstDefinedSpot is null && alternate.Components == 4 && channels is [-2, -2])
            {
                firstSpotName ??= ((PdfName)Resolve(names[0])).ValueAsLatin1();
                secondSpotName ??= ((PdfName)Resolve(names[1])).ValueAsLatin1();
                derivedSpots = firstSpotName != secondSpotName
                    && tintTransform([1, 0]).Ink is not null && tintTransform([0, 1]).Ink is not null;
            }
            bool twoSpots = firstDefinedSpot is not null && secondDefinedSpot is not null || derivedSpots;
            byte processMask = (byte)channels.Where(channel => channel >= 0)
                .Aggregate(0, (mask, channel) => mask | (1 << channel));
            string? mixedSpotName = mixedSpot ? spotName : null;
            return new ImageColorSpace(names.Count, null,
                MultiConverter: twoSpots ? values => tintTransform(values) with
                {
                    SpotName = firstSpotName, SpotTint = values[0],
                    SpotInk = derivedSpots ? tintTransform([values[0], 0]).Ink
                        : firstDefinedSpot!.Convert(values[0], 0, 0, 0).Ink,
                    AdditionalSpot = new SpotColorant(secondSpotName!, values[1],
                        (derivedSpots ? tintTransform([0, values[1]]).Ink
                            : secondDefinedSpot!.Convert(values[1], 0, 0, 0).Ink)!.Value)
                } : mixedSpot ? values =>
                {
                    var spotValues = new double[values.Length];
                    spotValues[spotIndex] = values[spotIndex];
                    Color spot = definedSpot is not null
                        ? definedSpot.Convert(values[spotIndex], 0, 0, 0)
                        : tintTransform(spotValues);
                    return tintTransform(values) with
                    {
                        SpotName = mixedSpotName, SpotTint = values[spotIndex],
                        SpotInk = spot.Ink, ProcessInk = ProcessColor(channels, values).Ink,
                        SpotProcessMask = processMask
                    };
                } : singleSpot is null ? tintTransform
                    : values => tintTransform(values) with
                    { SpotName = singleSpot, SpotTint = values[spotIndex] },
                ProcessChannels: supported ? channels : null, SuppressPainting: channels.All(channel => channel == -1),
                Initial: InitialColor.FullTint, HasIccSource: alternate.HasIccSource,
                HasSpotColorants: singleSpot is not null || mixedSpot || twoSpots,
                BlackPointAlternate: mixedSpot || twoSpots ? null : alternate);
        }
        if (kind.ValueAsLatin1() != "Indexed" || array.Count != 4
            || Resolve(array[2]) is not PdfInteger highValue
            || highValue.Value is < 0 or > 255)
            throw new NotSupportedException();
        ImageColorSpace baseSpace = ReadColorSpace(array[1], resources, depth + 1, useDefaults, diagnostics, intent);
        if (baseSpace.Palette is not null) throw new NotSupportedException();
        int baseComponents = baseSpace.Components;
        int entryCount = (int)highValue.Value + 1;
        int expected = checked(entryCount * baseComponents);
        byte[] lookup = Resolve(array[3]) switch
        {
            PdfString text => text.Bytes.ToArray(),
            PdfStream stream => _document.DecodeStream(
                stream, PdfStreamDecoder.IndexedLookupDecodeLimit(expected)),
            _ => throw new NotSupportedException()
        };
        if (lookup.Length < expected)
            throw new FormatException("An Indexed image color lookup is truncated.");
        Color[] palette = ImageColorSpace.BuildPalette(baseSpace, lookup, entryCount);
        return new ImageColorSpace(1, palette, PaletteBase: baseSpace, PaletteSamples: lookup);
    }

    private double[] ReadCieArray(PdfDictionary dictionary, string key, bool required,
        double[] defaultValues, int count = 3)
    {
        if (!dictionary.TryGetValue(Name(key), out PdfObject? value))
        {
            if (required) throw new FormatException($"A calibrated image /{key} array is missing.");
            return defaultValues;
        }
        PdfArray array = ResolveArray(value, count, $"Calibrated image /{key} array");
        return [.. array.Select(item => Number(Resolve(item)))];
    }

    private double[] ReadAndValidateBlackPoint(PdfDictionary dictionary, string colorSpace)
    {
        double[] blackPoint = ReadCieArray(dictionary, "BlackPoint", required: false,
            defaultValues: [0, 0, 0]);
        if (blackPoint.Any(value => !double.IsFinite(value) || value < 0))
            throw new FormatException($"A {colorSpace} image black point is invalid.");
        return blackPoint;
    }

    private static void ValidateWhitePoint(double[] whitePoint, string colorSpace)
    {
        if (whitePoint.Any(value => !double.IsFinite(value))
            || whitePoint[0] <= 0 || Math.Abs(whitePoint[1] - 1) > 1e-9
            || whitePoint[2] <= 0)
            throw new FormatException($"A {colorSpace} image white point is invalid.");
    }

    private static Func<double, double, double, Color> CreateXyzConverter(double[] whitePoint)
    {
        const double d65X = 0.95047, d65Y = 1, d65Z = 1.08883;
        (double sourceL, double sourceM, double sourceS) = Bradford(
            whitePoint[0], whitePoint[1], whitePoint[2]);
        (double targetL, double targetM, double targetS) = Bradford(d65X, d65Y, d65Z);
        double scaleL = targetL / sourceL;
        double scaleM = targetM / sourceM;
        double scaleS = targetS / sourceS;
        (double d50L, double d50M, double d50S) = Bradford(0.9642, 1, 0.8249);
        double connectionL = d50L / sourceL, connectionM = d50M / sourceM, connectionS = d50S / sourceS;
        return (x, y, z) =>
        {
            (double l, double m, double s) = Bradford(x, y, z);
            double l50 = l * connectionL, m50 = m * connectionM, s50 = s * connectionS;
            l *= scaleL;
            m *= scaleM;
            s *= scaleS;
            double adaptedX = 0.9869929 * l - 0.1470543 * m + 0.1599627 * s;
            double adaptedY = 0.4323053 * l + 0.5183603 * m + 0.0492912 * s;
            double adaptedZ = -0.0085287 * l + 0.0400428 * m + 0.9684867 * s;
            return Color.LinearRgb(
                3.2404542 * adaptedX - 1.5371385 * adaptedY - 0.4985314 * adaptedZ,
                -0.969266 * adaptedX + 1.8760108 * adaptedY + 0.041556 * adaptedZ,
                0.0556434 * adaptedX - 0.2040259 * adaptedY + 1.0572252 * adaptedZ) with
            {
                Connection = (0.9869929 * l50 - 0.1470543 * m50 + 0.1599627 * s50,
                    0.4323053 * l50 + 0.5183603 * m50 + 0.0492912 * s50,
                    -0.0085287 * l50 + 0.0400428 * m50 + 0.9684867 * s50)
            };
        };

        static (double L, double M, double S) Bradford(double x, double y, double z) => (
            0.8951 * x + 0.2664 * y - 0.1614 * z,
            -0.7502 * x + 1.7135 * y + 0.0367 * z,
            0.0389 * x - 0.0685 * y + 1.0296 * z);
    }

    /// <summary>
    /// A calibrated gamma whose 8-bit sample inputs, the whole steps of 1/255, read their power
    /// from a table of the same results; any other input computes it directly.
    /// </summary>
    private sealed class SampleGamma
    {
        private readonly double[] _inputs = new double[256];
        private readonly double[] _outputs = new double[256];
        private readonly double _gamma;

        internal SampleGamma(double gamma)
        {
            _gamma = gamma;
            for (int index = 0; index < 256; index++)
            {
                _inputs[index] = index / 255d;
                _outputs[index] = Math.Pow(_inputs[index], gamma);
            }
        }

        internal double Apply(double value)
        {
            double scaled = value * 255 + 0.5;
            if (scaled >= 0 && scaled < 256)
            {
                int index = (int)scaled;
                if (_inputs[index] == value) return _outputs[index];
            }
            return Math.Pow(value, _gamma);
        }
    }

    private static double LabInverse(double value)
    {
        const double threshold = 6d / 29;
        return value >= threshold ? value * value * value
            : 3 * threshold * threshold * (value - 4d / 29);
    }

    private Func<double, Color> ReadExponentialFunction(
        PdfObject value, ImageColorSpace alternate, string description)
    {
        int outputCount = alternate.Components;
        PdfObject resolved = Resolve(value);
        PdfDictionary dictionary = resolved switch
        {
            PdfDictionary direct => direct,
            PdfStream stream => stream.Dictionary,
            _ => throw new FormatException($"A {description} is invalid.")
        };
        if (!dictionary.TryGetValue(Name("FunctionType"), out PdfObject? typeValue)
            || Resolve(typeValue) is not PdfInteger { Value: 2 })
            throw new NotSupportedException();
        double[] domain = ReadFunctionArray(dictionary, "Domain", 2, required: true,
            defaultValues: []);
        if (!double.IsFinite(domain[0]) || !double.IsFinite(domain[1])
            || domain[0] >= domain[1])
            throw new FormatException($"A {description} domain is invalid.");
        double[] c0 = ReadFunctionArray(dictionary, "C0", outputCount, required: false,
            defaultValues: [.. Enumerable.Repeat(0d, outputCount)]);
        double[] c1 = ReadFunctionArray(dictionary, "C1", outputCount, required: false,
            defaultValues: [.. Enumerable.Repeat(1d, outputCount)]);
        if (!dictionary.TryGetValue(Name("N"), out PdfObject? exponentValue))
            throw new FormatException($"A {description} exponent is missing.");
        double exponent = Number(Resolve(exponentValue));
        if (!double.IsFinite(exponent) || exponent <= 0
            || c0.Any(component => !double.IsFinite(component))
            || c1.Any(component => !double.IsFinite(component)))
            throw new FormatException($"A {description} is invalid.");
        double[]? range = dictionary.TryGetValue(Name("Range"), out _)
            ? ReadFunctionArray(dictionary, "Range", outputCount * 2, required: true,
                defaultValues: []) : null;
        if (range is not null && (range.Any(component => !double.IsFinite(component))
            || Enumerable.Range(0, outputCount).Any(index =>
                range[index * 2] > range[index * 2 + 1])))
            throw new FormatException($"A {description} range is invalid.");
        return input =>
        {
            double factor = Math.Pow(Math.Clamp(input, domain[0], domain[1]), exponent);
            double Component(int index)
            {
                double component = c0[index] + factor * (c1[index] - c0[index]);
                return range is null ? component
                    : Math.Clamp(component, range[index * 2], range[index * 2 + 1]);
            }
            if (alternate.MultiConverter is not null)
            {
                var components = new double[outputCount];
                for (int index = 0; index < components.Length; index++)
                    components[index] = Component(index);
                return alternate.Convert(components);
            }
            return alternate.Convert(Component(0), outputCount > 1 ? Component(1) : 0,
                outputCount > 2 ? Component(2) : 0, outputCount > 3 ? Component(3) : 0);
        };
    }

    private Func<double, Color> ReadColorFunction(
        PdfObject value, ImageColorSpace colorSpace, string description)
    {
        PdfObject resolved = Resolve(value);
        if (resolved is PdfArray functions)
        {
            CalculatorColorFunction components = ReadCalculatorComponentFunctions(
                functions, 1, colorSpace, description);
            return input => components([input]);
        }
        PdfDictionary dictionary = resolved switch
        {
            PdfDictionary direct => direct,
            PdfStream stream => stream.Dictionary,
            _ => throw new FormatException($"A {description} is invalid.")
        };
        if (!dictionary.TryGetValue(Name("FunctionType"), out PdfObject? typeValue)
            || Resolve(typeValue) is not PdfInteger type)
            throw new FormatException($"A {description} type is missing.");
        return type.Value switch
        {
            0 => ReadSampledFunction(resolved, dictionary, colorSpace, description),
            2 => ReadExponentialFunction(value, colorSpace, description),
            3 => ReadStitchingFunction(dictionary, colorSpace, description),
            4 when resolved is PdfStream calculator =>
                ReadSingleInputCalculatorFunction(calculator, colorSpace, description),
            _ => throw new NotSupportedException()
        };
    }

    private Func<double, Color> ReadSingleInputCalculatorFunction(
        PdfStream stream, ImageColorSpace colorSpace, string description)
    {
        CalculatorColorFunction function = ReadCalculatorColorFunction(
            stream, 1, colorSpace, description);
        return input => function([input]);
    }

    private Func<double, Color> ReadSampledFunction(PdfObject resolved,
        PdfDictionary dictionary, ImageColorSpace colorSpace, string description)
    {
        if (resolved is not PdfStream stream) throw new FormatException(
            $"A sampled {description} must be a stream.");
        double[] domain = ReadFunctionArray(dictionary, "Domain", 2, required: true,
            defaultValues: []);
        if (!double.IsFinite(domain[0]) || !double.IsFinite(domain[1])
            || domain[0] >= domain[1])
            throw new FormatException($"A sampled {description} domain is invalid.");
        if (!dictionary.TryGetValue(Name("Size"), out PdfObject? sizeValue)
            || Resolve(sizeValue) is not PdfArray { Count: 1 } sizeArray
            || Resolve(sizeArray[0]) is not PdfInteger sizeInteger
            || sizeInteger.Value is < 1 or > 1_000_000)
            throw new FormatException($"A sampled {description} size is invalid.");
        int size = (int)sizeInteger.Value;
        if (!dictionary.TryGetValue(Name("BitsPerSample"), out PdfObject? bitsValue)
            || Resolve(bitsValue) is not PdfInteger bitsInteger
            || bitsInteger.Value is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32))
            throw new NotSupportedException();
        int bits = (int)bitsInteger.Value;
        if (dictionary.TryGetValue(Name("Order"), out PdfObject? orderValue)
            && Resolve(orderValue) is not PdfInteger { Value: 1 or 3 })
            throw new NotSupportedException();
        double[] range = ReadFunctionArray(dictionary, "Range",
            colorSpace.Components * 2, required: true, defaultValues: []);
        if (range.Any(value => !double.IsFinite(value))
            || Enumerable.Range(0, colorSpace.Components).Any(index =>
                range[index * 2] > range[index * 2 + 1]))
            throw new FormatException($"A sampled {description} range is invalid.");
        double[] encode = dictionary.TryGetValue(Name("Encode"), out _)
            ? ReadFunctionArray(dictionary, "Encode", 2, required: true, defaultValues: [])
            : [0, size - 1];
        if (encode.Any(value => !double.IsFinite(value)))
            throw new FormatException($"A sampled {description} encoding array is invalid.");
        double[] decode = dictionary.TryGetValue(Name("Decode"), out _)
            ? ReadFunctionArray(dictionary, "Decode", colorSpace.Components * 2,
                required: true, defaultValues: []) : range;
        if (decode.Any(value => !double.IsFinite(value)))
            throw new FormatException($"A sampled {description} decoding array is invalid.");
        int sampleCount = checked(size * colorSpace.Components);
        int expectedBytes = checked((sampleCount * bits + 7) / 8);
        byte[] samples = _document.DecodeStream(stream, expectedBytes);
        if (samples.Length != expectedBytes)
            throw new FormatException($"A sampled {description} stream is truncated.");
        uint maximum = bits == 32 ? uint.MaxValue : (1u << bits) - 1;
        return input =>
        {
            double normalized = (Math.Clamp(input, domain[0], domain[1]) - domain[0])
                / (domain[1] - domain[0]);
            double encoded = Math.Clamp(encode[0] + normalized * (encode[1] - encode[0]),
                0, size - 1);
            int lower = (int)Math.Floor(encoded);
            int upper = Math.Min(lower + 1, size - 1);
            double fraction = encoded - lower;
            double Component(int component)
            {
                uint first = ReadPackedSample(samples,
                    (lower * colorSpace.Components + component) * bits, bits);
                uint second = ReadPackedSample(samples,
                    (upper * colorSpace.Components + component) * bits, bits);
                double value = (first + fraction * (second - (double)first)) / maximum;
                double decoded = decode[component * 2] + value
                    * (decode[component * 2 + 1] - decode[component * 2]);
                return Math.Clamp(decoded, range[component * 2], range[component * 2 + 1]);
            }
            if (colorSpace.MultiConverter is not null)
            {
                var components = new double[colorSpace.Components];
                for (int component = 0; component < components.Length; component++)
                    components[component] = Component(component);
                return colorSpace.Convert(components);
            }
            return colorSpace.Convert(Component(0),
                colorSpace.Components > 1 ? Component(1) : 0,
                colorSpace.Components > 2 ? Component(2) : 0,
                colorSpace.Components > 3 ? Component(3) : 0);
        };
    }

    private Func<double[], Color> ReadMultidimensionalColorFunction(PdfObject value,
        int inputCount, ImageColorSpace colorSpace, string description)
    {
        PdfObject resolved = Resolve(value);
        if (resolved is PdfArray functions)
        {
            CalculatorColorFunction components = ReadCalculatorComponentFunctions(
                functions, inputCount, colorSpace, description);
            return inputs => components(inputs);
        }
        PdfDictionary dictionary = resolved switch
        {
            PdfDictionary direct => direct,
            PdfStream streamValue => streamValue.Dictionary,
            _ => throw new FormatException($"A {description} is invalid.")
        };
        if (!dictionary.TryGetValue(Name("FunctionType"), out PdfObject? typeValue)
            || Resolve(typeValue) is not PdfInteger type)
            throw new FormatException($"A {description} type is missing.");
        if (type.Value == 4)
            return resolved is PdfStream calculator
                ? ReadCalculatorFunction(calculator, inputCount, colorSpace, description)
                : throw new FormatException($"A {description} calculator must be a stream.");
        if (inputCount == 1 && type.Value != 0)
        {
            Func<double, Color> single = ReadColorFunction(value, colorSpace, description);
            return inputs => single(inputs[0]);
        }
        if (type.Value != 0)
            throw new NotSupportedException();
        if (resolved is not PdfStream stream)
            throw new FormatException($"A sampled {description} must be a stream.");
        double[] domain = ReadFunctionArray(dictionary, "Domain", inputCount * 2,
            required: true, defaultValues: []);
        if (domain.Any(component => !double.IsFinite(component))
            || Enumerable.Range(0, inputCount).Any(index =>
                domain[index * 2] >= domain[index * 2 + 1]))
            throw new FormatException($"A {description} domain is invalid.");
        if (!dictionary.TryGetValue(Name("Size"), out PdfObject? sizeValue)
            || Resolve(sizeValue) is not PdfArray sizeArray || sizeArray.Count != inputCount)
            throw new FormatException($"A {description} size array is invalid.");
        int[] sizes = [.. sizeArray.Select(item => Resolve(item) is PdfInteger size
                && size.Value is >= 1 and <= 1_000_000 ? (int)size.Value
                : throw new FormatException($"A {description} size is invalid."))];
        long points = 1;
        foreach (int size in sizes)
        {
            points = checked(points * size);
            if (points > 1_000_000) throw new FormatException(
                $"A {description} sample table exceeds the supported bound.");
        }
        if (!dictionary.TryGetValue(Name("BitsPerSample"), out PdfObject? bitsValue)
            || Resolve(bitsValue) is not PdfInteger bitsInteger
            || bitsInteger.Value is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32))
            throw new NotSupportedException();
        int bits = (int)bitsInteger.Value;
        if (dictionary.TryGetValue(Name("Order"), out PdfObject? orderValue)
            && Resolve(orderValue) is not PdfInteger { Value: 1 or 3 })
            throw new NotSupportedException();
        double[] range = ReadFunctionArray(dictionary, "Range",
            colorSpace.Components * 2, required: true, defaultValues: []);
        if (range.Any(component => !double.IsFinite(component))
            || Enumerable.Range(0, colorSpace.Components).Any(index =>
                range[index * 2] > range[index * 2 + 1]))
            throw new FormatException($"A {description} range is invalid.");
        double[] encode = dictionary.TryGetValue(Name("Encode"), out _)
            ? ReadFunctionArray(dictionary, "Encode", inputCount * 2,
                required: true, defaultValues: [])
            : [.. sizes.SelectMany(size => new[] { 0d, size - 1d })];
        double[] decode = dictionary.TryGetValue(Name("Decode"), out _)
            ? ReadFunctionArray(dictionary, "Decode", colorSpace.Components * 2,
                required: true, defaultValues: []) : range;
        if (encode.Any(component => !double.IsFinite(component))
            || decode.Any(component => !double.IsFinite(component)))
            throw new FormatException($"A {description} mapping array is invalid.");
        int sampleCount = checked((int)points * colorSpace.Components);
        int expectedBytes = checked((sampleCount * bits + 7) / 8);
        byte[] samples = _document.DecodeStream(stream, expectedBytes);
        if (samples.Length != expectedBytes)
            throw new FormatException($"A {description} stream is truncated.");
        uint maximum = bits == 32 ? uint.MaxValue : (1u << bits) - 1;
        int cornerCount = 1 << inputCount;
        return inputs =>
        {
            Span<int> lower = stackalloc int[inputCount];
            Span<int> upper = stackalloc int[inputCount];
            Span<double> fractions = stackalloc double[inputCount];
            for (int input = 0; input < inputCount; input++)
            {
                double normalized = (Math.Clamp(inputs[input], domain[input * 2],
                    domain[input * 2 + 1]) - domain[input * 2])
                    / (domain[input * 2 + 1] - domain[input * 2]);
                double mapped = Math.Clamp(encode[input * 2] + normalized
                    * (encode[input * 2 + 1] - encode[input * 2]), 0, sizes[input] - 1);
                lower[input] = (int)Math.Floor(mapped);
                upper[input] = Math.Min(lower[input] + 1, sizes[input] - 1);
                fractions[input] = mapped - lower[input];
            }
            Span<double> outputs = stackalloc double[colorSpace.Components];
            for (int corner = 0; corner < cornerCount; corner++)
            {
                double weight = 1;
                int point = 0, stride = 1;
                for (int input = 0; input < inputCount; input++)
                {
                    bool high = (corner & (1 << input)) != 0;
                    point += (high ? upper[input] : lower[input]) * stride;
                    stride *= sizes[input];
                    weight *= high ? fractions[input] : 1 - fractions[input];
                }
                if (weight == 0) continue;
                for (int output = 0; output < colorSpace.Components; output++)
                    outputs[output] += weight * ReadPackedSample(samples,
                        (point * colorSpace.Components + output) * bits, bits) / maximum;
            }
            for (int output = 0; output < outputs.Length; output++)
            {
                double decoded = decode[output * 2] + outputs[output]
                    * (decode[output * 2 + 1] - decode[output * 2]);
                outputs[output] = Math.Clamp(decoded,
                    range[output * 2], range[output * 2 + 1]);
            }
            return colorSpace.Convert(outputs);
        };
    }

    private Func<double[], Color> ReadCalculatorFunction(PdfStream stream,
        int inputCount, ImageColorSpace colorSpace, string description)
    {
        CalculatorColorFunction function = ReadCalculatorColorFunction(
            stream, inputCount, colorSpace, description);
        return inputs => function(inputs);
    }

    private delegate Color CalculatorColorFunction(ReadOnlySpan<double> inputs);
    private delegate void CalculatorValueFunction(ReadOnlySpan<double> inputs, Span<double> outputs);

    private CalculatorColorFunction ReadCalculatorColorFunction(PdfStream stream,
        int inputCount, ImageColorSpace colorSpace, string description)
    {
        CalculatorValueFunction values = ReadCalculatorValueFunction(
            stream, inputCount, colorSpace.Components, description);
        if (colorSpace.MultiConverter is not null)
            return inputs =>
            {
                var outputs = new double[colorSpace.Components];
                values(inputs, outputs);
                return colorSpace.Convert(outputs);
            };
        return inputs =>
        {
            Span<double> buffer = stackalloc double[4];
            Span<double> outputs = buffer[..colorSpace.Components];
            values(inputs, outputs);
            return colorSpace.Convert(outputs);
        };
    }

    private CalculatorColorFunction ReadCalculatorComponentFunctions(PdfArray functions,
        int inputCount, ImageColorSpace colorSpace, string description)
    {
        if (functions.Count != colorSpace.Components)
            throw new FormatException($"A {description} array has the wrong component count.");
        CalculatorValueFunction[] components = [.. functions.Select((item, index) =>
        {
            PdfObject component = Resolve(item);
            if (component is not PdfStream calculator
                || !calculator.Dictionary.TryGetValue(Name("FunctionType"),
                    out PdfObject? componentType)
                || Resolve(componentType) is not PdfInteger { Value: 4 })
                throw new NotSupportedException();
            return ReadCalculatorValueFunction(calculator, inputCount, 1,
                $"{description} component {index + 1}");
        })];
        if (colorSpace.MultiConverter is not null)
            return inputs =>
            {
                var outputs = new double[components.Length];
                for (int component = 0; component < components.Length; component++)
                    components[component](inputs, outputs.AsSpan(component, 1));
                return colorSpace.Convert(outputs);
            };
        return inputs =>
        {
            Span<double> buffer = stackalloc double[4];
            Span<double> outputs = buffer[..components.Length];
            for (int component = 0; component < components.Length; component++)
                components[component](inputs, outputs.Slice(component, 1));
            return colorSpace.Convert(outputs);
        };
    }

    private CalculatorValueFunction ReadCalculatorValueFunction(PdfStream stream,
        int inputCount, int outputCount, string description)
    {
        PdfDictionary dictionary = stream.Dictionary;
        double[] domain = ReadFunctionArray(dictionary, "Domain", inputCount * 2,
            required: true, defaultValues: []);
        double[] range = ReadFunctionArray(dictionary, "Range", outputCount * 2,
            required: true, defaultValues: []);
        if (domain.Any(value => !double.IsFinite(value))
            || Enumerable.Range(0, inputCount).Any(index =>
                domain[index * 2] >= domain[index * 2 + 1])
            || range.Any(value => !double.IsFinite(value))
            || Enumerable.Range(0, outputCount).Any(index =>
                range[index * 2] > range[index * 2 + 1]))
            throw new FormatException($"A {description} domain or range is invalid.");
        FunctionWork work = FunctionWork.Current;
        CalculatorProgram compiled = work.Program(stream, description,
            () => _document.DecodeStream(stream, 1024 * 1024), program =>
        {
            var tokenizer = new PdfTokenizer(program);
            if (tokenizer.Read().Kind != PdfTokenKind.BraceStart)
                throw new FormatException($"A {description} program is invalid.");
            CalculatorProgram read = CalculatorProgram.Compile(tokenizer, description);
            if (tokenizer.Read().Kind != PdfTokenKind.EndOfInput)
                throw new FormatException($"A {description} program has trailing content.");
            return read;
        });

        return (inputs, outputs) =>
        {
            if (inputs.Length != inputCount)
                throw new InvalidOperationException("A calculator function received the wrong input count.");
            compiled.Evaluate(inputs, domain, range, outputs, work);
        };
    }

    private static uint ReadPackedSample(byte[] source, int bitOffset, int bits)
    {
        // Samples that do not cross a byte boundary are one shift and mask; the bit loop
        // below handles every other width and alignment.
        int bitInByte = bitOffset & 7;
        if (bits > 0 && bits <= 8 && bitInByte + bits <= 8)
            return (uint)(source[bitOffset >> 3] >> (8 - bits - bitInByte)) & ((1u << bits) - 1);
        if (bits == 16 && bitInByte == 0)
            return (uint)(source[bitOffset >> 3] << 8 | source[(bitOffset >> 3) + 1]);
        uint value = 0;
        for (int bit = 0; bit < bits; bit++)
        {
            int offset = bitOffset + bit;
            value = (value << 1) | (uint)((source[offset / 8] >> (7 - offset % 8)) & 1);
        }
        return value;
    }

    // The same read at a bit offset past 2^31, which an image over 256 MiB of samples reaches.
    private static uint ReadPackedSample(byte[] source, long bitOffset, int bits)
    {
        if (bitOffset <= int.MaxValue) return ReadPackedSample(source, (int)bitOffset, bits);
        int bitInByte = (int)(bitOffset & 7);
        long index = bitOffset >> 3;
        if (bits > 0 && bits <= 8 && bitInByte + bits <= 8)
            return (uint)(source[index] >> (8 - bits - bitInByte)) & ((1u << bits) - 1);
        if (bits == 16 && bitInByte == 0)
            return (uint)(source[index] << 8 | source[index + 1]);
        uint value = 0;
        for (int bit = 0; bit < bits; bit++)
        {
            long offset = bitOffset + bit;
            value = (value << 1) | (uint)((source[offset >> 3] >> (7 - (int)(offset & 7))) & 1);
        }
        return value;
    }

    private Func<double, Color> ReadStitchingFunction(
        PdfDictionary dictionary, ImageColorSpace colorSpace, string description)
    {
        double[] domain = ReadFunctionArray(dictionary, "Domain", 2, required: true,
            defaultValues: []);
        if (!double.IsFinite(domain[0]) || !double.IsFinite(domain[1])
            || domain[0] >= domain[1])
            throw new FormatException($"A {description} domain is invalid.");
        if (dictionary.TryGetValue(Name("Range"), out _))
        {
            double[] range = ReadFunctionArray(dictionary, "Range",
                colorSpace.Components * 2, required: true, defaultValues: []);
            if (range.Any(component => !double.IsFinite(component))
                || Enumerable.Range(0, colorSpace.Components).Any(index =>
                    range[index * 2] != 0 || range[index * 2 + 1] != 1))
                throw new NotSupportedException();
        }
        if (!dictionary.TryGetValue(Name("Functions"), out PdfObject? functionsValue)
            || Resolve(functionsValue) is not PdfArray functionValues
            || functionValues.Count == 0)
            throw new FormatException($"A {description} function array is invalid.");
        Func<double, Color>[] functions = [.. functionValues.Select((function, index) =>
            ReadColorFunction(function, colorSpace, $"{description} segment {index + 1}"))];
        double[] bounds = functions.Length == 1 ? []
            : ReadFunctionArray(dictionary, "Bounds", functions.Length - 1, required: true,
                defaultValues: []);
        double previous = domain[0];
        foreach (double bound in bounds)
        {
            if (!double.IsFinite(bound) || bound < previous || bound > domain[1])
                throw new FormatException($"A {description} boundary array is invalid.");
            previous = bound;
        }
        double[] encode = ReadFunctionArray(dictionary, "Encode", functions.Length * 2,
            required: true, defaultValues: []);
        if (encode.Any(value => !double.IsFinite(value)))
            throw new FormatException($"A {description} encoding array is invalid.");
        return input =>
        {
            double clipped = Math.Clamp(input, domain[0], domain[1]);
            int segment = 0;
            while (segment < bounds.Length && clipped >= bounds[segment]) segment++;
            double start = segment == 0 ? domain[0] : bounds[segment - 1];
            double end = segment == bounds.Length ? domain[1] : bounds[segment];
            double fraction = end == start ? 0 : (clipped - start) / (end - start);
            double mapped = encode[segment * 2] + fraction
                * (encode[segment * 2 + 1] - encode[segment * 2]);
            return functions[segment](mapped);
        };
    }

    private bool TryRenderShading(PdfDictionary resources, PdfName resourceName,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, CancellationToken cancellationToken,
        out string? diagnostic, HashSet<string>? diagnostics = null)
    {
        diagnostic = null;
        try
        {
            if (!resources.TryGetValue(Name("Shading"), out PdfObject? shadingsValue)
                || Resolve(shadingsValue) is not PdfDictionary shadings
                || !shadings.TryGetValue(resourceName, out PdfObject? shadingValue))
                throw new FormatException("A shading resource could not be resolved.");
            return TryRenderResolvedShading(Resolve(shadingValue), resources, state, target,
                targetWidth, targetHeight, scaleX, scaleY, cancellationToken, out diagnostic, diagnostics);
        }
        catch (NotSupportedException)
        {
            diagnostic = "The shading type or function is not implemented.";
            return false;
        }
    }

    private bool TryRenderResolvedShading(PdfObject resolved, PdfDictionary resources,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, CancellationToken cancellationToken,
        out string? diagnostic, HashSet<string>? diagnostics = null)
    {
        diagnostic = null;
        try
        {
            PdfDictionary shading = resolved switch
            {
                PdfDictionary dictionary => dictionary,
                PdfStream stream => stream.Dictionary,
                _ => throw new FormatException("An axial shading dictionary is invalid.")
            };
            if (!shading.TryGetValue(Name("ShadingType"), out PdfObject? typeValue)
                || Resolve(typeValue) is not PdfInteger shadingType)
                throw new NotSupportedException();
            if (target.PreciseRgb is not null && shadingType.Value is not (2 or 3))
                throw new NotSupportedException("This high-precision shading type is not implemented.");
            if (shadingType.Value is >= 4 and <= 7
                && (state.FillAlpha < 1 || state.GraphicsSoftMask is not null
                    || state.Knockout is not null || state.Clips.Any(clip => !clip.StorageBounds) || state.FillOverprint
                    || state.BlendMode is not (RendererBlendMode.Normal or RendererBlendMode.Compatible)))
            {
                var meshBounds = GetRasterBounds(state.Clips, null,
                    targetWidth, targetHeight, scaleX, scaleY);
                meshBounds = (Math.Max(meshBounds.Left, target.Left), Math.Max(meshBounds.Top, target.Top),
                    Math.Min(meshBounds.Right, target.Right), Math.Min(meshBounds.Bottom, target.Bottom));
                if (meshBounds.Right <= meshBounds.Left || meshBounds.Bottom <= meshBounds.Top) return true;
                // Mesh elements replace each other within one shading object. Each
                // sample blends against the backdrop from before that object.
                var meshBackdrop = new KnockoutState(targetWidth, meshBounds, target,
                    restoreEveryPaint: true, parent: state.Knockout);
                meshBackdrop.BeginObject();
                state = state with { Knockout = meshBackdrop };
            }
            if (shadingType.Value == 1)
                return RenderFunctionShading(shading, resources, state, target,
                    targetWidth, targetHeight, scaleX, scaleY, diagnostics, cancellationToken);
            if (shadingType.Value == 4)
                return resolved is PdfStream freeForm
                    ? RenderFreeFormMeshShading(freeForm, resources, state, target,
                        targetWidth, targetHeight, scaleX, scaleY, diagnostics, cancellationToken)
                    : throw new FormatException("A free-form mesh shading must be a stream.");
            if (shadingType.Value == 5)
                return resolved is PdfStream lattice
                    ? RenderLatticeMeshShading(lattice, resources, state, target,
                        targetWidth, targetHeight, scaleX, scaleY, diagnostics, cancellationToken)
                    : throw new FormatException("A lattice mesh shading must be a stream.");
            if (shadingType.Value is 6 or 7)
                return resolved is PdfStream patch
                    ? RenderPatchMeshShading(patch, resources, state, target,
                        targetWidth, targetHeight, scaleX, scaleY,
                        tensorProduct: shadingType.Value == 7, diagnostics, cancellationToken)
                    : throw new FormatException("A patch mesh shading must be a stream.");
            if (shadingType.Value == 3)
                return RenderRadialShading(shading, resources, state, target,
                    targetWidth, targetHeight, scaleX, scaleY, diagnostics, cancellationToken);
            if (shadingType.Value != 2) throw new NotSupportedException();
            if (!shading.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
                throw new FormatException("An axial shading color space is missing.");
            ImageColorSpace colorSpace = ReadColorSpace(colorSpaceValue, resources, 0, diagnostics: diagnostics, intent: state.RenderingIntent)
                .ForDestination(target, state.BlackPointCompensation, diagnostics);
            if (target.PreciseRgb is not null
                && (colorSpace.Components is not (1 or 3) || colorSpace.Profile is not null
                    || colorSpace.Converter is not null || colorSpace.MultiConverter is not null
                    || colorSpace.Palette is not null || colorSpace.HasIccSource))
                throw new NotSupportedException("This high-precision shading color space is not implemented.");
            if (!shading.TryGetValue(Name("Coords"), out PdfObject? coordinatesValue))
                throw new FormatException("An axial shading coordinate array is missing.");
            PdfArray coordinates = ResolveArray(coordinatesValue, 4,
                "Axial shading coordinate array");
            double x0 = Number(Resolve(coordinates[0]));
            double y0 = Number(Resolve(coordinates[1]));
            double x1 = Number(Resolve(coordinates[2]));
            double y1 = Number(Resolve(coordinates[3]));
            double axisX = x1 - x0, axisY = y1 - y0;
            double axisLengthSquared = axisX * axisX + axisY * axisY;
            if (!double.IsFinite(axisLengthSquared) || axisLengthSquared <= 0)
                throw new FormatException("An axial shading axis is invalid.");
            if (!shading.TryGetValue(Name("Function"), out PdfObject? functionValue))
                throw new FormatException("An axial shading function is missing.");
            if (target.PreciseRgb is not null
                && (Resolve(functionValue) is not PdfDictionary preciseFunction
                    || !preciseFunction.TryGetValue(Name("FunctionType"), out PdfObject? preciseType)
                    || Resolve(preciseType) is not PdfInteger { Value: 2 }))
                throw new NotSupportedException("This high-precision shading function is not implemented.");
            Func<double, Color> function = ReadColorFunction(
                functionValue, colorSpace, "axial shading function");
            double[] domain = shading.TryGetValue(Name("Domain"), out PdfObject? domainValue)
                ? [.. ResolveArray(domainValue, 2, "Axial shading domain").Select(item => Number(Resolve(item)))]
                : [0, 1];
            if (domain.Any(value => !double.IsFinite(value)) || domain[0] >= domain[1])
                throw new FormatException("An axial shading domain is invalid.");
            bool extendStart = false, extendEnd = false;
            if (shading.TryGetValue(Name("Extend"), out PdfObject? extendValue))
            {
                PdfArray extend = ResolveArray(extendValue, 2, "Axial shading extension array");
                extendStart = Resolve(extend[0]) is PdfBoolean { Value: true };
                extendEnd = Resolve(extend[1]) is PdfBoolean { Value: true };
            }
            Point[]? bounds = ReadShadingBounds(shading, state, "Axial");
            if (!state.Transform.TryInverse(out Matrix inverse)) return true;
            (int left, int top, int right, int bottom) = GetRasterBounds(
                state.Clips, bounds, targetWidth, targetHeight, scaleX, scaleY);
            state = state with { GraphicsSoftMask = state.GraphicsSoftMask?.ForBounds(left, top, right, bottom) };
            Point[][]? boundsPolygons = bounds is null ? null : [bounds];
            Point deviceStart = state.Transform.Apply(x0, y0), deviceEnd = state.Transform.Apply(x1, y1);
            double axisDeviceX = (deviceEnd.X - deviceStart.X) * scaleX;
            double axisDeviceY = (deviceEnd.Y - deviceStart.Y) * scaleY;
            double axisPixels = Math.Sqrt(axisDeviceX * axisDeviceX + axisDeviceY * axisDeviceY);
            var colors = new ShadingColorTable(function, domain[0], domain[1], axisPixels,
                target.HasProfile || target.PreciseRgb is not null);
            long shadedPixels = (long)(right - left) * (bottom - top);
            // Profile-backed paints keep lazy color evaluation in the serial path.
            bool parallelPaint = !target.HasProfile && _rowParallelism > 1
                && shadedPixels >= ParallelPaintThreshold && bottom - top >= 2;
            if (parallelPaint)
                colors.Warm();
            bool reuseColumns = !parallelPaint && axisY == 0 && inverse.C == 0
                && right > left && bottom > top + 1 && right - left <= 8192
                && shadedPixels >= 8192 && double.IsFinite(scaleX) && double.IsFinite(scaleY)
                && double.IsFinite(inverse.A) && double.IsFinite(inverse.B)
                && double.IsFinite(inverse.D) && double.IsFinite(inverse.E)
                && double.IsFinite(inverse.F) && double.IsFinite(x0) && double.IsFinite(y0);
            Color[]? columnColors = reuseColumns ? new Color[right - left] : null;
            long[]? columnInputs = reuseColumns ? new long[right - left] : null;
            bool[]? columnFilled = reuseColumns ? new bool[right - left] : null;
            ForEachRow(top, bottom, shadedPixels, PaintRows,
                parallelPaint ? null : 1, cancellationToken);
            return true;

            void PaintRows(int rowStart, int rowEnd)
            {
                for (int y = rowStart; y < rowEnd; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    for (int x = left; x < right; x++)
                    {
                        double pageX = (x + 0.5) / scaleX;
                        double pageY = (targetHeight - y - 0.5) / scaleY;
                        double clipAlpha = ClipAlpha(state.Clips, x, y);
                        if (clipAlpha <= 0) continue;
                        if (boundsPolygons is not null && !Contains(boundsPolygons, false, pageX, pageY)) continue;
                        Point point = inverse.Apply(pageX, pageY);
                        double unit = ((point.X - x0) * axisX + (point.Y - y0) * axisY)
                            / axisLengthSquared;
                        if (unit < 0 && !extendStart || unit > 1 && !extendEnd) continue;
                        unit = Math.Clamp(unit, 0, 1);
                        double input = domain[0] + unit * (domain[1] - domain[0]);
                        Color color;
                        if (columnColors is not null && double.IsFinite(input))
                        {
                            int column = x - left;
                            long bits = BitConverter.DoubleToInt64Bits(input);
                            if (columnFilled![column] && columnInputs![column] == bits)
                                color = columnColors[column];
                            else
                            {
                                color = OverprintColor(colors.At(input), colorSpace,
                                    state.FillOverprint, 0);
                                if (!columnFilled[column])
                                {
                                    columnColors[column] = color;
                                    columnInputs![column] = bits;
                                    columnFilled[column] = true;
                                }
                            }
                        }
                        else color = OverprintColor(colors.At(input), colorSpace,
                            state.FillOverprint, 0);
                        SetPixel(target, targetWidth, x, y, color, state.FillAlpha * clipAlpha,
                            state.BlendMode, state.GraphicsSoftMask, state.Knockout,
                            shape: clipAlpha, alphaIsShape: state.AlphaIsShape);
                    }
                }
            }
        }
        catch (FunctionWorkException spent)
        {
            diagnostic = spent.Message;
            return false;
        }
        catch (NotSupportedException)
        {
            diagnostic = "The shading type or function is not implemented.";
            return false;
        }
        catch (FormatException) when (_document.UsesCompatibilityRecovery)
        {
            diagnostic = "A damaged shading was omitted.";
            return false;
        }
    }

    private bool RenderFunctionShading(PdfDictionary shading, PdfDictionary resources,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, HashSet<string>? diagnostics, CancellationToken cancellationToken)
    {
        if (!shading.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
            throw new FormatException("A function shading color space is missing.");
        ImageColorSpace colorSpace = ReadColorSpace(colorSpaceValue, resources, 0, diagnostics: diagnostics, intent: state.RenderingIntent)
            .ForDestination(target, state.BlackPointCompensation, diagnostics);
        if (!shading.TryGetValue(Name("Function"), out PdfObject? functionValue))
            throw new FormatException("A function shading function is missing.");
        Func<double[], Color> function = ReadMultidimensionalColorFunction(
            functionValue, 2, colorSpace, "function shading function");
        double[] domain = shading.TryGetValue(Name("Domain"), out _)
            ? ReadFunctionArray(shading, "Domain", 4, required: true, defaultValues: [])
            : [0, 1, 0, 1];
        if (domain.Any(value => !double.IsFinite(value))
            || domain[0] >= domain[1] || domain[2] >= domain[3])
            throw new FormatException("A function shading domain is invalid.");
        Matrix matrix = shading.TryGetValue(Name("Matrix"), out PdfObject? matrixValue)
            ? Matrix.From(ResolveArray(matrixValue, 6, "Function shading matrix"))
            : Matrix.Identity;
        Matrix shadingToPage = matrix.Then(state.Transform);
        if (!shadingToPage.TryInverse(out Matrix pageToShading)) return true;
        // BBox is in the shading's target space, which /Matrix maps the domain into.
        Point[]? bounds = ReadShadingBounds(shading, state, "Function");
        (int left, int top, int right, int bottom) = GetRasterBounds(
            state.Clips, bounds, targetWidth, targetHeight, scaleX, scaleY);
        state = state with { GraphicsSoftMask = state.GraphicsSoftMask?.ForBounds(left, top, right, bottom) };
        Point[][]? boundsPolygons = bounds is null ? null : [bounds];
        ForEachRow(top, bottom, (long)(right - left) * (bottom - top),
            PaintRows, null, cancellationToken);
        return true;

        void PaintRows(int rowStart, int rowEnd)
        {
            for (int y = rowStart; y < rowEnd; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int x = left; x < right; x++)
                {
                    double pageX = (x + 0.5) / scaleX;
                    double pageY = (targetHeight - y - 0.5) / scaleY;
                    double clipAlpha = ClipAlpha(state.Clips, x, y);
                    if (clipAlpha <= 0) continue;
                    if (boundsPolygons is not null
                        && !Contains(boundsPolygons, false, pageX, pageY)) continue;
                    Point point = pageToShading.Apply(pageX, pageY);
                    if (point.X < domain[0] || point.X > domain[1]
                        || point.Y < domain[2] || point.Y > domain[3]) continue;
                    Color color = OverprintColor(function([point.X, point.Y]), colorSpace,
                        state.FillOverprint, 0);
                    SetPixel(target, targetWidth, x, y, color,
                        state.FillAlpha * clipAlpha, state.BlendMode,
                        state.GraphicsSoftMask, state.Knockout, shape: clipAlpha,
                        alphaIsShape: state.AlphaIsShape);
                }
            }
        }
    }

    private bool RenderFreeFormMeshShading(PdfStream stream, PdfDictionary resources,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, HashSet<string>? diagnostics, CancellationToken cancellationToken)
    {
        MeshDecoder mesh = ReadMeshDecoder(
            stream, resources, hasFlags: true, state.Transform, target, diagnostics, state.RenderingIntent, state.BlackPointCompensation);
        var coverage = new MeshCoverage(mesh.Convert, mesh.ColorSpace, state, target,
            targetWidth, targetHeight, scaleX, scaleY, cancellationToken);
        var previous = new MeshVertex[3];
        bool rendered = false;
        ReadTriangles();
        return rendered;

        void ReadTriangles()
        {
            while (mesh.HasData)
            {
                uint flag = mesh.ReadFlag();
                if (flag == 0)
                {
                    previous[0] = mesh.ReadVertex();
                    mesh.ReadFlag();
                    previous[1] = mesh.ReadVertex();
                    mesh.ReadFlag();
                    previous[2] = mesh.ReadVertex();
                }
                else if (flag == 1)
                {
                    previous[0] = previous[1];
                    previous[1] = previous[2];
                    previous[2] = mesh.ReadVertex();
                }
                else if (flag == 2)
                {
                    previous[1] = previous[2];
                    previous[2] = mesh.ReadVertex();
                }
                else throw new FormatException("A free-form mesh shading has an invalid edge flag.");
                AddMeshTriangle(coverage, previous[0], previous[1], previous[2]);
                rendered = true;
            }
        }
    }

    private bool RenderLatticeMeshShading(PdfStream stream, PdfDictionary resources,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, HashSet<string>? diagnostics, CancellationToken cancellationToken)
    {
        int verticesPerRow = checked((int)AssertInteger(stream.Dictionary, "VerticesPerRow"));
        if (verticesPerRow is < 2 or > MaximumMeshVerticesPerRow)
            throw new FormatException("A lattice mesh shading has an invalid row width.");
        MeshDecoder mesh = ReadMeshDecoder(
            stream, resources, hasFlags: false, state.Transform, target, diagnostics, state.RenderingIntent, state.BlackPointCompensation);
        var coverage = new MeshCoverage(mesh.Convert, mesh.ColorSpace, state, target,
            targetWidth, targetHeight, scaleX, scaleY, cancellationToken);
        MeshVertex[]? previous = null;
        int rowCount = 0;
        ReadRows();
        return rowCount >= 2;

        void ReadRows()
        {
            while (mesh.HasData)
            {
                var current = new MeshVertex[verticesPerRow];
                for (int column = 0; column < current.Length; column++)
                {
                    if ((column & 0x3FFF) == 0)
                        cancellationToken.ThrowIfCancellationRequested();
                    if (!mesh.HasData)
                        throw new FormatException("A lattice mesh shading has an incomplete row.");
                    current[column] = mesh.ReadVertex();
                }
                if (previous is not null)
                    for (int column = 1; column < verticesPerRow; column++)
                    {
                        AddMeshTriangle(coverage, previous[column - 1], previous[column], current[column]);
                        AddMeshTriangle(coverage, previous[column - 1], current[column], current[column - 1]);
                    }
                previous = current;
                rowCount++;
            }
        }
    }

    private MeshDecoder ReadMeshDecoder(
        PdfStream stream, PdfDictionary resources, bool hasFlags, Matrix transform, RasterSurface target,
        HashSet<string>? diagnostics, int intent, bool blackPointCompensation)
    {
        PdfDictionary shading = stream.Dictionary;
        if (!shading.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
            throw new FormatException("A mesh shading color space is missing.");
        ImageColorSpace colorSpace = ReadColorSpace(colorSpaceValue, resources, 0, diagnostics: diagnostics, intent: intent)
            .ForDestination(target, blackPointCompensation, diagnostics);
        int coordinateBits = PositiveInteger(shading, "BitsPerCoordinate");
        int componentBits = PositiveInteger(shading, "BitsPerComponent");
        int flagBits = hasFlags ? PositiveInteger(shading, "BitsPerFlag") : 0;
        if (coordinateBits is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32)
            || componentBits is not (1 or 2 or 4 or 8 or 12 or 16)
            || hasFlags && flagBits is not (2 or 4 or 8))
            throw new NotSupportedException();
        Func<double, Color>? function = shading.TryGetValue(Name("Function"),
            out PdfObject? functionValue)
            ? ReadColorFunction(functionValue, colorSpace, "mesh shading function") : null;
        int dataComponents = function is null ? colorSpace.Components : 1;
        double[] decode = ReadFunctionArray(shading, "Decode",
            4 + dataComponents * 2, required: true, defaultValues: []);
        if (decode.Any(value => !double.IsFinite(value)))
            throw new FormatException("A mesh shading decode array is invalid.");
        return new MeshDecoder(_document.DecodeStream(stream),
            coordinateBits, componentBits, flagBits, decode, dataComponents,
            colorSpace, function, transform);
    }

    private static void AddMeshTriangle(MeshCoverage coverage, MeshVertex first, MeshVertex second,
        MeshVertex third) =>
        coverage.Add(first.Point, first.Values, second.Point, second.Values, third.Point, third.Values);

    private bool RenderPatchMeshShading(PdfStream stream, PdfDictionary resources,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, bool tensorProduct,
        HashSet<string>? diagnostics, CancellationToken cancellationToken)
    {
        PdfDictionary shading = stream.Dictionary;
        if (!shading.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
            throw new FormatException("A patch mesh shading color space is missing.");
        ImageColorSpace colorSpace = ReadColorSpace(colorSpaceValue, resources, 0, diagnostics: diagnostics, intent: state.RenderingIntent)
            .ForDestination(target, state.BlackPointCompensation, diagnostics);
        int coordinateBits = PositiveInteger(shading, "BitsPerCoordinate");
        int componentBits = PositiveInteger(shading, "BitsPerComponent");
        int flagBits = PositiveInteger(shading, "BitsPerFlag");
        if (coordinateBits is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32)
            || componentBits is not (1 or 2 or 4 or 8 or 12 or 16)
            || flagBits is not (2 or 4 or 8))
            throw new NotSupportedException();
        Func<double, Color>? function = shading.TryGetValue(Name("Function"),
            out PdfObject? functionValue)
            ? ReadColorFunction(functionValue, colorSpace, "patch mesh shading function") : null;
        int dataComponents = function is null ? colorSpace.Components : 1;
        double[] decode = ReadFunctionArray(shading, "Decode",
            4 + dataComponents * 2, required: true, defaultValues: []);
        if (decode.Any(value => !double.IsFinite(value)))
            throw new FormatException("A patch mesh shading decode array is invalid.");
        byte[] bytes = _document.DecodeStream(stream);
        int bitOffset = 0;
        bool rendered = false;
        int pointCount = tensorProduct ? 16 : 12;
        int minimumRecordBits = checked(flagBits
            + (pointCount - 4) * coordinateBits * 2
            + 2 * dataComponents * componentBits);
        var points = new Point[16];
        var values = new double[4][];
        const int divisions = 4;
        var grid = new Point[4, 4];
        var sampledPoints = new Point[divisions + 1, divisions + 1];
        var sampledValues = new double[divisions + 1, divisions + 1][];
        var bernstein = new double[divisions + 1][];
        for (int row = 0; row <= divisions; row++)
        {
            bernstein[row] = Bernstein(row / (double)divisions);
            for (int column = 0; column <= divisions; column++)
                sampledValues[row, column] = new double[dataComponents];
        }
        var coverage = new MeshCoverage(Convert, colorSpace, state, target,
            targetWidth, targetHeight, scaleX, scaleY, cancellationToken);
        ReadPatches();
        return rendered;

        void ReadPatches()
        {
            while (bytes.Length * 8 - bitOffset >= minimumRecordBits)
                ReadPatch();
        }
        void ReadPatch()
        {
            uint flag = Read(flagBits);
            if (flag > 3 || !rendered && flag != 0)
                throw new FormatException("A patch mesh shading has an invalid edge flag.");
            int firstPoint = 0;
            int firstColor = 0;
            if (flag != 0)
            {
                var shared = new Point[4];
                for (int index = 0; index < shared.Length; index++)
                    shared[index] = points[(flag * 3 + index) % 12];
                Array.Copy(shared, points, shared.Length);
                double[][] sharedValues = [values[flag], values[(flag + 1) % 4]];
                values[0] = sharedValues[0];
                values[1] = sharedValues[1];
                firstPoint = 4;
                firstColor = 2;
            }
            for (int index = firstPoint; index < pointCount; index++)
            {
                double x = Decode(Read(coordinateBits), coordinateBits, decode[0], decode[1]);
                double y = Decode(Read(coordinateBits), coordinateBits, decode[2], decode[3]);
                points[index] = state.Transform.Apply(x, y);
            }
            for (int corner = firstColor; corner < values.Length; corner++)
            {
                var components = new double[dataComponents];
                for (int component = 0; component < components.Length; component++)
                    components[component] = Decode(Read(componentBits), componentBits,
                        decode[4 + component * 2], decode[5 + component * 2]);
                values[corner] = components;
            }
            if (!tensorProduct) AddCoonsInteriorPoints(points);
            RenderPatch(points, values);
            rendered = true;
        }

        uint Read(int bits)
        {
            if (bitOffset + bits > bytes.Length * 8)
                throw new FormatException("A patch mesh shading stream is truncated.");
            uint value = ReadPackedSample(bytes, bitOffset, bits);
            bitOffset += bits;
            return value;
        }
        static double Decode(uint value, int bits, double minimum, double maximum)
        {
            double limit = bits == 32 ? uint.MaxValue : (1u << bits) - 1u;
            return minimum + value / limit * (maximum - minimum);
        }
        Color Convert(double[] components) =>
            function is null ? colorSpace.Convert(components) : function(components[0]);
        static void AddCoonsInteriorPoints(Point[] source)
        {
            source[12] = Combine(source[0], -4, source[1], 6, source[11], 6,
                source[3], -2, source[9], -2, source[8], 3, source[4], 3, source[6], -1);
            source[13] = Combine(source[3], -4, source[2], 6, source[4], 6,
                source[0], -2, source[6], -2, source[7], 3, source[11], 3, source[9], -1);
            source[15] = Combine(source[9], -4, source[8], 6, source[10], 6,
                source[6], -2, source[0], -2, source[1], 3, source[5], 3, source[3], -1);
            source[14] = Combine(source[6], -4, source[7], 6, source[5], 6,
                source[9], -2, source[3], -2, source[2], 3, source[10], 3, source[0], -1);

            static Point Combine(Point a, double aw, Point b, double bw,
                Point c, double cw, Point d, double dw, Point e, double ew,
                Point f, double fw, Point g, double gw, Point h, double hw) =>
                new((a.X * aw + b.X * bw + c.X * cw + d.X * dw + e.X * ew
                    + f.X * fw + g.X * gw + h.X * hw) / 9,
                    (a.Y * aw + b.Y * bw + c.Y * cw + d.Y * dw + e.Y * ew
                    + f.Y * fw + g.Y * gw + h.Y * hw) / 9);
        }
        void RenderPatch(Point[] source, double[][] colors)
        {
            // The mesh copies each triangle's values as it is added, so the sample buffers are
            // reused from patch to patch.
            grid[0, 0] = source[0]; grid[0, 1] = source[1]; grid[0, 2] = source[2]; grid[0, 3] = source[3];
            grid[1, 0] = source[11]; grid[1, 1] = source[12]; grid[1, 2] = source[13]; grid[1, 3] = source[4];
            grid[2, 0] = source[10]; grid[2, 1] = source[15]; grid[2, 2] = source[14]; grid[2, 3] = source[5];
            grid[3, 0] = source[9]; grid[3, 1] = source[8]; grid[3, 2] = source[7]; grid[3, 3] = source[6];
            for (int row = 0; row <= divisions; row++)
                for (int column = 0; column <= divisions; column++)
                {
                    double u = column / (double)divisions;
                    double v = row / (double)divisions;
                    sampledPoints[row, column] = BezierSurface(grid, bernstein[column], bernstein[row]);
                    Bilinear(colors, u, v, sampledValues[row, column]);
                }
            for (int row = 0; row < divisions; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int column = 0; column < divisions; column++)
                {
                    coverage.Add(sampledPoints[row, column], sampledValues[row, column],
                        sampledPoints[row, column + 1], sampledValues[row, column + 1],
                        sampledPoints[row + 1, column + 1], sampledValues[row + 1, column + 1]);
                    coverage.Add(sampledPoints[row, column], sampledValues[row, column],
                        sampledPoints[row + 1, column + 1], sampledValues[row + 1, column + 1],
                        sampledPoints[row + 1, column], sampledValues[row + 1, column]);
                }
            }
        }
        static Point BezierSurface(Point[,] points, double[] bu, double[] bv)
        {
            double x = 0, y = 0;
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                {
                    double weight = bu[column] * bv[row];
                    x += points[row, column].X * weight;
                    y += points[row, column].Y * weight;
                }
            return new Point(x, y);
        }
        static double[] Bernstein(double value)
        {
            double inverse = 1 - value;
            return [inverse * inverse * inverse, 3 * value * inverse * inverse,
                3 * value * value * inverse, value * value * value];
        }
        static void Bilinear(double[][] values, double u, double v, double[] result)
        {
            for (int component = 0; component < result.Length; component++)
                result[component] = values[0][component] * (1 - u) * (1 - v)
                    + values[1][component] * u * (1 - v)
                    + values[2][component] * u * v
                    + values[3][component] * (1 - u) * v;
        }
    }

    private bool RenderRadialShading(PdfDictionary shading, PdfDictionary resources,
        GraphicsState state, RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, HashSet<string>? diagnostics, CancellationToken cancellationToken)
    {
        if (!shading.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
            throw new FormatException("A radial shading color space is missing.");
        ImageColorSpace colorSpace = ReadColorSpace(colorSpaceValue, resources, 0, diagnostics: diagnostics, intent: state.RenderingIntent)
            .ForDestination(target, state.BlackPointCompensation, diagnostics);
        if (target.PreciseRgb is not null
            && (colorSpace.Components is not (1 or 3) || colorSpace.Profile is not null
                || colorSpace.Converter is not null || colorSpace.MultiConverter is not null
                || colorSpace.Palette is not null || colorSpace.HasIccSource))
            throw new NotSupportedException("This high-precision shading color space is not implemented.");
        if (!shading.TryGetValue(Name("Coords"), out PdfObject? coordinatesValue))
            throw new FormatException("A radial shading coordinate array is missing.");
        PdfArray coordinates = ResolveArray(coordinatesValue, 6,
            "Radial shading coordinate array");
        double x0 = Number(Resolve(coordinates[0]));
        double y0 = Number(Resolve(coordinates[1]));
        double r0 = Number(Resolve(coordinates[2]));
        double x1 = Number(Resolve(coordinates[3]));
        double y1 = Number(Resolve(coordinates[4]));
        double r1 = Number(Resolve(coordinates[5]));
        if (new[] { x0, y0, r0, x1, y1, r1 }.Any(value => !double.IsFinite(value))
            || r0 < 0 || r1 < 0 || x0 == x1 && y0 == y1 && r0 == r1)
            throw new FormatException("A radial shading geometry is invalid.");
        if (!shading.TryGetValue(Name("Function"), out PdfObject? functionValue))
            throw new FormatException("A radial shading function is missing.");
        if (target.PreciseRgb is not null
            && (Resolve(functionValue) is not PdfDictionary preciseFunction
                || !preciseFunction.TryGetValue(Name("FunctionType"), out PdfObject? preciseType)
                || Resolve(preciseType) is not PdfInteger { Value: 2 }))
            throw new NotSupportedException("This high-precision shading function is not implemented.");
        Func<double, Color> function = ReadColorFunction(
            functionValue, colorSpace, "radial shading function");
        double[] domain = shading.TryGetValue(Name("Domain"), out PdfObject? domainValue)
            ? [.. ResolveArray(domainValue, 2, "Radial shading domain").Select(item => Number(Resolve(item)))]
            : [0, 1];
        if (domain.Any(value => !double.IsFinite(value)) || domain[0] >= domain[1])
            throw new FormatException("A radial shading domain is invalid.");
        bool extendStart = false, extendEnd = false;
        if (shading.TryGetValue(Name("Extend"), out PdfObject? extendValue))
        {
            PdfArray extend = ResolveArray(extendValue, 2, "Radial shading extension array");
            extendStart = Resolve(extend[0]) is PdfBoolean { Value: true };
            extendEnd = Resolve(extend[1]) is PdfBoolean { Value: true };
        }
        Point[]? bounds = ReadShadingBounds(shading, state, "Radial");
        if (!state.Transform.TryInverse(out Matrix inverse)) return true;
        double centerX = x1 - x0, centerY = y1 - y0, radius = r1 - r0;
        (int left, int top, int right, int bottom) = GetRasterBounds(
            state.Clips, bounds, targetWidth, targetHeight, scaleX, scaleY);
        state = state with { GraphicsSoftMask = state.GraphicsSoftMask?.ForBounds(left, top, right, bottom) };
        Point[][]? boundsPolygons = bounds is null ? null : [bounds];
        Matrix transform = state.Transform;
        double transformScale = Math.Max(
            Math.Sqrt(transform.A * transform.A + transform.B * transform.B),
            Math.Sqrt(transform.C * transform.C + transform.D * transform.D));
        double extentPixels = (Math.Sqrt(centerX * centerX + centerY * centerY) + Math.Abs(radius))
            * transformScale * Math.Max(scaleX, scaleY);
        var colors = new ShadingColorTable(function, domain[0], domain[1], extentPixels,
            target.HasProfile || target.PreciseRgb is not null);
        for (int y = top; y < bottom; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = left; x < right; x++)
            {
                double pageX = (x + 0.5) / scaleX;
                double pageY = (targetHeight - y - 0.5) / scaleY;
                double clipAlpha = ClipAlpha(state.Clips, x, y);
                if (clipAlpha <= 0) continue;
                if (boundsPolygons is not null && !Contains(boundsPolygons, false, pageX, pageY)) continue;
                Point point = inverse.Apply(pageX, pageY);
                double relativeX = x0 - point.X, relativeY = y0 - point.Y;
                double a = centerX * centerX + centerY * centerY - radius * radius;
                double b = 2 * (relativeX * centerX + relativeY * centerY - r0 * radius);
                double c = relativeX * relativeX + relativeY * relativeY - r0 * r0;
                if (!TryRadialParameter(a, b, c, r0, radius,
                    extendStart, extendEnd, out double unit)) continue;
                unit = Math.Clamp(unit, 0, 1);
                double input = domain[0] + unit * (domain[1] - domain[0]);
                Color color = OverprintColor(colors.At(input), colorSpace,
                    state.FillOverprint, 0);
                SetPixel(target, targetWidth, x, y, color, state.FillAlpha * clipAlpha,
                    state.BlendMode, state.GraphicsSoftMask, state.Knockout,
                    shape: clipAlpha, alphaIsShape: state.AlphaIsShape);
            }
        }
        return true;
    }

    private static bool TryRadialParameter(double a, double b, double c,
        double startRadius, double radiusChange, bool extendStart, bool extendEnd,
        out double parameter)
    {
        Span<double> roots = stackalloc double[2];
        int count;
        if (Math.Abs(a) < 1e-12)
        {
            if (Math.Abs(b) < 1e-12)
            {
                parameter = 0;
                return false;
            }
            roots[0] = -c / b;
            count = 1;
        }
        else
        {
            double discriminant = b * b - 4 * a * c;
            if (discriminant < 0)
            {
                parameter = 0;
                return false;
            }
            double squareRoot = Math.Sqrt(discriminant);
            roots[0] = (-b - squareRoot) / (2 * a);
            roots[1] = (-b + squareRoot) / (2 * a);
            count = 2;
        }
        parameter = double.NaN;
        for (int index = 0; index < count; index++)
        {
            double candidate = roots[index];
            if (startRadius + candidate * radiusChange < 0) continue;
            bool paintable = candidate is >= 0 and <= 1
                || candidate < 0 && extendStart || candidate > 1 && extendEnd;
            if (!paintable) continue;
            // ISO 32000-2 8.7.4.5.4: circles paint in increasing s, so the larger s is on top.
            if (double.IsNaN(parameter) || candidate > parameter)
                parameter = candidate;
        }
        return !double.IsNaN(parameter);
    }

    private Point[]? ReadShadingBounds(
        PdfDictionary shading, GraphicsState state, string description)
    {
        if (!shading.TryGetValue(Name("BBox"), out PdfObject? boundsValue)) return null;
        PdfArray box = ResolveArray(boundsValue, 4, $"{description} shading bounding box");
        double left = Number(Resolve(box[0])), bottom = Number(Resolve(box[1]));
        double right = Number(Resolve(box[2])), top = Number(Resolve(box[3]));
        if (!double.IsFinite(left) || !double.IsFinite(bottom)
            || !double.IsFinite(right) || !double.IsFinite(top)
            || right <= left || top <= bottom)
            throw new FormatException($"A {description.ToLowerInvariant()} shading bounding box is invalid.");
        return
        [
            state.Transform.Apply(left, bottom), state.Transform.Apply(right, bottom),
            state.Transform.Apply(right, top), state.Transform.Apply(left, top)
        ];
    }

    private double[] ReadFunctionArray(PdfDictionary dictionary, string key, int count,
        bool required, double[] defaultValues)
    {
        if (!dictionary.TryGetValue(Name(key), out PdfObject? value))
        {
            if (required) throw new FormatException($"A Separation tint-transform /{key} array is missing.");
            return defaultValues;
        }
        PdfArray array = ResolveArray(value, count, $"Separation tint-transform /{key} array");
        return [.. array.Select(item => Number(Resolve(item)))];
    }

    private SoftMask? ReadSoftMask(PdfDictionary dictionary, PdfDictionary resources,
        HashSet<string>? diagnostics,
        Matrix transform, double scaleX, double scaleY, CancellationToken cancellationToken,
        bool precise = false)
    {
        if (!dictionary.TryGetValue(Name("SMask"), out PdfObject? value)) return null;
        PdfObject resolved = Resolve(value);
        if (resolved is PdfName name && name.ValueAsLatin1() == "None") return null;
        if (resolved is not PdfStream stream
            || NameValue(stream.Dictionary, "Subtype") != "Image"
            || stream.Dictionary.ContainsKey(Name("Mask"))
            || stream.Dictionary.ContainsKey(Name("SMask")))
            throw new NotSupportedException();
        if (!stream.Dictionary.TryGetValue(Name("ColorSpace"), out PdfObject? colorSpaceValue))
            throw new NotSupportedException();
        PdfObject maskSpace = Resolve(colorSpaceValue);
        if (maskSpace is not PdfName gray || gray.ValueAsLatin1() != "DeviceGray")
        {
            if (precise || !_document.UsesCompatibilityRecovery
                || maskSpace is not PdfArray { Count: >= 2 } array
                || Resolve(array[0]) is not PdfName kind
                || kind.ValueAsLatin1() is not ("CalGray" or "ICCBased"))
                throw new NotSupportedException();
            ImageColorSpace colorSpace = ReadColorSpace(maskSpace, resources, 0, diagnostics: diagnostics);
            if (colorSpace.Components != 1 || colorSpace.Palette is not null)
                throw new NotSupportedException();
            diagnostics?.Add("A non-DeviceGray image soft mask was interpreted as raw opacity samples during compatibility recovery.");
        }
        int bits = PositiveInteger(stream.Dictionary, "BitsPerComponent");
        if (bits is not (1 or 2 or 4 or 8 or 16)) throw new NotSupportedException();
        int width = PositiveInteger(stream.Dictionary, "Width");
        int height = PositiveInteger(stream.Dictionary, "Height");
        if (precise && (bits is not (1 or 8 or 16)
            || stream.Dictionary.TryGetValue(Name("ImageMask"), out PdfObject? stencil)
                && Resolve(stencil) is PdfBoolean { Value: true }))
            throw new NotSupportedException("This high-precision image soft mask is not implemented.");
        double deviceWidth = Math.Sqrt(Math.Pow(transform.A * scaleX, 2)
            + Math.Pow(transform.B * scaleY, 2));
        double deviceHeight = Math.Sqrt(Math.Pow(transform.C * scaleX, 2)
            + Math.Pow(transform.D * scaleY, 2));
        int reducedWidth = (int)Math.Clamp(Math.Ceiling(deviceWidth * 2), 1, width);
        int reducedHeight = (int)Math.Clamp(Math.Ceiling(deviceHeight * 2), 1, height);
        if (precise || reducedWidth == width && reducedHeight == height)
        {
            DecodedImage full = _imageCache.GetOrAdd(new ImageCacheKey(stream, -3), _ => DecodeMask());
            if (precise && (!double.IsFinite(full.MaskDecodeStart) || !double.IsFinite(full.MaskDecodeEnd)
                || full.MaskDecodeStart is < 0 or > 1 || full.MaskDecodeEnd is < 0 or > 1))
                throw new NotSupportedException("This high-precision image soft-mask Decode is not implemented.");
            return new SoftMask(full.Samples, full.Width, full.Height,
                full.MaskBits, full.MaskDecodeStart, full.MaskDecodeEnd);
        }
        while ((long)reducedWidth * reducedHeight > 4_000_000)
        {
            reducedWidth = Math.Max(1, reducedWidth / 2);
            reducedHeight = Math.Max(1, reducedHeight / 2);
        }
        DecodedImage reduced = _imageCache.GetOrAdd(
            new ImageCacheKey(stream, -5, reducedWidth, reducedHeight), _ => ReduceMask());
        return new SoftMask(reduced.Samples, reduced.Width, reduced.Height);

        DecodedImage ReduceMask()
        {
            // A full mask decoded solely for reduction is temporary. If an earlier large
            // render already cached it, reuse that entry without retaining another copy.
            DecodedImage full = _imageCache.TryGet(new ImageCacheKey(stream, -3), out DecodedImage cached)
                ? cached : DecodeMask();
            var mask = new SoftMask(full.Samples, full.Width, full.Height,
                full.MaskBits, full.MaskDecodeStart, full.MaskDecodeEnd);
            var samples = new byte[checked(reducedWidth * reducedHeight)];
            ForEachRow(0, reducedHeight, (long)width * height,
                ReduceRows, null, cancellationToken);
            return new DecodedImage(samples, reducedWidth, reducedHeight);

            void ReduceRows(int rowStart, int rowEnd)
            {
                for (int y = rowStart; y < rowEnd; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int startY = (int)((long)y * height / reducedHeight);
                    int endY = (int)((long)(y + 1) * height / reducedHeight);
                    for (int x = 0; x < reducedWidth; x++)
                    {
                        int startX = (int)((long)x * width / reducedWidth);
                        int endX = (int)((long)(x + 1) * width / reducedWidth);
                        long sum = 0;
                        for (int sourceY = startY; sourceY < endY; sourceY++)
                            sum += mask.SumRow(startX, endX, sourceY);
                        long count = (long)(endX - startX) * (endY - startY);
                        samples[y * reducedWidth + x] = (byte)((sum + count / 2) / count);
                    }
                }
            }
        }

        DecodedImage DecodeMask()
        {
            int expected = RawImageLayout(width, height, 1, bits, out _);
            double decodeStart = 0, decodeEnd = 1;
            if (stream.Dictionary.TryGetValue(Name("Decode"), out PdfObject? decodeValue))
            {
                PdfArray decode = ResolveArray(decodeValue, 2, "Image soft-mask decode array");
                decodeStart = Number(Resolve(decode[0]));
                decodeEnd = Number(Resolve(decode[1]));
            }
            byte[] packed = DecodeMaskSamples(stream, expected, decodeStart, decodeEnd,
                "Image soft-mask sample data has an invalid length.", diagnostics);
            return new DecodedImage(packed, width, height, MaskBits: bits,
                MaskDecodeStart: decodeStart, MaskDecodeEnd: decodeEnd);
        }
    }

    private SoftMask ReadExplicitImageMask(PdfStream stream)
    {
        bool declaredMask = stream.Dictionary.TryGetValue(
                Name("ImageMask"), out PdfObject? maskValue)
            && Resolve(maskValue) is PdfBoolean { Value: true };
        bool recoveredGrayMask = _document.UsesCompatibilityRecovery
            && !stream.Dictionary.ContainsKey(Name("ImageMask"))
            && NameValue(stream.Dictionary, "ColorSpace") == "DeviceGray"
            && stream.Dictionary.TryGetValue(Name("BitsPerComponent"), out PdfObject? bitsValue)
            && Resolve(bitsValue) is PdfInteger { Value: 1 };
        if (NameValue(stream.Dictionary, "Subtype") != "Image"
            || !(declaredMask || recoveredGrayMask)
            || stream.Dictionary.ContainsKey(Name("Mask"))
            || stream.Dictionary.ContainsKey(Name("SMask")))
            throw new NotSupportedException();
        int width = PositiveInteger(stream.Dictionary, "Width");
        int height = PositiveInteger(stream.Dictionary, "Height");
        DecodedImage decodedImage = _imageCache.GetOrAdd(
            new ImageCacheKey(stream, -4), _ => DecodeMask());
        return new SoftMask(decodedImage.Samples, decodedImage.Width, decodedImage.Height,
            decodedImage.MaskBits, decodedImage.MaskDecodeStart, decodedImage.MaskDecodeEnd);

        DecodedImage DecodeMask()
        {
            int expected = RawImageLayout(width, height, 1, 1, out _);
            bool paintsOne = recoveredGrayMask || StencilPaintsOne(stream.Dictionary);
            double decodeStart = paintsOne ? 0 : 1, decodeEnd = paintsOne ? 1 : 0;
            byte[] packed = DecodeMaskSamples(stream, expected, decodeStart, decodeEnd,
                "Image mask sample data has an invalid length.", diagnostics: null);
            return new DecodedImage(packed, width, height, MaskBits: 1,
                MaskDecodeStart: decodeStart, MaskDecodeEnd: decodeEnd);
        }
    }

    // Damaged CAD and scanner exports often carry mask streams a few bytes off. During
    // compatibility recovery, trim extra samples and treat missing ones as opaque so the
    // image stays visible instead of the whole page failing to render.
    private byte[] DecodeMaskSamples(PdfStream stream, int expected, double decodeStart,
        double decodeEnd, string invalidLengthMessage, HashSet<string>? diagnostics)
    {
        if (!_document.UsesCompatibilityRecovery)
        {
            byte[] exact = _document.DecodeStream(stream, expected);
            return exact.Length == expected ? exact : throw new FormatException(invalidLengthMessage);
        }
        byte[] packed = _document.DecodeImageSamples(stream,
            Math.Max(expected, PdfStreamDecoder.DefaultMaximumDecodedBytes), expected);
        if (packed.Length > expected) return packed[..expected];
        if (packed.Length == expected) return packed;
        var padded = new byte[expected];
        packed.CopyTo(padded, 0);
        padded.AsSpan(packed.Length).Fill(decodeEnd >= decodeStart ? (byte)0xFF : (byte)0x00);
        diagnostics?.Add("An image mask was missing sample data; the missing area was treated as opaque.");
        return padded;
    }

    private bool StencilPaintsOne(PdfDictionary dictionary)
    {
        if (!dictionary.TryGetValue(Name("Decode"), out PdfObject? value)) return false;
        PdfArray decode = ResolveArray(value, 2, "Image-mask decode array");
        return Number(Resolve(decode[0])) > Number(Resolve(decode[1]));
    }

    private double[] ReadImageDecode(
        PdfDictionary dictionary, ImageColorSpace colorSpace, bool imageMask)
    {
        if (imageMask) return [];
        if (!dictionary.TryGetValue(Name("Decode"), out PdfObject? value))
            return colorSpace.DefaultDecode ?? [.. Enumerable.Repeat(element,
                colorSpace.Components).SelectMany(pair => pair)];
        PdfArray array = ResolveArray(value, colorSpace.Components * 2, "Image decode array");
        return [.. array.Select(item => Number(Resolve(item)))];
    }

    /// <summary>
    /// Returns a copy of packed Indexed samples with the image Decode array applied, so each
    /// sample is the palette index ISO 32000-2 8.9.5.2 specifies: Dmin + raw * (Dmax - Dmin) /
    /// (2^bits - 1), rounded and clamped to the palette. Returns null for the identity mapping.
    /// The source array may be shared with the decoded-image cache and is never modified.
    /// </summary>
    internal static byte[]? RemapIndexedSamples(byte[] samples, int width, int height, int bits,
        double[] decode, int paletteLength)
    {
        if (decode.Length < 2 || paletteLength < 1) return null;
        int maximum = (1 << bits) - 1;
        var lookup = new byte[maximum + 1];
        bool identity = true;
        for (int raw = 0; raw <= maximum; raw++)
        {
            double mapped = decode[0] + raw * (decode[1] - decode[0]) / maximum;
            int index = double.IsFinite(mapped)
                ? Math.Clamp((int)Math.Round(mapped, MidpointRounding.AwayFromZero), 0,
                    Math.Min(paletteLength - 1, maximum))
                : 0;
            lookup[raw] = (byte)index;
            identity &= index == raw;
        }
        if (identity) return null;
        var result = new byte[samples.Length];
        if (bits == 8)
        {
            for (int index = 0; index < samples.Length; index++)
                result[index] = lookup[samples[index]];
            return result;
        }
        int rowBytes = (width * bits + 7) / 8;
        int perByte = 8 / bits;
        for (int row = 0; row < height; row++)
        {
            int rowStart = row * rowBytes;
            if (rowStart + rowBytes > samples.Length) break;
            for (int column = 0; column < width; column++)
            {
                int byteIndex = rowStart + column / perByte;
                int shift = 8 - bits * (column % perByte + 1);
                int raw = (samples[byteIndex] >> shift) & maximum;
                result[byteIndex] |= (byte)(lookup[raw] << shift);
            }
        }
        return result;
    }

    private static bool ImageMayReachTarget(Matrix transform, IReadOnlyList<ClipRegion> clips,
        int width, int height, double scaleX, double scaleY)
    {
        if (!transform.TryInverse(out _)) return false;
        Point a = transform.Apply(0, 0), b = transform.Apply(1, 0);
        Point c = transform.Apply(0, 1), d = transform.Apply(1, 1);
        double left = Math.Max(0, Math.Floor(Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)) * scaleX));
        double right = Math.Min(width, Math.Ceiling(Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) * scaleX));
        double top = Math.Max(0, height - Math.Ceiling(Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) * scaleY));
        double bottom = Math.Min(height, height - Math.Floor(Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)) * scaleY));
        // Coverage-mask bounds also enclose every antialiased edge pixel.
        foreach (ClipRegion clip in clips)
        {
            left = Math.Max(left, clip.Mask.Left);
            top = Math.Max(top, clip.Mask.Top);
            right = Math.Min(right, clip.Mask.Right);
            bottom = Math.Min(bottom, clip.Mask.Bottom);
        }
        return right > left && bottom > top;
    }

    private static void PaintImage(RasterSurface target, int targetWidth, int targetHeight,
        double scaleX, double scaleY, Matrix transform, byte[] samples,
        int sourceWidth, int sourceHeight, int components, int bits,
        IReadOnlyList<ClipRegion> clips, bool imageMask, bool stencilPaintsOne,
        SoftMask? softMask, double[] decode, int[]? colorKeyMask,
        ImageColorSpace colorSpace, Color stencilColor, double stencilAlpha,
        RendererBlendMode blendMode,
        double[]? preblendMatte, GraphicsSoftMask? graphicsSoftMask,
        KnockoutState? knockout, bool overprint, bool alphaIsShape, bool explicitMask,
        bool jpeg2000, bool interpolate, CancellationToken cancellationToken)
    {
        if (imageMask ? stencilColor.DoesNotPaint : colorSpace.DoesNotPaint) return;
        // Zero opacity on a plain RGB surface changes nothing outside a knockout group.
        if (stencilAlpha <= 0 && knockout is null && target.GroupShape is null
            && target.Ink is null && target.RgbProfile is null) return;
        bool deviceCmykImage = colorSpace.IsDeviceCmyk || colorSpace.PaletteBase?.IsDeviceCmyk == true;
        bool preserveProcessColorImageSpots = !imageMask && overprint && target.Ink is not null
            && target.HasSpotPlates && (colorSpace is { Components: 1 or 3, Palette: null, RegistrationColor: false }
                || colorSpace is { Components: 4, IsIccBased: true, Palette: null }
                || colorSpace.PaletteBase is { Components: 3, RegistrationColor: false }
                || colorSpace.PaletteBase is { Components: 4, IsIccBased: true })
            && !colorSpace.HasProcessColorants && !colorSpace.ContainsSpotColorants;
        colorSpace = colorSpace.ForDestination(target);
        Point[] corners =
        [
            transform.Apply(0, 0), transform.Apply(1, 0),
            transform.Apply(0, 1), transform.Apply(1, 1)
        ];
        double fullLeft = Math.Floor(corners.Min(p => p.X) * scaleX);
        double fullRight = Math.Ceiling(corners.Max(p => p.X) * scaleX);
        double fullBottom = Math.Floor(corners.Min(p => p.Y) * scaleY);
        double fullTop = Math.Ceiling(corners.Max(p => p.Y) * scaleY);
        int left = Math.Clamp((int)fullLeft, 0, targetWidth);
        int right = Math.Clamp((int)fullRight, 0, targetWidth);
        int top = Math.Clamp(targetHeight - (int)fullTop, 0, targetHeight);
        int bottom = Math.Clamp(targetHeight - (int)fullBottom, 0, targetHeight);
        if (!transform.TryInverse(out Matrix inverse)) return;
        // Enlarged continuous-tone images are smoothed, as 1.8 and most viewers show them, from
        // any enlargement until the image covers about eight pixels per sample, where 1.8 (in its
        // own integer arithmetic) and Poppler
        // stop smoothing: images enlarged that far are swatches, QR codes and pixel art whose
        // hard edges are the content. 1-bit images and image masks stay crisp for the same
        // reason. An explicit /Interpolate true is honored at any enlargement.
        double sampleStepX = Math.Sqrt(Math.Pow(inverse.A * sourceWidth, 2)
            + Math.Pow(inverse.B * sourceHeight, 2)) / scaleX;
        double sampleStepY = Math.Sqrt(Math.Pow(inverse.C * sourceWidth, 2)
            + Math.Pow(inverse.D * sourceHeight, 2)) / scaleY;
        static long DeviceLength(double x, double y)
        {
            double length = Math.Ceiling(Math.Sqrt(x * x + y * y) - 1e-9);
            return double.IsFinite(length) ? (long)Math.Clamp(length, 1, int.MaxValue) : int.MaxValue;
        }
        long deviceWidth = DeviceLength(transform.A * scaleX, transform.B * scaleY);
        long deviceHeight = DeviceLength(transform.C * scaleX, transform.D * scaleY);
        bool smoothImage = !imageMask && double.IsFinite(sampleStepX) && double.IsFinite(sampleStepY)
            && (interpolate ? Math.Max(sampleStepX, sampleStepY) <= 1 && Math.Min(sampleStepX, sampleStepY) < 1
                : bits != 1 && Math.Max(sampleStepX, sampleStepY) <= 1 && Math.Min(sampleStepX, sampleStepY) < 1
                    && deviceHeight / 8 < (long)sourceWidth * sourceHeight / deviceWidth);
        // Images the device path below does not smooth are smoothed from the converted plane,
        // which holds every source sample only up to its size limit. A larger 8-bit gray or RGB
        // image would be averaged down to fit first, so it keeps the full-resolution copies that
        // read every sample. The sampled copies of larger images read the plane's reduced grid,
        // so they gain nothing over smoothing from the plane and stay closed to smoothed images.
        bool smoothThroughPlane = smoothImage && (long)sourceWidth * sourceHeight <= MaximumImagePlaneCells;
        // A rectangular clip is fully applied by shrinking the painted bounds, so it does not
        // disqualify the direct paths; only antialiased clip masks need per-pixel coverage.
        // The plane resolution below still derives from the unclipped bounds so clipping
        // never changes which source samples are chosen.
        // Antialiased clip masks still bound the paint: every pixel outside a mask's bounds
        // has zero coverage and would be skipped, so the bounds shrink for them as well.
        bool rectangularClips = true;
        int paintLeft = left, paintTop = top, paintRight = right, paintBottom = bottom;
        foreach (ClipRegion clip in clips)
        {
            if (clip.Mask.Coverage is not null) rectangularClips = false;
            paintLeft = Math.Max(paintLeft, clip.Mask.Left);
            paintTop = Math.Max(paintTop, clip.Mask.Top);
            paintRight = Math.Min(paintRight, clip.Mask.Right);
            paintBottom = Math.Min(paintBottom, clip.Mask.Bottom);
        }
        if (paintRight <= paintLeft || paintBottom <= paintTop) return;
        graphicsSoftMask = graphicsSoftMask?.ForBounds(paintLeft, paintTop, paintRight, paintBottom);
        int rowBytes = (sourceWidth * components * bits + 7) / 8;
        if (target.PreciseRgb is not null)
        {
            if (colorKeyMask is null
                && preblendMatte is null && knockout is null && !overprint && !jpeg2000 && !alphaIsShape
                && TryPaintPreciseReducedImage(target, targetWidth, targetHeight, scaleX, scaleY,
                    inverse, samples, rowBytes, sourceWidth, sourceHeight, components, bits, decode,
                    colorSpace, imageMask, stencilColor, stencilPaintsOne, softMask, explicitMask, smoothImage,
                    stencilAlpha, blendMode, clips, corners,
                    paintLeft, paintTop, paintRight, paintBottom, graphicsSoftMask, cancellationToken)) return;
            bool naturalSamples = Math.Abs(sampleStepX - 1) <= 1e-9
                && Math.Abs(sampleStepY - 1) <= 1e-9;
            bool assumedCmyk = colorSpace is { Components: 4, IsDeviceCmyk: true, Profile: null,
                IsIccBased: false, HasIccSource: false, IsDefault: false, BlackPointCompensationEnabled: false }
                && target.PreciseCmyk is { } working && colorSpace.Converter == working.Convert;
            bool preciseCmyk = (colorSpace.IsIccBased || colorSpace.IsDeviceCmyk)
                && colorSpace is { ComponentRange: null,
                Profile: PdfIccProfileTransform { IsLutBased: true, IsLabInput: false,
                    Components: 4, RenderingIntent: 1, ForwardTableSignature: "A2B1" } }
                && colorSpace.Intent == 1 && !colorSpace.BlackPointCompensationEnabled;
            bool preciseIcc = preciseCmyk || colorSpace is { IsIccBased: true, ComponentRange: null,
                Profile: PdfIccProfileTransform { IsLutBased: false, IsLabInput: false,
                    Components: 1 or 3, RenderingIntent: 1 } }
                && colorSpace.Intent == 1 && !colorSpace.BlackPointCompensationEnabled;
            bool preciseCalGray = colorSpace is { IsZeroBlackCalGray: true, Components: 1,
                Profile: PdfCalibratedColorTransform { Components: 1 }, Converter: not null,
                ComponentRange: null, IsIccBased: false, HasIccSource: false, IsDefault: false,
                HasSpotColorants: false, Intent: 1, BlackPointCompensationEnabled: false };
            bool areaSamples = inverse.B == 0 && inverse.C == 0
                && sampleStepX > 1 && sampleStepY > 1
                && Math.Abs(sampleStepX - Math.Round(sampleStepX)) <= 1e-9
                && Math.Abs(sampleStepY - Math.Round(sampleStepY)) <= 1e-9;
            bool fractionalImageEdges = inverse.B == 0 && inverse.C == 0
                && sampleStepX <= 1 && sampleStepY <= 1
                && colorKeyMask is null && preblendMatte is null
                && (preciseCalGray && softMask is null || colorSpace is { Components: 1 or 3, Profile: null, Converter: null,
                    MultiConverter: null, Palette: null, IsIccBased: false, HasIccSource: false,
                    IsDefault: false, ComponentRange: null, HasSpotColorants: false,
                    BlackPointCompensationEnabled: false });
            if (imageMask || explicitMask
                || preblendMatte is not null && (softMask is null || preblendMatte.Length != components
                    || preblendMatte.Any(value => !double.IsFinite(value) || value < 0 || value > 1))
                || softMask is not null && (smoothImage || areaSamples || softMask.Bits is not (8 or 16)
                    || softMask.Width != sourceWidth || softMask.Height != sourceHeight)
                || colorKeyMask is not null && (smoothImage || areaSamples)
                || knockout is not null || overprint || jpeg2000
                || colorSpace.Profile is not null && !preciseIcc && !preciseCalGray
                || colorSpace.Converter is not null && !assumedCmyk && !preciseCalGray
                || colorSpace.MultiConverter is not null || colorSpace.Palette is not null
                || colorSpace.HasIccSource && !preciseIcc || components is not (1 or 3) && !preciseCmyk && !assumedCmyk
                || assumedCmyk && (inverse.B != 0 || inverse.C != 0)
                || bits is not (8 or 16) || preciseCmyk && (smoothImage
                    || !naturalSamples && (sampleStepX > 1 || sampleStepY > 1))
                || preciseIcc && (!naturalSamples && !areaSamples && (sampleStepX > 1 || sampleStepY > 1)
                    || inverse.B != 0 || inverse.C != 0
                    || softMask is not null && (preciseCmyk || !naturalSamples || colorSpace.IsDefault
                        || decode.Length != components * 2 || decode.Where((value, index) => value != index % 2).Any())
                    || colorKeyMask is not null || preblendMatte is not null)
                || preciseCalGray && (!naturalSamples && (sampleStepX > 1 || sampleStepY > 1)
                    || inverse.B != 0 || inverse.C != 0
                    || preblendMatte is not null && !naturalSamples
                    || decode.Length != 2 || !(decode[0] == 0 && decode[1] == 1
                        || naturalSamples && decode[0] == 1 && decode[1] == 0))
                || !naturalSamples && (inverse.B != 0 || inverse.C != 0
                    || (sampleStepX > 1 || sampleStepY > 1) && !areaSamples)
                || (smoothImage || areaSamples) && decode.Any(value => !double.IsFinite(value) || value < 0 || value > 1)
                || !fractionalImageEdges && corners.Any(point => Math.Abs(point.X * scaleX - Math.Round(point.X * scaleX)) > 1e-9
                    || Math.Abs(point.Y * scaleY - Math.Round(point.Y * scaleY)) > 1e-9))
                throw new NotSupportedException("This high-precision image paint is not implemented.");
            PaintPreciseImage(target, targetWidth, targetHeight, scaleX, scaleY, inverse,
                samples, rowBytes, sourceWidth, sourceHeight, components, bits, decode, colorSpace,
                stencilAlpha, blendMode, clips, paintLeft, paintTop, paintRight, paintBottom,
                smoothImage, areaSamples ? (int)Math.Round(sampleStepX) : 1,
                areaSamples ? (int)Math.Round(sampleStepY) : 1, colorKeyMask, softMask, graphicsSoftMask, preblendMatte,
                fractionalImageEdges, corners.Min(point => point.X) * scaleX,
                corners.Max(point => point.X) * scaleX,
                targetHeight - corners.Max(point => point.Y) * scaleY,
                targetHeight - corners.Min(point => point.Y) * scaleY, cancellationToken);
            return;
        }
        if (smoothImage && colorKeyMask is null && preblendMatte is null
            && TryPaintInterpolatedDeviceImage(target, targetWidth, targetHeight, scaleX, scaleY,
                inverse, samples, sourceWidth, sourceHeight, components, bits, decode,
                colorSpace, softMask, clips, stencilAlpha, blendMode, graphicsSoftMask,
                knockout, alphaIsShape, paintLeft, paintTop, paintRight, paintBottom,
                cancellationToken)) return;
        // Page bounds can clip one source column from an otherwise native-sized bitmap.
        // Copy aligned packed pixels directly so the clip does not rescale the other columns.
        bool directBitonal = target.Ink is null && target.RgbProfile is null
            && target.GroupAlpha is null && target.GroupShape is null
            && !target.HasRgbSpotShadow && !imageMask && bits == 1 && components == 1
            && sourceWidth >= 512 && sourceHeight >= 512
            && sourceWidth >= right - left && sourceWidth <= right - left + 1
            && sourceHeight == bottom - top && fullLeft == left
            && targetHeight - fullTop == top
            && Math.Abs(fullRight - fullLeft - sourceWidth) < .01
            && Math.Abs(fullTop - fullBottom - sourceHeight) < .01
            && Math.Abs(corners[0].X * scaleX - left) < .01
            && Math.Abs(targetHeight - corners[2].Y * scaleY - top) < .01
            && inverse.B == 0 && inverse.C == 0
            && softMask is null && colorKeyMask is null && rectangularClips
            && graphicsSoftMask is null && knockout is null && preblendMatte is null
            && colorSpace.Palette is null && colorSpace.Converter is null
            && colorSpace.Profile is null && colorSpace.ComponentRange is null
            && colorSpace.MultiConverter is null && decode is [0, 1]
            && samples.Length >= (long)rowBytes * sourceHeight && stencilAlpha == 1
            && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
        if (directBitonal)
        {
            byte[] data = target.Data;
            double unitStepX = inverse.A / scaleX;
            ForEachRow(paintTop, paintBottom,
                (long)(paintRight - paintLeft) * (paintBottom - paintTop),
                (rowStart, rowEnd) =>
                {
                    for (int y = rowStart; y < rowEnd; y++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        Point first = inverse.Apply((left + .5) / scaleX,
                            (targetHeight - y - .5) / scaleY);
                        double unitX = first.X;
                        double unitY = first.Y;
                        int rowOffset = target.Offset(left, y);
                        for (int x = left; x < paintRight; x++, unitX += unitStepX)
                        {
                            if (x < paintLeft || unitX < 0 || unitX >= 1
                                || unitY < 0 || unitY >= 1) continue;
                            int sourceX = x - left;
                            int sourceY = y - top;
                            int bit = samples[sourceY * rowBytes + (sourceX >> 3)]
                                >> (7 - (sourceX & 7)) & 1;
                            byte gray = (byte)(bit * 255);
                            int offset = rowOffset + (x - left) * 4;
                            data[offset] = gray;
                            data[offset + 1] = gray;
                            data[offset + 2] = gray;
                            data[offset + 3] = 255;
                            target.InvalidateRgbSpotPixel(offset);
                        }
                    }
                }, null, cancellationToken);
            return;
        }
        // Images the plane can smooth skip the nearest-sample copies; on ink pages the
        // interpolating device path above declines them and the plane smooths them instead.
        bool directRgb = !smoothThroughPlane && !preserveProcessColorImageSpots && target.RgbProfile is null && !imageMask && bits == 8 && components == 3
            && target.GroupShape is null
            && softMask is null && colorKeyMask is null && rectangularClips
            && graphicsSoftMask is null && knockout is null
            && colorSpace.Palette is null && colorSpace.Converter is null && colorSpace.Profile is null && colorSpace.ComponentRange is null
            && colorSpace.MultiConverter is null
            && decode is [0, 1, 0, 1, 0, 1]
            && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
        bool directGray = !smoothThroughPlane && !preserveProcessColorImageSpots && target.RgbProfile is null && !imageMask && bits == 8 && components == 1
            && target.GroupShape is null
            && softMask is null && colorKeyMask is null && rectangularClips
            && graphicsSoftMask is null && knockout is null
            && colorSpace.Palette is null && colorSpace.Converter is null && colorSpace.Profile is null && colorSpace.ComponentRange is null
            && colorSpace.MultiConverter is null
            && decode is [0, 1]
            && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
        if (directRgb || directGray)
        {
            double footprintWidth = sourceWidth * (Math.Abs(inverse.A / scaleX) + Math.Abs(inverse.C / scaleY));
            double footprintHeight = sourceHeight * (Math.Abs(inverse.B / scaleX) + Math.Abs(inverse.D / scaleY));
            bool areaSample = (inverse.B == 0 && inverse.C == 0 || inverse.A == 0 && inverse.D == 0)
                && (footprintWidth > 1 || footprintHeight > 1);
            double pageStepX = 1 / scaleX;
            double unitStepX = inverse.A * pageStepX;
            double unitStepY = inverse.B * pageStepX;
            byte[] directData = target.Data;
            // Opaque samples on an ink destination: the compositor would convert each sample's
            // color to ink and write it directly. The conversion is a pure function of the
            // sample bytes for this surface, so repeated values reuse the converted ink.
            bool inkDirect = target.Ink is not null && stencilAlpha == 1
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
            PdfImageAreaSampler.Column[]? areaColumns = null;
            if (areaSample && inverse.B == 0 && inverse.C == 0)
            {
                areaColumns = new PdfImageAreaSampler.Column[paintRight - left];
                double columnUnitX = inverse.Apply((left + 0.5) / scaleX,
                    (targetHeight - paintTop - 0.5) / scaleY).X;
                for (int x = left; x < paintRight; x++, columnUnitX += unitStepX)
                    areaColumns[x - left] = new(sourceWidth,
                        columnUnitX * sourceWidth, footprintWidth);
            }
            if (target.Ink is null && target.GroupAlpha is null && stencilAlpha == 1)
            {
                ForEachRow(paintTop, paintBottom,
                    (long)(paintRight - paintLeft) * (paintBottom - paintTop),
                    (rowStart, rowEnd) =>
                    {
                        for (int y = rowStart; y < rowEnd; y++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            double pageX = (left + 0.5) / scaleX;
                            double pageY = (targetHeight - y - 0.5) / scaleY;
                            Point first = inverse.Apply(pageX, pageY);
                            double unitX = first.X;
                            double unitY = first.Y;
                            PdfImageAreaSampler.Row areaRow = areaSample && inverse.B == 0
                                ? new(sourceHeight, (1 - unitY) * sourceHeight, footprintHeight) : default;
                            int directRowOffset = target.Offset(left, y);
                            for (int x = left; x < paintRight; x++, unitX += unitStepX, unitY += unitStepY)
                            {
                                if (x < paintLeft) continue;
                                if (unitX < 0 || unitX >= 1 || unitY < 0 || unitY >= 1) continue;
                                int sourceX = Math.Min((int)(unitX * sourceWidth), sourceWidth - 1);
                                int sourceY = Math.Min((int)((1 - unitY) * sourceHeight), sourceHeight - 1);
                                int sourceOffset = sourceY * rowBytes + sourceX * components;
                                uint rgb = areaSample ? areaColumns is not null
                                    ? PdfImageAreaSampler.Sample(samples, sourceWidth, components,
                                        areaColumns[x - left], areaRow, cancellationToken)
                                    : PdfImageAreaSampler.Sample(samples, sourceWidth,
                                        components, unitX * sourceWidth, footprintWidth, inverse.B == 0 ? areaRow
                                            : new(sourceHeight, (1 - unitY) * sourceHeight, footprintHeight), cancellationToken)
                                    : directGray ? (uint)samples[sourceOffset] * 0x010101u
                                    : (uint)samples[sourceOffset] << 16 | (uint)samples[sourceOffset + 1] << 8 | samples[sourceOffset + 2];
                                int targetOffset = directRowOffset + (x - left) * 4;
                                if (directGray)
                                {
                                    byte gray = (byte)rgb;
                                    directData[targetOffset] = gray;
                                    directData[targetOffset + 1] = gray;
                                    directData[targetOffset + 2] = gray;
                                }
                                else
                                {
                                    directData[targetOffset] = (byte)rgb;
                                    directData[targetOffset + 1] = (byte)(rgb >> 8);
                                    directData[targetOffset + 2] = (byte)(rgb >> 16);
                                }
                                directData[targetOffset + 3] = 255;
                                target.InvalidateRgbSpotPixel(targetOffset);
                            }
                        }
                    }, jpeg2000 && areaSample
                        ? Math.Max(_rowParallelism, _jpeg2000PaintParallelism)
                        : null, cancellationToken);
                return;
            }
            Span<ulong> inkLookup = inkDirect ? stackalloc ulong[directGray ? 256 : 4096] : [];
            inkLookup.Clear();
            for (int y = paintTop; y < paintBottom; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double pageX = (left + 0.5) / scaleX;
                double pageY = (targetHeight - y - 0.5) / scaleY;
                Point first = inverse.Apply(pageX, pageY);
                double unitX = first.X;
                double unitY = first.Y;
                PdfImageAreaSampler.Row areaRow = areaSample && inverse.B == 0
                    ? new(sourceHeight, (1 - unitY) * sourceHeight, footprintHeight) : default;
                int directRowOffset = target.Offset(left, y);
                // Step from the unclipped left edge so clipped rows sample identically.
                for (int x = left; x < paintRight; x++, unitX += unitStepX, unitY += unitStepY)
                {
                    if (x < paintLeft) continue;
                    if (unitX < 0 || unitX >= 1 || unitY < 0 || unitY >= 1) continue;
                    int sourceX = Math.Min((int)(unitX * sourceWidth), sourceWidth - 1);
                    int sourceY = Math.Min((int)((1 - unitY) * sourceHeight), sourceHeight - 1);
                    int sourceOffset = sourceY * rowBytes + sourceX * components;
                    uint rgb = areaSample ? areaColumns is not null
                        ? PdfImageAreaSampler.Sample(samples, sourceWidth, components,
                            areaColumns[x - left], areaRow, cancellationToken)
                        : PdfImageAreaSampler.Sample(samples, sourceWidth,
                            components, unitX * sourceWidth, footprintWidth, inverse.B == 0 ? areaRow
                                : new(sourceHeight, (1 - unitY) * sourceHeight, footprintHeight), cancellationToken)
                        : directGray ? (uint)samples[sourceOffset] * 0x010101u
                        : (uint)samples[sourceOffset] << 16 | (uint)samples[sourceOffset + 1] << 8 | samples[sourceOffset + 2];
                    if (inkDirect)
                    {
                        if (!target.Contains(x, y)) continue;
                        byte sample = (byte)(rgb >> 16);
                        uint key = directGray ? sample : rgb;
                        int slot = directGray ? sample : (int)((key * 2654435761u) >> 20);
                        ulong entry = inkLookup[slot];
                        uint ink;
                        if ((entry & 0x100000000ul) != 0 && (uint)(entry >> 40) == key) ink = (uint)entry;
                        else
                        {
                            Color sampleColor = directGray ? Color.Gray(sample / 255d)
                                : new(sample, (byte)(rgb >> 8), (byte)rgb);
                            ink = target.GetInk(sampleColor);
                            inkLookup[slot] = (ulong)key << 40 | 0x100000000ul | ink;
                        }
                        int inkOffset = target.Offset(x, y);
                        target.GroupAlpha?[inkOffset / 4] = 255;
                        WriteInk(target.Ink!, inkOffset, ink);
                        target.SetAlpha(inkOffset, 255);
                        continue;
                    }
                    if (stencilAlpha != 1 || target.Ink is not null
                        || target.GroupAlpha is not null && !target.Contains(x, y))
                    {
                        byte firstSample = (byte)(rgb >> 16);
                        Color color = directGray ? Color.Gray(firstSample / 255d)
                            : new(firstSample, (byte)(rgb >> 8), (byte)rgb);
                        SetPixel(target, targetWidth, x, y, color, stencilAlpha, blendMode);
                        continue;
                    }
                    int targetOffset = directRowOffset + (x - left) * 4;
                    // Full opacity sets group alpha to 255, the same as the compositor.
                    target.GroupAlpha?[targetOffset / 4] = 255;
                    if (directGray)
                    {
                        byte gray = (byte)rgb;
                        directData[targetOffset] = gray;
                        directData[targetOffset + 1] = gray;
                        directData[targetOffset + 2] = gray;
                    }
                    else
                    {
                        directData[targetOffset] = (byte)rgb;
                        directData[targetOffset + 1] = (byte)(rgb >> 8);
                        directData[targetOffset + 2] = (byte)(rgb >> 16);
                    }
                    directData[targetOffset + 3] = 255;
                    target.InvalidateRgbSpotPixel(targetOffset);
                }
            }
            return;
        }
        int destinationWidth = right - left, destinationHeight = bottom - top;
        if (destinationWidth <= 0 || destinationHeight <= 0) return;
        // A page crop limits painting, not the image's sampling scale or source grid.
        static int FullExtent(double extent, int fallback) => double.IsFinite(extent) && extent > 0
            ? (int)Math.Min(extent, int.MaxValue) : fallback;
        int fullDestinationWidth = FullExtent(fullRight - fullLeft, destinationWidth);
        int fullDestinationHeight = FullExtent(fullTop - fullBottom, destinationHeight);
        bool interpolateSoftMask = softMask is not null
            && (sourceWidth > fullDestinationWidth || sourceHeight > fullDestinationHeight);

        // Build a bounded plane in destination colors. Average unmasked reduced images
        // across their source footprints so thin features survive the final nearest lookup.
        int samplingWidth = sourceWidth;
        int samplingHeight = sourceHeight;
        int factor = Math.Max(1, (int)Math.Floor(Math.Min(
            samplingWidth / (double)fullDestinationWidth, samplingHeight / (double)fullDestinationHeight)));
        // Larger 8-bit images are read from their samples and leave the plane, but scans of one bit
        // or a palette have only the plane, and a 300 dpi page is over the limit. The factor above
        // already reduces them on a small page, so the room is only used when every sample shows.
        long planeLimit = imageMask || bits == 1 || colorSpace.Palette is not null ? MaximumScanPlaneCells : MaximumImagePlaneCells;
        while (((long)samplingWidth + factor - 1) / factor * (((long)samplingHeight + factor - 1) / factor)
            > planeLimit) factor++;
        int planeWidth = (int)(((long)samplingWidth + factor - 1) / factor);
        int planeHeight = (int)(((long)samplingHeight + factor - 1) / factor);
        // Opaque page painting can retain separate inks through sampling and clip coverage.
        bool opaqueInkImage = !imageMask && target.Ink is not null && target.GroupAlpha is null
            && target.GroupShape is null && knockout is null && graphicsSoftMask is null
            && softMask is null && colorKeyMask is null && preblendMatte is null
            && Math.Clamp(stencilAlpha, 0, 1) == 1
            && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
        bool preserveRgbSpots = target.HasRgbSpotShadow && colorSpace.ContainsSpotColorants;
        bool opaqueRgbSpotImage = preserveRgbSpots && !imageMask && target.GroupAlpha is null
            && target.GroupShape is null && knockout is null && graphicsSoftMask is null
            && softMask is null && colorKeyMask is null && preblendMatte is null
            && Math.Clamp(stencilAlpha, 0, 1) == 1
            && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
        bool preserveRgbProcessImageSpots = !imageMask && overprint && deviceCmykImage
            && target.HasRgbSpotShadow && target.HasSpotPlates;
        bool nativeImageSamples = target.Ink is not null || preserveRgbSpots
            || target.HasRgbSpotShadow && (deviceCmykImage || colorSpace.NativeProcessMask.HasValue);
        Color[]? spotPalette = (target.Ink is not null || preserveRgbSpots)
            && colorSpace.PaletteBase?.HasSpotColorants == true ? colorSpace.Palette : null;
        // A reduced palette over one spot keeps that spot's averaged ink in the color plane; a
        // second spot needs plane cells of its own.
        string? reducedPaletteSpotName = spotPalette is { Length: > 0 }
            && spotPalette[0].ProcessInk is null && spotPalette[0].AdditionalSpot is null
            ? spotPalette[0].SpotName : null;
        // The array overload supports the named-spot converter; the span overload rejects it.
        string? imageSpotName = (target.Ink is not null || preserveRgbSpots)
            && (factor == 1 || opaqueInkImage || opaqueRgbSpotImage) && !imageMask
            && colorSpace.HasSpotColorants && colorSpace.Components == 1 && colorSpace.Palette is null
            ? colorSpace.Convert((double[])[1]).SpotName : null;
        // Below twofold reduction, bounds describe source-axis footprints only without
        // rotation or shear. Spot metadata still addresses the unreduced source samples.
        bool reducedPlane = factor > 1 || inverse.B == 0 && inverse.C == 0
            && !colorSpace.ContainsSpotColorants
            && Math.Abs(inverse.A / scaleX) * sourceWidth > 1
            && Math.Abs(inverse.D / scaleY) * sourceHeight > 1
            && samplingWidth > destinationWidth && samplingHeight > destinationHeight;
        bool averagePlane = reducedPlane && !imageMask && preblendMatte is null
            && colorKeyMask is null && softMask is null;
        bool preserveReducedSpot = averagePlane && (opaqueInkImage || opaqueRgbSpotImage)
            && (imageSpotName is not null || reducedPaletteSpotName is not null);
        bool pixelAlignedPlane = averagePlane && factor == 1;
        // Stencil masks average too below twofold reduction: Type 3 bitmap glyphs are reduced
        // by less than half on screen, and nearest sampling there skipped one-sample strokes.
        // A rotated or sheared mask's bounding box is wider than its footprint along the source
        // axes, so it is supersampled per pixel instead of read from an averaged plane.
        bool averageStencil = imageMask && reducedPlane && inverse.B == 0 && inverse.C == 0;
        bool directInkSamples = !smoothImage && !averagePlane && nativeImageSamples && !imageMask && preblendMatte is null
            && colorKeyMask is null && bits == 8 && components == 4 && colorSpace.Components == 4
            && !colorSpace.DoesNotPaint && colorSpace.Palette is null && colorSpace.Converter is null
            && colorSpace.MultiConverter is null && colorSpace.ComponentRange is null
            && (colorSpace.Profile is null || SameProfile(colorSpace.Profile, target.BlendProfile))
            && decode is [0, 1, 0, 1, 0, 1, 0, 1];
        bool directDeviceSamples = !smoothImage && !averagePlane && target.Ink is null && target.RgbProfile is null
            && !imageMask && preblendMatte is null && colorKeyMask is null && bits == 8
            && components == colorSpace.Components && colorSpace.Palette is null
            && colorSpace.Converter is null && colorSpace.MultiConverter is null
            && colorSpace.Profile is null && colorSpace.ComponentRange is null
            && (components == 1 && decode is [0, 1] || components == 3 && decode is [0, 1, 0, 1, 0, 1]);
        // An axis-aligned reduced plane has one cell per pixel whose center lies inside the
        // image, the pixels the paint loops draw, and is read by pixel position. Read through
        // the image's fractional extent, a plane sized to the outward-rounded bounds drifted
        // against the pixels and skipped a cell where they parted by one: a page scan lost a
        // column and shifted a pixel from there on, and small mask glyphs lost strokes.
        double exactLeft = corners.Min(p => p.X) * scaleX, exactRight = corners.Max(p => p.X) * scaleX;
        double exactTop = targetHeight - corners.Max(p => p.Y) * scaleY;
        double exactBottom = targetHeight - corners.Min(p => p.Y) * scaleY;
        // A center exactly on an image edge is left out: the paint loops' half-open test may skip
        // that pixel, and an end cell no pixel reads would drop the edge content folded into it.
        // If the pixel is painted after all, it reads the end cell again.
        const double onEdge = 1e-9;
        int firstCenterColumn = (int)Math.Ceiling(exactLeft - 0.5 + onEdge);
        int firstCenterRow = (int)Math.Ceiling(exactTop - 0.5 + onEdge);
        int centerColumns = (int)Math.Floor(exactRight - 0.5 - onEdge) - firstCenterColumn + 1;
        int centerRows = (int)Math.Floor(exactBottom - 0.5 - onEdge) - firstCenterRow + 1;
        // An image one pixel across with both edges on pixel centers keeps one cell, the whole
        // source: the paint loops draw one of those two pixels, and it reads that cell.
        if (centerColumns < 1 && Math.Floor(exactRight - 0.5) >= Math.Ceiling(exactLeft - 0.5)) centerColumns = 1;
        if (centerRows < 1 && Math.Floor(exactBottom - 0.5) >= Math.Ceiling(exactTop - 0.5)) centerRows = 1;
        bool alignedPlane = !pixelAlignedPlane && (averagePlane || averageStencil)
            && inverse.B == 0 && inverse.C == 0 && centerColumns >= 1 && centerRows >= 1;
        if (averagePlane || averageStencil)
        {
            planeWidth = Math.Min(planeWidth, pixelAlignedPlane ? destinationWidth
                : alignedPlane ? centerColumns : fullDestinationWidth);
            planeHeight = Math.Min(planeHeight, pixelAlignedPlane ? destinationHeight
                : alignedPlane ? centerRows : fullDestinationHeight);
        }
        var columnAxis = new PlaneAxis(firstCenterColumn, planeWidth, inverse.A < 0,
            alignedPlane && planeWidth == centerColumns);
        var rowAxis = new PlaneAxis(firstCenterRow, planeHeight, inverse.D < 0,
            alignedPlane && planeHeight == centerRows);
        // Spot data the color plane cannot carry gets plane cells of its own: a reduced palette
        // over process and spot, or over two spots, and any other image whose spot is not read
        // back from its source samples below. Unreduced palettes and single-component spots read
        // their samples per pixel instead. Like a spot stencil, an image below full opacity paints
        // its converted ink, which knocks the plates under it out by its opacity and keeps them.
        Color? spotProbe = spotPalette is { Length: > 0 } ? spotPalette[0]
            : (target.Ink is not null || preserveRgbSpots) && !imageMask
                && colorSpace.ContainsSpotColorants && !colorSpace.DoesNotPaint
                ? colorSpace.Convert(Enumerable.Repeat(1d, colorSpace.Components).ToArray()) : null;
        bool paletteSpotPlane = averagePlane && spotPalette is { Length: > 0 }
            && (spotPalette[0].ProcessInk is not null || target.HasRgbSpotShadow)
            && Math.Clamp(stencilAlpha, 0, 1) == 1;
        bool sampledSpotPlane = (target.Ink is not null || preserveRgbSpots) && !imageMask
            && preblendMatte is null && bits is > 0 and <= 16 && spotProbe?.SpotName is not null
            && Math.Clamp(stencilAlpha, 0, 1) == 1 && !preserveReducedSpot
            && !(factor == 1 && (spotPalette is not null || imageSpotName is not null))
            // Knockout groups and other blend modes paint a spot pixel's converted ink anyway.
            && knockout is null && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
        SpotInkSample[]? spotPlane = paletteSpotPlane || sampledSpotPlane
            ? new SpotInkSample[checked(planeWidth * planeHeight)] : null;
        string? spotPlaneName = spotPlane is null ? null : spotProbe!.Value.SpotName;
        string? spotPlaneSecondName = spotPlane is null ? null : spotProbe!.Value.AdditionalSpot?.Name;
        byte spotPlaneProcessMask = spotPlane is null ? (byte)0 : spotProbe!.Value.SpotProcessMask;
        bool binaryAverage = averagePlane && !pixelAlignedPlane && bits == 1 && components == 1;
        // Small masks keep the cheaper per-pixel path.
        bool binaryRowAverage = binaryAverage && (long)sourceWidth * sourceHeight >= 10_000_000;
        // An aligned cell averages the source under its own pixel. Dividing the source evenly
        // among the cells assumed the image starts on a pixel edge, and shifted content up to
        // half a pixel where it does not, such as stacked scan strips and placed masks. The end
        // cells reach the image's edges: a pixel only partly covered by the image is not painted,
        // and the source under it folds into its neighbor instead of vanishing.
        (double Start, double End)[]? columnRanges = alignedPlane && planeWidth == centerColumns
            ? new (double, double)[planeWidth] : null;
        (double Start, double End)[]? rowRanges = alignedPlane && planeHeight == centerRows
            ? new (double, double)[planeHeight] : null;
        for (int cell = 0; cell < (columnRanges?.Length ?? 0); cell++)
        {
            int pixel = inverse.A < 0 ? firstCenterColumn + planeWidth - 1 - cell : firstCenterColumn + cell;
            double start = inverse.Apply(pixel / scaleX, 0).X * sourceWidth;
            double end = inverse.Apply((pixel + 1) / scaleX, 0).X * sourceWidth;
            columnRanges![cell] = (cell == 0 ? 0 : Math.Min(start, end),
                cell == planeWidth - 1 ? sourceWidth : Math.Max(start, end));
        }
        for (int cell = 0; cell < (rowRanges?.Length ?? 0); cell++)
        {
            int pixel = inverse.D < 0 ? firstCenterRow + planeHeight - 1 - cell : firstCenterRow + cell;
            double start = (1 - inverse.Apply(0, (targetHeight - pixel) / scaleY).Y) * sourceHeight;
            double end = (1 - inverse.Apply(0, (targetHeight - pixel - 1) / scaleY).Y) * sourceHeight;
            rowRanges![cell] = (cell == 0 ? 0 : Math.Min(start, end),
                cell == planeHeight - 1 ? sourceHeight : Math.Max(start, end));
        }
        PdfBinaryAreaSampler.Column[]? binaryColumns = binaryAverage || averageStencil
            ? columnRanges?.Select(range => PdfBinaryAreaSampler.Column.FromRange(range.Start, range.End, sourceWidth)).ToArray()
                ?? PdfBinaryAreaSampler.CreateColumns(sourceWidth, planeWidth) : null;
        PdfBinaryAreaSampler.Row[]? binaryRows = binaryAverage || averageStencil
            ? rowRanges?.Select(range => PdfBinaryAreaSampler.Row.FromRange(range.Start, range.End, sourceHeight)).ToArray()
            : null;
        ImageSampleConverter.AreaSpan[]? converterAreaColumns = averagePlane && !binaryAverage
            ? columnRanges?.Select(range => ImageSampleConverter.AreaSpan.FromRange(range.Start, range.End, sourceWidth)).ToArray()
                ?? ImageSampleConverter.CreateAreaSpans(sourceWidth, planeWidth) : null;
        ImageSampleConverter.AreaSpan[]? converterAreaRows = averagePlane && !binaryAverage
            ? rowRanges?.Select(range => ImageSampleConverter.AreaSpan.FromRange(range.Start, range.End, sourceHeight)).ToArray()
                ?? ImageSampleConverter.CreateAreaSpans(sourceHeight, planeHeight) : null;
        // Averaged spot samples cover the same source as the color plane, whichever sampler builds
        // that plane: a 1-bit palette's color goes through the binary sampler.
        ImageSampleConverter.AreaSpan[]? spotAreaColumns = spotPlane is null ? null : converterAreaColumns
            ?? columnRanges?.Select(range => ImageSampleConverter.AreaSpan.FromRange(range.Start, range.End, sourceWidth)).ToArray();
        ImageSampleConverter.AreaSpan[]? spotAreaRows = spotPlane is null ? null : converterAreaRows
            ?? rowRanges?.Select(range => ImageSampleConverter.AreaSpan.FromRange(range.Start, range.End, sourceHeight)).ToArray();
        if (pixelAlignedPlane)
        {
            double footprintWidth = Math.Abs(inverse.A / scaleX) * sourceWidth;
            double footprintHeight = Math.Abs(inverse.D / scaleY) * sourceHeight;
            for (int px = 0; px < planeWidth; px++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double center = inverse.Apply((left + px + .5) / scaleX, 0).X * sourceWidth;
                converterAreaColumns![px] = ImageSampleConverter.AreaSpan.FromFootprint(
                    center, footprintWidth, sourceWidth);
            }
            for (int py = 0; py < planeHeight; py++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double center = (1 - inverse.Apply(0, (targetHeight - top - py - .5) / scaleY).Y) * sourceHeight;
                converterAreaRows![py] = ImageSampleConverter.AreaSpan.FromFootprint(
                    center, footprintHeight, sourceHeight);
            }
        }
        if (averagePlane && !binaryAverage
            && (!nativeImageSamples && target.Ink is null
                || opaqueInkImage && !overprint && !target.HasSpotPlates)
            && target.RgbProfile is null && !target.HasRgbSpotShadow
            && target.GroupShape is null && !colorSpace.DoesNotPaint
            && !colorSpace.ContainsSpotColorants && !colorSpace.NativeProcessMask.HasValue
            && inverse.B == 0 && inverse.C == 0 && graphicsSoftMask is null
            && knockout is null && Math.Clamp(stencilAlpha, 0, 1) == 1
            && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
        {
            PaintReducedImageRows(target, targetWidth, targetHeight, scaleX, scaleY,
                inverse, samples, rowBytes, sourceWidth, sourceHeight, components,
                bits, decode, colorSpace, converterAreaColumns, converterAreaRows,
                binaryColumns, binaryRows, planeWidth, planeHeight, pixelAlignedPlane, columnAxis, rowAxis,
                clips, rectangularClips, left, top, paintLeft, paintTop, paintRight,
                paintBottom, cancellationToken);
            return;
        }
        var matteConverter = preblendMatte is not null && !imageMask
            ? new ImageSampleConverter(samples, rowBytes, components,
                bits, decode, colorSpace, target.Ink is not null, target.InputProfile, matte: true) : null;
        byte[]? plane = imageMask || preblendMatte is not null || directInkSamples || directDeviceSamples
            ? null : RasterBuffers.Rent(checked(planeWidth * planeHeight * 4));
        // Images the device fast path does not take are smoothed from their converted plane, so
        // every color space and both RGB and ink pages are smoothed alike. Spot palettes and
        // color-key masks keep their exact samples. Other spot samples blend with their colors.
        bool smoothPlane = smoothImage && plane is not null && !averagePlane
            && spotPalette is null && !preserveReducedSpot && colorKeyMask is null && matteConverter is null;
        byte[]? alphaPlane = null;
        try
        {
            byte stencilAlphaByte = (byte)Math.Round(Math.Clamp(stencilAlpha, 0, 1) * 255);
            bool separateStencilShape = imageMask && (knockout is not null || target.GroupShape is not null);
            byte stencilCoverageByte = separateStencilShape ? (byte)255 : stencilAlphaByte;
            Color paintedStencil = imageMask && target.Ink is not null
                ? InkColor(target.GetInk(stencilColor)) with
                { OverprintComponents = stencilColor.OverprintComponents } : stencilColor;
            // A stencil filled with a spot color at full opacity keeps its spot, so it paints that
            // spot's plate as a vector fill of the same color does. Below full opacity it paints
            // its converted ink, which knocks the plates under it out by its opacity and keeps
            // them.
            bool spotStencil = imageMask && stencilColor.SpotName is not null
                && Math.Clamp(stencilAlpha, 0, 1) == 1 && (target.Ink is not null || target.HasRgbSpotShadow);
            Color spotStencilColor = spotStencil && target.Ink is not null ? paintedStencil with
            {
                SpotName = stencilColor.SpotName, SpotTint = stencilColor.SpotTint,
                SpotInk = stencilColor.SpotInk, ProcessInk = stencilColor.ProcessInk,
                SpotProcessMask = stencilColor.SpotProcessMask, AdditionalSpot = stencilColor.AdditionalSpot
            } : paintedStencil;
            if (averageStencil)
            {
                alphaPlane = RasterBuffers.Rent(checked(planeWidth * planeHeight));
                for (int py = 0; py < planeHeight; py++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var row = binaryRows?[py] ?? PdfBinaryAreaSampler.Row.Create(py, sourceHeight, planeHeight);
                    for (int px = 0; px < planeWidth; px++)
                        alphaPlane[py * planeWidth + px] = (byte)PdfBinaryAreaSampler.Sample(
                            samples, rowBytes, binaryColumns![px], row,
                            stencilPaintsOne ? 0u : stencilCoverageByte,
                            stencilPaintsOne ? stencilCoverageByte : 0u, cancellationToken);
                }
            }
            if (plane is not null)
            {
                if (nativeImageSamples && colorKeyMask is not null)
                    alphaPlane = RasterBuffers.Rent(checked(planeWidth * planeHeight));
                byte[] planeData = plane;
                byte[]? alphaPlaneData = alphaPlane;
                bool targetInk = nativeImageSamples;
                PdfColorTransform? blendProfile = target.InputProfile;
                // Every plane sample is a pure function of its source sample, so row ranges can
                // convert independently. Each range owns its converter because the converter
                // keeps a small color cache. Eight-bit RGB ranges share one larger cache of
                // converted colors instead, so a color converted in one band is not converted
                // again in the next.
                ulong[]? sharedColors = components == 3 && bits == 8 && !averagePlane
                    ? new ulong[ImageSampleConverter.SharedColorSlots((long)planeWidth * planeHeight)] : null;
                ForEachRow(0, planeHeight, (long)planeWidth * planeHeight, (rowStart, rowEnd) =>
                {
                    var converter = new ImageSampleConverter(samples, rowBytes, components,
                        bits, decode, colorSpace, targetInk, blendProfile,
                        areaColumns: converterAreaColumns, areaRows: converterAreaRows,
                        binaryColumns: binaryColumns, binaryRows: binaryRows, preserveSpotZero: preserveReducedSpot,
                        sharedColors: sharedColors);
                    var spots = spotPlane is null ? null : new ImageSpotSampler(samples, rowBytes,
                        components, bits, decode, colorSpace, blendProfile, spotPalette);
                    long[]? binaryCoverage = binaryRowAverage ? new long[planeWidth] : null;
                    uint[]? binaryColors = binaryRowAverage ? new uint[planeWidth] : null;
                    for (int py = rowStart; py < rowEnd; py++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (binaryAverage && py > rowStart)
                        {
                            int firstRow = binaryRows?[py - 1].First ?? (int)((long)(py - 1) * sourceHeight / planeHeight);
                            int lastRow = binaryRows?[py].Last ?? (int)(((long)(py + 1) * sourceHeight - 1) / planeHeight);
                            bool identical = true;
                            for (int sourceRow = firstRow + 1; sourceRow <= lastRow; sourceRow++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (!samples.AsSpan(firstRow * rowBytes, rowBytes)
                                    .SequenceEqual(samples.AsSpan(sourceRow * rowBytes, rowBytes)))
                                {
                                    identical = false;
                                    break;
                                }
                            }
                            if (identical)
                            {
                                planeData.AsSpan((py - 1) * planeWidth * 4, planeWidth * 4)
                                    .CopyTo(planeData.AsSpan(py * planeWidth * 4, planeWidth * 4));
                                spotPlane?.AsSpan((py - 1) * planeWidth, planeWidth)
                                        .CopyTo(spotPlane.AsSpan(py * planeWidth, planeWidth));
                                continue;
                            }
                        }
                        int sy = Math.Min((int)((long)py * factor * sourceHeight / samplingHeight), sourceHeight - 1);
                        if (binaryColors is not null)
                            converter.ConvertAreaRow(py, planeHeight, sourceWidth, sourceHeight,
                                binaryCoverage!, binaryColors, cancellationToken);
                        for (int px = 0; px < planeWidth; px++)
                        {
                            int sx = Math.Min((int)((long)px * factor * sourceWidth / samplingWidth), sourceWidth - 1);
                            int offset = (py * planeWidth + px) * 4;
                            uint color = binaryColors is not null ? binaryColors[px] : averagePlane
                                ? converter.ConvertArea(px, py, planeWidth, planeHeight,
                                    sourceWidth, sourceHeight, cancellationToken)
                                : converter.Convert(sx, sy);
                            spotPlane?[py * planeWidth + px] = averagePlane
                                ? spots!.Average(px, py, sourceWidth, sourceHeight, planeWidth,
                                    planeHeight, spotAreaColumns, spotAreaRows)
                                : spots!.At(sx, sy);
                            int alpha = colorKeyMask is not null && converter.MatchesColorKey(sx, sy, colorKeyMask)
                                ? 0 : 255;
                            if (targetInk)
                            {
                                WriteInk(planeData, offset, color);
                                alphaPlaneData?[offset / 4] = (byte)alpha;
                            }
                            else
                            {
                                WriteInk(planeData, offset, (color & 0xFFFFFF) | (uint)alpha << 24);
                            }
                        }
                    }
                }, null, cancellationToken);
            }

            // Stencil opacity uses its existing byte rounding. Ordinary images apply
            // nonstroking opacity after their image mask, without another byte rounding.
            double imageOpacity = imageMask ? separateStencilShape ? stencilAlphaByte / 255d : 1
                : Math.Clamp(stencilAlpha, 0, 1);
            // Sampled process colors replace process channels in either OPM mode, retaining spot ink.
            bool preserveProcessImageSpots = (deviceCmykImage || preserveProcessColorImageSpots) && overprint && opaqueInkImage
                && target.HasSpotPlates;
            // Group alpha is compatible with the direct writes: an opaque pixel sets it to
            // 255, which is what the compositor computes for full opacity.
            // Antialiased clips only change pixels with partial clip coverage; fully covered
            // pixels take the same direct write, and partially covered ones use the compositor
            // with the same clip factor as the general loop.
            bool direct = target.Ink is null && target.RgbProfile is null && !nativeImageSamples
                && imageOpacity == 1 && graphicsSoftMask is null && knockout is null
                && target.GroupShape is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
            bool perPixelClip = !rectangularClips;
            // A spot pixel the image covers only partly, through its soft mask, a stencil's edge
            // or an antialiased clip, blends its plates by that coverage over an opaque backdrop,
            // as a vector fill's antialiased edge does, instead of clearing them. Group alpha is
            // tracked the same way; shape groups, knockout groups and lower opacity keep the
            // compositor.
            bool spotCoverage = (target.Ink is not null || target.HasRgbSpotShadow)
                && Math.Clamp(stencilAlpha, 0, 1) == 1 && imageOpacity == 1
                && knockout is null && target.GroupShape is null && graphicsSoftMask is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
            bool spotOverprint = imageMask ? (stencilColor.OverprintComponents & 16) != 0 : overprint;
            byte[]? directGroupAlpha = target.GroupAlpha;
            double pageStepX = 1 / scaleX;
            double unitStepX = inverse.A * pageStepX;
            double unitStepY = inverse.B * pageStepX;
            // One device row down moves the unit position by the inverse's second column.
            double unitRowStepX = -inverse.C / scaleY, unitRowStepY = -inverse.D / scaleY;
            // A reduced stencil that cannot use the averaged plane, because it is rotated or
            // sheared, is supersampled per pixel so strokes one source sample wide are not
            // skipped; stronger reductions take more samples. Magnified masks keep their
            // crisp nearest lookup.
            double stencilFootprint = Math.Max(
                (Math.Abs(unitStepX) + Math.Abs(unitRowStepX)) * sourceWidth,
                (Math.Abs(unitStepY) + Math.Abs(unitRowStepY)) * sourceHeight);
            bool supersampleStencil = imageMask && alphaPlane is null && stencilFootprint > 1;
            int stencilSamples = supersampleStencil ? Math.Clamp((int)Math.Ceiling(stencilFootprint), 4, 8) : 0;
            if (!smoothPlane && direct && (plane is not null || directDeviceSamples) && alphaPlane is null && matteConverter is null
                && !colorSpace.NativeProcessMask.HasValue)
            {
                // Plain RGB destination with an opaque or color-keyed plane: opaque samples copy
                // straight across, and the rare partial alpha uses the ordinary compositor.
                // An image soft mask scales the alpha the same way the general loop does.
                byte[] data = target.Data;
                byte[] planeData = plane ?? samples;
                int redIndex = directDeviceSamples ? 0 : 2;
                int greenIndex = directDeviceSamples && components == 1 ? 0 : 1;
                int blueIndex = directDeviceSamples && components == 3 ? 2 : 0;
                // Without rotation or skew, a destination column reads the same plane column on
                // every row. Those columns are found once, with the same stepping as the loop
                // below, and each opaque pixel copies its plane pixel whole.
                int[]? planeColumns = null;
                if (!directDeviceSamples && softMask is null && !perPixelClip
                    && inverse.B == 0 && inverse.C == 0 && BitConverter.IsLittleEndian)
                {
                    planeColumns = new int[paintRight - paintLeft];
                    Point first = inverse.Apply((left + 0.5) / scaleX, (targetHeight - paintTop - 0.5) / scaleY);
                    double unitX = first.X;
                    for (int x = left; x < paintRight; x++, unitX += unitStepX)
                    {
                        if (x < paintLeft) continue;
                        planeColumns[x - paintLeft] = unitX < 0 || unitX >= 1 ? -1
                            : pixelAlignedPlane ? x - left
                            : columnAxis.Cell(x, unitX);
                    }
                }
                ForEachRow(paintTop, paintBottom, (long)(paintRight - paintLeft) * (paintBottom - paintTop),
                    (rowStart, rowEnd) =>
                {
                    for (int y = rowStart; y < rowEnd; y++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        Point first = inverse.Apply((left + 0.5) / scaleX, (targetHeight - y - 0.5) / scaleY);
                        double unitX = first.X, unitY = first.Y;
                        int rowOffset = target.Offset(left, y);
                        if (planeColumns is not null)
                        {
                            if (unitY < 0 || unitY >= 1) continue;
                            int planeRow = (pixelAlignedPlane ? y - top
                                : rowAxis.Cell(y, 1 - unitY)) * planeWidth;
                            ReadOnlySpan<uint> planePixels = System.Runtime.InteropServices.MemoryMarshal
                                .Cast<byte, uint>(planeData.AsSpan(0, planeWidth * planeHeight * 4));
                            Span<uint> targetPixels = System.Runtime.InteropServices.MemoryMarshal
                                .Cast<byte, uint>(data.AsSpan());
                            int targetPixel = (rowOffset >> 2) + (paintLeft - left);
                            for (int column = 0; column < planeColumns.Length; column++)
                            {
                                int px = planeColumns[column];
                                if (px < 0) continue;
                                uint pixel = planePixels[planeRow + px];
                                uint pixelAlpha = pixel >> 24;
                                if (pixelAlpha == 0) continue;
                                if (pixelAlpha == 255)
                                {
                                    targetPixels[targetPixel + column] = pixel;
                                    target.InvalidateRgbSpotPixel((targetPixel + column) * 4);
                                    directGroupAlpha?[targetPixel + column] = 255;
                                    continue;
                                }
                                SetPixel(target, targetWidth, paintLeft + column, y,
                                    new Color((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel),
                                    pixelAlpha / 255d, blendMode, graphicsSoftMask, knockout);
                            }
                            continue;
                        }
                        for (int x = left; x < paintRight; x++, unitX += unitStepX, unitY += unitStepY)
                        {
                            if (x < paintLeft) continue;
                            if (unitX < 0 || unitX >= 1 || unitY < 0 || unitY >= 1) continue;
                            int px = pixelAlignedPlane ? x - left
                                : columnAxis.Cell(x, unitX);
                            int py = pixelAlignedPlane ? y - top
                                : rowAxis.Cell(y, 1 - unitY);
                            int planeOffset = directDeviceSamples
                                ? py * factor * rowBytes + px * factor * components
                                : (py * planeWidth + px) * 4;
                            int alpha = directDeviceSamples ? 255 : planeData[planeOffset + 3];
                            if (alpha == 0) continue;
                            if (softMask is not null)
                            {
                                byte maskSample = interpolateSoftMask
                                    ? softMask.SampleBilinear(unitX, 1 - unitY)
                                    : softMask.Sample(
                                        Math.Min((int)(unitX * softMask.Width), softMask.Width - 1),
                                        Math.Min((int)((1 - unitY) * softMask.Height), softMask.Height - 1));
                                alpha = (alpha * maskSample + 127) / 255;
                                if (alpha == 0) continue;
                            }
                            int clipCover = 255;
                            if (perPixelClip)
                            {
                                clipCover = ClipCoverage(clips, x, y);
                                if (clipCover == 0) continue;
                            }
                            if (alpha == 255 && clipCover == 255)
                            {
                                int targetOffset = rowOffset + (x - left) * 4;
                                data[targetOffset] = planeData[planeOffset + blueIndex];
                                data[targetOffset + 1] = planeData[planeOffset + greenIndex];
                                data[targetOffset + 2] = planeData[planeOffset + redIndex];
                                data[targetOffset + 3] = 255;
                                target.InvalidateRgbSpotPixel(targetOffset);
                                directGroupAlpha?[targetOffset / 4] = 255;
                                continue;
                            }
                            SetPixel(target, targetWidth, x, y,
                                new Color(planeData[planeOffset + redIndex], planeData[planeOffset + greenIndex], planeData[planeOffset + blueIndex]),
                                perPixelClip ? alpha / 255d * imageOpacity * (clipCover / 255d) : alpha / 255d,
                                blendMode, graphicsSoftMask, knockout);
                        }
                    }
                }, null, cancellationToken);
                return;
            }
            // Opaque native ink samples on an ink destination take the same direct write the
            // compositor performs for full opacity, without building a color per pixel.
            // The direct write skips spot bookkeeping, which a page without spot plates needs only
            // for an image that carries a spot itself: such an image must create its plate.
            bool directInk = target.Ink is not null && !target.HasSpotPlates && imageOpacity == 1
                && target.GroupShape is null
                && graphicsSoftMask is null && knockout is null
                && imageSpotName is null && spotPalette is null && !preserveReducedSpot && spotPlane is null
                && !(overprint && colorSpace.ContainsSpotColorants)
                && (imageMask || !colorSpace.NativeProcessMask.HasValue)
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
            if (directInk && directInkSamples && softMask is null && alphaPlane is null
                && matteConverter is null && rectangularClips)
            {
                ForEachRow(paintTop, paintBottom,
                    (long)(paintRight - paintLeft) * (paintBottom - paintTop),
                    (rowStart, rowEnd) =>
                    {
                        for (int y = rowStart; y < rowEnd; y++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            Point first = inverse.Apply(
                                (left + 0.5) / scaleX, (targetHeight - y - 0.5) / scaleY);
                            double unitX = first.X, unitY = first.Y;
                            for (int x = left; x < paintRight;
                                x++, unitX += unitStepX, unitY += unitStepY)
                            {
                                if (x < paintLeft) continue;
                                if (unitX < 0 || unitX >= 1 || unitY < 0 || unitY >= 1) continue;
                                int px = columnAxis.Cell(x, unitX);
                                int py = rowAxis.Cell(y, 1 - unitY);
                                if (!target.Contains(x, y)) continue;
                                int targetOffset = target.Offset(x, y);
                                int sourceOffset = Math.Min(py * factor, sourceHeight - 1) * rowBytes
                                    + Math.Min(px * factor, sourceWidth - 1) * 4;
                                WriteInk(target.Ink!, targetOffset, ReadInk(samples, sourceOffset));
                                target.SetAlpha(targetOffset, 255);
                                target.GroupAlpha?[targetOffset / 4] = 255;
                            }
                        }
                    }, null, cancellationToken);
                return;
            }
            RasterSurface.PreparedSpotPaint? preparedSpotPaint = null;
            if (target.Ink is not null && !directInk && !imageMask && matteConverter is null
                && knockout is null && target.GroupShape is null
                && graphicsSoftMask is null && softMask is null && alphaPlane is null
                && imageOpacity == 1
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible
                && (long)(paintRight - paintLeft) * (paintBottom - paintTop) >= ParallelPaintThreshold)
            {
                string? spotName = null, secondSpotName = null;
                if (spotPalette is { Length: > 0 } && (spotPlane is not null || factor == 1))
                {
                    spotName = spotPalette[0].SpotName;
                    secondSpotName = spotPalette[0].AdditionalSpot?.Name;
                    for (int index = 1; spotName is not null && index < spotPalette.Length; index++)
                        if (!string.Equals(spotName, spotPalette[index].SpotName, StringComparison.Ordinal)
                            || !string.Equals(secondSpotName, spotPalette[index].AdditionalSpot?.Name, StringComparison.Ordinal))
                            spotName = null;
                }
                // Spot plane cells name the same spots on every pixel.
                else if (spotPlane is not null)
                    (spotName, secondSpotName) = (spotPlaneName, spotPlaneSecondName);
                // A reduced palette over one spot paints that spot's name on every pixel, so it can
                // use the prepared plate write too instead of locking the plates per pixel.
                else if (factor == 1 || preserveReducedSpot)
                    spotName = imageSpotName ?? (preserveReducedSpot ? reducedPaletteSpotName : null);
                if (spotName is not null)
                    preparedSpotPaint = target.PrepareSpotPaint(spotName, secondSpotName);
            }
            // A spot stencil's covered pixels write its plates without the plate lock, however
            // small the stencil: Type 3 bitmap glyphs paint one small stencil each.
            else if (spotStencil && knockout is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
                preparedSpotPaint = target.PrepareSpotPaint(stencilColor.SpotName!, stencilColor.AdditionalSpot?.Name);
            void PaintRows(int rowStart, int rowEnd)
            {
                // A second spot's colorant is an object; equal tints and inks share one per range.
                SpotColorant?[]? secondSpots = spotPlaneSecondName is null ? null : new SpotColorant?[256];
                // An ink target composites native samples as ink; an RGB target with a spot shadow
                // shows their display color.
                bool inkTarget = target.Ink is not null;
                PdfCmykDisplayTable cmyk = target.Cmyk;
                for (int y = rowStart; y < rowEnd; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Point first = inverse.Apply((left + 0.5) / scaleX, (targetHeight - y - 0.5) / scaleY);
                    double unitX = first.X, unitY = first.Y;
                    // Step from the unclipped left edge so clipped rows sample identically.
                    for (int x = left; x < paintRight; x++, unitX += unitStepX, unitY += unitStepY)
                    {
                        if (x < paintLeft) continue;
                        if (unitX < 0 || unitX >= 1 || unitY < 0 || unitY >= 1) continue;
                        int px = pixelAlignedPlane ? x - left
                            : columnAxis.Cell(x, unitX);
                        int py = pixelAlignedPlane ? y - top
                            : rowAxis.Cell(y, 1 - unitY);
                        int alpha;
                        Color color;
                        double smoothedSpotTint = double.NaN;
                        SpotInkSample? smoothedSpot = null;
                        // Full clip coverage leaves the compositor's opacity at exactly one, so the
                        // direct ink write applies under antialiased clips as well.
                        int clipCoverage = rectangularClips ? 255 : ClipCoverage(clips, x, y);
                        byte imageMaskSample = softMask is null ? (byte)255
                            : interpolateSoftMask || smoothPlane ? softMask.SampleBilinear(unitX, 1 - unitY)
                            : softMask.Sample(
                                Math.Min((int)(unitX * softMask.Width), softMask.Width - 1),
                                Math.Min((int)((1 - unitY) * softMask.Height), softMask.Height - 1));
                        if (imageMaskSample == 0)
                        {
                            if ((knockout is not null || target.GroupShape is not null)
                                && !alphaIsShape && !explicitMask && !imageMask && clipCoverage > 0)
                                SetPixel(target, targetWidth, x, y, Color.Black, 0, blendMode,
                                    knockout: knockout, shape: clipCoverage / 255d);
                            continue;
                        }
                        if (!smoothPlane && directInk && clipCoverage == 255 && matteConverter is null && imageMaskSample == 255
                            && (plane is not null || directInkSamples)
                            && (alphaPlane is null || alphaPlane[py * planeWidth + px] == 255)
                            && target.Contains(x, y))
                        {
                            int targetOffset = target.Offset(x, y);
                            uint ink = plane is not null ? ReadInk(plane, (py * planeWidth + px) * 4)
                                : ReadInk(samples, Math.Min(py * factor, sourceHeight - 1) * rowBytes
                                    + Math.Min(px * factor, sourceWidth - 1) * 4);
                            WriteInk(target.Ink!, targetOffset, ink);
                            target.SetAlpha(targetOffset, 255);
                            target.GroupAlpha?[targetOffset / 4] = 255;
                            continue;
                        }
                        if (matteConverter is not null)
                        {
                            int sx = Math.Min((int)(unitX * sourceWidth), sourceWidth - 1);
                            int sy = Math.Min((int)((1 - unitY) * sourceHeight), sourceHeight - 1);
                            uint packed = matteConverter.ConvertMatte(sx, sy, preblendMatte!, imageMaskSample);
                            color = inkTarget ? InkOnlyColor(packed)
                                : target.ColorFromRgb(new Color((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed));
                            alpha = 255;
                        }
                        else if (directInkSamples)
                        {
                            // Preserve the reduced plane's sampling grid without copying its bytes.
                            int sx = Math.Min(px * factor, sourceWidth - 1);
                            int sy = Math.Min(py * factor, sourceHeight - 1);
                            uint ink = ReadInk(samples, sy * rowBytes + sx * 4);
                            color = inkTarget ? InkOnlyColor(ink) : InkColor(ink, cmyk);
                            alpha = 255;
                        }
                        else if (directDeviceSamples)
                        {
                            int sourceOffset = py * factor * rowBytes + px * factor * components;
                            byte red = samples[sourceOffset];
                            color = components == 1 ? new Color(red, red, red)
                                : new Color(red, samples[sourceOffset + 1], samples[sourceOffset + 2]);
                            alpha = 255;
                        }
                        else if (plane is null)
                        {
                            if (alphaPlane is not null)
                                alpha = alphaPlane[py * planeWidth + px];
                            else if (supersampleStencil)
                            {
                                int painted = 0, count = stencilSamples;
                                for (int sampleY = 0; sampleY < count; sampleY++)
                                    for (int sampleX = 0; sampleX < count; sampleX++)
                                    {
                                        double offsetX = (sampleX + 0.5) / count - 0.5;
                                        double offsetY = (sampleY + 0.5) / count - 0.5;
                                        double u = unitX + offsetX * unitStepX + offsetY * unitRowStepX;
                                        double v = unitY + offsetX * unitStepY + offsetY * unitRowStepY;
                                        if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
                                        int column = Math.Min((int)(u * sourceWidth), sourceWidth - 1);
                                        int row = Math.Min((int)((1 - v) * sourceHeight), sourceHeight - 1);
                                        bool sample = (samples[row * rowBytes + column / 8] & (0x80 >> (column & 7))) != 0;
                                        if (sample == stencilPaintsOne) painted++;
                                    }
                                if (painted == 0) continue;
                                alpha = (stencilCoverageByte * painted + count * count / 2) / (count * count);
                            }
                            else
                            {
                                int sx = Math.Min(px * factor, sourceWidth - 1);
                                int sy = Math.Min(py * factor, sourceHeight - 1);
                                bool one = (samples[sy * rowBytes + sx / 8] & (0x80 >> (sx & 7))) != 0;
                                if (one != stencilPaintsOne) continue;
                                alpha = stencilCoverageByte;
                            }
                            color = spotStencilColor;
                        }
                        else if (smoothPlane)
                        {
                            // Bilinear between the four nearest converted samples. Colors weight
                            // by alpha and soft mask, so a sample the mask hides cannot tint the
                            // visible edge; the mask itself is interpolated above.
                            // A plane reduced to fit holds every factor-th sample, so cell c sits at
                            // source sample c * factor rather than at an even share of the image.
                            double sampleX = Math.Clamp((unitX * sourceWidth - 0.5) / factor, 0, planeWidth - 1d);
                            double sampleY = Math.Clamp(((1 - unitY) * sourceHeight - 0.5) / factor, 0, planeHeight - 1d);
                            int x0 = (int)sampleX, y0 = (int)sampleY;
                            int x1 = Math.Min(x0 + 1, planeWidth - 1), y1 = Math.Min(y0 + 1, planeHeight - 1);
                            double wx = sampleX - x0, wy = sampleY - y0;
                            int o00 = (y0 * planeWidth + x0) * 4, o10 = (y0 * planeWidth + x1) * 4;
                            int o01 = (y1 * planeWidth + x0) * 4, o11 = (y1 * planeWidth + x1) * 4;
                            double w00 = (1 - wx) * (1 - wy), w10 = wx * (1 - wy), w01 = (1 - wx) * wy, w11 = wx * wy;
                            double a00 = w00 * (nativeImageSamples ? 255 : plane![o00 + 3]);
                            double a10 = w10 * (nativeImageSamples ? 255 : plane![o10 + 3]);
                            double a01 = w01 * (nativeImageSamples ? 255 : plane![o01 + 3]);
                            double a11 = w11 * (nativeImageSamples ? 255 : plane![o11 + 3]);
                            double total = a00 + a10 + a01 + a11;
                            if (total <= 0) continue;
                            alpha = nativeImageSamples ? 255 : (int)Math.Round(total);
                            if (softMask is not null)
                            {
                                // Each cell weighs by the mask where its own source sample lies.
                                double Masked(double weight, int column, int row) => weight * softMask.Sample(
                                    Math.Min((int)((Math.Min(column * factor, sourceWidth - 1) + 0.5) / sourceWidth * softMask.Width), softMask.Width - 1),
                                    Math.Min((int)((Math.Min(row * factor, sourceHeight - 1) + 0.5) / sourceHeight * softMask.Height), softMask.Height - 1));
                                double m00 = Masked(a00, x0, y0), m10 = Masked(a10, x1, y0);
                                double m01 = Masked(a01, x0, y1), m11 = Masked(a11, x1, y1);
                                // A finer mask can show a pixel whose four samples it hides;
                                // keep the unmasked blend there.
                                if (m00 + m10 + m01 + m11 > 0)
                                {
                                    (a00, a10, a01, a11) = (m00, m10, m01, m11);
                                    total = m00 + m10 + m01 + m11;
                                }
                            }
                            double Mixed(int channel) => (a00 * plane![o00 + channel] + a10 * plane[o10 + channel]
                                + a01 * plane[o01 + channel] + a11 * plane[o11 + channel]) / total;
                            if (spotPlane is not null)
                                smoothedSpot = BlendSpotSamples(spotPlane, o00 / 4, o10 / 4, o01 / 4, o11 / 4,
                                    a00, a10, a01, a11, total);
                            // A Separation image's plate blends with its ink, so a blank sample
                            // cannot clear the plate on its side of an edge. Cells are source
                            // samples here because the plane is not reduced.
                            if (imageSpotName is not null && factor == 1 && bits is > 0 and <= 16)
                            {
                                double Sample(int column, int row) =>
                                    ReadPackedSample(samples, (long)row * rowBytes * 8 + (long)column * bits, bits);
                                double blended = (a00 * Sample(x0, y0) + a10 * Sample(x1, y0)
                                    + a01 * Sample(x0, y1) + a11 * Sample(x1, y1)) / total;
                                smoothedSpotTint = decode[0] + blended / ((1 << bits) - 1) * (decode[1] - decode[0]);
                            }
                            if (nativeImageSamples)
                            {
                                uint packed = 0;
                                for (int channel = 0; channel < 4; channel++)
                                    packed |= (uint)Math.Round(Mixed(channel)) << (channel * 8);
                                color = inkTarget ? InkOnlyColor(packed) : InkColor(packed, cmyk);
                            }
                            else
                                color = target.ColorFromRgb(new((byte)Math.Round(Mixed(2)),
                                    (byte)Math.Round(Mixed(1)), (byte)Math.Round(Mixed(0))));
                        }
                        else
                        {
                            int planeOffset = (py * planeWidth + px) * 4;
                            alpha = nativeImageSamples
                                ? alphaPlane is not null ? alphaPlane[planeOffset / 4] : 255
                                : plane[planeOffset + 3];
                            color = nativeImageSamples
                                ? inkTarget ? InkOnlyColor(ReadInk(plane, planeOffset)) : InkColor(ReadInk(plane, planeOffset), cmyk)
                                : target.ColorFromRgb(new(plane[planeOffset + 2], plane[planeOffset + 1], plane[planeOffset]));
                        }
                        if (alpha == 0) continue;
                        if (spotPlane is not null)
                        {
                            SpotInkSample spot = smoothedSpot ?? spotPlane[py * planeWidth + px];
                            SpotColorant? second = null;
                            if (secondSpots is not null)
                            {
                                int slot = (int)((spot.SecondInk ^ (uint)spot.SecondTint << 24) * 2654435761u >> 24);
                                second = secondSpots[slot];
                                if (second is null || second.Ink != spot.SecondInk || second.Tint != spot.SecondTint / 255d)
                                    secondSpots[slot] = second = new SpotColorant(spotPlaneSecondName!,
                                        spot.SecondTint / 255d, spot.SecondInk);
                            }
                            color = color with
                            {
                                SpotName = spotPlaneName, SpotTint = spot.Tint / 255d,
                                SpotInk = spot.SpotInk, ProcessInk = spot.ProcessInk,
                                SpotProcessMask = spotPlaneProcessMask, AdditionalSpot = second
                            };
                        }
                        else if (preserveReducedSpot)
                        {
                            // The plane already averages this single spot's destination ink.
                            // A positive marker retains that ink, including an all-zero plate.
                            color = color with
                            { SpotName = imageSpotName ?? reducedPaletteSpotName, SpotTint = 1, SpotInk = color.Ink };
                        }
                        else if (factor == 1 && plane is not null && bits is > 0 and <= 16 && imageOpacity == 1
                            && (spotPalette is not null || imageSpotName is not null))
                        {
                            int sx = Math.Min(px, sourceWidth - 1);
                            int sy = Math.Min(py, sourceHeight - 1);
                            long bitOffset = (long)sy * rowBytes * 8 + (long)sx * bits;
                            int sample = checked((int)ReadPackedSample(samples, bitOffset, bits));
                            if (spotPalette is not null)
                            {
                                Color spot = spotPalette[Math.Min(sample, spotPalette.Length - 1)];
                                color = color with
                                {
                                    SpotName = spot.SpotName, SpotTint = spot.SpotTint,
                                    SpotInk = spot.SpotInk ?? spot.Ink, ProcessInk = spot.ProcessInk,
                                    SpotProcessMask = spot.SpotProcessMask, AdditionalSpot = spot.AdditionalSpot
                                };
                            }
                            else
                            {
                                double tint = !double.IsNaN(smoothedSpotTint) ? smoothedSpotTint
                                    : decode[0] + sample / (double)((1 << bits) - 1) * (decode[1] - decode[0]);
                                color = color with { SpotName = imageSpotName, SpotTint = tint };
                            }
                        }
                        if (softMask is not null && alpha != 0)
                        {
                            alpha = (alpha * imageMaskSample + 127) / 255;
                        }
                        if (alpha == 0) continue;
                        // A page that simulates overprint on RGB keeps a spot shadow. A spot color, or
                        // a stencil color with ink, goes through the compositor, which paints or
                        // tracks it there; any other color is written straight to RGB and only marks
                        // its shadow pixel stale, which takes no lock.
                        if (direct && alpha == 255 && clipCoverage == 255
                            && !(target.HasRgbSpotShadow && (color.SpotName is not null || color.Ink is not null)))
                        {
                            int targetOffset = target.Offset(x, y);
                            target[targetOffset] = color.Blue;
                            target[targetOffset + 1] = color.Green;
                            target[targetOffset + 2] = color.Red;
                            target[targetOffset + 3] = 255;
                            target.InvalidateRgbSpotPixel(targetOffset);
                            directGroupAlpha?[targetOffset / 4] = 255;
                            continue;
                        }
                        double clipAlpha = rectangularClips ? 1 : clipCoverage / 255d;
                        if (clipAlpha <= 0) continue;
                        if (spotCoverage && color.SpotName is not null
                            && (alpha < 255 || clipCoverage < 255) && target.Contains(x, y))
                        {
                            int offset = target.Offset(x, y);
                            if (target.Alpha(offset) == 255 && target.CanPaintSpot(offset))
                            {
                                byte cover = (byte)((alpha * clipCoverage + 127) / 255);
                                uint ink = color.Ink ?? target.GetInk(color);
                                if (RasterSurface.Prepares(preparedSpotPaint, color))
                                    target.PaintSpotCoveragePrepared(offset, color, ink, cover, spotOverprint,
                                        preparedSpotPaint!.Plate, preparedSpotPaint.SecondPlate);
                                else target.PaintSpotCoverage(offset, color, ink, cover, spotOverprint);
                                target.GroupAlpha?[offset / 4] = (byte)Math.Round(cover
                                    + target.GroupAlpha[offset / 4] * (1 - cover / 255d));
                                continue;
                            }
                        }
                        // Elsewhere a spot stencil's partly covered pixels paint its converted ink.
                        if (spotStencil && (alpha < 255 || clipCoverage < 255)) color = paintedStencil;
                        if (preserveProcessImageSpots)
                        {
                            // Clip edges blend the process plate without erasing the underlying spot.
                            if (clipCoverage < 255 && alpha == 255 && target.Contains(x, y))
                            {
                                int offset = target.Offset(x, y);
                                if (target.Alpha(offset) == 255
                                    && target.TryReplaceProcessInkKeepingSpots(offset,
                                        color.Ink ?? target.GetInk(color), clipCoverage)) continue;
                            }
                            color = color with { OverprintComponents = (byte)(color.OverprintComponents | PreserveNamedSpots) };
                        }
                        else if (preserveRgbProcessImageSpots)
                            color = color with { OverprintComponents = PreserveNamedSpots };
                        else if (!imageMask && (preserveProcessColorImageSpots
                            || colorSpace.NativeProcessMask.HasValue || colorSpace.ContainsSpotColorants))
                            color = OverprintColor(color, colorSpace, overprint, 0);
                        SetPixel(target, targetWidth, x, y,
                            color,
                            alpha / 255d * imageOpacity * clipAlpha, blendMode, graphicsSoftMask, knockout,
                            shape: separateStencilShape ? alpha / 255d * clipAlpha : clipAlpha,
                            alphaIsShape: alphaIsShape, resolvedInk: color.Ink,
                            preparedSpotPaint: preparedSpotPaint);
                    }
                }
            }
            if (matteConverter is null && knockout is null)
                ForEachRow(paintTop, paintBottom,
                    (long)(paintRight - paintLeft) * (paintBottom - paintTop), PaintRows, null, cancellationToken);
            else PaintRows(paintTop, paintBottom);
        }
        finally
        {
            if (alphaPlane is not null) RasterBuffers.Return(alphaPlane);
            if (plane is not null) RasterBuffers.Return(plane);
        }
    }

    // One plane cell's spot data: the spot's ink and tint, the process ink painted with it, and a
    // second spot's ink and tint.
    private readonly record struct SpotInkSample(uint SpotInk, uint ProcessInk, uint SecondInk,
        byte Tint, byte SecondTint);

    /// <summary>
    /// Reads the spot data an image's colors carry, which its ink plane cannot hold. A palette
    /// supplies it per entry; any other spot color space converts each sample, through a small
    /// cache of converted samples, so row ranges each own an instance.
    /// </summary>
    private sealed class ImageSpotSampler
    {
        private const int CacheSlots = 4096;
        private readonly byte[] _samples;
        private readonly int _rowBytes;
        private readonly int _components;
        private readonly int _bits;
        private readonly double[] _decode;
        private readonly ImageColorSpace _colorSpace;
        private readonly PdfColorTransform? _profile;
        private readonly SpotRead[]? _palette;
        private readonly double[] _values;
        private readonly bool _cacheable;
        private ulong[]? _cacheKeys;
        private bool[]? _cacheValid;
        private SpotRead[]? _cacheReads;

        // One sample's spot data at full precision, so an averaged cell rounds once.
        private readonly record struct SpotRead(uint Spot, uint Process, uint Second, double Tint,
            double SecondTint);

        internal ImageSpotSampler(byte[] samples, int rowBytes, int components, int bits,
            double[] decode, ImageColorSpace colorSpace, PdfColorTransform? profile, Color[]? palette)
        {
            _samples = samples;
            _rowBytes = rowBytes;
            _components = components;
            _bits = bits;
            _decode = decode;
            _colorSpace = colorSpace;
            _profile = profile;
            // A palette entry's spot ink falls back to its ink as the palette's spot plane always has.
            _palette = palette?.Select(entry => new SpotRead(entry.SpotInk ?? entry.Ink ?? 0,
                entry.ProcessInk ?? 0, entry.AdditionalSpot?.Ink ?? 0, entry.SpotTint,
                entry.AdditionalSpot?.Tint ?? 0)).ToArray();
            _values = new double[components];
            // A 64-bit key holds every sample of the common layouts, CMYK plus a spot at 8 bits
            // among them.
            _cacheable = palette is null && components * bits <= 64;
        }

        private SpotRead Read(int x, int y)
        {
            if (_palette is not null) return _palette[Math.Min(Raw(x, y, 0), _palette.Length - 1)];
            ulong key = 0;
            int slot = 0;
            if (_cacheable)
            {
                for (int component = 0; component < _components; component++)
                    key = key << _bits | (uint)Raw(x, y, component);
                slot = (int)((key * 11400714819323198485UL) >> 52);
                _cacheKeys ??= new ulong[CacheSlots];
                _cacheValid ??= new bool[CacheSlots];
                _cacheReads ??= new SpotRead[CacheSlots];
                if (_cacheValid[slot] && _cacheKeys[slot] == key) return _cacheReads[slot];
            }
            int maximum = (1 << _bits) - 1;
            for (int component = 0; component < _components; component++)
                _values[component] = _decode[component * 2] + Raw(x, y, component) / (double)maximum
                    * (_decode[component * 2 + 1] - _decode[component * 2]);
            Color color = _colorSpace.Convert(_values);
            var read = new SpotRead(color.SpotInk ?? ColorInk(color, _profile), color.ProcessInk ?? 0,
                color.AdditionalSpot?.Ink ?? 0, color.SpotTint, color.AdditionalSpot?.Tint ?? 0);
            if (_cacheable)
            {
                _cacheKeys![slot] = key;
                _cacheReads![slot] = read;
                _cacheValid![slot] = true;
            }
            return read;
        }

        private int Raw(int x, int y, int component) => (int)ReadPackedSample(_samples,
            (long)y * _rowBytes * 8 + ((long)x * _components + component) * _bits, _bits);

        /// <summary>The spot data of the one source sample a nearest-sampled cell holds.</summary>
        internal SpotInkSample At(int x, int y)
        {
            SpotRead read = Read(x, y);
            return new SpotInkSample(read.Spot, read.Process, read.Second, TintByte(read.Tint),
                TintByte(read.SecondTint));
        }

        private static byte TintByte(double tint) => (byte)Math.Round(Math.Clamp(tint, 0, 1) * 255);

        /// <summary>
        /// Averages the spot data over the same source as the color plane's cell, so the plates and
        /// the process ink of an aligned plane stay in phase.
        /// </summary>
        internal SpotInkSample Average(int px, int py, int sourceWidth, int sourceHeight,
            int planeWidth, int planeHeight, ImageSampleConverter.AreaSpan[]? columns,
            ImageSampleConverter.AreaSpan[]? rows)
        {
            var column = columns?[px] ?? ImageSampleConverter.AreaSpan.Create(px, sourceWidth, planeWidth);
            var row = rows?[py] ?? ImageSampleConverter.AreaSpan.Create(py, sourceHeight, planeHeight);
            Span<double> channels = stackalloc double[14];
            for (int y = row.First; y < row.End; y++)
                for (int x = column.First; x < column.End; x++)
                {
                    SpotRead read = Read(x, y);
                    double weight = row.Weight(y) * column.Weight(x) / (row.Length * column.Length);
                    for (int channel = 0; channel < 4; channel++)
                    {
                        channels[channel] += (byte)(read.Spot >> (channel * 8)) * weight;
                        channels[channel + 4] += (byte)(read.Process >> (channel * 8)) * weight;
                        channels[channel + 9] += (byte)(read.Second >> (channel * 8)) * weight;
                    }
                    channels[8] += read.Tint * 255 * weight;
                    channels[13] += read.SecondTint * 255 * weight;
                }
            uint spotInk = 0, processInk = 0, secondInk = 0;
            for (int channel = 0; channel < 4; channel++)
            {
                spotInk |= (uint)(byte)Math.Round(channels[channel]) << (channel * 8);
                processInk |= (uint)(byte)Math.Round(channels[channel + 4]) << (channel * 8);
                secondInk |= (uint)(byte)Math.Round(channels[channel + 9]) << (channel * 8);
            }
            return new SpotInkSample(spotInk, processInk, secondInk,
                (byte)Math.Round(channels[8]), (byte)Math.Round(channels[13]));
        }
    }

    // Blends four spot cells with the smoothing weights of their color cells.
    private static SpotInkSample BlendSpotSamples(SpotInkSample[] plane, int i00, int i10, int i01,
        int i11, double a00, double a10, double a01, double a11, double total)
    {
        SpotInkSample s00 = plane[i00], s10 = plane[i10], s01 = plane[i01], s11 = plane[i11];
        byte Mixed(byte v00, byte v10, byte v01, byte v11) =>
            (byte)Math.Round((a00 * v00 + a10 * v10 + a01 * v01 + a11 * v11) / total);
        uint Ink(uint v00, uint v10, uint v01, uint v11)
        {
            uint ink = 0;
            for (int shift = 0; shift < 32; shift += 8)
                ink |= (uint)Mixed((byte)(v00 >> shift), (byte)(v10 >> shift),
                    (byte)(v01 >> shift), (byte)(v11 >> shift)) << shift;
            return ink;
        }
        return new SpotInkSample(Ink(s00.SpotInk, s10.SpotInk, s01.SpotInk, s11.SpotInk),
            Ink(s00.ProcessInk, s10.ProcessInk, s01.ProcessInk, s11.ProcessInk),
            Ink(s00.SecondInk, s10.SecondInk, s01.SecondInk, s11.SecondInk),
            Mixed(s00.Tint, s10.Tint, s01.Tint, s11.Tint),
            Mixed(s00.SecondTint, s10.SecondTint, s01.SecondTint, s11.SecondTint));
    }

    /// <summary>Reads packed image samples and converts them to device colors with a small cache.</summary>
    private sealed class ImageSampleConverter
    {
        // Captured once per paint, inside the render's working CMYK scope.
        private readonly PdfCmykDisplayTable _cmyk = PdfCmykDisplayTable.Current;
        private readonly int _cacheShift;
        private readonly byte[] _samples;
        private readonly int _rowBytes;
        private readonly int _components;
        private readonly int _bits;
        private readonly double[] _decode;
        private readonly ImageColorSpace _colorSpace;
        private readonly double[] _values;
        private readonly uint[]? _lookup;
        private readonly bool[]? _lookupSet;
        private readonly uint[]? _cacheKeys;
        private readonly uint[]? _cacheValues;
        private readonly bool[]? _cacheValid;
        private readonly byte[]? _matteAlpha;
        private readonly int _maximum;
        private readonly bool _targetInk;
        private readonly PdfColorTransform? _targetProfile;
        private readonly AreaSpan[]? _areaColumns;
        private readonly AreaSpan[]? _areaRows;
        private readonly PdfBinaryAreaSampler.Column[]? _binaryColumns;
        private readonly PdfBinaryAreaSampler.Row[]? _binaryRows;
        private readonly bool _directRgb;
        private readonly bool _directRgbInk;
        private readonly bool _directGray;
        private readonly bool _directCmyk;
        private readonly bool _directCmykInk;
        private readonly bool _preserveSpotZero;
        private readonly ulong[]? _sharedColors;
        private readonly int _sharedShift;
        private int _binaryRowIndex = -1;
        private PdfBinaryAreaSampler.Row _binaryRow;


        internal ImageSampleConverter(byte[] samples, int rowBytes,
            int components, int bits, double[] decode, ImageColorSpace colorSpace,
            bool targetInk, PdfColorTransform? targetProfile, bool matte = false,
            AreaSpan[]? areaColumns = null, AreaSpan[]? areaRows = null,
            PdfBinaryAreaSampler.Column[]? binaryColumns = null, PdfBinaryAreaSampler.Row[]? binaryRows = null,
            bool preserveSpotZero = false, ulong[]? sharedColors = null)
        {
            _samples = samples;
            _rowBytes = rowBytes;
            _components = components;
            _bits = bits;
            _decode = decode;
            _colorSpace = colorSpace;
            _targetInk = targetInk;
            _targetProfile = targetProfile;
            _areaColumns = areaColumns;
            _areaRows = areaRows;
            _binaryColumns = binaryColumns;
            _binaryRows = binaryRows;
            _preserveSpotZero = preserveSpotZero;
            _values = new double[(colorSpace.PaletteBase ?? colorSpace).Components];
            _maximum = bits >= 31 ? int.MaxValue : (1 << bits) - 1;
            // Plain 8-bit device gray or RGB samples with the default decode convert to the
            // same byte they started as, so those images skip the double conversion chain.
            bool plainSpace = targetProfile is null && !colorSpace.DoesNotPaint
                && colorSpace.Palette is null && colorSpace.Converter is null
                && colorSpace.MultiConverter is null && colorSpace.Profile is null
                && colorSpace.ComponentRange is null
                && bits == 8 && colorSpace.Components == components;
            bool plainRgb = plainSpace && components == 3 && decode is [0, 1, 0, 1, 0, 1];
            _directRgb = plainRgb && !targetInk;
            _directRgbInk = plainRgb && targetInk;
            _directGray = plainSpace && !targetInk && components == 1 && decode is [0, 1];
            _directCmyk = plainSpace && !targetInk && components == 4 && decode is [0, 1, 0, 1, 0, 1, 0, 1];
            // Matching source/destination profiles already preserve native CMYK channels
            // in ConvertDecoded. Retain their encoded bytes directly, including reduction.
            bool matchingInkProfile = targetProfile is not null
                && SameProfile(colorSpace.Profile, targetProfile)
                && !colorSpace.DoesNotPaint && !colorSpace.ContainsSpotColorants && colorSpace.Palette is null
                && colorSpace.Converter is null && colorSpace.MultiConverter is null
                && colorSpace.ComponentRange is null && bits == 8 && colorSpace.Components == 4;
            _directCmykInk = (plainSpace || matchingInkProfile) && targetInk && components == 4
                && decode is [0, 1, 0, 1, 0, 1, 0, 1];
            if (components == 1 && bits <= 16)
            {
                _lookup = new uint[1 << bits];
                _lookupSet = new bool[1 << bits];
                if (matte) _matteAlpha = new byte[1 << bits];
            }
            else if (sharedColors is not null && bits == 8 && components == 3 && !matte
                && System.Numerics.BitOperations.IsPow2(sharedColors.Length))
            {
                _sharedColors = sharedColors;
                _sharedShift = 32 - System.Numerics.BitOperations.Log2((uint)sharedColors.Length);
            }
            else if (bits <= 8 && components <= 4 && !(_directCmykInk && !matte))
            {
                _cacheShift = samples.Length >= 1024 * 1024 ? 18 : 20;
                int cacheSize = 1 << (32 - _cacheShift);
                _cacheKeys = new uint[cacheSize];
                _cacheValues = new uint[cacheSize];
                _cacheValid = new bool[cacheSize];
                if (matte) _matteAlpha = new byte[cacheSize];
            }
            else if (bits == 16 && components is >= 2 and <= 4 && !matte)
            {
                const int cacheSize = 8192;
                _cacheKeys = new uint[cacheSize * 2];
                _cacheValues = new uint[cacheSize];
                _cacheValid = new bool[cacheSize];
            }
        }

        internal int Raw(int x, int y, int component)
        {
            if (_bits == 8) return _samples[y * _rowBytes + x * _components + component];
            long bitOffset = (long)y * _rowBytes * 8 + ((long)x * _components + component) * _bits;
            return checked((int)ReadPackedSample(_samples, checked((int)bitOffset), _bits));
        }

        private uint ReadCacheKey(int x, int y)
        {
            if (_bits == 8)
            {
                int offset = y * _rowBytes + x * _components;
                if (_components == 4)
                    return BinaryPrimitives.ReadUInt32BigEndian(_samples.AsSpan(offset, 4));
                if (_components == 3)
                    return (uint)(_samples[offset] << 16 | _samples[offset + 1] << 8 | _samples[offset + 2]);
            }
            if (_bits == 16)
                return checked((uint)(y * _rowBytes + x * _components * 2));
            uint key = 0;
            for (int component = 0; component < _components; component++)
                key = (key << 8) | (uint)Raw(x, y, component);
            return key;
        }

        internal bool MatchesColorKey(int x, int y, int[] colorKeyMask)
        {
            for (int component = 0; component < _components; component++)
            {
                int sample = Raw(x, y, component);
                if (sample < colorKeyMask[component * 2] || sample > colorKeyMask[component * 2 + 1])
                    return false;
            }
            return true;
        }

        internal Color ConvertPrecise(int x, int y)
        {
            for (int component = 0; component < _components; component++)
                _values[component] = Decode(component, Raw(x, y, component));
            return _colorSpace.Convert(_values);
        }

        internal Color ConvertPreciseMatte(int x, int y, double[] matte, double alpha)
        {
            for (int component = 0; component < _components; component++)
            {
                double decoded = Decode(component, Raw(x, y, component));
                _values[component] = Math.Clamp((decoded - matte[component]) / alpha + matte[component], 0, 1);
            }
            return _colorSpace.Convert(_values);
        }

        internal Color ConvertPreciseBilinear(double x, double y, int width, int height)
        {
            x = Math.Clamp(x, 0, width - 1);
            y = Math.Clamp(y, 0, height - 1);
            int left = (int)Math.Floor(x), top = (int)Math.Floor(y);
            int right = Math.Min(left + 1, width - 1), bottom = Math.Min(top + 1, height - 1);
            double fractionX = x - left, fractionY = y - top;
            for (int component = 0; component < _components; component++)
            {
                double first = Decode(component, Raw(left, top, component));
                double second = Decode(component, Raw(right, top, component));
                double third = Decode(component, Raw(left, bottom, component));
                double fourth = Decode(component, Raw(right, bottom, component));
                double upper = first + fractionX * (second - first);
                double lower = third + fractionX * (fourth - third);
                _values[component] = upper + fractionY * (lower - upper);
            }
            return _colorSpace.Convert(_values);
        }

        internal Color ConvertPreciseArea(double centerX, double centerY, int width, int height,
            int columns, int rows, CancellationToken cancellationToken)
        {
            int left = Math.Clamp((int)Math.Round(centerX - columns / 2d), 0, width - columns);
            int top = Math.Clamp((int)Math.Round(centerY - rows / 2d), 0, height - rows);
            Array.Clear(_values);
            for (int y = top; y < top + rows; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int x = left; x < left + columns; x++)
                    for (int component = 0; component < _components; component++)
                        _values[component] += Decode(component, Raw(x, y, component));
            }
            double area = (double)columns * rows;
            for (int component = 0; component < _components; component++)
                _values[component] /= area;
            return _colorSpace.Convert(_values);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal uint Convert(int x, int y)
        {
            if (_directRgb)
            {
                int offset = y * _rowBytes + x * 3;
                return (uint)(_samples[offset + 2] | _samples[offset + 1] << 8 | _samples[offset] << 16)
                    | 0xFF000000;
            }
            if (_directGray)
            {
                uint gray = _samples[y * _rowBytes + x];
                return gray | gray << 8 | gray << 16 | 0xFF000000;
            }
            if (_directCmykInk)
                return ReadInk(_samples, y * _rowBytes + x * 4);
            if (_directCmyk)
            {
                int offset = y * _rowBytes + x * 4;
                uint ink = ReadInk(_samples, offset);
                int slot = (int)((ink * 2654435761u) >> _cacheShift);
                if (_cacheValid![slot] && _cacheKeys![slot] == ink) return _cacheValues![slot];
                uint color = _cmyk.ToRgb(ink) | 0xFF000000;
                _cacheKeys![slot] = ink;
                _cacheValues![slot] = color;
                _cacheValid[slot] = true;
                return color;
            }
            if (_lookup is not null)
            {
                int sample = Math.Min(Raw(x, y, 0), _lookup.Length - 1);
                if (!_lookupSet![sample])
                {
                    _lookup[sample] = ConvertRaw(sample, 0, 0, 0);
                    _lookupSet[sample] = true;
                }
                return _lookup[sample];
            }
            if (_cacheKeys is not null || _sharedColors is not null)
                return ConvertCacheKey(ReadCacheKey(x, y));
            if (_colorSpace.Palette is not null)
                return Pack(_colorSpace.Palette[Math.Min(Raw(x, y, 0), _colorSpace.Palette.Length - 1)]);
            for (int component = 0; component < _components; component++)
                _values[component] = Decode(component, Raw(x, y, component));
            return ConvertDecoded(_colorSpace);
        }

        private uint ConvertWideCacheKey(int offset)
        {
            ulong key = _components switch
            {
                4 => BinaryPrimitives.ReadUInt64BigEndian(_samples.AsSpan(offset, 8)),
                3 => ((ulong)BinaryPrimitives.ReadUInt32BigEndian(_samples.AsSpan(offset, 4)) << 16)
                    | BinaryPrimitives.ReadUInt16BigEndian(_samples.AsSpan(offset + 4, 2)),
                _ => BinaryPrimitives.ReadUInt32BigEndian(_samples.AsSpan(offset, 4))
            };
            int slot = (int)(unchecked(key * 11400714819323198485UL) >> 51);
            int keySlot = slot * 2;
            if (_cacheValid![slot] && _cacheKeys![keySlot] == (uint)key
                && _cacheKeys[keySlot + 1] == (uint)(key >> 32)) return _cacheValues![slot];
            uint color = ConvertRaw((int)(key >> (16 * (_components - 1))) & 65535,
                (int)(key >> (16 * (_components - 2))) & 65535,
                _components > 2 ? (int)(key >> (16 * (_components - 3))) & 65535 : 0,
                _components > 3 ? (int)key & 65535 : 0);
            _cacheKeys![keySlot] = (uint)key;
            _cacheKeys[keySlot + 1] = (uint)(key >> 32);
            _cacheValues![slot] = color;
            _cacheValid[slot] = true;
            return color;
        }

        /// <summary>Slots for a shared color cache serving an image of the given size.</summary>
        internal static int SharedColorSlots(long pixels) =>
            1 << Math.Clamp(System.Numerics.BitOperations.Log2((ulong)Math.Max(1, pixels)) - 1, 12, 17);

        private uint ConvertCacheKey(uint key)
        {
            if (_bits == 16) return ConvertWideCacheKey(checked((int)key));
            if (_sharedColors is not null)
            {
                // Each slot holds a 24-bit color with a presence bit and its converted value in
                // one 64-bit word, so converters on other rows read whole entries; two
                // converting the same color store the same value.
                int shared = (int)((key * 2654435761u) >> _sharedShift);
                ulong tag = (ulong)(key | 0x01000000u) << 32;
                ulong entry = _sharedColors[shared];
                if ((entry & 0xFFFFFFFF00000000ul) == tag) return (uint)entry;
                uint converted = ConvertRaw((int)(key >> 16) & 255, (int)(key >> 8) & 255,
                    (int)key & 255, 0);
                _sharedColors[shared] = tag | converted;
                return converted;
            }
            int slot = (int)((key * 2654435761u) >> _cacheShift);
            if (_cacheValid![slot] && _cacheKeys![slot] == key) return _cacheValues![slot];
            uint color = ConvertRaw((int)(key >> (8 * (_components - 1))) & 255,
                _components > 1 ? (int)(key >> (8 * (_components - 2))) & 255 : 0,
                _components > 2 ? (int)(key >> (8 * (_components - 3))) & 255 : 0,
                _components > 3 ? (int)key & 255 : 0);
            _cacheKeys![slot] = key;
            _cacheValues![slot] = color;
            _cacheValid[slot] = true;
            return color;
        }

        internal void ConvertAreaRow(int py, int planeHeight,
            int sourceWidth, int sourceHeight, Span<long> coverage, Span<uint> destination,
            CancellationToken cancellationToken)
        {
            for (int sample = 0; sample < 2; sample++)
            {
                if (_lookupSet![sample]) continue;
                _lookup![sample] = ConvertRaw(sample, 0, 0, 0);
                _lookupSet[sample] = true;
            }
            PdfBinaryAreaSampler.SampleRow(_samples, _rowBytes,
                _binaryRows?[py] ?? PdfBinaryAreaSampler.Row.Create(py, sourceHeight, planeHeight), _binaryColumns!,
                _lookup![0], _lookup[1], coverage, destination, cancellationToken);
        }

        internal uint ConvertArea(int px, int py, int planeWidth, int planeHeight,
            int sourceWidth, int sourceHeight, CancellationToken cancellationToken)
        {
            if (_binaryColumns is not null)
            {
                for (int sample = 0; sample < 2; sample++)
                {
                    if (_lookupSet![sample]) continue;
                    _lookup![sample] = ConvertRaw(sample, 0, 0, 0);
                    _lookupSet[sample] = true;
                }
                // Each converter serves one fixed output grid and owns its row range.
                if (_binaryRowIndex != py)
                {
                    _binaryRow = _binaryRows?[py] ?? PdfBinaryAreaSampler.Row.Create(py, sourceHeight, planeHeight);
                    _binaryRowIndex = py;
                }
                return PdfBinaryAreaSampler.Sample(_samples, _rowBytes,
                    _binaryColumns![px], _binaryRow, _lookup![0], _lookup[1], cancellationToken);
            }
            AreaSpan column = _areaColumns?[px] ?? AreaSpan.Create(px, sourceWidth, planeWidth);
            AreaSpan row = _areaRows?[py] ?? AreaSpan.Create(py, sourceHeight, planeHeight);
            if (column.Length <= 0 || row.Length <= 0) return 0;
            double first = 0, second = 0, third = 0, fourth = 0;
            if (_directCmykInk)
            {
                for (int y = row.First; y < row.End; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double vertical = row.Weight(y);
                    int sampleOffset = y * _rowBytes + column.First * 4;
                    for (int x = column.First; x < column.End; x++, sampleOffset += 4)
                    {
                        double weight = vertical * column.Weight(x);
                        uint ink = ReadInk(_samples, sampleOffset);
                        first += (byte)ink * weight;
                        second += (byte)(ink >> 8) * weight;
                        third += (byte)(ink >> 16) * weight;
                        fourth += (byte)(ink >> 24) * weight;
                    }
                }
            }
            else if (_directCmyk)
            {
                for (int y = row.First; y < row.End; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double vertical = row.Weight(y);
                    int sampleOffset = y * _rowBytes + column.First * 4;
                    for (int x = column.First; x < column.End; x++, sampleOffset += 4)
                    {
                        double weight = vertical * column.Weight(x);
                        uint ink = ReadInk(_samples, sampleOffset);
                        int slot = (int)((ink * 2654435761u) >> _cacheShift);
                        uint color;
                        if (_cacheValid![slot] && _cacheKeys![slot] == ink)
                            color = _cacheValues![slot];
                        else
                        {
                            color = _cmyk.ToRgb(ink) | 0xFF000000;
                            _cacheKeys![slot] = ink;
                            _cacheValues![slot] = color;
                            _cacheValid[slot] = true;
                        }
                        first += (byte)color * weight;
                        second += (byte)(color >> 8) * weight;
                        third += (byte)(color >> 16) * weight;
                        fourth += (byte)(color >> 24) * weight;
                    }
                }
            }
            else if (_bits == 8 && _components == 4 && _cacheKeys is not null)
            {
                for (int y = row.First; y < row.End; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double vertical = row.Weight(y);
                    int sampleOffset = y * _rowBytes + column.First * 4;
                    for (int x = column.First; x < column.End; x++, sampleOffset += 4)
                    {
                        double weight = vertical * column.Weight(x);
                        uint color = ConvertCacheKey(BinaryPrimitives.ReadUInt32BigEndian(
                            _samples.AsSpan(sampleOffset, 4)));
                        first += (byte)color * weight;
                        second += (byte)(color >> 8) * weight;
                        third += (byte)(color >> 16) * weight;
                        fourth += (byte)(color >> 24) * weight;
                    }
                }
            }
            else if (_bits == 8 && _components == 3 && _cacheKeys is not null
                && !_directRgb && !_directRgbInk)
            {
                for (int y = row.First; y < row.End; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double vertical = row.Weight(y);
                    int sampleOffset = y * _rowBytes + column.First * 3;
                    for (int x = column.First; x < column.End; x++, sampleOffset += 3)
                    {
                        double weight = vertical * column.Weight(x);
                        uint key = (uint)(_samples[sampleOffset] << 16
                            | _samples[sampleOffset + 1] << 8 | _samples[sampleOffset + 2]);
                        uint color = ConvertCacheKey(key);
                        first += (byte)color * weight;
                        second += (byte)(color >> 8) * weight;
                        third += (byte)(color >> 16) * weight;
                        fourth += (byte)(color >> 24) * weight;
                    }
                }
            }
            else
            {
                for (int y = row.First; y < row.End; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double vertical = row.Weight(y);
                    for (int x = column.First; x < column.End; x++)
                    {
                        double weight = vertical * column.Weight(x);
                        if (_directRgb)
                        {
                            int offset = y * _rowBytes + x * 3;
                            first += _samples[offset + 2] * weight;
                            second += _samples[offset + 1] * weight;
                            third += _samples[offset] * weight;
                            fourth += 255 * weight;
                        }
                        else if (_directGray)
                        {
                            byte gray = _samples[y * _rowBytes + x];
                            first += gray * weight;
                            second += gray * weight;
                            third += gray * weight;
                            fourth += 255 * weight;
                        }
                        else
                        {
                            uint color;
                            if (_bits == 8 && _components == 1 && _lookup is not null)
                            {
                                int sample = _samples[y * _rowBytes + x];
                                if (!_lookupSet![sample])
                                {
                                    _lookup[sample] = ConvertRaw(sample, 0, 0, 0);
                                    _lookupSet[sample] = true;
                                }
                                color = _lookup[sample];
                            }
                            else color = Convert(x, y);
                            first += (byte)color * weight;
                            second += (byte)(color >> 8) * weight;
                            third += (byte)(color >> 16) * weight;
                            fourth += (byte)(color >> 24) * weight;
                        }
                    }
                }
            }
            double area = column.Length * row.Length;
            return (uint)Math.Clamp(Math.Round(first / area), 0, 255)
                | (uint)Math.Clamp(Math.Round(second / area), 0, 255) << 8
                | (uint)Math.Clamp(Math.Round(third / area), 0, 255) << 16
                | (uint)Math.Clamp(Math.Round(fourth / area), 0, 255) << 24;
        }

        internal static AreaSpan[] CreateAreaSpans(int sourceLength, int destinationLength)
        {
            var spans = new AreaSpan[destinationLength];
            for (int index = 0; index < spans.Length; index++)
                spans[index] = AreaSpan.Create(index, sourceLength, destinationLength);
            return spans;
        }

        internal readonly struct AreaSpan
        {
            internal int First { get; }
            internal int End { get; }
            internal double Length { get; }
            private readonly double _firstWeight;
            private readonly double _lastWeight;

            private AreaSpan(double start, double end)
            {
                First = (int)start;
                End = (int)Math.Ceiling(end);
                Length = end - start;
                _firstWeight = Math.Min(First + 1, end) - Math.Max(First, start);
                _lastWeight = Math.Min(End, end) - Math.Max(End - 1, start);
            }

            internal static AreaSpan Create(int index, int sourceLength, int destinationLength)
            {
                double start = index * (double)sourceLength / destinationLength;
                double end = (index + 1) * (double)sourceLength / destinationLength;
                return new AreaSpan(start, end);
            }

            internal static AreaSpan FromFootprint(double center, double length, int sourceLength)
                => FromRange(center - length / 2, center + length / 2, sourceLength);

            internal static AreaSpan FromRange(double start, double end, int sourceLength)
                => new(Math.Clamp(start, 0, sourceLength), Math.Clamp(end, 0, sourceLength));

            internal double Weight(int index) => index == First
                ? _firstWeight : index == End - 1 ? _lastWeight : 1;
        }

        private uint ConvertRaw(int first, int second, int third, int fourth)
        {
            if (_directRgbInk)
                return PdfDeviceCmyk.FromRgb((byte)first, (byte)second, (byte)third);
            if (_colorSpace.Palette is not null)
                return Pack(_colorSpace.Palette[Math.Min(first, _colorSpace.Palette.Length - 1)]);
            ReadOnlySpan<int> raw = [first, second, third, fourth];
            for (int component = 0; component < _components; component++)
                _values[component] = Decode(component, raw[component]);
            return ConvertDecoded(_colorSpace);
        }

        private uint ConvertDecoded(ImageColorSpace space)
        {
            if (_targetInk && space.Components == 4 && space.Profile is not null
                && space.ComponentRange is null && SameProfile(space.Profile, _targetProfile))
                return Color.CmykInk(_values[0], _values[1], _values[2], _values[3]);
            if (_targetInk && space.Components == 3 && space.Profile is not null
                && space.Palette is null && space.Converter is null && space.MultiConverter is null
                && space.ComponentRange is null && !space.DoesNotPaint
                && _targetProfile is { CanConvertFromXyz: true })
            {
                // The ink destination consumes XYZ directly, so display RGB conversion is unnecessary.
                Span<double> xyz = stackalloc double[3];
                space.Profile.ToXyz(_values.AsSpan(0, 3), xyz);
                Span<double> ink = stackalloc double[4];
                _targetProfile.FromXyz(xyz, ink);
                return Color.CmykInk(ink[0], ink[1], ink[2], ink[3]);
            }
            // Plain DeviceCMYK into ink packs its own ink, and Pack never reads the display
            // channels of an untagged ink, so they are left unconverted. Its spot tint is zero.
            if (_targetInk && space is { Components: 4, Profile: null, Converter: null, MultiConverter: null,
                Palette: null, ComponentRange: null, DoesNotPaint: false } && _values.Length >= 4)
                return _preserveSpotZero ? 0 : Color.CmykInk(_values[0], _values[1], _values[2], _values[3]);
            return Pack(space.Convert(_values));
        }

        private uint Pack(Color color)
        {
            if (_preserveSpotZero && color.SpotTint <= 0) return 0;
            if (_targetInk) return ColorInk(color, _targetProfile);
            color = ColorRgb(color, _targetProfile);
            return (uint)(color.Blue | color.Green << 8 | color.Red << 16) | 0xFF000000;
        }

        internal uint ConvertMatte(int x, int y, double[] matte, byte alpha)
        {
            int slot = -1;
            uint key = 0;
            if (_lookup is not null)
            {
                slot = Math.Min(Raw(x, y, 0), _lookup.Length - 1);
                if (_lookupSet![slot] && _matteAlpha![slot] == alpha) return _lookup[slot];
            }
            else if (_cacheKeys is not null)
            {
                key = ReadCacheKey(x, y);
                slot = (int)(((key ^ alpha) * 2654435761u) >> _cacheShift);
                if (_cacheValid![slot] && _cacheKeys[slot] == key && _matteAlpha![slot] == alpha)
                    return _cacheValues![slot];
            }
            ImageColorSpace space = _colorSpace.PaletteBase ?? _colorSpace;
            int paletteOffset = _colorSpace.Palette is null ? 0
                : Math.Min(Raw(x, y, 0), _colorSpace.Palette.Length - 1) * space.Components;
            for (int component = 0; component < space.Components; component++)
            {
                double value = _colorSpace.PaletteSamples is byte[] palette
                    ? space.DefaultValue(component, palette[paletteOffset + component] / 255d)
                    : Decode(component, Raw(x, y, component));
                _values[component] = (value - matte[component]) * (255d / alpha) + matte[component];
            }
            uint color = ConvertDecoded(space);
            if (_lookup is not null)
            {
                _lookup[slot] = color;
                _lookupSet![slot] = true;
                _matteAlpha![slot] = alpha;
            }
            else if (_cacheKeys is not null)
            {
                _cacheKeys[slot] = key;
                _cacheValues![slot] = color;
                _cacheValid![slot] = true;
                _matteAlpha![slot] = alpha;
            }
            return color;
        }

        private double Decode(int component, int sample)
        {
            double normalized = sample / (double)_maximum;
            return _decode[component * 2] + normalized
                * (_decode[component * 2 + 1] - _decode[component * 2]);
        }
    }

    private static void WritePackedSample(
        byte[] target, int bitOffset, int bits, uint value)
    {
        for (int bit = bits - 1; bit >= 0; bit--, bitOffset++)
            if ((value & (1u << bit)) != 0)
                target[bitOffset / 8] |= (byte)(1 << (7 - bitOffset % 8));
    }

    private bool TryGetGraphicsState(PdfDictionary resources, PdfName resourceName,
        out double? fillAlpha, out double? strokeAlpha, out RendererBlendMode? blendMode,
        out bool unsupportedBlend, out PdfObject? softMaskValue, out PdfObject? fontValue,
        out PdfDictionary? strokeSettings)
    {
        fillAlpha = strokeAlpha = null;
        blendMode = null;
        unsupportedBlend = false;
        softMaskValue = null;
        fontValue = null;
        strokeSettings = null;
        if (!resources.TryGetValue(Name("ExtGState"), out PdfObject? statesValue)
            || Resolve(statesValue) is not PdfDictionary states
            || !states.TryGetValue(resourceName, out PdfObject? stateValue)
            || Resolve(stateValue) is not PdfDictionary dictionary)
            return false;
        strokeSettings = dictionary;
        ReadGraphicsState(dictionary, out fillAlpha, out strokeAlpha, out blendMode,
            out unsupportedBlend, out softMaskValue, out fontValue);
        return true;
    }

    private void ReadGraphicsState(PdfDictionary dictionary,
        out double? fillAlpha, out double? strokeAlpha, out RendererBlendMode? blendMode,
        out bool unsupportedBlend, out PdfObject? softMaskValue, out PdfObject? fontValue)
    {
        blendMode = null;
        unsupportedBlend = false;
        fillAlpha = Alpha(dictionary, "ca");
        strokeAlpha = Alpha(dictionary, "CA");
        dictionary.TryGetValue(Name("SMask"), out softMaskValue);
        dictionary.TryGetValue(Name("Font"), out fontValue);
        if (dictionary.TryGetValue(Name("BM"), out PdfObject? blendValue))
        {
            PdfObject blend = Resolve(blendValue);
            if (blend is PdfName name)
            {
                unsupportedBlend = !TryReadBlendMode(name, out RendererBlendMode parsed);
                if (!unsupportedBlend) blendMode = parsed;
            }
            else if (blend is PdfArray array)
            {
                unsupportedBlend = true;
                foreach (PdfObject item in array)
                    if (Resolve(item) is PdfName candidate
                        && TryReadBlendMode(candidate, out RendererBlendMode parsed))
                    {
                        blendMode = parsed;
                        unsupportedBlend = false;
                        break;
                    }
            }
            else unsupportedBlend = true;
        }
        double? Alpha(PdfDictionary source, string key)
        {
            if (!source.TryGetValue(Name(key), out PdfObject? value)) return null;
            double alpha = Number(Resolve(value));
            return double.IsFinite(alpha) ? Math.Clamp(alpha, 0, 1) : 1;
        }
    }

    private GraphicsState ApplyGraphicsStrokeSettings(GraphicsState state,
        PdfDictionary dictionary, HashSet<string> diagnostics)
    {
        foreach (string key in new[] { "LW", "LC", "LJ", "ML", "D", "SA" })
        {
            if (!dictionary.TryGetValue(Name(key), out PdfObject? value)) continue;
            try
            {
                if (key == "SA")
                {
                    if (Resolve(value) is not PdfBoolean adjustment)
                        throw new FormatException("A graphics-state stroke adjustment flag is invalid.");
                    state = state with { StrokeAdjust = adjustment.Value };
                    continue;
                }
                if (key == "D")
                {
                    PdfArray dash = ResolveArray(value, 2, "A graphics-state dash pattern");
                    if (Resolve(dash[0]) is not PdfArray array)
                        throw new FormatException("A graphics-state dash array is invalid.");
                    double[] pattern = [.. array.Select(item => Number(Resolve(item)))];
                    double phase = Number(Resolve(dash[1]));
                    double cycle = pattern.Sum() * (pattern.Length % 2 == 0 ? 1 : 2);
                    if (pattern.Any(length => !double.IsFinite(length) || length < 0)
                        || pattern.Length > 0 && cycle == 0
                        || !double.IsFinite(cycle) || !double.IsFinite(phase))
                        throw new FormatException("A graphics-state dash pattern is invalid.");
                    if (phase < 0 && pattern.Length > 0)
                        phase = (phase % cycle + cycle) % cycle;
                    state = state with { DashPattern = Array.AsReadOnly(pattern), DashPhase = phase };
                    continue;
                }
                double number = Number(Resolve(value));
                if (!double.IsFinite(number))
                    throw new FormatException("A graphics-state stroke value is invalid.");
                switch (key)
                {
                    case "LW":
                        if (number < 0) throw new FormatException("A graphics-state line width is invalid.");
                        state = state with { LineWidth = number };
                        break;
                    case "LC":
                    case "LJ":
                        if (number != Math.Truncate(number) || number is < 0 or > 2)
                            throw new FormatException("A graphics-state line style is invalid.");
                        state = key == "LC"
                            ? state with { LineCap = (RendererLineCap)(int)number }
                            : state with { LineJoin = (RendererLineJoin)(int)number };
                        break;
                    case "ML":
                        if (number < 1)
                        {
                            if (!_document.UsesCompatibilityRecovery)
                                throw new FormatException("A graphics-state miter limit is invalid.");
                            diagnostics.Add("An invalid graphics-state miter limit was clamped to one.");
                            number = 1;
                        }
                        state = state with { MiterLimit = number };
                        break;
                }
            }
            catch (FormatException) when (_document.UsesCompatibilityRecovery)
            {
                diagnostics.Add($"An invalid graphics-state /{key} stroke setting was ignored.");
            }
        }
        return state;
    }

    // Only the ISO 32000 names; Enum.TryParse also accepted numbers and comma lists such as /2.
    private static readonly Dictionary<string, RendererBlendMode> BlendModeNames =
        Enum.GetValues<RendererBlendMode>().ToDictionary(mode => mode.ToString(), StringComparer.Ordinal);

    private static bool TryReadBlendMode(PdfName name, out RendererBlendMode mode) =>
        BlendModeNames.TryGetValue(name.ValueAsLatin1(), out mode);

    private int PositiveInteger(PdfDictionary dictionary, string key)
    {
        if (!dictionary.TryGetValue(Name(key), out PdfObject? value)
            || Resolve(value) is not PdfInteger integer || integer.Value <= 0 || integer.Value > int.MaxValue)
            throw new FormatException($"An image /{key} value is invalid.");
        return (int)integer.Value;
    }

    private string NameValue(PdfDictionary dictionary, string key) =>
        dictionary.TryGetValue(Name(key), out PdfObject? value) && Resolve(value) is PdfName name
            ? name.ValueAsLatin1() : string.Empty;

    private bool IsName(PdfDictionary dictionary, string key, string expected) =>
        NameValue(dictionary, key) == expected;

    private PdfArray ResolveArray(PdfObject value, int count, string description)
    {
        if (Resolve(value) is not PdfArray array || array.Count != count)
            throw new FormatException($"{description} is invalid.");
        return array;
    }

    private PdfObject Resolve(PdfObject value)
    {
        if (value is not PdfIndirectReference reference) return value;
        PdfObject resolved = _document.Resolve(reference);
        return resolved is not PdfIndirectReference ? resolved : ResolveReferenceChain(reference, resolved);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private PdfObject ResolveReferenceChain(PdfIndirectReference first, PdfObject value)
    {
        Span<(int Number, int Generation)> visited = stackalloc (int, int)[32];
        visited[0] = (first.ObjectNumber, first.Generation);
        int count = 1;
        while (value is PdfIndirectReference reference)
        {
            if (count == visited.Length)
                throw new FormatException("An image resource contains an invalid reference chain.");
            for (int index = 0; index < count; index++)
                if (visited[index].Number == reference.ObjectNumber && visited[index].Generation == reference.Generation)
                    throw new FormatException("An image resource contains an invalid reference chain.");
            visited[count++] = (reference.ObjectNumber, reference.Generation);
            value = _document.Resolve(reference);
        }
        return value;
    }

    private static PdfName Name(string value) => new(System.Text.Encoding.ASCII.GetBytes(value));

    // A group surface copies its backdrop and composites back into it, so it never needs to
    // extend past the surface it is drawn on, which can itself be a smaller group surface.
    private static (int Left, int Top, int Right, int Bottom) Within(
        (int Left, int Top, int Right, int Bottom) bounds, RasterSurface surface)
    {
        int left = Math.Clamp(bounds.Left, surface.Left, surface.Right);
        int top = Math.Clamp(bounds.Top, surface.Top, surface.Bottom);
        return (left, top, Math.Clamp(bounds.Right, left, surface.Right),
            Math.Clamp(bounds.Bottom, top, surface.Bottom));
    }

    // Where an image that could not be drawn would have gone: the whole pixels inside its corners' box, so an
    // image exactly the size of a redaction box counts as under it. One thinner than a pixel keeps the pixels
    // it touches, so it is never lost from the count.
    private static (int Left, int Top, int Right, int Bottom) UndrawnImageArea(Matrix transform,
        int width, int height, double scaleX, double scaleY)
    {
        Point[] corners = [transform.Apply(0, 0), transform.Apply(1, 0), transform.Apply(1, 1), transform.Apply(0, 1)];
        double minimumX = corners.Min(point => point.X) * scaleX, maximumX = corners.Max(point => point.X) * scaleX;
        double minimumY = height - corners.Max(point => point.Y) * scaleY;
        double maximumY = height - corners.Min(point => point.Y) * scaleY;
        int left = (int)Math.Clamp(Math.Ceiling(minimumX), 0, width), right = (int)Math.Clamp(Math.Floor(maximumX), 0, width);
        int top = (int)Math.Clamp(Math.Ceiling(minimumY), 0, height), bottom = (int)Math.Clamp(Math.Floor(maximumY), 0, height);
        if (right <= left)
            (left, right) = ((int)Math.Clamp(Math.Floor(minimumX), 0, width), (int)Math.Clamp(Math.Ceiling(maximumX), 0, width));
        if (bottom <= top)
            (top, bottom) = ((int)Math.Clamp(Math.Floor(minimumY), 0, height), (int)Math.Clamp(Math.Ceiling(maximumY), 0, height));
        return (left, top, right, bottom);
    }

    private static (int Left, int Top, int Right, int Bottom) GetRasterBounds(
        IReadOnlyList<ClipRegion> clips, Point[]? explicitBounds,
        int width, int height, double scaleX, double scaleY)
    {
        double minimumX = 0, minimumY = 0;
        double maximumX = width / scaleX, maximumY = height / scaleY;
        Intersect(explicitBounds);
        if (minimumX >= maximumX || minimumY >= maximumY)
            return (0, 0, 0, 0);
        int left = (int)Math.Clamp(Math.Floor(minimumX * scaleX), 0, width);
        int right = (int)Math.Clamp(Math.Ceiling(maximumX * scaleX), 0, width);
        int top = (int)Math.Clamp(height - Math.Ceiling(maximumY * scaleY), 0, height);
        int bottom = (int)Math.Clamp(height - Math.Floor(minimumY * scaleY), 0, height);
        foreach (ClipRegion clip in clips)
        {
            left = Math.Max(left, clip.Mask.Left);
            top = Math.Max(top, clip.Mask.Top);
            right = Math.Min(right, clip.Mask.Right);
            bottom = Math.Min(bottom, clip.Mask.Bottom);
        }
        if (right <= left || bottom <= top) return (0, 0, 0, 0);
        return (left, top, right, bottom);

        void Intersect(Point[]? polygon)
        {
            if (polygon is null || polygon.Length == 0) return;
            minimumX = Math.Max(minimumX, polygon.Min(point => point.X));
            minimumY = Math.Max(minimumY, polygon.Min(point => point.Y));
            maximumX = Math.Min(maximumX, polygon.Max(point => point.X));
            maximumY = Math.Min(maximumY, polygon.Max(point => point.Y));
        }
    }

    private static void FillPaths(RasterSurface pixels, int width, int height, double scaleX,
        double scaleY, IReadOnlyList<List<Point>> paths, Color color, double alpha, bool evenOdd,
        RendererBlendMode blendMode, IReadOnlyList<ClipRegion> clips,
        GraphicsSoftMask? graphicsSoftMask, KnockoutState? knockout,
        CancellationToken cancellationToken, bool alphaIsShape = false, bool glyph = false)
    {
        if (color.DoesNotPaint) return;
        var frame = new RasterFrame(width, height, scaleX, scaleY);
        (int Left, int Top, int Right, int Bottom)? bounds =
            (pixels.Left, pixels.Top, pixels.Right, pixels.Bottom);
        int geometricClips = 0;
        bool antialiasedClip = false;
        foreach (ClipRegion clip in clips)
        {
            if (clip.StorageBounds) continue;
            geometricClips++;
            antialiasedClip |= clip.Mask.Coverage is not null;
        }
        // Identical geometric clips are recognized by whole-mask coverage. Retain
        // that comparison when a single antialiased clip may be idempotent.
        if (geometricClips == 1 && antialiasedClip) bounds = null;
        // A glyph is never a table rule: a small I or l keeps its true coverage, as the glyph
        // cache paints it, instead of snapping to a solid pixel.
        CoverageMask mask = (glyph ? null : ThinRectangle(paths, frame)) ?? RasterizeFill(paths, evenOdd, frame, rent: true,
            bounds: bounds);
        try
        {
            PaintCoverage(pixels, width, mask, color, alpha, blendMode, clips,
                graphicsSoftMask, knockout, cancellationToken, alphaIsShape);
        }
        finally
        {
            mask.Return();
        }
    }

    // A filled axis-aligned rectangle thinner than a device pixel, typically a table rule, is
    // painted one whole pixel across its thin side, as PDFium, Poppler and Acrobat's thin-line
    // enhancement draw it; at exact coverage it came out as a faint gray line. Its long side
    // snaps to whole pixels too. Wider, rotated and zero-area rectangles keep their geometry.
    // Every fill route uses it: ordinary fills, combined opaque process fills on ink pages, and
    // the clip a pattern fill is painted through.
    private static CoverageMask? ThinRectangle(IReadOnlyList<List<Point>> paths, RasterFrame frame)
    {
        List<Point>? single = null;
        foreach (List<Point> path in paths)
        {
            if (path.Count < 3) continue;
            if (single is not null) return null;
            single = path;
        }
        if (single is null || single.Count is not (4 or 5)) return null;
        Point[] p = frame.ToPixels(single);
        if (p.Length == 5 && p[0] != p[4]) return null;
        bool aligned = p[0].X == p[1].X && p[1].Y == p[2].Y && p[2].X == p[3].X && p[3].Y == p[0].Y
            || p[0].Y == p[1].Y && p[1].X == p[2].X && p[2].Y == p[3].Y && p[3].X == p[0].X;
        if (!aligned) return null;
        double left = Math.Min(p[0].X, p[2].X), right = Math.Max(p[0].X, p[2].X);
        double top = Math.Min(p[0].Y, p[2].Y), bottom = Math.Max(p[0].Y, p[2].Y);
        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(top) || !double.IsFinite(bottom))
            return null;
        double wide = right - left, tall = bottom - top;
        if (!(wide > 0) || !(tall > 0) || wide >= 1 && tall >= 1) return null;
        (int Start, int End) Span(double start, double end) => end - start < 1
            ? ((int)Math.Floor((start + end) / 2), (int)Math.Floor((start + end) / 2) + 1)
            : ((int)Math.Floor(start + 0.5), Math.Max((int)Math.Floor(start + 0.5) + 1, (int)Math.Floor(end + 0.5)));
        (int x0, int x1) = Span(left, right);
        (int y0, int y1) = Span(top, bottom);
        return CoverageMask.Rectangle(Math.Clamp(x0, 0, frame.Width), Math.Clamp(y0, 0, frame.Height),
            Math.Clamp(x1, 0, frame.Width), Math.Clamp(y1, 0, frame.Height));
    }

    private static void StrokePaths(RasterSurface pixels, int width, int height, double scaleX,
        double scaleY, IReadOnlyList<List<Point>> paths, Color color, double alpha,
        double lineWidth, RendererLineCap lineCap, RendererLineJoin lineJoin,
        double miterLimit, RendererBlendMode blendMode,
        IReadOnlyList<ClipRegion> clips, GraphicsSoftMask? graphicsSoftMask,
        KnockoutState? knockout,
        CancellationToken cancellationToken, bool alphaIsShape = false, bool strokeAdjust = false,
        Matrix? userTransform = null, bool strokeAddsWeight = false)
    {
        if (color.DoesNotPaint) return;
        var frame = new RasterFrame(width, height, scaleX, scaleY);
        CoverageMask mask = RasterizeStroke(paths, lineWidth, lineCap, lineJoin, miterLimit, frame,
            rent: true, bounds: (pixels.Left, pixels.Top, pixels.Right, pixels.Bottom), strokeAdjust: strokeAdjust,
            userTransform: userTransform, strokeAddsWeight: strokeAddsWeight);
        try
        {
            PaintCoverage(pixels, width, mask, color, alpha, blendMode, clips,
                graphicsSoftMask, knockout, cancellationToken, alphaIsShape);
        }
        finally
        {
            mask.Return();
        }
    }

    private static void AddCubic(List<Point> path, Point start, Point control1,
        Point control2, Point end)
    {
        // Reserve the curve's points in one step instead of growing through several resizes.
        if (path.Capacity - path.Count < 16) path.Capacity = Math.Max(path.Capacity * 2, path.Count + 16);
        for (int step = 1; step <= 16; step++)
        {
            double t = step / 16d, u = 1 - t;
            path.Add(new Point(u * u * u * start.X + 3 * u * u * t * control1.X
                + 3 * u * t * t * control2.X + t * t * t * end.X,
                u * u * u * start.Y + 3 * u * u * t * control1.Y
                + 3 * u * t * t * control2.Y + t * t * t * end.Y));
        }
    }

    private List<List<Point>> FlattenGlyphOutline(
        PdfGlyphOutline outline, Matrix transform)
    {
        IReadOnlyList<Point[]> source = _glyphPathCache.GetOrAdd(
            outline, FlattenGlyphOutlineCore);
        var paths = new List<List<Point>>(source.Count);
        foreach (Point[] sourcePath in source)
        {
            var path = new List<Point>(sourcePath.Length);
            foreach (Point point in sourcePath)
                path.Add(transform.Apply(point.X, point.Y));
            paths.Add(path);
        }
        return paths;
    }

    private static IReadOnlyList<Point[]> FlattenGlyphOutlineCore(
        PdfGlyphOutline outline)
    {
        var paths = new List<Point[]>(outline.Contours.Count);
        var path = new List<Point>();
        foreach (PdfGlyphContour contour in outline.Contours)
        {
            path.Clear();
            IReadOnlyList<PdfGlyphPoint> points = contour.Points;
            if (points.Count == 0) continue;
            PdfGlyphPoint first = points[0], last = points[^1];
            if (points.Any(point => point.IsCubicControl))
            {
                if (!first.OnCurve) continue;
                var cubicPath = path;
                cubicPath.Add(new(first.X, first.Y));
                bool valid = true;
                for (int cubicIndex = 1; cubicIndex < points.Count;)
                {
                    PdfGlyphPoint point = points[cubicIndex];
                    if (point.OnCurve)
                    {
                        cubicPath.Add(new Point(point.X, point.Y));
                        cubicIndex++;
                    }
                    else if (point.IsCubicControl && cubicIndex + 2 < points.Count
                        && points[cubicIndex + 1].IsCubicControl
                        && points[cubicIndex + 2].OnCurve)
                    {
                        AddCubic(cubicPath, cubicPath[^1],
                            new Point(point.X, point.Y),
                            new Point(points[cubicIndex + 1].X,
                                points[cubicIndex + 1].Y),
                            new Point(points[cubicIndex + 2].X,
                                points[cubicIndex + 2].Y));
                        cubicIndex += 3;
                    }
                    else
                    {
                        valid = false;
                        break;
                    }
                }
                if (!valid) continue;
                if (cubicPath[^1] != cubicPath[0]) cubicPath.Add(cubicPath[0]);
                paths.Add([.. cubicPath]);
                continue;
            }
            PdfGlyphPoint start;
            int index, consumed;
            if (first.OnCurve)
            {
                start = first;
                index = 1;
                consumed = 1;
            }
            else if (last.OnCurve)
            {
                start = last;
                index = 0;
                consumed = 1;
            }
            else
            {
                start = Midpoint(last, first);
                index = 0;
                consumed = 0;
            }
            path.Add(new(start.X, start.Y));
            PdfGlyphPoint current = start;
            while (consumed < points.Count)
            {
                PdfGlyphPoint point = points[index % points.Count];
                if (point.OnCurve)
                {
                    path.Add(new Point(point.X, point.Y));
                    current = point;
                    index++;
                    consumed++;
                    continue;
                }
                PdfGlyphPoint next = points[(index + 1) % points.Count];
                PdfGlyphPoint end = next.OnCurve ? next : Midpoint(point, next);
                for (int step = 1; step <= 12; step++)
                {
                    double t = step / 12d, u = 1 - t;
                    path.Add(new Point(
                        u * u * current.X + 2 * u * t * point.X + t * t * end.X,
                        u * u * current.Y + 2 * u * t * point.Y + t * t * end.Y));
                }
                current = end;
                index++;
                consumed++;
                if (next.OnCurve)
                {
                    index++;
                    consumed++;
                }
            }
            if (path[^1] != path[0]) path.Add(path[0]);
            paths.Add([.. path]);
        }
        return paths;

        static PdfGlyphPoint Midpoint(PdfGlyphPoint first, PdfGlyphPoint second) =>
            new((first.X + second.X) / 2, (first.Y + second.Y) / 2, true);
    }

    private static void SetPixel(RasterSurface pixels, int width, int x, int y,
        in Color color, double opacity, RendererBlendMode blendMode,
        GraphicsSoftMask? graphicsSoftMask = null, KnockoutState? knockout = null, double shape = 1,
        bool alphaIsShape = false, bool recordShape = true, uint? resolvedInk = null,
        RasterSurface.PreparedSpotPaint? preparedSpotPaint = null)
    {
        if (color.DoesNotPaint || !pixels.Contains(x, y)) return;
        int offset = pixels.Offset(x, y);
        if (pixels.PreciseRgb is not null)
        {
            // As below: the clamped opacity times the mask value, so group alpha accumulates it too.
            PaintPrecisePixel(pixels, offset, color, graphicsSoftMask is null ? opacity
                : Math.Clamp(opacity, 0, 1) * graphicsSoftMask.At(x, y) / 255d, blendMode, knockout);
            return;
        }
        if ((knockout is not null || pixels.GroupShape is not null) && alphaIsShape)
        {
            opacity = Math.Clamp(opacity, 0, 1) * (graphicsSoftMask?.At(x, y) ?? 255) / 255d;
            shape = opacity;
            graphicsSoftMask = null;
        }
        bool newShape = recordShape && (knockout?.RecordShape(x, y, Math.Clamp(shape, 0, 1)) ?? true);
        if (newShape && pixels.GroupShape is not null)
        {
            double coverage = Math.Clamp(shape, 0, 1);
            pixels.GroupShape[offset / 4] = (byte)Math.Round(coverage * 255
                + pixels.GroupShape[offset / 4] * (1 - coverage));
        }
        if (knockout is not null && shape < 1)
        {
            shape = Math.Clamp(shape, 0, 1);
            if (shape == 0) return;
            knockout.PrepareImmediatePixel(pixels, x, y);
            Span<byte> immediate = stackalloc byte[4];
            pixels.Data.AsSpan(offset, 4).CopyTo(immediate);
            double immediateAlpha = pixels.Alpha(offset) / 255d;
            byte immediateGroupAlpha = pixels.GroupAlpha?[offset / 4] ?? 0;
            knockout.PreparePixel(pixels, x, y);
            SetPixel(pixels, width, x, y, color, opacity / shape, blendMode, graphicsSoftMask,
                recordShape: false, resolvedInk: resolvedInk);
            double initialWeight = (1 - shape) * immediateAlpha;
            double paintedWeight = shape * pixels.Alpha(offset) / 255d;
            double resultAlpha = initialWeight + paintedWeight;
            if (resultAlpha > 0)
                for (int channel = 0; channel < (pixels.Ink is null ? 3 : 4); channel++)
                    pixels[offset + channel] = (byte)Math.Round(Math.Clamp(
                        (immediate[channel] * initialWeight + pixels[offset + channel] * paintedWeight)
                            / resultAlpha, 0, 255));
            pixels.SetAlpha(offset, (byte)Math.Round(resultAlpha * 255));
            pixels.GroupAlpha?[offset / 4] = (byte)Math.Round(
                    immediateGroupAlpha * (1 - shape) + pixels.GroupAlpha[offset / 4] * shape);
            return;
        }
        knockout?.PreparePixel(pixels, x, y);
        double sourceAlpha = Math.Clamp(opacity, 0, 1);
        if (graphicsSoftMask is not null)
            sourceAlpha *= graphicsSoftMask.At(x, y) / 255d;
        if (pixels.GroupAlpha is not null)
        {
            int index = offset / 4;
            pixels.GroupAlpha[index] = (byte)Math.Round(sourceAlpha * 255
                + pixels.GroupAlpha[index] * (1 - sourceAlpha));
        }
        if (pixels.Ink is not null)
        {
            if (sourceAlpha == 0 && color.SpotName is null && pixels.HasSpotPlates
                && graphicsSoftMask is null && knockout is null
                && pixels.GroupAlpha is null && pixels.GroupShape is null)
                return;
            if (color.SpotName is not null && sourceAlpha == 1
                && pixels.Alpha(offset) is 0 or 255 && knockout is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
            {
                if (RasterSurface.Prepares(preparedSpotPaint, color))
                    pixels.PaintSpotPrepared(offset, color, (color.OverprintComponents & 16) != 0,
                        resolvedInk ?? pixels.GetInk(color), preparedSpotPaint!);
                else
                    pixels.PaintSpot(offset, color, (color.OverprintComponents & 16) != 0,
                        resolvedInk ?? pixels.GetInk(color));
                return;
            }
            if (((color.OverprintComponents & PreserveNamedSpots) != 0
                    || (color.OverprintComponents & (16 | 64)) == 16) && pixels.HasSpotPlates
                && sourceAlpha == 1
                && pixels.Alpha(offset) == 255 && knockout is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible
                && pixels.TryReplaceProcessInkKeepingSpots(offset, resolvedInk ?? pixels.GetInk(color),
                    preserveComponents: (color.OverprintComponents & 16) != 0
                        ? color.OverprintComponents & 15 : 0))
                return;
            if (color.SpotName is null && sourceAlpha > 0 && sourceAlpha < 1
                && ((color.OverprintComponents & PreserveNamedSpots) != 0
                    || (color.OverprintComponents & (16 | 64)) == 16) && pixels.HasSpotPlates
                && pixels.Alpha(offset) == 255 && knockout is null && graphicsSoftMask is null
                && pixels.GroupAlpha is null && pixels.GroupShape is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible
                && pixels.TryBlendProcessInkKeepingSpots(offset, resolvedInk ?? pixels.GetInk(color), sourceAlpha,
                    (color.OverprintComponents & 16) != 0 ? color.OverprintComponents & 15 : 0))
                return;
            if (color.SpotName is null && sourceAlpha > 0 && sourceAlpha < 1
                && (color.OverprintComponents & ~15) == 0 && pixels.HasSpotPlates
                && pixels.Alpha(offset) == 255 && knockout is null && graphicsSoftMask is null
                && pixels.GroupAlpha is null && pixels.GroupShape is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible
                && pixels.TryBlendProcessKnockoutKeepingSpots(offset,
                    resolvedInk ?? pixels.GetInk(color), sourceAlpha))
                return;
            if (resolvedInk is uint ink)
                SetInkPixel(pixels, offset, ink, color.OverprintComponents, sourceAlpha, blendMode);
            else SetInkPixel(pixels, offset, color, sourceAlpha, blendMode);
            pixels.ClearSpotPixel(offset);
            return;
        }
        if (pixels.HasRgbSpotShadow)
        {
            bool opaqueBackdrop = pixels.Alpha(offset) == 255
                && graphicsSoftMask is null && knockout is null && pixels.GroupShape is null
                && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible;
            bool supported = sourceAlpha == 1 && opaqueBackdrop;
            if (supported && color.SpotName is not null
                && pixels.TryPaintRgbSpot(offset, color, (color.OverprintComponents & 16) != 0,
                    resolvedInk ?? pixels.GetInk(color), preparedSpotPaint)) return;
            if (sourceAlpha > 0 && opaqueBackdrop
                && (sourceAlpha == 1 || pixels.GroupAlpha is null)
                && (color.SpotName is not null && sourceAlpha < 1
                    || color.SpotName is null && (color.OverprintComponents & 64) != 0)
                && pixels.TryBlendRgbSpotPixel(offset, color,
                    resolvedInk ?? pixels.GetInk(color), sourceAlpha)) return;
            if (sourceAlpha > 0 && opaqueBackdrop
                && (sourceAlpha == 1 || pixels.GroupAlpha is null)
                && color.SpotName is null
                && (color.OverprintComponents & (16 | PreserveNamedSpots)) != 0
                && pixels.TryPaintRgbProcessOverprint(offset, color,
                    resolvedInk ?? pixels.GetInk(color), sourceAlpha)) return;
            if (supported && color.SpotName is null)
                pixels.TrackRgbProcessPixel(offset, color, resolvedInk);
            else if (sourceAlpha > 0 && sourceAlpha < 1 && opaqueBackdrop
                && pixels.GroupAlpha is null && color.SpotName is null
                && pixels.TryBlendRgbProcessKnockout(offset, color, resolvedInk, sourceAlpha)) return;
            else pixels.InvalidateRgbSpotPixel(offset);
        }
        if (pixels.RgbProfile is not null)
            SetRgbPixel(pixels, offset, pixels.GetRgb(color), sourceAlpha, blendMode);
        else SetRgbPixel(pixels, offset, color, sourceAlpha, blendMode);
    }

    private static void SetRgbPixel(RasterSurface pixels, int offset, in Color color,
        double sourceAlpha, RendererBlendMode blendMode)
    {
        double targetAlpha = pixels[offset + 3] / 255d;
        double outputAlpha = sourceAlpha + targetAlpha * (1 - sourceAlpha);
        if (outputAlpha <= 0) return;
        if (targetAlpha == 1 && blendMode is RendererBlendMode.Normal or RendererBlendMode.Compatible)
        {
            // Normal blending over an opaque pixel: the same arithmetic as Composite with
            // its zero and unit factors removed, so the rounded bytes are identical.
            double targetWeight = 1 - sourceAlpha;
            pixels[offset] = Blend(color.Blue, pixels[offset]);
            pixels[offset + 1] = Blend(color.Green, pixels[offset + 1]);
            pixels[offset + 2] = Blend(color.Red, pixels[offset + 2]);
            pixels[offset + 3] = (byte)Math.Round(outputAlpha * 255);
            return;

            byte Blend(byte sourceByte, byte targetByte)
            {
                double value = (targetWeight * (targetByte / 255d) + sourceAlpha * (sourceByte / 255d)) / outputAlpha;
                return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
            }
        }
        (double blendRed, double blendGreen, double blendBlue) = blendMode switch
        {
            RendererBlendMode.Hue or RendererBlendMode.Saturation
                or RendererBlendMode.Color or RendererBlendMode.Luminosity =>
                BlendNonSeparable(pixels[offset + 2] / 255d, pixels[offset + 1] / 255d,
                    pixels[offset] / 255d, color.Red / 255d, color.Green / 255d,
                    color.Blue / 255d, blendMode),
            _ => (BlendChannel(pixels[offset + 2] / 255d, color.Red / 255d, blendMode,
                    pixels.Pdf20BlendEndpoints),
                BlendChannel(pixels[offset + 1] / 255d, color.Green / 255d, blendMode,
                    pixels.Pdf20BlendEndpoints),
                BlendChannel(pixels[offset] / 255d, color.Blue / 255d, blendMode,
                    pixels.Pdf20BlendEndpoints))
        };
        if (targetAlpha == 1 && sourceAlpha == 1)
        {
            pixels[offset] = Opaque(blendBlue);
            pixels[offset + 1] = Opaque(blendGreen);
            pixels[offset + 2] = Opaque(blendRed);
            pixels[offset + 3] = 255;
            return;

            static byte Opaque(double blended) =>
                (byte)Math.Round(Math.Clamp(blended, 0, 1) * 255);
        }
        pixels[offset] = Composite(color.Blue, pixels[offset], blendBlue);
        pixels[offset + 1] = Composite(color.Green, pixels[offset + 1], blendGreen);
        pixels[offset + 2] = Composite(color.Red, pixels[offset + 2], blendRed);
        pixels[offset + 3] = (byte)Math.Round(outputAlpha * 255);

        byte Composite(byte sourceByte, byte targetByte, double blended)
        {
            double source = sourceByte / 255d, target = targetByte / 255d;
            double value = ((1 - targetAlpha) * sourceAlpha * source
                + (1 - sourceAlpha) * targetAlpha * target
                + sourceAlpha * targetAlpha * blended) / outputAlpha;
            return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
        }
    }

    private static double BlendChannel(
        double backdrop, double source, RendererBlendMode mode, bool pdf20Endpoints) => mode switch
    {
        RendererBlendMode.Multiply => backdrop * source,
        RendererBlendMode.Screen => backdrop + source - backdrop * source,
        RendererBlendMode.Overlay => HardLight(source, backdrop),
        RendererBlendMode.Darken => Math.Min(backdrop, source),
        RendererBlendMode.Lighten => Math.Max(backdrop, source),
        RendererBlendMode.ColorDodge => pdf20Endpoints && backdrop <= 0 ? 0
            : source >= 1 ? 1 : Math.Min(1, backdrop / (1 - source)),
        RendererBlendMode.ColorBurn => pdf20Endpoints && backdrop >= 1 ? 1
            : source <= 0 ? 0 : 1 - Math.Min(1, (1 - backdrop) / source),
        RendererBlendMode.HardLight => HardLight(backdrop, source),
        RendererBlendMode.SoftLight => source <= 0.5
            ? backdrop - (1 - 2 * source) * backdrop * (1 - backdrop)
            : backdrop + (2 * source - 1) * (SoftLightD(backdrop) - backdrop),
        RendererBlendMode.Difference => Math.Abs(backdrop - source),
        RendererBlendMode.Exclusion => backdrop + source - 2 * backdrop * source,
        _ => source
    };

    private static double HardLight(double backdrop, double source) => source <= 0.5
        ? 2 * backdrop * source : 1 - 2 * (1 - backdrop) * (1 - source);

    private static double SoftLightD(double value) => value <= 0.25
        ? ((16 * value - 12) * value + 4) * value : Math.Sqrt(value);

    private static (double Red, double Green, double Blue) BlendNonSeparable(
        double backdropRed, double backdropGreen, double backdropBlue,
        double sourceRed, double sourceGreen, double sourceBlue, RendererBlendMode mode)
    {
        var backdrop = new ColorVector(backdropRed, backdropGreen, backdropBlue);
        var source = new ColorVector(sourceRed, sourceGreen, sourceBlue);
        ColorVector result = mode switch
        {
            RendererBlendMode.Hue => SetLum(SetSat(source, Sat(backdrop)), Lum(backdrop)),
            RendererBlendMode.Saturation => SetLum(SetSat(backdrop, Sat(source)), Lum(backdrop)),
            RendererBlendMode.Color => SetLum(source, Lum(backdrop)),
            _ => SetLum(backdrop, Lum(source))
        };
        return (result.Red, result.Green, result.Blue);

        static double Lum(ColorVector color) =>
            0.3 * color.Red + 0.59 * color.Green + 0.11 * color.Blue;

        static double Sat(ColorVector color) =>
            Math.Max(color.Red, Math.Max(color.Green, color.Blue))
            - Math.Min(color.Red, Math.Min(color.Green, color.Blue));

        static ColorVector SetLum(ColorVector color, double luminosity)
        {
            double difference = luminosity - Lum(color);
            return ClipColor(new ColorVector(color.Red + difference,
                color.Green + difference, color.Blue + difference));
        }

        static ColorVector SetSat(ColorVector color, double saturation)
        {
            double red = color.Red, green = color.Green, blue = color.Blue;
            int minimum = red <= green && red <= blue ? 0 : green <= blue ? 1 : 2;
            int maximum = red >= green && red >= blue ? 0 : green >= blue ? 1 : 2;
            double minimumValue = Value(minimum), maximumValue = Value(maximum);
            if (maximumValue == minimumValue) return new ColorVector(0, 0, 0);
            int middle = 3 - minimum - maximum;
            Set(middle, (Value(middle) - minimumValue) * saturation
                / (maximumValue - minimumValue));
            Set(maximum, saturation);
            Set(minimum, 0);
            return new ColorVector(red, green, blue);

            double Value(int index) => index switch { 0 => red, 1 => green, _ => blue };
            void Set(int index, double value)
            {
                if (index == 0) red = value;
                else if (index == 1) green = value;
                else blue = value;
            }
        }

        static ColorVector ClipColor(ColorVector color)
        {
            double luminosity = Lum(color);
            double red = color.Red, green = color.Green, blue = color.Blue;
            double minimum = Math.Min(red, Math.Min(green, blue));
            double maximum = Math.Max(red, Math.Max(green, blue));
            if (minimum < 0)
            {
                red = luminosity + (red - luminosity) * luminosity / (luminosity - minimum);
                green = luminosity + (green - luminosity) * luminosity / (luminosity - minimum);
                blue = luminosity + (blue - luminosity) * luminosity / (luminosity - minimum);
            }
            if (maximum > 1)
            {
                red = luminosity + (red - luminosity) * (1 - luminosity) / (maximum - luminosity);
                green = luminosity + (green - luminosity) * (1 - luminosity) / (maximum - luminosity);
                blue = luminosity + (blue - luminosity) * (1 - luminosity) / (maximum - luminosity);
            }
            return new ColorVector(red, green, blue);
        }
    }

    private static GraphicsState ApplyPendingClip(GraphicsState state,
        IReadOnlyList<List<Point>> path, ref bool? pendingClipEvenOdd, RasterFrame frame)
    {
        if (!pendingClipEvenOdd.HasValue) return state;
        CoverageMask mask = RasterizeClip(path, pendingClipEvenOdd.Value, frame);
        pendingClipEvenOdd = null;
        IReadOnlyList<ClipRegion> clips = AddClip(state.Clips, mask);
        CoverageMask combined = clips[0].Mask;
        if (!ReferenceEquals(mask, combined)) ClipScratchScope.Current?.ReleaseTemporary(mask);
        foreach (ClipRegion old in state.Clips)
            if (!ReferenceEquals(old.Mask, combined)) ClipScratchScope.Current?.ReleaseTemporary(old.Mask);
        return state with { Clips = clips };
    }

    private static IReadOnlyList<List<Point>>? CreateDashedPaths(
        IReadOnlyList<List<Point>> paths, Matrix transform,
        System.Collections.ObjectModel.ReadOnlyCollection<double> suppliedPattern,
        double suppliedPhase, CancellationToken cancellationToken, bool compatibilityRecovery)
    {
        if (!transform.TryInverse(out Matrix inverse)) return paths;
        double[] pattern = suppliedPattern.Count % 2 == 0
            ? [.. suppliedPattern]
            : [.. suppliedPattern, .. suppliedPattern];
        double cycle = pattern.Sum();
        int steps = 0;
        var result = new List<List<Point>>();
        foreach (List<Point> path in paths)
        {
            int patternIndex = 0;
            bool paints = true;
            double remaining = pattern[0];
            double phase = suppliedPhase % cycle;
            while (phase > 0)
            {
                if (!CheckProgress()) return null;
                if (phase < remaining)
                {
                    remaining -= phase;
                    phase = 0;
                }
                else
                {
                    phase -= remaining;
                    AdvancePattern();
                }
            }

            List<Point>? painted = null;
            for (int segment = 1; segment < path.Count; segment++)
            {
                Point pageStart = path[segment - 1], pageEnd = path[segment];
                Point userStart = inverse.Apply(pageStart.X, pageStart.Y);
                Point userEnd = inverse.Apply(pageEnd.X, pageEnd.Y);
                double userX = userEnd.X - userStart.X;
                double userY = userEnd.Y - userStart.Y;
                double userLength = Math.Sqrt(userX * userX + userY * userY);
                if (userLength <= 0) continue;
                cancellationToken.ThrowIfCancellationRequested();
                // Full cycles give a conservative lower bound regardless of the current phase.
                // Reject only work guaranteed to exceed the remaining expansion budget.
                if (compatibilityRecovery
                    && (Math.Floor(userLength / cycle) - 1) * pattern.Length > 1_000_000 - steps)
                    return null;
                double used = 0;
                while (used < userLength)
                {
                    if (!CheckProgress()) return null;
                    while (remaining <= 0)
                    {
                        if (!CheckProgress()) return null;
                        if (paints && pattern[patternIndex] == 0)
                            result.Add(new ZeroLengthDash(Lerp(pageStart, pageEnd, used / userLength),
                                new Point(pageEnd.X - pageStart.X, pageEnd.Y - pageStart.Y)));
                        AdvancePattern();
                    }
                    double length = Math.Min(remaining, userLength - used);
                    if (used + length <= used)
                        throw new NotSupportedException("A line dash is too small to advance along its path.");
                    double startUnit = used / userLength;
                    double endUnit = (used + length) / userLength;
                    Point start = Lerp(pageStart, pageEnd, startUnit);
                    Point end = Lerp(pageStart, pageEnd, endUnit);
                    if (paints)
                    {
                        if (painted is null || painted[^1] != start)
                        {
                            painted = [start];
                            result.Add(painted);
                        }
                        painted.Add(end);
                    }
                    else painted = null;
                    used += length;
                    remaining -= length;
                    if (remaining <= 0) AdvancePattern();
                }
            }

            void AdvancePattern()
            {
                patternIndex = (patternIndex + 1) % pattern.Length;
                paints = !paints;
                remaining = pattern[patternIndex];
            }
        }
        return result;

        bool CheckProgress()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++steps > 1_000_000)
            {
                if (compatibilityRecovery) return false;
                throw new NotSupportedException("Line dash expansion limit exceeded.");
            }
            return true;
        }

        static Point Lerp(Point from, Point to, double amount) => new(
            from.X + (to.X - from.X) * amount,
            from.Y + (to.Y - from.Y) * amount);
    }

    private sealed class ZeroLengthDash(Point location, Point direction) : List<Point>([location])
    {
        internal Point Direction { get; } = direction;
    }

    private static bool Contains(IReadOnlyList<Point[]> polygons,
        bool evenOdd, double x, double y)
    {
        int winding = 0;
        int crossings = 0;
        foreach (Point[] polygon in polygons)
        {
            for (int current = 0, previous = polygon.Length - 1;
                current < polygon.Length; previous = current++)
            {
                Point from = polygon[previous], to = polygon[current];
                if ((from.Y > y) == (to.Y > y)) continue;
                double intersection = (to.X - from.X) * (y - from.Y)
                    / (to.Y - from.Y) + from.X;
                if (x >= intersection) continue;
                crossings++;
                winding += to.Y > from.Y ? 1 : -1;
            }
        }
        return evenOdd ? crossings % 2 != 0 : winding != 0;
    }

    private static double Number(PdfObject value) => value switch
    {
        PdfInteger integer => integer.Value,
        PdfReal real => real.Value,
        _ => throw new FormatException("A rendering operand is not numeric.")
    };

    private Color ReadDevicePaint(ImageColorSpace space, IReadOnlyList<PdfObject> operands,
        out double[]? sourceComponents)
    {
        sourceComponents = null;
        if (space.PreciseProcessBinding is { } binding)
        {
            double cyan = Number(Resolve(operands[0])), magenta = Number(Resolve(operands[1]));
            double yellow = Number(Resolve(operands[2])), black = Number(Resolve(operands[3]));
            byte zeros = (byte)((cyan == 0 ? 1 : 0) | (magenta == 0 ? 2 : 0)
                | (yellow == 0 ? 4 : 0) | (black == 0 ? 8 : 0));
            var native = new PreciseProcessPaint(cyan, magenta, yellow, black, zeros, binding);
            return space.Convert(cyan, magenta, yellow, black) with { PreciseProcess = native };
        }
        if (space.HasProcessColorants || space.MultiConverter is not null)
        {
            var values = new double[space.Components];
            for (int index = 0; index < values.Length; index++) values[index] = Number(Resolve(operands[index]));
            if (space.HasProcessColorants) sourceComponents = values;
            return space.Convert(values);
        }
        return space.Convert(Number(Resolve(operands[0])),
            space.Components > 1 ? Number(Resolve(operands[1])) : 0,
            space.Components > 2 ? Number(Resolve(operands[2])) : 0,
            space.Components > 3 ? Number(Resolve(operands[3])) : 0);
    }

    private Color ReadPaintColor(ImageColorSpace colorSpace,
        IReadOnlyList<PdfObject> operands, Color current, ICollection<string> diagnostics,
        double[]? currentComponents, out double[]? sourceComponents)
    {
        sourceComponents = currentComponents;
        if (operands.Count != colorSpace.Components)
        {
            if (!_document.UsesCompatibilityRecovery)
                throw new FormatException("A color operator has the wrong component count.");
            diagnostics.Add("A color operator with an invalid component count was recovered.");
            if (operands.Count < colorSpace.Components) return current;
        }
        var components = new double[colorSpace.Components];
        for (int index = 0; index < components.Length; index++)
            components[index] = Number(Resolve(operands[index]));
        Color result;
        try { result = colorSpace.Convert(components); }
        catch (Exception error) when (LeavesColorOut(error))
        {
            // The rest of the page still shows, in the color that was set before.
            diagnostics.Add(LeftOutNote(error));
            return current;
        }
        sourceComponents = colorSpace.HasProcessColorants ? components : null;
        return result;
    }

    private Color ReadInitialPaint(ImageColorSpace colorSpace,
        ICollection<string> diagnostics, out double[]? components)
    {
        try { return colorSpace.InitialPaint(out components); }
        catch (Exception error) when (LeavesColorOut(error))
        {
            diagnostics.Add(LeftOutNote(error));
            components = null;
            return Color.Gray(0);
        }
    }

    private readonly record struct GraphicsState(
        Matrix Transform, Color Fill, Color Stroke, double FillAlpha, double StrokeAlpha,
        double LineWidth, RendererLineCap LineCap, RendererLineJoin LineJoin,
        double MiterLimit,
        System.Collections.ObjectModel.ReadOnlyCollection<double> DashPattern, double DashPhase,
        RendererBlendMode BlendMode,
        IReadOnlyList<ClipRegion> Clips, bool FillPatternSpace,
        ImageColorSpace? FillPatternBase, PatternPaint? FillPattern,
        bool StrokePatternSpace, ImageColorSpace? StrokePatternBase,
        PatternPaint? StrokePattern, ImageColorSpace? FillColorSpace,
        ImageColorSpace? StrokeColorSpace, GraphicsSoftMask? GraphicsSoftMask,
        KnockoutState? Knockout, bool FillOverprint = false, bool StrokeOverprint = false,
        int OverprintMode = 0, double[]? FillComponents = null, double[]? StrokeComponents = null,
        int RenderingIntent = 1, IReadOnlyList<PdfObject>? FillOperands = null, IReadOnlyList<PdfObject>? StrokeOperands = null,
        bool AlphaIsShape = false, bool StrokeAdjust = false, bool BlackPointCompensation = false,
        byte[]? Transfer = null)
    {
        internal Color PaintFill => ApplyTransfer(
            OverprintColor(Fill, FillColorSpace, FillOverprint, OverprintMode), Transfer);
        internal Color PaintStroke => ApplyTransfer(
            OverprintColor(Stroke, StrokeColorSpace, StrokeOverprint, OverprintMode), Transfer);
    }
    private enum RendererLineCap { Butt, Round, ProjectingSquare }
    private enum RendererLineJoin { Miter, Round, Bevel }
    private enum RendererBlendMode
    {
        Normal, Compatible, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge,
        ColorBurn, HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color,
        Luminosity
    }
    private readonly record struct ColorVector(double Red, double Green, double Blue);
    /// <summary>A device-space clip held as an anti-aliased coverage mask.</summary>
    private sealed class ClipRegion
    {
        internal ClipRegion(CoverageMask mask, bool storageBounds = false)
        {
            Mask = mask;
            StorageBounds = storageBounds;
        }

        internal CoverageMask Mask { get; }
        internal bool StorageBounds { get; }
    }

    /// <summary>Intersects a new clip mask with the active clips into one region.</summary>
    private static IReadOnlyList<ClipRegion> AddClip(IReadOnlyList<ClipRegion> clips,
        CoverageMask mask)
    {
        CoverageMask combined = mask;
        foreach (ClipRegion clip in clips)
            if (!clip.StorageBounds) combined = CoverageMask.Intersect(combined, clip.Mask);
        // Keep storage limits separate from document coverage. Trimming a fractional
        // document mask changes correlated-edge paint decisions inside the crop.
        return [new ClipRegion(combined), .. clips.Where(clip => clip.StorageBounds)];
    }
    private sealed record SoftMask(byte[] Samples, int Width, int Height,
        int Bits = 8, double DecodeStart = 0, double DecodeEnd = 1)
    {
        internal double SamplePrecise(int x, int y)
        {
            int offset = checked(y * ((Width * Bits + 7) / 8) + x * (Bits / 8));
            int value = Bits == 16 ? Samples[offset] * 256 + Samples[offset + 1] : Samples[offset];
            return Math.Clamp(DecodeStart + value / (double)((1u << Bits) - 1)
                * (DecodeEnd - DecodeStart), 0, 1);
        }

        internal long SumRow(int start, int end, int y)
        {
            long sum = 0;
            if (Bits == 8 && DecodeStart == 0 && DecodeEnd == 1)
            {
                ReadOnlySpan<byte> row = Samples.AsSpan(checked(y * Width + start), end - start);
                while (row.Length >= 8)
                {
                    ulong values = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(row);
                    // Sum adjacent byte pairs in wider lanes so carries cannot cross samples.
                    values = (values & 0x00FF00FF00FF00FFUL)
                        + ((values >> 8) & 0x00FF00FF00FF00FFUL);
                    values = (values & 0x0000FFFF0000FFFFUL)
                        + ((values >> 16) & 0x0000FFFF0000FFFFUL);
                    sum += (long)((values & uint.MaxValue) + (values >> 32));
                    row = row[8..];
                }
                foreach (byte value in row) sum += value;
                return sum;
            }
            if (Bits == 1 && DecodeStart == 0 && DecodeEnd == 1)
            {
                int row = checked(y * ((Width + 7) / 8));
                while (start < end && (start & 7) != 0) sum += Sample(start++, y);
                while (start + 8 <= end)
                {
                    sum += System.Numerics.BitOperations.PopCount((uint)Samples[row + start / 8]) * 255L;
                    start += 8;
                }
            }
            while (start < end) sum += Sample(start++, y);
            return sum;
        }

        internal byte Sample(int x, int y)
        {
            int rowBytes = checked((Width * Bits + 7) / 8);
            int byteOffset = checked(y * rowBytes + x * Bits / 8);
            uint value = Bits switch
            {
                8 => Samples[byteOffset],
                16 => (uint)(Samples[byteOffset] * 256 + Samples[byteOffset + 1]),
                _ => (uint)(Samples[byteOffset] >> (8 - Bits - x * Bits % 8))
                    & ((1u << Bits) - 1)
            };
            if (Bits == 8 && DecodeStart == 0 && DecodeEnd == 1) return (byte)value;
            if (Bits == 1)
            {
                if (DecodeStart == 0 && DecodeEnd == 1) return value == 0 ? (byte)0 : (byte)255;
                if (DecodeStart == 1 && DecodeEnd == 0) return value == 0 ? (byte)255 : (byte)0;
            }
            double decoded = DecodeStart + value / (double)((1u << Bits) - 1)
                * (DecodeEnd - DecodeStart);
            return (byte)Math.Round(Math.Clamp(decoded, 0, 1) * 255);
        }

        internal byte SampleBilinear(double unitX, double unitY)
        {
            double sourceX = unitX * Width - 0.5;
            double sourceY = unitY * Height - 0.5;
            int rawX = (int)Math.Floor(sourceX);
            int rawY = (int)Math.Floor(sourceY);
            int x0 = Math.Clamp(rawX, 0, Width - 1);
            int y0 = Math.Clamp(rawY, 0, Height - 1);
            int x1 = Math.Clamp(rawX + 1, 0, Width - 1);
            int y1 = Math.Clamp(rawY + 1, 0, Height - 1);
            double xWeight = Math.Clamp(sourceX - rawX, 0, 1);
            double yWeight = Math.Clamp(sourceY - rawY, 0, 1);
            if (Bits == 8 && DecodeStart == 0 && DecodeEnd == 1)
            {
                int topRow = y0 * Width, bottomRow = y1 * Width;
                double topValue = Samples[topRow + x0] * (1 - xWeight)
                    + Samples[topRow + x1] * xWeight;
                double bottomValue = Samples[bottomRow + x0] * (1 - xWeight)
                    + Samples[bottomRow + x1] * xWeight;
                return (byte)Math.Round(topValue * (1 - yWeight) + bottomValue * yWeight);
            }
            double top = Sample(x0, y0) * (1 - xWeight) + Sample(x1, y0) * xWeight;
            double bottom = Sample(x0, y1) * (1 - xWeight) + Sample(x1, y1) * xWeight;
            return (byte)Math.Round(top * (1 - yWeight) + bottom * yWeight);
        }
    }
    /// <summary>
    /// A graphics-state soft mask over its full device bounds (the group bounding box within
    /// the clip). The mask group renders on demand: a paint materializes the region it will
    /// read through <see cref="ForBounds"/>, and any read outside the materialized region
    /// materializes the full bounds, so results never depend on the region a paint chose.
    /// </summary>
    private sealed class GraphicsSoftMask
    {
        private const int MaximumRenderTilePixels = 2 * 1024 * 1024;
        private readonly Func<int, int, int, int, (byte[]? Samples, byte Constant)> _render;
        private readonly Lock _sync = new();
        // Replaced as a whole so concurrent readers always see one consistent region.
        private volatile Region? _region;

        private sealed record Region(byte[]? Samples, int Left, int Top, int Width, int Height, byte Constant)
        {
            internal bool Covers(int left, int top, int right, int bottom) =>
                left >= Left && top >= Top && right <= Left + Width && bottom <= Top + Height;
        }

        // Float renders charge mask storage against their frame budget: the kept samples (one
        // byte a pixel) until Release, and each tile's surface and samples (five bytes a pixel)
        // while it renders. Byte renders pass no charge.
        private readonly Action<long>? _charge;
        private long _kept;
        private bool _released;

        internal GraphicsSoftMask(int fullLeft, int fullTop, int fullRight, int fullBottom,
            byte outside, Func<int, int, int, int, (byte[]? Samples, byte Constant)> render,
            Action<long>? charge = null)
        {
            FullLeft = fullLeft;
            FullTop = fullTop;
            FullRight = fullRight;
            FullBottom = fullBottom;
            Outside = outside;
            _charge = charge;
            _render = charge is null ? render : (left, top, right, bottom) =>
            {
                long transient = 5L * (right - left) * (bottom - top);
                Charge(transient);
                try { return render(left, top, right, bottom); }
                finally { Charge(-transient); }
            };
        }

        private void Charge(long bytes)
        {
            if (!_released) _charge?.Invoke(bytes);
        }

        /// <summary>Returns the kept samples' charge once no graphics state can reach this mask.</summary>
        internal void Release()
        {
            lock (_sync)
            {
                Charge(-_kept);
                _kept = 0;
                _released = true;
            }
        }

        internal int FullLeft { get; }
        internal int FullTop { get; }
        internal int FullRight { get; }
        internal int FullBottom { get; }
        /// <summary>The value of every pixel outside the full bounds.</summary>
        internal byte Outside { get; }
        /// <summary>Materialized samples, or null when the region is uniformly <see cref="Constant"/>.</summary>
        internal byte[]? Samples => Materialized.Samples;
        internal int Left => Materialized.Left;
        internal int Top => Materialized.Top;
        internal int Width => Materialized.Width;
        internal int Height => Materialized.Height;
        internal byte Constant => Materialized.Constant;

        private Region Materialized => _region ?? Materialize(FullLeft, FullTop, FullRight, FullBottom);

        internal byte At(int x, int y)
        {
            if (x < FullLeft || x >= FullRight || y < FullTop || y >= FullBottom) return Outside;
            Region region = Materialized;
            if ((uint)(x - region.Left) >= (uint)region.Width || (uint)(y - region.Top) >= (uint)region.Height)
                region = Materialize(FullLeft, FullTop, FullRight, FullBottom);
            return region.Samples is null ? region.Constant
                : region.Samples[(y - region.Top) * region.Width + x - region.Left];
        }

        /// <summary>
        /// Ensures the mask covers the given device rectangle, rendering only that part of the
        /// full bounds when nothing has been rendered yet.
        /// </summary>
        internal GraphicsSoftMask ForBounds(int left, int top, int right, int bottom)
        {
            left = Math.Max(left, FullLeft);
            top = Math.Max(top, FullTop);
            right = Math.Min(right, FullRight);
            bottom = Math.Min(bottom, FullBottom);
            if (right <= left || bottom <= top) return this;
            if (_region is not { } region || !region.Covers(left, top, right, bottom))
                Materialize(left, top, right, bottom);
            return this;
        }

        internal bool TryNonzeroBounds(ref (int Left, int Top, int Right, int Bottom) bounds,
            CancellationToken cancellationToken)
        {
            if (Outside != 0) return true;
            int left = Math.Max(bounds.Left, FullLeft), top = Math.Max(bounds.Top, FullTop);
            int right = Math.Min(bounds.Right, FullRight), bottom = Math.Min(bounds.Bottom, FullBottom);
            if (right <= left || bottom <= top) return false;
            ForBounds(left, top, right, bottom);
            Region region = Materialized;
            if (region.Samples is null)
            {
                if (region.Constant == 0) return false;
                bounds = (left, top, right, bottom);
                return true;
            }
            byte[] samples = region.Samples;
            int activeLeft = right, activeTop = bottom, activeRight = left, activeBottom = top;
            for (int y = top; y < bottom; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int row = (y - region.Top) * region.Width - region.Left;
                ReadOnlySpan<byte> values = samples.AsSpan(row + left, right - left);
                int first = values.IndexOfAnyExcept((byte)0);
                if (first < 0) continue;
                int last = values.LastIndexOfAnyExcept((byte)0);
                activeLeft = Math.Min(activeLeft, left + first);
                activeTop = Math.Min(activeTop, y);
                activeRight = Math.Max(activeRight, left + last + 1);
                activeBottom = y + 1;
            }
            if (activeRight <= activeLeft || activeBottom <= activeTop) return false;
            bounds = (activeLeft, activeTop, activeRight, activeBottom);
            return true;
        }

        private Region Materialize(int left, int top, int right, int bottom)
        {
            lock (_sync)
            {
                if (_region is { } existing)
                {
                    if (existing.Covers(left, top, right, bottom)) return existing;
                    (left, top, right, bottom) = (FullLeft, FullTop, FullRight, FullBottom);
                }
                if (_charge is not null)
                {
                    long kept = (long)(right - left) * (bottom - top);
                    Charge(kept - _kept);
                    _kept = kept;
                }
                (byte[]? samples, byte constant) = RenderBounded(left, top, right, bottom);
                var region = new Region(samples, left, top, right - left, bottom - top, constant);
                _region = region;
                return region;
            }
        }

        private (byte[]? Samples, byte Constant) RenderBounded(
            int left, int top, int right, int bottom)
        {
            int width = right - left;
            int height = bottom - top;
            if ((long)width * height <= MaximumRenderTilePixels)
                return _render(left, top, right, bottom);

            int tileWidth = Math.Min(width, MaximumTransparencyTileWidth);
            int tileHeight = Math.Max(1, MaximumRenderTilePixels / tileWidth);
            int tileColumns = (width + tileWidth - 1) / tileWidth;
            int tileRows = (height + tileHeight - 1) / tileHeight;
            byte[]? combined = null;
            byte first = 0;
            bool hasFirst = false;
            for (int tileIndex = 0; tileIndex < tileColumns * tileRows; tileIndex++)
            {
                int tileLeft = left + tileIndex % tileColumns * tileWidth;
                int tileTop = top + tileIndex / tileColumns * tileHeight;
                int tileRight = Math.Min(right, tileLeft + tileWidth);
                int tileBottom = Math.Min(bottom, tileTop + tileHeight);
                (byte[]? samples, byte constant) = _render(tileLeft, tileTop, tileRight, tileBottom);
                int renderedWidth = tileRight - tileLeft;
                int renderedRows = tileBottom - tileTop;
                if (!hasFirst)
                {
                    first = samples is null ? constant : samples[0];
                    hasFirst = true;
                }
                if (combined is null && (samples is not null
                    || constant != first))
                {
                    combined = GC.AllocateUninitializedArray<byte>(checked(width * height));
                    combined.AsSpan().Fill(first);
                }
                if (combined is not null)
                {
                    for (int row = 0; row < renderedRows; row++)
                    {
                        Span<byte> target = combined.AsSpan(
                            checked((tileTop - top + row) * width + tileLeft - left), renderedWidth);
                        if (samples is null) target.Fill(constant);
                        else samples.AsSpan(row * renderedWidth, renderedWidth).CopyTo(target);
                    }
                }
            }
            return (combined, first);
        }
    }
    private sealed class KnockoutState
    {
        private readonly int[] _objects;
        private readonly byte[] _shapes;
        private readonly byte[]? _backdrop;
        private readonly byte[]? _backdropInk;
        private readonly PdfColorTransform? _backdropInkProfile;
        private readonly PdfColorTransform? _backdropRgbProfile;
        private readonly byte[]? _backdropAlpha;
        private readonly byte[]? _backdropGroupAlpha;
        private readonly int _pageWidth;
        private readonly int _left;
        private readonly int _top;
        private readonly int _width;
        private int _currentObject;
        private readonly bool _restoreEveryPaint;
        private readonly KnockoutState? _parent;
        private byte[]? _immediateBackdrop;
        private byte[]? _immediateAlpha;
        private byte[]? _immediateGroupAlpha;

        internal KnockoutState(int pageWidth, (int Left, int Top, int Right, int Bottom) bounds,
            RasterSurface? backdrop = null, bool restoreEveryPaint = false, KnockoutState? parent = null)
        {
            _restoreEveryPaint = restoreEveryPaint;
            _parent = parent;
            _pageWidth = pageWidth;
            _left = bounds.Left;
            _top = bounds.Top;
            _width = bounds.Right - bounds.Left;
            int height = bounds.Bottom - bounds.Top;
            _objects = new int[checked(_width * height)];
            _shapes = new byte[_objects.Length];
            if (backdrop is not null)
            {
                _backdropRgbProfile = backdrop.RgbProfile;
                _backdrop = new byte[checked(_objects.Length * 4)];
                if (backdrop.Ink is not null)
                {
                    _backdropInk = _backdrop;
                    _backdropInkProfile = backdrop.InkProfile;
                    _backdropAlpha = new byte[_objects.Length];
                }
                if (backdrop.GroupAlpha is not null) _backdropGroupAlpha = new byte[_objects.Length];
                for (int row = 0; row < height; row++)
                {
                    backdrop.Data.AsSpan(backdrop.Offset(_left, row + _top), _width * 4)
                        .CopyTo(_backdrop.AsSpan(row * _width * 4));
                    if (_backdropAlpha is not null)
                        backdrop.CopyInkAlphaTo(backdrop.Offset(_left, row + _top),
                            _backdropAlpha.AsSpan(row * _width, _width));
                    if (_backdropGroupAlpha is not null)
                        backdrop.GroupAlpha!.AsSpan(backdrop.Offset(_left, row + _top) / 4, _width)
                            .CopyTo(_backdropGroupAlpha.AsSpan(row * _width));
                }
            }
        }

        internal void BeginObject()
        {
            if (_currentObject == int.MaxValue)
            {
                Array.Clear(_objects);
                _currentObject = 0;
            }
            _currentObject++;
        }

        private int LocalPixel(int offset)
        {
            int pagePixel = offset / 4;
            int y = pagePixel / _pageWidth;
            int x = pagePixel - y * _pageWidth;
            return (y - _top) * _width + x - _left;
        }

        internal bool WasTouched(int offset) => _objects[LocalPixel(offset)] != 0;

        internal double ShapeAt(int x, int y) => _shapes[(y - _top) * _width + x - _left] / 255d;

        internal bool RecordShape(int x, int y, double shape)
        {
            int pixel = (y - _top) * _width + x - _left;
            if (_restoreEveryPaint && _objects[pixel] != 0) return false;
            _shapes[pixel] = (byte)Math.Round(shape * 255 + _shapes[pixel] * (1 - shape));
            if (_restoreEveryPaint) _parent?.RecordShape(x, y, shape);
            return true;
        }

        internal void PrepareImmediatePixel(RasterSurface target, int x, int y)
        {
            if (!_restoreEveryPaint) return;
            if (_parent is null)
            {
                RestorePixel(target, x, y);
                return;
            }
            int offset = target.Offset(x, y);
            int pixel = (y - _top) * _width + x - _left;
            _immediateBackdrop ??= new byte[checked(_objects.Length * 4)];
            if (target.Ink is not null) _immediateAlpha ??= new byte[_objects.Length];
            if (target.GroupAlpha is not null) _immediateGroupAlpha ??= new byte[_objects.Length];
            if (_objects[pixel] == 0)
            {
                target.Data.AsSpan(offset, 4).CopyTo(_immediateBackdrop.AsSpan(pixel * 4, 4));
                _immediateAlpha?[pixel] = target.Alpha(offset);
                _immediateGroupAlpha?[pixel] = target.GroupAlpha![offset / 4];
                return;
            }
            _immediateBackdrop.AsSpan(pixel * 4, 4).CopyTo(target.Data.AsSpan(offset, 4));
            if (_immediateAlpha is not null) target.SetAlpha(offset, _immediateAlpha[pixel]);
            if (_immediateGroupAlpha is not null)
                target.GroupAlpha![offset / 4] = _immediateGroupAlpha[pixel];
        }

        internal void PreparePixel(RasterSurface target, int x, int y)
        {
            int offset = target.Offset(x, y);
            int pixel = (y - _top) * _width + x - _left;
            if (_objects[pixel] == _currentObject && !_restoreEveryPaint) return;
            if (_restoreEveryPaint && _objects[pixel] == 0 && _parent is not null)
            {
                _parent.PreparePixel(target, x, y);
                target.Data.AsSpan(offset, 4).CopyTo(_backdrop!.AsSpan(pixel * 4, 4));
                _backdropAlpha?[pixel] = target.Alpha(offset);
                _backdropGroupAlpha?[pixel] = target.GroupAlpha![offset / 4];
            }
            _objects[pixel] = _currentObject;
            RestorePixel(target, x, y);
        }

        internal void CopyBackdropTo(RasterSurface target, CancellationToken cancellationToken)
        {
            for (int y = target.Top; y < target.Bottom; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int x = target.Left; x < target.Right; x++) RestorePixel(target, x, y);
            }
        }

        internal void RestorePixel(RasterSurface target, int x, int y)
        {
            int offset = target.Offset(x, y);
            int pixel = (y - _top) * _width + x - _left;
            target.GroupAlpha?[offset / 4] = _backdropGroupAlpha?[pixel] ?? 0;
            if (_backdrop is null)
            {
                target.Data.AsSpan(offset, 4).Clear();
                target.SetAlpha(offset, 0);
                return;
            }
            if ((target.Ink is null) == (_backdropInk is null)
                && SameProfile(target.InkProfile, _backdropInkProfile)
                && SameProfile(target.RgbProfile, _backdropRgbProfile))
            {
                _backdrop.AsSpan(pixel * 4, 4).CopyTo(target.Data.AsSpan(offset, 4));
                if (_backdropAlpha is not null) target.SetAlpha(offset, _backdropAlpha[pixel]);
                return;
            }
            Color color = _backdropInk is not null ? InkColor(ReadInk(_backdropInk, pixel * 4), _backdropInkProfile)
                : new(_backdrop[pixel * 4 + 2], _backdrop[pixel * 4 + 1], _backdrop[pixel * 4]);
            if (_backdropRgbProfile is not null) color = ProfileRgbToDisplay(color, _backdropRgbProfile);
            if (target.Ink is not null) WriteInk(target.Ink, offset, target.GetInk(color));
            else
            {
                color = ColorRgb(color, target.RgbProfile);
                target[offset] = color.Blue;
                target[offset + 1] = color.Green;
                target[offset + 2] = color.Red;
            }
            target.SetAlpha(offset, _backdropAlpha?[pixel] ?? _backdrop[pixel * 4 + 3]);
        }
    }
    private sealed record PatternPaint(PdfStream? Tiling, PdfObject? Shading,
        Matrix Matrix, Color? BaseColor, PdfDictionary? Parameters = null, PdfObject? Background = null);
    private readonly record struct MeshVertex(Point Point, double[] Values);
    private sealed class MeshDecoder(
        byte[] source, int coordinateBits, int componentBits, int flagBits,
        double[] decode, int dataComponents, ImageColorSpace colorSpace,
        Func<double, Color>? function, Matrix transform)
    {
        private int _bitOffset;
        internal ImageColorSpace ColorSpace => colorSpace;
        private int VertexBits => checked(coordinateBits * 2 + componentBits * dataComponents);
        internal bool HasData => source.Length * 8 - _bitOffset
            >= VertexBits + (flagBits == 0 ? 0 : flagBits);

        internal uint ReadFlag()
        {
            if (flagBits == 0) throw new InvalidOperationException();
            return Read(flagBits);
        }

        internal MeshVertex ReadVertex()
        {
            double x = Decode(Read(coordinateBits), coordinateBits, decode[0], decode[1]);
            double y = Decode(Read(coordinateBits), coordinateBits, decode[2], decode[3]);
            var values = new double[dataComponents];
            for (int component = 0; component < values.Length; component++)
                values[component] = Decode(Read(componentBits), componentBits,
                    decode[4 + component * 2], decode[5 + component * 2]);
            return new MeshVertex(transform.Apply(x, y), values);
        }

        internal Color Convert(double[] values) =>
            function is null ? colorSpace.Convert(values) : function(values[0]);

        private uint Read(int bits)
        {
            if (_bitOffset + bits > source.Length * 8)
                throw new FormatException("A mesh shading stream is truncated.");
            uint value = ReadPackedSample(source, _bitOffset, bits);
            _bitOffset += bits;
            return value;
        }

        private static double Decode(uint value, int bits, double minimum, double maximum)
        {
            double limit = bits == 32 ? uint.MaxValue : (1u << bits) - 1u;
            return minimum + value / limit * (maximum - minimum);
        }
    }
    private enum InitialColor { Zero, BlackInk, FullTint }

    private sealed record BlackPointBinding(ImageColorSpace Source,
        PdfColorTransform? Destination, PdfBlackPointCompensation? Compensation);

    private sealed record ImageColorSpace(int Components, Color[]? Palette,
        Func<double, double, double, double, Color>? Converter = null,
        double[]? DefaultDecode = null, Func<double[], Color>? MultiConverter = null,
        PdfColorTransform? Profile = null, ImageColorSpace? PaletteBase = null,
        byte[]? PaletteSamples = null, bool IsIccBased = false, double[]? ComponentRange = null,
        int[]? ProcessChannels = null, byte? NativeProcessMask = null, ImageColorSpace? SourceSpace = null,
        bool SuppressPainting = false, bool RegistrationColor = false, InitialColor Initial = InitialColor.Zero,
        bool IsLab = false, bool IsDefault = false, bool HasIccSource = false, bool HasSpotColorants = false,
        PdfObject? Definition = null, PdfDictionary? SourceResources = null, int Intent = 1,
        bool IsDeviceCmyk = false, BlackPointBinding? BlackPointControl = null,
        ImageColorSpace? BlackPointAlternate = null, bool IsZeroBlackCalGray = false,
        PreciseProcessPlan? PreciseProcessBinding = null)
    {
        internal bool BlackPointCompensationEnabled => BlackPointControl is not null;
        internal ImageColorSpace? BlackPointSource => BlackPointControl?.Source;
        internal PdfColorTransform? BlackPointDestination => BlackPointControl?.Destination;
        internal PdfBlackPointCompensation? Compensation => BlackPointControl?.Compensation;
        internal bool DoesNotPaint => SuppressPainting || PaletteBase?.SuppressPainting == true;
        internal bool HasProcessColorants => RegistrationColor || ProcessChannels is not null
            || PaletteBase?.HasProcessColorants == true;
        internal bool ContainsSpotColorants => HasSpotColorants || PaletteBase?.ContainsSpotColorants == true;

        internal Color InitialPaint(out double[]? components)
        {
            components = null;
            double tint = Initial == InitialColor.FullTint ? 1 : 0;
            if (HasProcessColorants || MultiConverter is not null)
            {
                var values = new double[Components];
                if (tint != 0) Array.Fill(values, tint);
                if (Initial == InitialColor.BlackInk) values[3] = 1;
                if (HasProcessColorants) components = values;
                return Convert(values);
            }
            return Convert(tint, tint, tint, Initial == InitialColor.BlackInk ? 1 : tint);
        }

        internal ImageColorSpace ForDestination(RasterSurface destination, bool? compensate = null,
            HashSet<string>? diagnostics = null)
        {
            bool enabled = compensate ?? BlackPointCompensationEnabled;
            if (enabled && BlackPointSource is not null
                && SameProfile(BlackPointDestination, destination.InputProfile)) return this;
            ImageColorSpace source = BlackPointSource ?? this;
            if (destination.PreciseRgb is not null && destination.PreciseCmyk is { } working
                && source is { Components: 4, IsDeviceCmyk: true,
                Profile: null, HasIccSource: false, IsDefault: false, Converter: null, MultiConverter: null })
                source = source with { Converter = working.Convert };
            if (destination.PreciseProcessPlan is { } process && process.Matches(source))
                source = source with { PreciseProcessBinding = process };
            ImageColorSpace bound = source.ForNativeDestination(destination);
            return enabled ? BindBlackPointCompensation(source, bound, destination, diagnostics) : bound;
        }

        private ImageColorSpace ForNativeDestination(RasterSurface destination) =>
            NativeProcessMask.HasValue && (destination.Ink is not null || destination.HasRgbSpotShadow) ? this
            : Profile is null && SourceSpace is { Components: 4, Profile: not null } original
                && destination.Ink is not null && SameProfile(original.Profile, destination.InkProfile) ? this
            : SourceSpace is not null ? SourceSpace.ForNativeDestination(destination)
            : PaletteBase is { HasProcessColorants: true }
                && (destination.Ink is not null || destination.HasRgbSpotShadow)
                ? BindProcessPalette(destination)
            : RegistrationColor && destination.Ink is not null
                ? this with
                {
                    Converter = (tint, _, _, _) => Color.Cmyk(tint, tint, tint, tint),
                    NativeProcessMask = 15,
                    SourceSpace = this
                }
            : ProcessChannels is { } channels
                && (destination.Ink is not null || destination.HasRgbSpotShadow)
                ? this with
                {
                    Converter = channels.Length <= 4
                        ? (first, second, third, fourth) => ProcessColor(channels, first, second, third, fourth) : null,
                    MultiConverter = channels.Length > 4 ? values => ProcessColor(channels, values) : null,
                    SourceSpace = this,
                    NativeProcessMask = (byte)channels.Aggregate(0,
                        (mask, channel) => channel >= 0 ? mask | (1 << channel) : mask)
                }
            : Components == 4 && Profile is not null && destination.Ink is not null
                && SameProfile(Profile, destination.InkProfile)
                ? this with { Profile = null, SourceSpace = this, IsIccBased = false, IsDeviceCmyk = true } : this;

        private ImageColorSpace BindProcessPalette(RasterSurface destination)
        {
            ImageColorSpace mapped = PaletteBase!.ForDestination(destination);
            return this with
            {
                Palette = BuildPalette(mapped, PaletteSamples!, Palette!.Length),
                PaletteBase = mapped,
                NativeProcessMask = mapped.NativeProcessMask,
                SourceSpace = this
            };
        }

        internal static Color[] BuildPalette(ImageColorSpace space, byte[] samples, int count)
        {
            var palette = new Color[count];
            var values = new double[space.Components];
            for (int entry = 0; entry < count; entry++)
            {
                int offset = entry * space.Components;
                for (int component = 0; component < values.Length; component++)
                    values[component] = space.DefaultValue(component, samples[offset + component] / 255d);
                palette[entry] = space.Convert(values);
            }
            return palette;
        }

        internal Color Convert(double first, double second, double third, double fourth)
        {
            if (DoesNotPaint) return Color.NonPainting;
            if (ComponentRange is not null)
            {
                first = Math.Clamp(first, ComponentRange[0], ComponentRange[1]);
                if (Components > 1) second = Math.Clamp(second, ComponentRange[2], ComponentRange[3]);
                if (Components > 2) third = Math.Clamp(third, ComponentRange[4], ComponentRange[5]);
                if (Components > 3) fourth = Math.Clamp(fourth, ComponentRange[6], ComponentRange[7]);
            }
            return Palette is not null
                ? Palette[Math.Clamp((int)Math.Round(first), 0, Palette.Length - 1)]
                : Profile is not null && Converter is null ? ConvertProfileColor(Profile, first, second, third, fourth)
                : Converter?.Invoke(first, second, third, fourth) ?? Components switch
            {
                1 => Color.Gray(first),
                3 => Color.Rgb(first, second, third),
                _ => Color.Cmyk(first, second, third, fourth)
            };
        }
        internal Color Convert(ReadOnlySpan<double> values)
        {
            if (DoesNotPaint) return Color.NonPainting;
            if (MultiConverter is not null) throw new NotSupportedException();
            return Convert(values[0], values.Length > 1 ? values[1] : 0,
                values.Length > 2 ? values[2] : 0, values.Length > 3 ? values[3] : 0);
        }
        internal Color Convert(double[] values)
        {
            if (DoesNotPaint) return Color.NonPainting;
            if (Palette is not null) return Palette[Math.Clamp((int)Math.Round(values[0]), 0, Palette.Length - 1)];
            if (MultiConverter is null) return Convert((ReadOnlySpan<double>)values);
            double[] constrained = values;
            if (ComponentRange is not null)
                for (int component = 0; component < Components; component++)
                {
                    double value = Math.Clamp(values[component], ComponentRange[component * 2], ComponentRange[component * 2 + 1]);
                    if (value == values[component]) continue;
                    if (ReferenceEquals(constrained, values)) constrained = (double[])values.Clone();
                    constrained[component] = value;
                }
            return MultiConverter(constrained);
        }
        internal double DefaultValue(int component, double normalized) => DefaultDecode is null
            ? normalized : DefaultDecode[component * 2] + normalized
                * (DefaultDecode[component * 2 + 1] - DefaultDecode[component * 2]);
    }
    internal sealed class BoundedCache<TKey, TValue> where TKey : notnull
    {
        private readonly int _capacity;
        private readonly long _maximumWeight;
        private readonly Func<TValue, long> _weight;
        private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value, long Weight)>> _entries;
        private readonly LinkedList<(TKey Key, TValue Value, long Weight)> _usage = [];
        // System.Threading.Lock takes its uncontended fast path without the monitor slow path
        // that showed up under the per-glyph cache lookups.
        private readonly Lock _sync = new();
        private long _currentWeight;

        internal BoundedCache(int capacity, IEqualityComparer<TKey>? comparer = null,
            long maximumWeight = long.MaxValue, Func<TValue, long>? weight = null)
        {
            _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
            _maximumWeight = maximumWeight > 0 ? maximumWeight
                : throw new ArgumentOutOfRangeException(nameof(maximumWeight));
            _weight = weight ?? (_ => 1);
            _entries = new Dictionary<TKey,
                LinkedListNode<(TKey Key, TValue Value, long Weight)>>(comparer);
        }

        internal int Count
        {
            get { lock (_sync) return _entries.Count; }
        }

        internal long Weight
        {
            get { lock (_sync) return _currentWeight; }
        }

        internal void RemoveAboveWeight(long maximumWeight)
        {
            lock (_sync)
            {
                for (LinkedListNode<(TKey Key, TValue Value, long Weight)>? node = _usage.Last;
                    node is not null;)
                {
                    LinkedListNode<(TKey Key, TValue Value, long Weight)>? previous = node.Previous;
                    if (node.Value.Weight > maximumWeight)
                    {
                        _usage.Remove(node);
                        _entries.Remove(node.Value.Key);
                        _currentWeight -= node.Value.Weight;
                    }
                    node = previous;
                }
            }
        }

        internal bool TryGet(TKey key, out TValue value)
        {
            lock (_sync)
            {
                if (_entries.TryGetValue(key, out var existing))
                {
                    _usage.Remove(existing);
                    _usage.AddFirst(existing);
                    value = existing.Value.Value;
                    return true;
                }
                value = default!;
                return false;
            }
        }

        internal TValue GetOrAdd(TKey key, Func<TKey, TValue> factory)
        {
            lock (_sync)
            {
                if (_entries.TryGetValue(key, out var existing))
                {
                    _usage.Remove(existing);
                    _usage.AddFirst(existing);
                    return existing.Value.Value;
                }
            }

            TValue value = factory(key);
            lock (_sync)
            {
                if (_entries.TryGetValue(key, out var existing))
                {
                    _usage.Remove(existing);
                    _usage.AddFirst(existing);
                    return existing.Value.Value;
                }
                long valueWeight = _weight(value);
                if (valueWeight < 0) throw new InvalidOperationException("A cache entry has a negative weight.");
                if (valueWeight > _maximumWeight) return value;
                var node = _usage.AddFirst((key, value, valueWeight));
                _entries.Add(key, node);
                _currentWeight += valueWeight;
                while (_entries.Count > _capacity || _currentWeight > _maximumWeight)
                {
                    LinkedListNode<(TKey Key, TValue Value, long Weight)> oldest = _usage.Last!;
                    _usage.RemoveLast();
                    _entries.Remove(oldest.Value.Key);
                    _currentWeight -= oldest.Value.Weight;
                }
                return value;
            }
        }
    }
    private readonly record struct RenderCacheKey(
        int PageIndex, int Width, int Height, bool TransparentBackground,
        bool IncludeAnnotations, bool IncludeFormFields, bool IncludeRedactionMarks,
        bool IncludeMeasurementAnnotations, bool ForPrinting,
        bool IncludePushButtonFields, bool IncludeSignedSignatureFields,
        // Untagged CMYK displays through this working profile, so its identity is part of the key.
        string WorkingCmykSha256);

    // A dimension line, polyline, or polygon, or one of those carrying a /Measure dictionary:
    // what PdfMeasurementAnnotationReader reads back as a measurement.
    private bool IsMeasurementAnnotation(PdfDictionary annotation) =>
        (IsName(annotation, "Subtype", "Line") || IsName(annotation, "Subtype", "PolyLine")
            || IsName(annotation, "Subtype", "Polygon"))
        && (annotation.ContainsKey(Name("Measure")) || IsName(annotation, "IT", "LineDimension")
            || IsName(annotation, "IT", "PolyLineDimension")
            || IsName(annotation, "IT", "PolygonDimension"));
    internal readonly record struct ImageCacheKey(PdfStream Stream, int ResolutionLevel,
        int MaskWidth = 0, int MaskHeight = 0);
    internal sealed record DecodedImage(byte[] Samples, int Width, int Height, byte[]? Alpha = null,
        int MaskBits = 8, double MaskDecodeStart = 0, double MaskDecodeEnd = 1);
    internal sealed record ParsedStream(
        IReadOnlyList<PdfContentInstruction> Instructions, int SourceBytes);
    internal readonly record struct Point(double X, double Y);
    private readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
    {
        internal static Matrix Identity => new(1, 0, 0, 1, 0, 0);
        internal static Matrix From(PdfArray values) => new(
            Number(values[0]), Number(values[1]), Number(values[2]),
            Number(values[3]), Number(values[4]), Number(values[5]));
        internal Matrix Then(Matrix next) => new(
            A * next.A + B * next.C, A * next.B + B * next.D,
            C * next.A + D * next.C, C * next.B + D * next.D,
            E * next.A + F * next.C + next.E, E * next.B + F * next.D + next.F);
        internal Point Apply(double x, double y) =>
            new(x * A + y * C + E, x * B + y * D + F);
        internal double StrokeScale => Math.Sqrt(Math.Abs(A * D - B * C));
        internal bool TryInverse(out Matrix inverse)
        {
            double determinant = A * D - B * C;
            if (!double.IsFinite(determinant) || Math.Abs(determinant) < 1e-12)
            {
                inverse = default;
                return false;
            }
            inverse = new Matrix(D / determinant, -B / determinant,
                -C / determinant, A / determinant,
                (C * F - D * E) / determinant, (B * E - A * F) / determinant);
            return true;
        }
    }

    // Axial and radial shadings read colors from this table instead of evaluating the
    // color function for every pixel. The domain is sampled several times per device
    // pixel of the shading's extent; a pixel takes the table color only when the two
    // samples bracketing its input agree, and otherwise evaluates the function for its
    // own input. Every jump, knot, or quantization step therefore lands exactly where
    // direct evaluation puts it; the only inputs that can differ are those under a
    // feature narrower than one step that returns to the same color on both sides.
    // Samples fill on demand for serial paints and before workers start for parallel paints.
    private sealed class ShadingColorTable
    {
        private const int SamplesPerPixel = 8;
        private const int MinimumSamples = 64;
        private const int MaximumSamples = 16384;
        private readonly Func<double, Color> _function;
        private readonly double _start;
        private readonly double _scale;
        private readonly bool _compareConnection;
        private readonly Color[] _colors;
        private readonly bool[] _filled;

        // Compare complete colors when the destination reads unquantized RGB or XYZ.
        // Byte destinations may reuse samples whose quantized channels and ink agree.
        internal ShadingColorTable(Func<double, Color> function, double start, double end,
            double pixelExtent, bool compareConnection)
        {
            _function = function;
            _compareConnection = compareConnection;
            int samples = double.IsFinite(pixelExtent)
                ? (int)Math.Clamp(Math.Ceiling(pixelExtent * SamplesPerPixel), MinimumSamples, MaximumSamples)
                : MaximumSamples;
            _start = start;
            _scale = (samples - 1) / (end - start);
            _colors = new Color[samples];
            _filled = new bool[samples];
        }

        internal Color At(double input)
        {
            double position = (input - _start) * _scale;
            int lower = (int)position;
            if (lower < 0) lower = 0;
            int last = _colors.Length - 1;
            if (lower >= last) return Sample(last);
            Color below = Sample(lower), above = Sample(lower + 1);
            bool same = _compareConnection ? below == above
                : below.Red == above.Red && below.Green == above.Green && below.Blue == above.Blue
                    && below.Ink == above.Ink && below.OverprintComponents == above.OverprintComponents
                    && SameProfile(below.InkProfile, above.InkProfile);
            if (same && (below.SpotName is not null || above.SpotName is not null))
                same = below.SpotName == above.SpotName && below.SpotTint == above.SpotTint
                    && below.SpotInk == above.SpotInk && below.ProcessInk == above.ProcessInk
                    && below.SpotProcessMask == above.SpotProcessMask
                    && Equals(below.AdditionalSpot, above.AdditionalSpot);
            return same ? below : _function(input);
        }

        internal void Warm()
        {
            for (int index = 0; index < _colors.Length; index++) Sample(index);
        }

        private Color Sample(int index)
        {
            if (!_filled[index])
            {
                _colors[index] = _function(_start + index / _scale);
                _filled[index] = true;
            }
            return _colors[index];
        }
    }

    private sealed record SpotColorant(string Name, double Tint, uint Ink);

    private readonly record struct Color(byte Red, byte Green, byte Blue)
    {
        // A paint carries either a source RGB triple or a PCS connection value. Sharing
        // their storage keeps byte-path shading tables from retaining two triples per color.
        private readonly (double X, double Y, double Z)? _connection;
        private readonly bool _connectionIsRgb;
        internal (double Red, double Green, double Blue)? PreciseRgb
        {
            get => _connectionIsRgb ? _connection : null;
            init { _connection = value; _connectionIsRgb = true; }
        }
        internal byte OverprintComponents { get; init; }
        internal PreciseProcessPaint? PreciseProcess { get; init; }
        internal bool DoesNotPaint => (OverprintComponents & 32) != 0;
        internal static Color NonPainting => new(0, 0, 0) { OverprintComponents = 32 };
        internal uint? Ink { get; init; }
        internal string? SpotName { get; init; }
        internal double SpotTint { get; init; }
        internal uint? SpotInk { get; init; }
        internal SpotColorant? AdditionalSpot { get; init; }
        internal uint? ProcessInk { get; init; }
        internal byte SpotProcessMask { get; init; }
        internal PdfColorTransform? InkProfile { get; init; }
        internal (double X, double Y, double Z)? Connection
        {
            get => _connectionIsRgb ? null : _connection;
            init { _connection = value; _connectionIsRgb = false; }
        }
        internal static Color Black => new(0, 0, 0) { Ink = 0xFF000000, PreciseRgb = (0, 0, 0) };
        internal static Color White => new(255, 255, 255) { PreciseRgb = (1, 1, 1) };
        internal static Color Gray(double gray)
        {
            byte value = Channel(gray);
            double normalized = Math.Clamp(gray, 0, 1);
            return new(value, value, value)
            {
                Ink = (uint)(255 - value) << 24,
                PreciseRgb = (normalized, normalized, normalized)
            };
        }
        internal static Color Rgb(double red, double green, double blue) =>
            new(Channel(red), Channel(green), Channel(blue))
            {
                PreciseRgb = (Math.Clamp(red, 0, 1), Math.Clamp(green, 0, 1), Math.Clamp(blue, 0, 1))
            };
        internal static Color LinearRgb(double red, double green, double blue) =>
            new(SrgbEncoding.Encode(red), SrgbEncoding.Encode(green), SrgbEncoding.Encode(blue));
        internal static Color Cmyk(double cyan, double magenta, double yellow, double black)
        {
            uint ink = CmykInk(cyan, magenta, yellow, black);
            return InkColor(ink) with
            {
                OverprintComponents = ZeroInkComponents(cyan, magenta, yellow, black)
            };
        }
        /// <summary>The packed ink of <see cref="Cmyk"/>, without its display conversion.</summary>
        internal static uint CmykInk(double cyan, double magenta, double yellow, double black) =>
            (uint)(Channel(cyan) | Channel(magenta) << 8 | Channel(yellow) << 16 | Channel(black) << 24);
        internal static byte ZeroInkComponents(double cyan, double magenta, double yellow, double black) =>
            (byte)((cyan <= 0 ? 1 : 0) | (magenta <= 0 ? 2 : 0)
                | (yellow <= 0 ? 4 : 0) | (black <= 0 ? 8 : 0));
        private static byte Channel(double value) =>
            (byte)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.AwayFromZero);
        private static double Compand(double value) => value <= 0.0031308
            ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;

        /// <summary>
        /// Encodes a linear value to its sRGB byte, the same byte as companding and rounding it.
        /// That byte is a step function of the value. Its steps above the linear segment are
        /// found once by bisection on the same arithmetic, so a lookup replaces the power;
        /// values very close to a step, or outside the stepped range, are computed directly.
        /// </summary>
        private static class SrgbEncoding
        {
            private const double Knee = 0.0031308;
            private const int Cells = 4096;
            private const double Margin = 1e-9;
            private static readonly double[] Steps = new double[257];
            private static readonly byte[] CellStart = new byte[Cells];

            static SrgbEncoding()
            {
                int lowest = Encoded(Math.BitIncrement(Knee));
                Steps[lowest] = Knee;
                for (int value = lowest + 1; value <= 255; value++)
                {
                    double low = Steps[value - 1], high = 1.5;
                    while (Math.BitIncrement(low) < high)
                    {
                        double middle = low + (high - low) / 2;
                        if (middle <= low || middle >= high) break;
                        if (Encoded(middle) >= value) high = middle;
                        else low = middle;
                    }
                    Steps[value] = high;
                }
                Steps[256] = double.PositiveInfinity;
                for (int cell = 0; cell < Cells; cell++)
                {
                    double start = cell / (double)Cells;
                    int value = lowest;
                    while (value < 255 && Steps[value + 1] <= start) value++;
                    CellStart[cell] = (byte)value;
                }
            }

            private static byte Encoded(double value) => Channel(Compand(value));

            internal static byte Encode(double value)
            {
                if (value >= Steps[255] && value - Steps[255] >= value * Margin) return 255;
                if (!(value > Knee) || !(value < 1)) return Encoded(value);
                int encoded = CellStart[(int)(value * Cells)];
                while (value >= Steps[encoded + 1]) encoded++;
                if (value - Steps[encoded] < value * Margin
                    || Steps[encoded + 1] - value < value * Margin)
                    return Encoded(value);
                return (byte)encoded;
            }
        }
    }
}
