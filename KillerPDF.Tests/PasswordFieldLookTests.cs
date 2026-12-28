using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace KillerPDF.Tests;

// The dialogs' password boxes and a form's are built in code with a look of their own. The kit's Controls.xaml has a style
// for every password box that asks for none, which moved their text and dots. Laid out off-screen. No window is created.
public sealed class PasswordFieldLookTests
{
    [Fact]
    public void ADialogsPasswordBoxKeepsItsOwnLook()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                (double Height, string Look) alone = Laid(Make(), styled: false), kit = Laid(Make(), styled: true);
                Assert.Equal(alone, kit);
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void EveryPasswordBoxMadeInCodeAsksForNoStyle()
    {
        DirectoryInfo root = Root();
        int made = 0;
        foreach (string folder in new[] { "Controls", "Shell", "Features" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root.FullName, folder), "*.cs", SearchOption.AllDirectories))
                foreach (Match box in Regex.Matches(File.ReadAllText(file), @"(new PasswordBox\b|PasswordBox Password\(\) => new\(\))(?<set>[^;]*);"))
                {
                    made++;
                    Assert.True(Regex.IsMatch(box.Groups["set"].Value, @"\bStyle\s*=\s*null\b"), $"{Path.GetFileName(file)} makes a password box that takes the kit's style.");
                }
        Assert.Equal(3, made);
    }

    private static (double, string) Laid(PasswordBox box, bool styled)
    {
        var parent = new Grid();
        if (styled)
        {
            // Louder than the kit's, so whatever a box leaves open shows.
            var style = new Style(typeof(PasswordBox));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(40, 20, 40, 20)));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Bottom));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Courier New")));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 30.0));
            style.Setters.Add(new Setter(PasswordBox.SelectionOpacityProperty, 0.1));
            parent.Resources[typeof(PasswordBox)] = style;
        }
        parent.Children.Add(box);
        parent.Measure(new Size(200, 200));
        return (box.DesiredSize.Height, string.Join(" ", box.Padding, box.VerticalContentAlignment, box.FontFamily, box.FontSize, box.SelectionOpacity));
    }

    // The test project does not compile the dialogs, so this takes the box from the built app, as ClassicDisabledButtonTests does.
    private static PasswordBox Make()
    {
        string config = AppContext.BaseDirectory.Contains("Release", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
        Assembly app = Assembly.LoadFrom(Path.Combine(Root().FullName, "bin", config, "net10.0-windows", "KillerPDF.dll"));
        MethodInfo make = app.GetType("KillerPDF.UiKit", throwOnError: true)!.GetMethod("PasswordField", [typeof(double)])!;
        return (PasswordBox)make.Invoke(null, [double.NaN])!;
    }

    private static DirectoryInfo Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "KillerPDF.csproj"))) root = root.Parent;
        return root!;
    }
}
