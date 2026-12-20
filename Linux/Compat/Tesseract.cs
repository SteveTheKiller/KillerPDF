// The parts of the Windows Tesseract package that Services/TesseractOcrFallback.cs uses, under the same names, over the
// distribution's own libtesseract. Pictures go to it as plain bytes, so the Leptonica library needs no binding here.
using System.Runtime.InteropServices;

namespace Tesseract;

public enum EngineMode { Default = 3 }
public enum PageSegMode { Auto = 3, SparseText = 11 }
public enum PageIteratorLevel { Block, Para, TextLine, Word, Symbol }
public readonly record struct Rect(int X1, int Y1, int X2, int Y2);

public sealed class TesseractException(string message) : Exception(message);

/// <summary>Finds Tesseract 5. Both apps bring their own, built as libtesseract.so (third_party/Tesseract): the desktop one
/// sits beside the app. A desktop build without it falls back to the distribution's, named after the major version or the
/// minor one too.</summary>
internal static partial class Library
{
    internal const string Name = "killerpdf-tesseract";
    private static readonly Lazy<IntPtr> Handle = new(() =>
    {
        string[] names = OperatingSystem.IsAndroid() ? ["libtesseract.so"]
            : [Path.Combine(AppContext.BaseDirectory, "libtesseract.so"), "libtesseract.so.5",
               .. Enumerable.Range(0, 10).Reverse().Select(minor => $"libtesseract.so.5.{minor}")];
        foreach (string name in names)
            if (NativeLibrary.TryLoad(name, out IntPtr handle)) return handle;
        return IntPtr.Zero;
    });

    static Library() => NativeLibrary.SetDllImportResolver(typeof(Library).Assembly, (name, _, _) => name == Name ? Handle.Value : IntPtr.Zero);

    internal static bool Installed => Handle.Value != IntPtr.Zero;

    [LibraryImport(Name)] internal static partial IntPtr TessBaseAPICreate();
    [LibraryImport(Name)] internal static partial void TessBaseAPIDelete(IntPtr api);
    [LibraryImport(Name, StringMarshalling = StringMarshalling.Utf8)] internal static partial int TessBaseAPIInit2(IntPtr api, string dataPath, string language, int mode);
    [LibraryImport(Name, StringMarshalling = StringMarshalling.Utf8)] internal static partial int TessBaseAPISetVariable(IntPtr api, string name, string value);
    [LibraryImport(Name)] internal static partial void TessBaseAPISetPageSegMode(IntPtr api, int mode);
    [LibraryImport(Name)] internal static partial void TessBaseAPISetImage(IntPtr api, IntPtr pixels, int width, int height, int bytesPerPixel, int bytesPerLine);
    [LibraryImport(Name)] internal static partial int TessBaseAPIRecognize(IntPtr api, IntPtr monitor);
    [LibraryImport(Name)] internal static partial IntPtr TessBaseAPIGetUTF8Text(IntPtr api);
    [LibraryImport(Name)] internal static partial int TessBaseAPIMeanTextConf(IntPtr api);
    [LibraryImport(Name)] internal static partial IntPtr TessBaseAPIGetIterator(IntPtr api);
    [LibraryImport(Name)] internal static partial void TessBaseAPIClear(IntPtr api);
    [LibraryImport(Name)] internal static partial void TessDeleteText(IntPtr text);
    [LibraryImport(Name)] internal static partial void TessResultIteratorDelete(IntPtr iterator);
    [LibraryImport(Name)] internal static partial IntPtr TessResultIteratorGetPageIterator(IntPtr iterator);
    [LibraryImport(Name)] internal static partial int TessResultIteratorNext(IntPtr iterator, int level);
    [LibraryImport(Name)] internal static partial IntPtr TessResultIteratorGetUTF8Text(IntPtr iterator, int level);
    [LibraryImport(Name)] internal static partial float TessResultIteratorConfidence(IntPtr iterator, int level);
    [LibraryImport(Name)] internal static partial void TessPageIteratorBegin(IntPtr iterator);
    [LibraryImport(Name)] internal static partial int TessPageIteratorIsAtFinalElement(IntPtr iterator, int level, int element);
    [LibraryImport(Name)] internal static partial int TessPageIteratorBoundingBox(IntPtr iterator, int level, out int left, out int top, out int right, out int bottom);

    /// <summary>A text the library made, which is handed back to it once read.</summary>
    internal static string Text(IntPtr text)
    {
        if (text == IntPtr.Zero) return "";
        try { return Marshal.PtrToStringUTF8(text) ?? ""; }
        finally { TessDeleteText(text); }
    }
}

/// <summary>An 8-bit gray picture.</summary>
public sealed class Pix : IDisposable
{
    private IntPtr _pixels;
    private Pix(int width, int height)
    {
        (Width, Height, Stride) = (width, height, checked((width + 3) / 4 * 4));
        _pixels = Marshal.AllocHGlobal(checked((nint)Stride * height));
    }

