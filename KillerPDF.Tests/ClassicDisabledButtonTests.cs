using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace KillerPDF.Tests;

// 98SE's raised button looked the same on and off, so "Forget trusted sites" seemed to do nothing when pressed.
// Laid out and rendered off-screen. No window is created.
public sealed class ClassicDisabledButtonTests
{
    [Fact]
    public void ADisabledClassicButtonFadesItsCaptionAndKeepsItsRaisedEdge() => OnSta(() =>
    {
        Button button = AppButton("Forget trusted sites");
        button.Resources["UseDialogCaption"] = true;
        button.Resources["ChipFaceBrush"] = new SolidColorBrush(Color.FromRgb(192, 192, 192));
        button.Resources["TextBrush"] = Brushes.Black;
        button.Resources["BevelLightBrush"] = Brushes.White;
        button.Resources["BevelDarkBrush"] = Brushes.Black;
        button.Resources["ButtonBevelLightThickness"] = new Thickness(2, 2, 0, 0);
        button.Resources["ButtonBevelDarkThickness"] = new Thickness(0, 0, 2, 2);

        byte[] on = Render(button);
        button.IsEnabled = false;
        byte[] off = Render(button);

        Assert.True(Darkest(on) < 60, $"The caption's darkest pixel is {Darkest(on)} while the button is on.");
        Assert.True(Darkest(off) > 90, $"The caption's darkest pixel is {Darkest(off)} while the button is off.");
        Assert.Equal(255, Red(off, 60, 0));
        Assert.Equal(192, Red(off, 6, 12));
        Assert.Equal(0, Red(off, 60, Height - 1));
    });

    // The test project does not compile UiKit, so this takes the button from the built app, as WindowCardPackingTests does.
    private static Button AppButton(string caption)
    {
        string config = AppContext.BaseDirectory.Contains("Release", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "KillerPDF.csproj"))) root = root.Parent;
        Assembly app = Assembly.LoadFrom(Path.Combine(root!.FullName, "bin", config, "net10.0-windows", "KillerPDF.dll"));
        MethodInfo make = app.GetType("KillerPDF.UiKit", throwOnError: true)!.GetMethod("Make", [typeof(object), typeof(bool)])!;
        return (Button)make.Invoke(null, [caption, false])!;
    }

    private const int Width = 160, Height = 26;

    private static int Red(byte[] pixels, int x, int y) => pixels[(y * Width + x) * 4 + 2];

    // Inside the bevel, so only the caption is dark.
    private static int Darkest(byte[] pixels)
    {
        int darkest = 255;
        for (int y = 3; y < Height - 3; y++)
            for (int x = 3; x < Width - 3; x++) darkest = Math.Min(darkest, Red(pixels, x, y));
        return darkest;
    }

    private static byte[] Render(FrameworkElement element)
    {
        element.Measure(new Size(Width, Height));
        element.Arrange(new Rect(0, 0, Width, Height));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var pixels = new byte[Width * Height * 4];
        bitmap.CopyPixels(pixels, Width * 4, 0);
        return pixels;
    }

    private static void OnSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
