# EPUB and DjVu

EPUB and DjVu support is in development. The engine reads both formats with its own readers and does not convert them to PDF unless you ask. `PdfReadSnapshot` presents either format through one surface for page count, page geometry, text, outline, and rendering.

## Read EPUB and DjVu documents

```csharp
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Formats.Epub;

TrueTypeFont font = TrueTypeFont.Load(File.ReadAllBytes("regular.ttf"));
var options = new EpubLayoutOptions(PageWidth: 794, PageHeight: 1123, DefaultFont: font);

PdfReadSnapshot book = PdfReadSnapshot.OpenEpub(File.ReadAllBytes("book.epub"), options);
PdfReadSnapshot scan = PdfReadSnapshot.OpenDjvu(File.ReadAllBytes("scan.djvu"));

Console.WriteLine($"{book.Format}: {book.PageCount} pages");
Console.WriteLine($"{scan.Format}: {scan.PageCount} pages");

PdfReadPageGeometry geometry = scan.GetPageGeometry(0);
Console.WriteLine($"{geometry.Width} x {geometry.Height} {geometry.Unit} at {geometry.DpiX} dpi");
```

EPUB is reflowable, so layout needs a page size and a fallback TrueType font that your application supplies. `EpubLayoutOptions` takes the page size in CSS pixels at 96 per inch, and every page of one book shares that geometry. A DjVu page is a scan, so each page reports its own size in pixels and its recorded resolution. `PdfReadSnapshot.OpenEpub` lays out the whole book before it returns. The snapshot keeps its own copy of the bytes, and the `Owned` variants take your array instead of copying it.

For metadata, the reading order, or raw chapter text without a layout, open the format directly:

```csharp
using KillerPdf.Engine.Formats.Djvu;
using KillerPdf.Engine.Formats.Epub;

EpubDocument epub = EpubDocument.Open(File.ReadAllBytes("book.epub"));
Console.WriteLine($"{epub.Metadata.Title} by {epub.Metadata.Creator}");
foreach (EpubSpineItem item in epub.Spine)
    Console.WriteLine(item.Item.Href);
string firstChapter = epub.ReadText(0);

DjvuDocument djvu = DjvuDocument.Open(File.ReadAllBytes("scan.djvu"));
foreach (DjvuDiagnostic notice in djvu.Diagnostics)
    Console.WriteLine($"{notice.Code}: {notice.Message}");
```

`EpubDocument` accepts EPUB 2 and EPUB 3 packages. `DjvuDocument.Pages` lists each page's size, resolution, orientation, and bundled component name. Opening a DjVu document does not decode any page image.

## Open a long EPUB progressively

`PdfReadSnapshot.OpenEpubProgressive` lays out the first chapter in reading order and returns while a background thread paginates the rest of the book. `PageCount` grows by whole chapters, pages already counted never change, and the finished snapshot has the same pages that `OpenEpub` lays out.

```csharp
PdfReadSnapshot book = PdfReadSnapshot.OpenEpubProgressive(bytes, options);
try
{
    bool exists = await book.WaitForPageAsync(40);

    string target = "EPUB/chapter12.xhtml#start";
    await book.WaitForNavigationTargetAsync(target);
    PdfReadNavigationDestination place = book.ResolveNavigationTarget(target);

    await book.Pagination;
    Console.WriteLine($"{book.PageCount} pages");
}
finally
{
    book.ReleaseLayout();
}
```

`IsPaginating` and `PaginationProgress` report how far pagination has come. `WaitForPageAsync` returns false when pagination ended before it reached the page. `ResolveNavigationTarget` throws `InvalidOperationException` for a target whose chapter is not paginated yet, so wait with `WaitForNavigationTargetAsync` first. `Pagination` completes when every page is known, faults with the error that stopped pagination, and is canceled when `ReleaseLayout` runs first. Call `ReleaseLayout` when the book closes so queued layout work stops. Page text stays readable afterward, but a page that would need layout again is refused. The token you pass to the open call cancels only the first chapter.

## Read text, outlines, and links in EPUB and DjVu

```csharp
PdfReadTextPage text = book.ReadTextPage(0);
Console.WriteLine(text.Text);
foreach (PdfReadTextRegion region in text.Regions)
    Console.WriteLine($"{region.Start}, {region.Length}: {region.Bounds}");

foreach (PdfReadNavigationEntry entry in book.ReadNavigation())
    Console.WriteLine($"{entry.Label}: {entry.Target}");

foreach (PdfReadLinkRegion link in book.ReadLinkRegions(0))
    Console.WriteLine($"{link.Target}: {link.Bounds}");
```

