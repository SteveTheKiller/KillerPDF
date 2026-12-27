using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Compat;
using KillerPDF.Services;
using Xunit;
using TextBox = Avalonia.Controls.TextBox;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>What a double-click in a list opens, what it doesn't, and that a tooltip never takes a click.</summary>
public sealed class ListClickTests
{
    [Fact]
    public void ADoubleClickCountsOnARowAndNotOnAPartWithItsOwnUse() => Run(() =>
    {
        var check = new CheckBox { Width = 30, Height = 24 };
        var words = new TextBlock { Text = "a folder", Width = 80, Height = 20 };
        var rename = new TextBox { Text = "a name", Width = 80, Height = 24 };
        var list = new ListBox { Width = 300, Height = 120 };
        list.Items.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { words, check, rename } });
        int opened = 0;
        list.MouseDoubleClick += (_, _) => opened++;
        var window = new KillerFamily.Compat.Window { Width = 400, Height = 200, Content = list };
        window.Show();
        try
        {
            Wait(300);
            Assert.Equal(1, Twice(window, words, () => opened));
            Assert.Equal(0, Twice(window, words, () => opened, Avalonia.Input.MouseButton.Right));
            Assert.Equal(0, Twice(window, check, () => opened));
            Assert.Equal(0, Twice(window, rename, () => opened));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AFolderInTheFilePickerOpensOnADoubleClickAndTheScrollBarOpensNothing() => Run(() =>
    {
        string folder = Directory.CreateDirectory(Path.Combine(Folder, "picker")).FullName, first = Directory.CreateDirectory(Path.Combine(folder, "0 first")).FullName;
        for (int i = 0; i < 60; i++) Directory.CreateDirectory(Path.Combine(folder, $"folder {i:00}"));
        var picker = new Controls.FileDialog(Controls.FileDialogMode.Open) { InitialDirectory = folder, Filter = "PDF|*.pdf" };
        picker.Prepare();
        picker.Show();
        try
        {
            Wait(2500);
            var list = picker.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "FileList");
            var path = picker.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "PathBox");
            Assert.Equal(61, list.ItemCount);
            string shown = path.Text!;
            var bar = list.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>().First(b => b.IsEffectivelyVisible);
            Twice(picker, bar, () => 0);
            Assert.Equal(shown, path.Text);
            list.ScrollIntoView(0);
            Wait(300);
            Twice(picker, list.ContainerFromIndex(0)!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.Contains("0 first") == true), () => 0);
            Wait(1500);
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } pictures)
                picker.CaptureRenderedFrame()!.Save(Path.Combine(pictures, "picker.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            Assert.Equal(first, path.Text);
        }
        finally { picker.Close(); }
    });

    // Under Wayland a tooltip is a window of its own, and it took the click meant for the row under it.
    [Fact]
    public void TheMouseGoesThroughATooltip() => Run(() =>
    {
        var words = new TextBlock { Text = "a row", Width = 80, Height = 20 };
        ToolTip.SetTip(words, "about the row");
        var window = new KillerFamily.Compat.Window { Width = 400, Height = 200, Content = words };
        window.Show();
        try
        {
            ToolTip.SetIsOpen(words, true);
            Wait(300);
            var tip = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.OverlayPopupHost>().Single();
            Assert.False(tip.IsHitTestVisible);
        }
        finally { window.Close(); }
    });

    private static int Twice(Avalonia.Controls.Window window, Visual at, Func<int> count, Avalonia.Input.MouseButton button = Avalonia.Input.MouseButton.Left)
    {
        Wait(700);   // clear of the clicks before
        int before = count();
        Point on = at.TranslatePoint(new(at.Bounds.Width / 2, at.Bounds.Height / 2), window)!.Value;
        for (int i = 0; i < 2; i++)
        {
            window.MouseMove(on);
            window.MouseDown(on, button);
            window.MouseUp(on, button);
            Wait(20);
        }
        return count() - before;
    }
}
