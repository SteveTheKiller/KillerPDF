using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace KillerPDF.Tests;

// The family window card packs its tiles three across (Steve 2026-11-27): six tiles are two rows of three, and a
// seventh would sit alone on a third row, so the dimmed one of Maximize and Restore steps out. The test project
// does not compile MainWindow, so this loads the built KillerPDF.dll and runs the kit's own SystemMenuTiles and
// PackSystemMenuTiles, the same calls BuildSystemMenu makes.
public sealed class WindowCardPackingTests
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly Assembly App = LoadApp();

    private static Assembly LoadApp()
    {
        var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string config = System.AppContext.BaseDirectory.Contains(@"\Release\") ? "Release" : "Debug";
        string dll = Path.Combine(dir!.FullName, "bin", config, "net10.0-windows", "KillerPDF.dll");
        Assert.True(File.Exists(dll), "build KillerPDF first: " + dll);
        return Assembly.LoadFrom(dll);
    }

    private static System.Type Window => App.GetType("KillerPDF.Shell.MainWindow")!;
    private static System.Type TileType => App.GetType("KillerFamily.Controls.CardTile")!;

    private static IList Kit(bool maximized)
        => (IList)Window.GetMethod("SystemMenuTiles", Any)!
            .Invoke(null, [maximized, (System.Func<string, string, string>)((_, fallback) => fallback), (System.Action<int>)(_ => { })])!;

    private static string[] Pack(IList groups)
        => ((IEnumerable)Window.GetMethod("PackSystemMenuTiles", Any)!.Invoke(null, [groups])!)
            .Cast<object>().Select(t => (string)TileType.GetProperty("Caption")!.GetValue(t)!).ToArray();

    private static object Tile(string caption)
    {
        var ctor = TileType.GetConstructors().First(c => c.GetParameters().Length == 6);
        return ctor.Invoke(["x", caption, null, (System.Action)(() => { }), false, true]);
    }

    [Fact]
    public void SixKitTilesAreTwoFullRowsWithCloseLast()
        => Assert.Equal(["Minimize", "Maximize", "Restore", "Move", "Size", "Close"], Pack(Kit(false)));

    [Fact]
    public void ASeventhTileTakesTheDimmedRestoresSpot()
    {
        var groups = Kit(false);
        ((IList)groups[1]!).Add(Tile("Full screen"));
        Assert.Equal(["Minimize", "Maximize", "Move", "Size", "Full screen", "Close"], Pack(groups));
    }

    [Fact]
    public void MaximizedTheDimmedMaximizeStepsOutInstead()
    {
        var groups = Kit(true);
        ((IList)groups[2]!).Insert(0, Tile("Show toolbar"));
        Assert.Equal(["Minimize", "Restore", "Move", "Size", "Show toolbar", "Close"], Pack(groups));
    }

    [Fact]
    public void NineTilesKeepEveryTile()
    {
        var groups = Kit(false);
        ((IList)groups[1]!).Add(Tile("Full screen"));
        ((IList)groups[2]!).Insert(0, Tile("Page buttons"));
        ((IList)groups[2]!).Insert(0, Tile("Show toolbar"));
        Assert.Equal(["Minimize", "Maximize", "Restore", "Move", "Size", "Full screen", "Show toolbar", "Page buttons", "Close"], Pack(groups));
    }
}
