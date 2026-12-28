using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace KillerPDF.Tests;

// A dialog's field looks turned off when it is. The certificate password in Sign Document kept its full strength.
// Laid out off-screen. No window is created.
public sealed class TurnedOffFieldTests
{
    [Theory]
    [InlineData("Field")]
    [InlineData("PasswordField")]
    public void AFieldFadesWhileItIsTurnedOff(string maker)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Control field = AppField(maker);
                field.Measure(new Size(200, 40));
                Assert.Equal(1.0, field.Opacity);
                field.IsEnabled = false;
                Assert.Equal(0.4, field.Opacity);
                field.IsEnabled = true;
                Assert.Equal(1.0, field.Opacity);
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    // The test project does not compile UiKit, so this takes the field from the built app, as ClassicDisabledButtonTests does.
    private static Control AppField(string maker)
    {
        string config = AppContext.BaseDirectory.Contains("Release", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "KillerPDF.csproj"))) root = root.Parent;
        Assembly app = Assembly.LoadFrom(Path.Combine(root!.FullName, "bin", config, "net10.0-windows", "KillerPDF.dll"));
        MethodInfo make = app.GetType("KillerPDF.UiKit", throwOnError: true)!.GetMethod(maker, [typeof(double)])!;
        return (Control)make.Invoke(null, [double.NaN])!;
    }
}