    public int Width { get; }
    public int Height { get; }
    internal int Stride { get; }
    internal IntPtr Pixels => _pixels != IntPtr.Zero ? _pixels : throw new ObjectDisposedException(nameof(Pix));
    public static Pix Create(int width, int height, int depth) =>
        depth == 8 && width > 0 && height > 0 ? new Pix(width, height) : throw new ArgumentException("The picture must be 8-bit gray and not empty.");
    public PixData GetData() => new(this);

    public void Dispose()
    {
        Marshal.FreeHGlobal(_pixels);
        _pixels = IntPtr.Zero;
    }
}

public sealed class PixData(Pix pix)
{
    public IntPtr Data { get; } = pix.Pixels;
    public int WordsPerLine { get; } = pix.Stride / 4;
    public static unsafe void SetDataByte(uint* row, int index, uint value) => ((byte*)row)[index] = (byte)value;
}

/// <summary>One recognizer. It reads one picture at a time.</summary>
public sealed class TesseractEngine : IDisposable
{
    private IntPtr _api;

    public TesseractEngine(string dataPath, string language, EngineMode mode)
    {
        _api = Library.TessBaseAPICreate();
        // It writes its notes to the terminal otherwise, in the middle of a command's own lines.
        Library.TessBaseAPISetVariable(_api, "debug_file", "/dev/null");
        if (Library.TessBaseAPIInit2(_api, dataPath, language, (int)mode) == 0) return;
        Dispose();
        throw new TesseractException($"The language data for \"{language}\" in {dataPath} could not be read.");
    }

    internal IntPtr Api => _api != IntPtr.Zero ? _api : throw new ObjectDisposedException(nameof(TesseractEngine));
    public bool SetVariable(string name, string? value) => Library.TessBaseAPISetVariable(Api, name, value ?? "") != 0;
    public bool SetVariable(string name, int value) => SetVariable(name, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public Page Process(Pix pix, PageSegMode mode = PageSegMode.Auto)
    {
        Library.TessBaseAPISetPageSegMode(Api, (int)mode);
        Library.TessBaseAPISetImage(Api, pix.Pixels, pix.Width, pix.Height, 1, pix.Stride);   // it keeps a copy
        return new Page(this);
    }

    public void Dispose()
    {
        if (_api == IntPtr.Zero) return;
        Library.TessBaseAPIDelete(_api);
        _api = IntPtr.Zero;
    }
}

/// <summary>What was read in one picture.</summary>
public sealed class Page(TesseractEngine engine) : IDisposable
{
    private bool _read;

    private IntPtr Read()
    {
        if (!_read && Library.TessBaseAPIRecognize(engine.Api, IntPtr.Zero) != 0) throw new InvalidOperationException("Tesseract could not read the page.");
        _read = true;
        return engine.Api;
    }

    public string GetText() => Library.Text(Library.TessBaseAPIGetUTF8Text(Read()));
    public float GetMeanConfidence() => Library.TessBaseAPIMeanTextConf(Read()) / 100f;
    public ResultIterator GetIterator() => new(Library.TessBaseAPIGetIterator(Read()));
    public void Dispose() => Library.TessBaseAPIClear(engine.Api);
}

/// <summary>Walks the words and letters of a page. A page with nothing on it has no words to walk.</summary>
public sealed class ResultIterator(IntPtr words) : IDisposable
{
    private readonly IntPtr _places = words == IntPtr.Zero ? IntPtr.Zero : Library.TessResultIteratorGetPageIterator(words);

    public void Begin() { if (words != IntPtr.Zero) Library.TessPageIteratorBegin(_places); }
    public bool Next(PageIteratorLevel level) => words != IntPtr.Zero && Library.TessResultIteratorNext(words, (int)level) != 0;
    public bool Next(PageIteratorLevel level, PageIteratorLevel element) => !IsAtFinalOf(level, element) && Next(element);
    public bool IsAtFinalOf(PageIteratorLevel level, PageIteratorLevel element) => words == IntPtr.Zero || Library.TessPageIteratorIsAtFinalElement(_places, (int)level, (int)element) != 0;
    public string GetText(PageIteratorLevel level) => words == IntPtr.Zero ? "" : Library.Text(Library.TessResultIteratorGetUTF8Text(words, (int)level));
    public float GetConfidence(PageIteratorLevel level) => words == IntPtr.Zero ? 0 : Library.TessResultIteratorConfidence(words, (int)level);

    public bool TryGetBoundingBox(PageIteratorLevel level, out Rect bounds)
    {
        bounds = default;
        if (words == IntPtr.Zero || Library.TessPageIteratorBoundingBox(_places, (int)level, out int left, out int top, out int right, out int bottom) == 0) return false;
        bounds = new Rect(left, top, right, bottom);
        return true;
    }

    public void Dispose() { if (words != IntPtr.Zero) Library.TessResultIteratorDelete(words); }
}