Text regions map a UTF-16 range of the page text to bounds in points, with the origin at the lower left, before the page's intrinsic rotation. `ReadPageText` returns a page's text without its regions. For EPUB it reads from the book's page index and never lays the chapter out again.

| Capability | EPUB | DjVu |
| --- | --- | --- |
| Metadata | Title, identifier, language, and creator | Page size, resolution, and orientation |
| Page text | Yes, with regions | Yes, with regions when the page has located text |
| Outline | EPUB 3 navigation document, with the NCX as a fallback, or the EPUB 2 NCX | Bookmarks stored in the document |
| Link regions | Yes, for linked text | No. `ReadLinkRegions` throws `NotSupportedException` |

`ReadNavigation` returns each outline entry's label, an opaque target string, and its children. Nothing is fetched or executed. `ResolveNavigationTarget` turns a target into a page index and a position:

- An EPUB target is a package-relative chapter path with an optional fragment, such as `EPUB/chapter12.xhtml#start`. Targets and fragments are case-sensitive.
- A DjVu target must begin with `#` and name a page by component ID, component name, component title, one-based page number, or a relative offset such as `+2` or `-1`. A relative offset needs the `currentPageIndex` argument. External resources and viewer commands throw `NotSupportedException`.

A DjVu destination always has a left and top of zero. A DjVu page can carry link and highlight annotations, but the engine does not read them as link regions and they do not change the rendered pixels.

## Render native pages and regions

```csharp
using KillerPdf.Engine.Rendering;

var render = new PdfRenderOptions(794, 1123);
PdfRenderedFrame frame = book.RenderPage(0, render);
byte[] bgra = frame.ToSrgbBgra32();

PdfRenderedFrame visible = book.RenderPageRegion(0, render, left: 100, top: 200, width: 256, height: 256);
PdfRenderedFrame natural = scan.RenderPage(0);
```

Native rendering returns a `PdfRenderedFrame`, the same float32 frame type as the precision renderer for PDF. `RenderPage(pageIndex)` draws a page at its natural size with any intrinsic rotation applied. The overload that takes `PdfRenderOptions` draws it at an exact pixel size. EPUB text is not reflowed for that size, and its glyph outlines are scaled.

`RenderPageRegion` draws the pixel rectangle at `left` and `top` of a page drawn at the full size in the options. It returns exactly that crop, and only the region counts against the storage limits. A viewer can use it to draw the visible part of a page sharply at any zoom. A DjVu page is decoded once into its own compact form, and only the requested pixels are resampled from it, so 300 and 600 dpi scans render whole, resized, and by region.

Native renderers accept `PdfRenderOptions.Proof` and apply it as described in [Color and proofing](color-proofing.html). They refuse `SeparationPlate` with `NotSupportedException`.

## Convert EPUB and DjVu to PDF

Conversion is always explicit. Opening a document never produces a PDF.

```csharp
byte[] epubPdf = epub.ConvertToPdf(new EpubPdfConversionOptions(font)
{
    PageWidthPoints = 612,
    PageHeightPoints = 792,
    MarginPoints = 54,
    IsolateChapterFailures = true,
    DiagnosticReported = notice => Console.WriteLine($"{notice.Reason}: {notice.Message}")
});

var notices = new List<DjvuDiagnostic>();
byte[] djvuPdf = djvu.ConvertToPdf(notices);
foreach (DjvuDiagnostic notice in notices)
    Console.WriteLine($"{notice.PageIndex}: {notice.Code}");
```

EPUB conversion takes paper size, margin, and fallback font size in points, and defaults to A4 paper. It keeps selectable text in the fonts the layout used, local and web links, PNG and JPEG images, solid backgrounds, and a bookmark hierarchy from the book's outline. Paper must be 3 to 14,400 points on each side, and `EpubPdfConversionOptions.FitsPdfPageLimit` checks that before you convert. `DiagnosticReported` receives each chapter, resource, or navigation item the conversion left out.

DjVu conversion handles bitonal, grayscale, color photo, and compound pages. It writes located page text as an invisible, selectable layer and local bookmarks as PDF bookmarks. Color photo pages convert without loss unless you set `DjvuPdfConversionOptions.JpegEncoder` to a `PdfJpegEncoder` from `KillerPdf.Engine.Writing`, and `JpegQuality` (1 through 100, default 98) then applies. DjVu conversion does not write links.

## What the native readers ignore, replace, or refuse

**EPUB** ignores some content, replaces some with a notice, and refuses the rest:

