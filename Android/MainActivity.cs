using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Avalonia.Android;
using Avalonia.Themes.Simple;
using KillerPDF.Screens;

namespace KillerPDF.Phone
{
    [Android.App.Application]
    public sealed class PhoneApplication(nint handle, JniHandleOwnership transfer) : AvaloniaAndroidApplication<PhoneApp>(handle, transfer)
    {
        // Before the first screen, because it reads the settings from there.
        public override void OnCreate()
        {
            Settings.Use(FilesDir!.AbsolutePath);
            base.OnCreate();
        }
    }

    public sealed class PhoneApp : Avalonia.Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());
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
        private AppView? _app;

        // Avalonia reads the Back key as Escape, and then Android reports Back as well: one press would close
        // two things, or close a page and leave the app. Only Android's report is let through.
        public override bool DispatchKeyEvent(KeyEvent? e) =>
            e is { KeyCode: Keycode.Back } ? e.Dispatch(this, Window?.DecorView.KeyDispatcherState, this) : base.DispatchKeyEvent(e);

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            _app = new AppView(new PhoneHost(this));
            Content = _app;
            // Also when Android made the window again after it stopped the app in the background: the new
            // window has no document, and the request still holds the other app's permission to read it.
            Handed(Intent);
        }

        // The app is open already: one window, so the document comes into it.
        protected override void OnNewIntent(Intent? intent)
        {
            base.OnNewIntent(intent);
            Handed(intent);
        }

        private void Handed(Intent? intent)
        {
            if (_app == null || Handed(intent, ContentResolver!) is not { } picked) return;
            _ = _app.Load(picked);
        }

        /// <summary>The PDF another app opened or shared with this one, or null. It may be written only when
        /// that app said so; otherwise saving asks where to put a copy.</summary>
        internal static Picked? Handed(Intent? intent, Android.Content.ContentResolver resolver)
        {
            var uri = intent?.Action switch
            {
                Intent.ActionView => intent.Data,
                Intent.ActionSend => OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? (Android.Net.Uri?)intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri)))
                    : (Android.Net.Uri?)intent.GetParcelableExtra(Intent.ExtraStream),
                _ => null,
            };
            // Only a content address carries the other app's permission. A file address would be read and
            // written as this app, which could hand over the app's own private files.
            if (uri == null || uri.Scheme != Android.Content.ContentResolver.SchemeContent) return null;
            bool writable = intent!.Flags.HasFlag(ActivityFlags.GrantWriteUriPermission);
            return new Picked(NameOf(uri, resolver),
                () => Task.FromResult(resolver.OpenInputStream(uri) ?? throw new IOException("Nothing to read.")),
                Bookmark: null,
                Write: writable ? () => Task.FromResult(resolver.OpenOutputStream(uri, "wt") ?? throw new IOException("Nothing to write.")) : null);
        }

        // What the other app calls the file. A file address carries it in its last part.
        private static string NameOf(Android.Net.Uri uri, Android.Content.ContentResolver resolver)
        {
            try
            {
                using var row = resolver.Query(uri, [Android.Provider.IOpenableColumns.DisplayName], null, null, null);
                if (row?.MoveToFirst() == true && row.GetString(0) is { Length: > 0 } name) return name;
            }
            catch (Java.Lang.Exception) { }
            return uri.LastPathSegment is { Length: > 0 } last ? last : "document.pdf";
        }

        // Android before 11 brings the bars back for a question from the system, and then leaves them there,
        // over the app.
        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus && Options.Is("FullScreen")) _app?.ApplyFullScreen();
        }

        /// <summary>Hears Android's answer to a permission the app asked for: the request's number, and yes or no.</summary>
        internal Action<int, bool>? Answered { get; set; }

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            Answered?.Invoke(requestCode, grantResults.Length > 0 && grantResults[0] == Permission.Granted);
        }

        protected override void OnDestroy()
        {
            _app = null;
            base.OnDestroy();
        }
    }
}
