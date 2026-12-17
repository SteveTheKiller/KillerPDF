using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using KillerFamily.Compat;

namespace KillerPDF.Phone
{
    /// <summary>KillerPDF on Android: the same App as on Linux, with its windows stacked in the phone's one view.</summary>
    [Android.App.Application]
    public sealed class PhoneApplication(nint handle, JniHandleOwnership transfer) : AvaloniaAndroidApplication<KillerPDF.App>(handle, transfer)
    {
        protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        {
            KillerPDF.App.Prepare();
            // A dialog's wait runs Android's own message loop, since Avalonia cannot run a nested one here.
            ViewHost.WaitWhile = ModalLoop.Wait;
            return base.CustomizeAppBuilder(builder).With(KillerPDF.App.Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        }
    }

    /// <summary>The app's only window. Turning the phone or changing its settings leaves it as it is. Another
    /// app can open a PDF with it, or share one to it.</summary>
    [IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataMimeType = "application/pdf", DataScheme = "content")]
    [IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "application/pdf")]
    [Activity(Name = "net.killerpdf.Main", Label = "KillerPDF", MainLauncher = true, Exported = true, Theme = "@style/App", LaunchMode = LaunchMode.SingleTask,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode
            | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Density | ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection)]
    public sealed class MainActivity : AvaloniaMainActivity
    {
        // Avalonia reads the Back key as Escape, and then Android reports Back as well: one press would close
        // two things, or close a dialog and leave the app. Back closes the window on top, and on the main
        // window it goes to Android, which leaves the app.
        public override bool DispatchKeyEvent(KeyEvent? e)
        {
            if (e is not { KeyCode: Keycode.Back }) return base.DispatchKeyEvent(e);
            if (e.Action == KeyEventActions.Up && ViewHost.Back()) return true;
            return ViewHost.Open.Count > 1 || base.DispatchKeyEvent(e);
        }

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            // Not again after Android made the window again, which hands over the same request.
            if (savedInstanceState == null) Handed(Intent);
        }

        // The app is open already: one window, so the document comes into it.
        protected override void OnNewIntent(Intent? intent)
        {
            base.OnNewIntent(intent);
            Handed(intent);
        }

        /// <summary>The PDF another app opened or shared: copied into the app's own space and opened from there, as a
        /// file the Linux code can read.</summary>
        private void Handed(Intent? intent)
        {
            var uri = intent?.Action switch
            {
                Intent.ActionView => intent.Data,
                Intent.ActionSend => OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? (Android.Net.Uri?)intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri)))
                    : (Android.Net.Uri?)intent.GetParcelableExtra(Intent.ExtraStream),
                _ => null,
            };
            if (uri == null || ContentResolver is not { } resolver) return;
            string folder = System.IO.Path.Combine(CacheDir!.AbsolutePath, "handed", Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, NameOf(uri, resolver));
            using (var from = resolver.OpenInputStream(uri) ?? throw new System.IO.IOException("Nothing to read."))
            using (var to = System.IO.File.Create(path))
                from.CopyTo(to);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => KillerPDF.App.OpenHanded(path));
        }

        // What the other app calls the file. A file address carries it in its last part.
        private static string NameOf(Android.Net.Uri uri, ContentResolver resolver)
        {
            try
            {
                using var row = resolver.Query(uri, [Android.Provider.IOpenableColumns.DisplayName], null, null, null);
                if (row?.MoveToFirst() == true && row.GetString(0) is { Length: > 0 } name) return System.IO.Path.GetFileName(name);
            }
            catch (Java.Lang.Exception) { }
            return uri.LastPathSegment is { Length: > 0 } last ? System.IO.Path.GetFileName(last) : "document.pdf";
        }
    }
}
