using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Security;

namespace KillerPDF.Screens.Tests
{
    /// <summary>PDFs made for the tests, small and each with what one test needs.</summary>
    internal static class Fixtures
    {
        internal static Picked Hand(string name, byte[] bytes, string? bookmark = null) =>
            new(name, () => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)), bookmark);

        /// <summary>Three pages: a letter page with a red square, a landscape A5 page, and a letter page
        /// turned on its side. The first page has a line of Helvetica that is not in the file, so the engine
        /// has to bring a face of its own.</summary>
        /// <summary>Pages of plain words, each line saying which page it is on, for Find Text.</summary>
        internal static byte[] Worded(int pages)
        {
            var builder = new PdfDocumentBuilder();
            for (int page = 1; page <= pages; page++)
            {
                var content = new PdfContentStreamBuilder().SetFillRgb(0, 0, 0);
                for (int line = 0; line < 12; line++)
                    content.BeginText().SetFont(PdfStandardFont.Helvetica, 14).MoveText(72, 720 - line * 48)
                        .ShowLatin1Text(line % 4 == 1 ? $"This is page {page}, where the words are found." : "Plain words fill the rest of the line here.").EndText();
                builder.AddPage(612, 792, content);
            }
            return builder.Build();
        }

        /// <summary>A page with a rule across its top, and a curve across its middle that can't be cut.</summary>
        internal static byte[] Drawn()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(0.4, 0.4, 0.4).Rectangle(40, 760, 532, 4).Fill()
                .MoveTo(60, 380).CurveTo(200, 520, 400, 260, 550, 420).Stroke());
            return builder.Build();
        }

        internal static byte[] ThreePages(bool outline = true, PdfPasswordEncryptionOptions? password = null)
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder()
                .SetFillRgb(0.9, 0.1, 0.1).Rectangle(72, 600, 200, 120).Fill()
                .SetFillRgb(0, 0, 0).BeginText().SetFont(PdfStandardFont.Helvetica, 48).MoveText(72, 400).ShowLatin1Text("HHHHHHHH").EndText());
            builder.AddPage(595, 420, new PdfContentStreamBuilder().SetFillRgb(0.1, 0.3, 0.9).Rectangle(50, 50, 495, 320).Fill());
            builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(0.1, 0.7, 0.2).Rectangle(0, 0, 612, 396).Fill());
            builder.SetPageRotation(2, 90);
            if (outline)
            {
                builder.AddBookmark("Introduction", 0);
                builder.AddBookmarkHeading("Part two", 0);
                builder.AddBookmark("Wide page", 1, 1);
                builder.AddBookmark("Turned page", 2, 1);
            }
            if (password != null) builder.SetPasswordEncryption(password);
            return builder.Build();
        }

        internal static byte[] File(string name) => System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", name));

        internal static PdfPasswordEncryptionOptions Locked => new() { UserPassword = "hunter2", OwnerPassword = "owner-hunter2" };

        /// <summary>Two white pages to draw on. The first is cut down to part of its sheet away from the
        /// corner and turned on its side, so a mark only lands where the finger was when the screen's places
        /// are turned back into the page's own the right way.</summary>
        internal static byte[] Blank(PdfPasswordEncryptionOptions? password = null)
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            builder.SetPageBox(0, PdfPageBox.Crop, 100, 150, 400, 500);
            builder.SetPageRotation(0, 90);
            builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            if (password != null) builder.SetPasswordEncryption(password);
            return builder.Build();
        }

        /// <summary>A form: a text field near the top of the page and a check box under it.</summary>
        internal static byte[] Form()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(1, 1, 1).Rectangle(0, 0, 612, 792).Fill());
            builder.AddTextField(0, "Name", 72, 650, 300, 40);
            builder.AddCheckBox(0, "Agree", 72, 560, 40, 40);
            return builder.Build();
        }

        /// <summary>Pages that each have a width of their own, 300 points and 50 more for every page after the
        /// first, so their order can be read back from their sizes.</summary>
        internal static byte[] Sized(int pages)
        {
            var builder = new PdfDocumentBuilder();
            for (int i = 0; i < pages; i++)
                builder.AddPage(300 + 50 * i, 500, new PdfContentStreamBuilder().SetFillRgb(0.2 * i, 0.4, 0.8 - 0.15 * i).Rectangle(20, 20, 260 + 50 * i, 460).Fill());
            return builder.Build();
        }

        /// <summary>A certificate of its own making, good for a year, as a file locked with a password.</summary>
        internal static byte[] CertificateFile(string password, string name = "Test Signer")
        {
            using var rsa = System.Security.Cryptography.RSA.Create(2048);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=" + name, rsa,
                System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
            return certificate.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, password);
        }

        /// <summary>A key the phone keeps, an elliptic curve one, which signs without ever being read out.</summary>
        internal static SigningKey PhoneKey(string name = "Phone Signer")
        {
            var ec = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=" + name, ec, System.Security.Cryptography.HashAlgorithmName.SHA256);
            var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
            // Only the public part, as Android hands it over; the key signs on its own.
            var publicOnly = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(certificate.RawData);
            return new SigningKey(publicOnly, [], ec);
        }

        internal static byte[] Many(int pages)
        {
            var builder = new PdfDocumentBuilder();
            for (int i = 0; i < pages; i++)
                builder.AddPage(612, 792, new PdfContentStreamBuilder().SetFillRgb(i % 2, 0.2, 0.5).Rectangle(72, 72, 468, 648).Fill());
            return builder.Build();
        }
    }
}