- CSS declarations and rules the reader does not implement are ignored. `PdfReadSnapshot.IgnoredDeclarations` counts them for each chapter.
- A single image or SVG drawing that the reader cannot use is left out, and the chapter still lays out. The omission appears in `PdfReadSnapshot.ContentDiagnostics` with an `EpubOmissionReason` and the item's package path. Only PNG and JPEG images draw. A PNG or JPEG with a color profile other than sRGB, an image that is too large or damaged, and an SVG that is more than a static cover are left out. A link to a target that is not in the book stays inert.
- A character that no available font maps draws the font's missing-glyph box and adds a content diagnostic.
- A chapter whose content is refused ends layout and conversion with an exception. Set `IsolateChapterFailures` in `EpubLayoutOptions` or `EpubPdfConversionOptions` to replace that chapter with one page that states `UnavailableChapterLabel`, the chapter's path, and the reason, and the rest of the book lays out. `PdfReadSnapshot.ChapterDiagnostics` lists each replaced chapter. The reasons include encryption, scripting, text that needs shaping or bidirectional processing the reader does not implement, layout constructs it does not implement, safety limits, and invalid markup.
- Package problems always refuse the book: a first ZIP entry that is not an uncompressed `mimetype` entry holding `application/epub+zip`, a missing container or package document, a package version other than 2 or 3, unsafe or ambiguous resource paths, and any exceeded package limit.
- A package file larger than 8 MiB expanded, or one that cannot be read, is left out, and conversion reports it through `DiagnosticReported`. A chapter file in that state is refused like any other refused chapter.

**DjVu** reports what it cannot do through stable notice codes:

- `DjvuDocument.Diagnostics` and `PdfReadSnapshot.DjvuDiagnostics` list notices from opening, such as `ExternalComponentsUnsupported`, `IncludedComponentUnsupported`, `PageVersionUnsupported`, `ImageDecodingUnsupported`, and `UnrecognizedChunkSkipped`. Components outside a bundled document are never fetched.
- Text that is not valid UTF-8 reads with one replacement character for each unreadable sequence, and a `TextEncodingInvalid` notice names the page. `PdfReadTextPage.Diagnostics` carries it.
- A page the renderer cannot draw throws `NotSupportedException`. This covers pages that use JPEG layers, striped MMR masks, or a page version newer than 0.26. Embedded thumbnails are not decoded.
- During conversion, a page that cannot be converted becomes a 612 by 792 point page that states `Page N could not be converted` and the reason, and a `PageNotConverted` notice with the page index is added. Page positions stay aligned with the source.
- During conversion, page text that cannot be placed is left out with a `TextNotConverted` notice and the page image is kept. Characters the text layer cannot represent are written as replacement characters with a `TextCharactersReplaced` notice. A bookmark that names no page is left out with a `BookmarkNotConverted` notice, and its children move up a level.
- A container with no local pages, such as an indirect multi-file document, makes `PdfReadSnapshot.OpenDjvu` throw `NotSupportedException`. A file that is not a DjVu container, or whose structure is invalid, throws `InvalidDataException`.

Full format coverage remains in progress for both readers. Treat each diagnostic as a statement about the source file, and check the diagnostics before you rely on a conversion.

## Native format limits

The readers enforce these limits in code and refuse or report input that exceeds them. An EPUB resource larger than 8 MiB expanded is left out instead of refusing the book.

| Limit | EPUB | DjVu |
| --- | --- | --- |
| Input size | 128 MiB package, and 256 MiB expanded in total | 64 MiB |
| Container entries | 4,096 ZIP entries, 4,096 manifest items, and 4,096 spine items | Not applicable |
| Page size | 32,768 CSS pixels on a side, and at most 4,194,304 pixels | 100 million pixels per page |
| Pages | 10,000 per book | 4,096 per document |
| Text | 16,000,000 laid-out characters per book | 4 MiB and 65,536 located zones per page |
| Outline | 16,384 entries, 32 levels deep | 1,024 bookmarks, 32 levels deep |
| Navigation target | 4,096 characters | 4,096 characters |

`EpubLayoutOptions.FitsPageLimits` checks a page size, margin, and font size before you lay out. `EpubLayoutOptions.TableFlowWorkLimit` sets the per-chapter table work budget from 1 through 16,000,000, and the default is 1,000,000. A DjVu page whose resolution is outside 25 to 6,000 dpi is read as 300 dpi. `PdfReadSnapshot.OpenDjvu` refuses input over 64 MiB, and `DjvuDocument.RenderPage` at natural size is limited to a 128 MiB float frame, which is 8,388,608 pixels. Render a larger page with a `PdfRenderOptions` size or by region instead.
