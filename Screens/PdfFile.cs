using Avalonia;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Writing;

namespace KillerPDF.Screens
{
    /// <summary>A document the system handed over: its name, a way to read it, and a key that opens it
    /// again after the app was closed. A file picked on Android stays readable only through that key.</summary>
    internal sealed record Picked(string Name, Func<Task<Stream>> Read, string? Bookmark, Func<Task<Stream>>? Write = null);

    /// <summary>A folder the system handed over, and a way to make a file in it by name.</summary>
    internal sealed record Folder(string Name, Func<string, Task<Stream>> Create);

    /// <summary>The document needs a password, or the one given does not open it.</summary>
    internal sealed class PasswordNeeded(bool wrong) : Exception
    {
        internal bool Wrong { get; } = wrong;
    }

    /// <summary>One open PDF and what the screens read from it: the size of each page, the outline, and
    /// pictures of its pages. Opened and drawn away from the screen's thread.</summary>
    internal sealed class PdfFile
    {
        private readonly PdfPageRenderer _renderer;
        // The renderer is not made for two pages at once. The viewer and the thumbnails take turns.
        private readonly Lock _rendering = new();

        private PdfFile(string name, byte[] bytes, PdfDocument document, string? password)
        {
            Name = name;
            Bytes = bytes;
            Document = document;
            _password = password;
            _renderer = new PdfPageRenderer(document, fontResolver: null, sharedCache: new PdfPageRenderer.SharedCache());
            Info = PdfPageInformation.Read(document);
            Pages = [.. Info.Select(Shown)];
            Outline = ReadOutline(document);
            CanMark = Marks.CanMark(document);
            CanFill = Marks.CanFill(document);
            CanArrange = Marks.CanArrange(document);
        }

        private readonly string? _password;

        /// <summary>The file's name. Save As gives it the new one.</summary>
        internal string Name { get; set; }

        /// <summary>The soft proof the pages are shown through, from Color management, or none.</summary>
        internal KillerPdf.Engine.ColorManagement.PdfDocumentProofSettings? Proof { get; set; }

        /// <summary>The file as it is now, with every change in it. A change is added to the end of the file,
        /// so what was there before, signatures too, is kept, and a locked file stays locked. Without changes
        /// it is the file exactly as it came.</summary>
        internal byte[] Bytes { get; }

        internal PdfDocument Document { get; }

        /// <summary>Marks may be added and taken off.</summary>
        internal bool CanMark { get; }

        /// <summary>Fields may be filled in.</summary>
        internal bool CanFill { get; }

        /// <summary>Pages may be turned, moved, added and taken out.</summary>
        internal bool CanArrange { get; }

        /// <summary>The author lets the document be printed. Opened with the owner's password, it always may be.</summary>
        internal bool CanPrint => Marks.CanPrint(Document);

        /// <summary>The same file opened with another password, such as the owner's. Throws
        /// <see cref="PasswordNeeded"/> when it doesn't open it.</summary>
        internal PdfFile Unlocked(string password) => Open(Bytes, Name, password);

        /// <summary>The file as a printer can take it: with every change, and without its password, since a
        /// printer has nobody to ask. The copy goes only to the printer.</summary>
        internal byte[] ForPrinting() => Document.IsEncrypted
            ? KillerPdf.Engine.Writing.PdfDocumentWriter.Write(Document, new KillerPdf.Engine.Writing.PdfDocumentWriteOptions
            {
                RemoveEncryption = true,
                ForRestrictedViewing = true,
                AllowSignatureInvalidation = true,
            })
            : Bytes;

        /// <summary>The document opened a second time, to take pages from while the first is changed.</summary>
        internal PdfDocument Copy() => With(Bytes).Document;

        /// <summary>The same document after a change: opened again from the file the change made, with the
        /// password it was opened with.</summary>
        internal PdfFile With(byte[] bytes) => Open(bytes, Name, _password);

        /// <summary>The password it was opened with, kept so an earlier state of it opens again the same way.</summary>
        internal string? Password => _password;

        /// <summary>Each page's place on its sheet and how it is turned.</summary>
        internal IReadOnlyList<PdfPageInformation> Info { get; }

        /// <summary>Each page's size in points as it is shown, turned the way the page says.</summary>
        internal IReadOnlyList<Size> Pages { get; }

        internal IReadOnlyList<PdfBookmarkInfo> Outline { get; }

        /// <summary>Opens a PDF. Throws <see cref="PasswordNeeded"/> when it is locked and the password
        /// is missing or does not open it.</summary>
        internal static PdfFile Open(byte[] bytes, string name, string? password = null)
        {
            PdfDocument document;
            try
            {
                document = password == null ? PdfDocument.OpenWithCompatibilityRecovery(bytes) : PdfDocument.OpenWithCompatibilityRecovery(bytes, password);
            }
            catch (Exception ex) when (password != null && ex is not OutOfMemoryException && PdfDocument.OpenWithCompatibilityRecovery(bytes).IsEncrypted)
            {
                throw new PasswordNeeded(wrong: true);
            }
            // A file locked only against changes has an empty password for reading, and nobody is asked for it.
            if (!document.CanReadPageContent && password == null)
            {
                try { document = PdfDocument.OpenWithCompatibilityRecovery(bytes, ""); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
            }
            if (!document.CanReadPageContent) throw new PasswordNeeded(wrong: password != null);
            return new PdfFile(name, bytes, document, password ?? (document.IsEncrypted ? "" : null));
        }

        private static Size Shown(PdfPageInformation page)
        {
            double width = Math.Max(1, page.PhysicalWidth), height = Math.Max(1, page.PhysicalHeight);
            return page.Rotation is 90 or 270 ? new(height, width) : new(width, height);
        }

        // A broken outline is no reason to keep the pages closed.
        private static IReadOnlyList<PdfBookmarkInfo> ReadOutline(PdfDocument document)
        {
            try { return PdfBookmarkReader.Read(document); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        }

        /// <summary>The height of a page drawn this wide.</summary>
        internal int HeightAt(int page, int width) => Math.Max(1, (int)Math.Round(width * Pages[page].Height / Pages[page].Width));

        /// <summary>A picture of a page this many pixels wide, as BGRA with no transparency. Nothing is
        /// kept: the screens keep only the pictures they show.</summary>
        internal Picture Render(int page, int width, CancellationToken cancel)
        {
            width = Math.Clamp(width, 1, PdfRenderOptions.MaximumDimension);
            int height = Math.Clamp(HeightAt(page, width), 1, PdfRenderOptions.MaximumDimension);
            var options = Proofing.Apply(new PdfRenderOptions(width, height) { Proof = Proof });
            if (Proof is { Enabled: true })
            {
                // A proof is drawn in full color precision and brought back to the screen's sRGB, as the desktop
                // draws one, with its gamut warnings marked when they are asked for.
                PdfRenderedFrame frame;
                lock (_rendering)
                {
                    cancel.ThrowIfCancellationRequested();
                    frame = _renderer.RenderFrame(page, options, cancel);
                }
                return new(frame.WithGamutWarningsMarked(cancel).ToSrgbBgra32(cancel), frame.Width, frame.Height);
            }
            var pixels = new byte[checked(width * height * 4)];
            lock (_rendering)
            {
                cancel.ThrowIfCancellationRequested();
                _renderer.RenderInto(page, options, pixels, cancel);
            }
            return new(pixels, width, height);
        }
    }

    internal sealed record Picture(byte[] Pixels, int Width, int Height);
}
