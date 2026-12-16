using Android.App;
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

    /// <summary>The app's only window. Turning the phone or changing its settings leaves it as it is.</summary>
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
        }

        // Android before 11 brings the bars back for a question from the system, and then leaves them there,
        // over the app.
        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus && Options.Is("FullScreen")) _app?.ApplyFullScreen();
        }

        protected override void OnDestroy()
        {
            _app = null;
            base.OnDestroy();
        }
    }
}
