using Xunit;

namespace KillerPDF.Tests;

public sealed class StartMinimizedTests
{
    // SOURCE PIN: App is not compiled into this project. The entry that starts KillerPDF at sign-in passes --minimized, and
    // nothing read it, so the window opened in full. It has to be put away after it is built, which gives it its saved size
    // and state, and before it is shown.
    [Fact]
    public void TheWindowOpensMinimizedWhenTheSignInEntryAsksForIt()
    {
        string entry = ShellSource.Read("Services", "StartupRegistration.cs");
        Assert.Contains("bool Set(string appName, bool enabled, string arguments = MinimizedArgument)", entry);

        string beforeItIsShown = ShellSource.Between(ShellSource.Read("App.xaml.cs"), "var mainWindow = new MainWindow();", "mainWindow.Show();");
        int asked = beforeItIsShown.IndexOf("if (KillerFamily.Deployment.StartupRegistration.HasMinimizedArgument(e.Args))", StringComparison.Ordinal);
        int away = beforeItIsShown.IndexOf("KillerFamily.Deployment.StartupRegistration.StartMinimized(mainWindow);", StringComparison.Ordinal);
        Assert.True(asked >= 0 && away > asked);
    }
}
