using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using static DocumentStateSmoke;

internal static class StartupLayoutSmoke
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    internal static int Stage(string appPath, string data)
    {
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string path = Path.Combine(Path.GetDirectoryName(appPath)!, name.Name + ".dll");
            return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
        };
        Assembly app = Assembly.LoadFrom(appPath);
        Type storeType = app.GetType("KillerPDF.Services.UpdateRestartStore", true)!;
        using var account = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        string identity = Path.Combine(Path.GetDirectoryName(appPath)!, "KillerPDF.App.exe").ToUpperInvariant();
        object store = Activator.CreateInstance(storeType, Members, null,
            [Path.Combine(data, "UpdateRestart"), identity, account.User!.Value, process.SessionId, null, null], null)!;
        storeType.GetMethod("Stage")!.Invoke(store, [Array.Empty<string>(), null]);
        return 0;
    }

    internal static void PrepareRecent(Assembly app, string appPath, string data, string folder)
    {
        string file = Path.Combine(folder, "recent.pdf");
        File.WriteAllBytes(file, SignedCopySmoke.Fixture(measurement: false));
        Type type = app.GetType("KillerPDF.App", true)!;
        var setting = type.GetMethod("SetSetting", Members)!;
        setting.Invoke(null, ["RecentFiles", file]);
        setting.Invoke(null, ["RememberOpenFiles", "0"]);
        setting.Invoke(null, ["NoRecentFiles", "0"]);
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(StartupLayoutSmoke).Assembly.Location);
        foreach (string argument in new[] { "--stage-empty-recent-restart", appPath, data }) start.ArgumentList.Add(argument);
        using var child = Process.Start(start)!;
        if (!child.WaitForExit(15000)) { child.Kill(true); throw new TimeoutException("Restart staging timed out."); }
        if (child.ExitCode != 0) throw new InvalidOperationException("Restart staging failed.");
        type.GetMethod("LoadPendingUpdateRestart", Members)!.Invoke(null, null);
    }

    internal static int Recent(Window owner, string folder)
    {
        owner.Opacity = 1;
        owner.Width = 1100; owner.Height = 760;
        Pump(); owner.UpdateLayout(); Pump();
        var viewer = (FrameworkElement)owner.FindName("Viewer");
        var list = (ItemsControl)viewer.FindName("RecentFilesList");
        var box = (FrameworkElement)viewer.FindName("RecentFilesBox");
        CaptureOwnedWindow(owner, Path.Combine(folder, "recent-after-update.png"));
        if (list.Items.Count != 1 || !box.IsVisible)
            throw new InvalidOperationException($"Update reopened empty without its recent column: rows={list.Items.Count}, visible={box.IsVisible}, width={viewer.ActualWidth}.");
        owner.Width = 500; owner.UpdateLayout(); Pump();
        if (box.IsVisible) throw new InvalidOperationException("Narrow-pane negative control kept the recent column.");
        owner.Width = 1100; owner.UpdateLayout(); Pump();
        if (!box.IsVisible || list.Items.Count != 1) throw new InvalidOperationException("Widening did not restore the same recent entry.");
        File.WriteAllText(Path.Combine(folder, "result.txt"), "PASS recent column populated immediately after a real empty update handoff; narrow/wide controls pass.");
        return 0;
    }

    internal static int About(Window owner, string folder)
    {
        owner.Opacity = 1;
        var label = (UIElement)owner.FindName("VersionLabel");
        // The version opens About through the kit link's Click, which a click, Enter and Space all raise. A raised
        // mouse press is no click, because the link also needs the pointer over it on release.
        var click = (RoutedEvent)owner.GetType().Assembly.GetType("KillerFamily.Controls.FooterLink", true)!
            .GetField("ClickEvent")!.GetValue(null)!;
        label.RaiseEvent(new RoutedEventArgs(click, label));
        var about = (FrameworkElement)owner.FindName("AboutOverlay");
        Wait(() => about.IsVisible && about.Opacity > .95, "About opens from version label");
        // Every setting moved to App Settings, so the card itself carries no check box and no Clear all Data.
        if (Descendants<CheckBox>(about).Any())
            throw new InvalidOperationException("The About card still carries a setting.");
        if (Descendants<TextBlock>(about).Any(block => block.Inlines.OfType<Hyperlink>()
            .Any(hyperlink => hyperlink.Inlines.OfType<Run>().Any(run => run.Text == "Clear all Data"))))
            throw new InvalidOperationException("Clear all Data is still on the About card.");
        Type manager = owner.GetType().Assembly.GetType("KillerPDF.Services.ThemeManager", true)!;
        Type theme = owner.GetType().Assembly.GetType("KillerPDF.Services.Theme", true)!;
        foreach (string name in new[] { "Dark", "Light", "SE98" })
        {
            manager.GetMethod("Apply")!.Invoke(null, [Enum.Parse(theme, name)]);
            Pump(); owner.UpdateLayout(); Pump();
            CaptureOwnedWindow(owner, Path.Combine(folder, "about-" + name + ".png"));
            var zoom = (ComboBox)owner.FindName("ZoomBox");
            zoom.ApplyTemplate();
            var editor = (TextBox)zoom.Template.FindName("PART_EditableTextBox", zoom);
            editor.ApplyTemplate();
            var input = (FrameworkElement)editor.Template.FindName("InputRoot", editor);
            if (input.ActualHeight > editor.ActualHeight + 0.5)
                throw new InvalidOperationException($"Zoom text exceeds editor in {name}: {input.ActualHeight}/{editor.ActualHeight}.");
            File.AppendAllText(Path.Combine(folder, "alignment.txt"),
                $"{name}: zoom={zoom.ActualHeight}, editor={editor.ActualHeight}, root={input.ActualHeight}\n");
        }
        about.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Wait(() => !about.IsVisible, "About closes");
        // The dialog is modal, so the theme cannot change under it: each theme gets a freshly opened window.
        foreach (string name in new[] { "Dark", "Light", "SE98", "TrashPolka" })
        {
            manager.GetMethod("Apply")!.Invoke(null, [Enum.Parse(theme, name)]);
            Pump(); owner.UpdateLayout(); Pump();
            AppSettings(owner, folder, name);
        }
        File.WriteAllText(Path.Combine(folder, "result.txt"),
            "PASS About carries no settings; App Settings rows line up across Startup and Behavior and Clear all Data sits left of Close in Dark, Light, 98SE and Trash Polka.");
        return 0;
    }

    // App Settings is modal, so ShowAppSettings blocks while a timer inside the dialog's loop checks it.
    private static void AppSettings(Window owner, string folder, string name)
    {
        Exception? failure = null;
        bool checkedAll = false;
        var watch = Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(25) };
        timer.Tick += (_, _) =>
        {
            Window? dialog = null;
            try
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException("App Settings did not open.");
                dialog = Application.Current.Windows.Cast<Window>().FirstOrDefault(window => window.GetType().Name == "AppSettingsDialog" && window.IsVisible);
                if (dialog is null) return;
                timer.Stop();
                T Part<T>(string property) => (T)dialog.GetType().GetProperty(property, Members)!.GetValue(dialog)!;
                var startup = Part<CheckBox>("StartupUpdateCheck");
                var tray = Part<CheckBox>("CloseToTray");
                var recent = Part<CheckBox>("NoRecent");
                Button clear = Part<Button>("ClearData");
                Button close = Descendants<Button>(dialog).Single(button => button.IsCancel);
                {
                    dialog.UpdateLayout();
                    Point Square(CheckBox control)
                    {
                        // ThemeCheck: the square is the template's "ring" border.
                        var square = (FrameworkElement)control.Template.FindName("ring", control);
                        return square.TransformToAncestor(dialog).Transform(new Point());
                    }
                    Point left = Square(startup), right = Square(tray), last = Square(recent);
                    Point link = clear.TransformToAncestor(dialog).Transform(new Point());
                    Point button = close.TransformToAncestor(dialog).Transform(new Point());
                    CaptureOwnedWindow(dialog, Path.Combine(folder, "settings-" + name + ".png"));
                    foreach (double scale in new[] { 1.1, 1.25 })
                    {
                        // The same window rasterized at 110% and 125% display scale.
                        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth * scale),
                            (int)Math.Ceiling(dialog.ActualHeight * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
                        bitmap.Render(dialog);
                        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                        using var output = File.Create(Path.Combine(folder, $"settings-{name}-{scale * 100:0}.png"));
                        png.Save(output);
                    }
                    File.AppendAllText(Path.Combine(folder, "alignment.txt"),
                        $"{name} settings: startup={left}, tray={right}, recent={last}, clear={link}, close={button}\n");
                    if (Math.Abs(left.Y - right.Y) > 1 || right.X <= left.X || last.Y <= right.Y)
                        throw new InvalidOperationException($"App Settings columns are off in {name}: startup={left}, tray={right}, recent={last}.");
                    // Clear all Data is a button at the left of Close's row.
                    if (link.X + clear.ActualWidth >= button.X || Math.Abs(link.Y - button.Y) > 1)
                        throw new InvalidOperationException($"Clear all Data is not left of Close in {name}: clear={link}, close={button}.");
                }
                checkedAll = true;
            }
            catch (Exception error) { failure = error; timer.Stop(); }
            finally { if (dialog is not null || failure is not null) dialog?.Close(); }
        };
        timer.Start();
        try
        {
            owner.GetType().GetMethod("ShowAppSettings", Members)!.Invoke(owner, null);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            if (!checkedAll) throw new InvalidOperationException("App Settings closed before the check reached it.");
        }
        finally { timer.Stop(); }
    }
}
