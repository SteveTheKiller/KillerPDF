using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The signature report, the certificate catalog and the measurements report, opened from Document
    /// tools as on the desktop.</summary>
    public sealed class CertificatePageTests
    {
        private static async Task Open(Phone phone, byte[] bytes, string name = "Doc.pdf")
        {
            await phone.Open(new Disk(name, bytes, "key-" + name).Picked);
            phone.Settle();
        }

        private static void FromTools(Phone phone, string key)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W[key]);
            phone.Settle();
        }

        private static byte[] Authority()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=Phone Test Root", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
            return made.Export(X509ContentType.Cert);
        }

        [Fact]
        public Task TheSignatureReportOpens() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "DocumentTools_Signatures");
            var report = Assert.IsType<ReportPage>(phone.App.Front);
            Assert.False(string.IsNullOrWhiteSpace(report.Text));
            Assert.DoesNotContain("Str_", report.Text);
            phone.Picture("report-signatures");
        });

        [Fact]
        public Task ACertificateIsImportedAndTrusted() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "CertCatalog_Title");
            var page = Assert.IsType<CertificatesPage>(phone.App.Front);
            phone.Picture("certificates-empty");
            await page.Import("root.cer", Authority());
            phone.Settle();
            var entry = Assert.Single(page.Entries, e => e.Subject.Contains("Phone Test Root"));
            Assert.False(entry.IsTrustedRoot);
            await page.Trust(entry, true);
            phone.Settle();
            Assert.True(Assert.Single(page.Entries, e => e.Subject.Contains("Phone Test Root")).IsTrustedRoot);
            phone.Picture("certificates");
            phone.Tap(page.Entries[0].Subject);
            phone.Settle();
            phone.Picture("certificate-details");
            Assert.IsType<ReportPage>(phone.App.Front);
        });

        [Fact]
        public Task AFileThatIsNotACertificateIsRefused() => Phone.Run(async phone =>
        {
            await Open(phone, Fixtures.ThreePages());
            FromTools(phone, "CertCatalog_Title");
            var page = Assert.IsType<CertificatesPage>(phone.App.Front);
            await page.Import("notes.txt", "hello"u8.ToArray());
            Assert.Empty(page.Entries);
            phone.Host.Problems.Clear();
        });

        [Fact]
        public Task MeasurementsAreReportedAndSaved() => Phone.Run(async phone =>
        {
            var document = PdfDocument.Open(Fixtures.Blank());
            var profile = new PdfMeasurementProfile("1 in = 10 ft", 10.0 / 72, "ft");
            byte[] bytes = new PdfIncrementalAnnotationEditor(document)
                .AddDistanceMeasurement(0, new PdfPoint(72, 700), new PdfPoint(144, 700), profile, contents: "10.00 ft").Build();
            await Open(phone, bytes);
            FromTools(phone, "DocumentTools_Measurements");
            var page = Assert.IsType<MeasurementsPage>(phone.App.Front);
            var result = Assert.Single(page.Results);
            Assert.Equal(10, result.Value, 3);
            Assert.Contains("10.00 ft", page.Text);
            phone.Picture("measurements");
            var target = new Disk("Doc-measurements.csv", [], "key-csv");
            phone.Host.SaveTo = target;
            Assert.True(await page.Save("csv"));
            Assert.Equal("Doc-measurements.csv", phone.Host.Suggested);
            Assert.NotEmpty(target.Bytes);
        });
    }
}
