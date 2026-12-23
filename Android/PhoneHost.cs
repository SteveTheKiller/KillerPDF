using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android.App;
using Android.Content.PM;
using KillerPDF.Screens;
using SystemSettings = Android.Provider.Settings;

namespace KillerPDF.Phone
{
    /// <summary>What the screens ask of Android.</summary>
    internal sealed class PhoneHost(Activity activity) : Host
    {
        internal override string DataFolder { get; } = activity.FilesDir!.AbsolutePath;
        internal override string CacheFolder { get; } = activity.CacheDir!.AbsolutePath;
        internal override string Version { get; } = activity.PackageManager!.GetPackageInfo(activity.PackageName!, 0)!.VersionName ?? "";
#if !GOOGLE_PLAY
        internal override string? AppFile => activity.ApplicationInfo?.SourceDir;
#endif

        // Asked of Android each time. The app sets .NET's own to the language that is chosen in it.
        internal override CultureInfo Region
        {
            get
            {
                string? tag = activity.Resources?.Configuration?.Locales?.Get(0)?.ToLanguageTag();
                try { return tag == null ? base.Region : CultureInfo.GetCultureInfo(tag); }
                catch (CultureNotFoundException) { return base.Region; }
            }
        }

        internal override (string Publisher, string Thumbprint)? Signature
        {
            get
            {
                var signers = activity.PackageManager!.GetPackageInfo(activity.PackageName!, PackageInfoFlags.SigningCertificates)?.SigningInfo?.GetApkContentsSigners();
                if (signers is not { Length: > 0 } || signers[0].ToByteArray() is not { } bytes) return null;
                using var certificate = X509CertificateLoader.LoadCertificate(bytes);
                return (certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false), Convert.ToHexString(SHA256.HashData(bytes)));
            }
        }

        // Android before 11 takes no Back swipe while an app hides the navigation bar.
        internal override bool CanHideNavigation => OperatingSystem.IsAndroidVersionAtLeast(30) || !SwipesBack;

        /// <summary>The phone is set to swipes instead of navigation buttons. Xiaomi had them before Android did.</summary>
        private bool SwipesBack => SystemSettings.Secure.GetInt(activity.ContentResolver, "navigation_mode", 0) == 2
            || SystemSettings.Global.GetInt(activity.ContentResolver, "force_fsg_nav_bar", 0) == 1;

        internal override void FullScreenSet(bool on)
        {
            if (activity.Window is not { } window) return;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                // Avalonia asks for bars that a swipe brings back for a moment. Android then takes no Back swipe.
                if (on && window.InsetsController is { } bars) bars.SystemBarsBehavior = 1;   // BEHAVIOR_DEFAULT, which has that name only since Android 12
            }
            else if (on && SwipesBack) window.AddFlags(Android.Views.WindowManagerFlags.Fullscreen);
            else window.ClearFlags(Android.Views.WindowManagerFlags.Fullscreen);
        }

        internal override Avalonia.Thickness? FullScreenEdges(double scale)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) return null;
            var insets = activity.Window?.DecorView.RootWindowInsets;
            double shown = CanHideNavigation ? 0 : insets?.StableInsetBottom ?? 0;
            return insets?.DisplayCutout is { } cut
                ? new(cut.SafeInsetLeft / scale, cut.SafeInsetTop / scale, cut.SafeInsetRight / scale, Math.Max(shown, cut.SafeInsetBottom) / scale) : new(0, 0, 0, shown / scale);
        }

        internal override Avalonia.Rect? CameraHole(double scale) =>
            activity.Window?.DecorView.RootWindowInsets?.DisplayCutout?.BoundingRectTop is { IsEmpty: false } hole
                ? new(hole.Left / scale, hole.Top / scale, hole.Width() / scale, hole.Height() / scale) : null;

        internal override ICamera? Camera => _camera ??= activity is MainActivity main
            && activity.PackageManager!.HasSystemFeature(PackageManager.FeatureCameraAny) ? new PhoneCamera(main) : null;
        private ICamera? _camera;

        internal override Func<byte[], int, int, byte[]>? Jpeg => PhoneCamera.Encode;

        // The system's own decoder reads what the phone's cameras write, HEIC too, and turns a photo upright by
        // what its camera recorded.
        internal override Picture? Decode(byte[] file)
        {
            try
            {
                using var source = Android.Graphics.ImageDecoder.CreateSource(Java.Nio.ByteBuffer.Wrap(file)!);
                using var bitmap = Android.Graphics.ImageDecoder.DecodeBitmap(source, new Sizing());
                return PhoneCamera.Pixels(bitmap);
            }
            catch (Exception ex) when (ex is Java.Lang.Exception or ArgumentException)
            {
                Log(ex);
                return null;
            }
        }

        // No more than a page needs, in memory the app can read, with see-through parts kept as they are.
        private sealed class Sizing : Java.Lang.Object, Android.Graphics.ImageDecoder.IOnHeaderDecodedListener
        {
            public void OnHeaderDecoded(Android.Graphics.ImageDecoder decoder, Android.Graphics.ImageDecoder.ImageInfo info, Android.Graphics.ImageDecoder.Source source)
            {
                decoder.Allocator = Android.Graphics.ImageDecoderAllocator.Software;
                decoder.UnpremultipliedRequired = true;
                int w = info.Size.Width, h = info.Size.Height, longest = Math.Max(w, h);
                if (longest <= Host.Largest) return;
                double scale = (double)Host.Largest / longest;
                decoder.SetTargetSize(Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)));
            }
        }

        internal override Action<string, byte[]>? Print => (name, bytes) => Printing.Print(activity, name, bytes);

        internal override Func<Task<SigningKey?>>? KeyChain => () => KeyChainKey.Choose(activity);

        // Tesseract is in the APK (third_party/Tesseract).
        internal override Func<string, string, IPageReader>? Reader => (folder, languages) => new TesseractReader(folder, languages);

        internal override void Log(Exception problem) => Android.Util.Log.Error("KillerPDF", problem.ToString());

        // The phone's own fonts for words written on a page. Roboto and Noto Sans come first, and the other Noto
        // fonts cover the scripts those two lack. Collections (.ttc) can't be embedded and are left out.
        internal override IReadOnlyList<string> FontFiles => _fonts ??= Fonts();
        private static IReadOnlyList<string>? _fonts;

        private static IReadOnlyList<string> Fonts()
        {
            try
            {
                static int Rank(string name) => name.StartsWith("Roboto-Regular", StringComparison.OrdinalIgnoreCase) ? 0
                    : name.StartsWith("NotoSans-Regular", StringComparison.OrdinalIgnoreCase) ? 1
                    : name.StartsWith("NotoSans", StringComparison.OrdinalIgnoreCase) && name.Contains("-Regular", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
                return [.. Directory.EnumerateFiles("/system/fonts", "*.ttf").OrderBy(f => Rank(Path.GetFileName(f))).ThenBy(f => f, StringComparer.Ordinal)];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        }
    }
}
