using System.Runtime.CompilerServices;
using System.Xml.Linq;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>What the app's entry on Google Play says about it: that it sends nothing anywhere, goes online by
    /// itself only for an OCR language, uses the camera only when there is one, and never updates itself, which only
    /// the store may do there. Whoever makes one of these fail has to change the data safety and permission answers
    /// on Google Play, and the privacy policy, before the next upload.</summary>
    public sealed class PlayTests
    {
        private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android", Tools = "http://schemas.android.com/tools";

        private static XElement Manifest => XDocument.Load(Path.Combine(Repo(), "Android", "AndroidManifest.xml")).Root!;
        private static string Name(XElement element) => ((string)element.Attribute(Android + "name")!).Replace("android.permission.", "", StringComparison.Ordinal);
        private static bool Removed(XElement element) => (string?)element.Attribute(Tools + "node") == "remove";

        [Fact]
        public void TheAppAsksAndroidForTheInternetAndTheCameraOnly()
        {
            var asked = Manifest.Elements().Where(e => e.Name.LocalName.StartsWith("uses-permission", StringComparison.Ordinal)).ToList();
            Assert.Equal(["CAMERA", "INTERNET"], asked.Where(e => !Removed(e)).Select(Name).Order(StringComparer.Ordinal));
        }

        // The camera permission alone makes the store hide the app from everything without a camera with autofocus.
        [Fact]
        public void TheStoreOffersTheAppToDevicesWithoutACamera() =>
            Assert.Equal(["android.hardware.camera", "android.hardware.camera.autofocus"], Manifest.Elements("uses-feature")
                .Where(e => (string?)e.Attribute(Android + "required") == "false").Select(Name).Order(StringComparer.Ordinal));

        [Fact]
        public void OnnxRuntimeAndItsUsageReportingStayOutOfTheApp()
        {
            var kept = XDocument.Load(Path.Combine(Repo(), "Android", "KillerPDF.Android.csproj")).Descendants("PackageReference")
                .Where(e => (string?)e.Attribute("ExcludeAssets") == "all").Select(e => (string)e.Attribute("Include")!);
            Assert.Equal(["Microsoft.ML.OnnxRuntime", "Microsoft.ML.OnnxRuntime.Managed"], kept);
            // An older version than the engine's stops the build.
            string Version(params string[] project) => (string)XDocument.Load(Path.Combine([Repo(), .. project])).Descendants("PackageReference")
                .Single(e => (string?)e.Attribute("Include") == "Microsoft.ML.OnnxRuntime").Attribute("Version")!;
            Assert.Equal(Version("engine", "KillerPdf.Engine", "KillerPdf.Engine.csproj"), Version("Android", "KillerPDF.Android.csproj"));
        }

        [Fact]
        public void EveryOcrLanguageComesFromTheTesseractProjectOnGitHub()
        {
            foreach (var (_, code) in OcrCatalog.LocaleToCode)
                foreach (bool best in new[] { false, true })
                {
                    var address = new Uri(OcrLanguages.Address(code, best));
                    Assert.Equal(("https", "raw.githubusercontent.com"), (address.Scheme, address.Host));
                    Assert.StartsWith("/tesseract-ocr/", address.AbsolutePath, StringComparison.Ordinal);
                }
        }

        // The engine can fetch a signature's timestamp and look up certificates online. The phone app does neither.
        [Fact]
        public void TheAppHasNoUpdaterAndGoesOnlineInOnePlace()
        {
            Assert.DoesNotContain(typeof(AppView).Assembly.GetTypes(), t => !t.IsNested && t.Name.Contains("Update", StringComparison.Ordinal));
            var sources = new[] { "Screens", "Android" }.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Repo(), folder), "*.cs", SearchOption.AllDirectories))
                .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")).ToList();
            Assert.NotEmpty(sources);
            string[] Using(params string[] words) => [.. sources.Where(file => words.Any(File.ReadAllText(file).Contains)).Select(file => Path.GetFileName(file)!)];
            Assert.Equal(["Ocr.cs"], Using("HttpClient", "WebRequest", "TcpClient", "HttpURLConnection", "DownloadManager"));
            Assert.Empty(Using("PdfTimestampAuthority", "X509RevocationMode.Online", "DisableCertificateDownloads = false"));
        }

        /// <summary>Android and Google Play replace the app only with a version code at least as high. The .apk has
        /// two zeros where a bundle has its upload, so every bundle of its version is above it, and it is above every
        /// bundle of the version before.</summary>
        [Theory]
        [InlineData("2.0.2", "-p:ForRelease=true", "2000200")]
        [InlineData("2.0.2", "-p:ForPlay=true -p:PlayUpload=1", "2000201")]
        [InlineData("2.0.2", "-p:ForPlay=true -p:PlayUpload=99", "2000299")]
        [InlineData("2.0.3", "-p:ForRelease=true", "2000300")]
        [InlineData("2.10.0", "-p:ForRelease=true", "2100000")]
        public void TheApkAndThePlayCopyCanUpdateEachOther(string version, string build, string code) =>
            Assert.Equal(code, Property("ApplicationVersion", $"-p:AppVersion={version} {build}"));

        // Google makes the files a phone gets from it, so their checksum matches nothing that is published.
        [Theory]
        [InlineData("-p:ForPlay=true -p:PlayUpload=1", true)]
        [InlineData("-p:ForRelease=true", false)]
        [InlineData("", false)]
        public void OnlyThePlayCopyIsBuiltWithoutItsChecksum(string build, bool without) =>
            Assert.Equal(without, Property("DefineConstants", build).Split(';').Contains("GOOGLE_PLAY"));

        private static string Property(string name, string build)
        {
            string project = Path.Combine(Repo(), "Android", "KillerPDF.Android.csproj");
            // Reading a property needs no Android tools, and outside the project's folder no particular SDK.
            var start = new System.Diagnostics.ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
                $"msbuild \"{project}\" -getProperty:{name} -p:Configuration=Release {build}")
            { RedirectStandardOutput = true, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() };
            using var run = System.Diagnostics.Process.Start(start)!;
            string found = run.StandardOutput.ReadToEnd().Trim();
            run.WaitForExit();
            Assert.Equal(0, run.ExitCode);
            return found;
        }

        private static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;
    }
}
