// Linux/Program.cs and Linux/Check.cs on a phone: no command line and no scripted check of a desktop window. The shared code
// still asks whether a check is running, and a batch run gets the toolkit ready the same way the app is.
namespace KillerPDF;

static class Program
{
    internal static FontManagerOptions Fonts => App.Fonts;

    /// <summary>The app is running already whenever a batch runs here.</summary>
    internal static void ReadyWithoutWindow() { }
}

static class Check
{
    internal static bool Running => false;
    internal static bool Headless => false;
}
