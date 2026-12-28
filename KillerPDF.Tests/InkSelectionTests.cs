using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>Selected words are drawn in the box's SelectionTextBrush. On a page they keep the document's ink.</summary>
public sealed class InkSelectionTests
{
    [Fact]
    public void SelectedWordsKeepTheInkOfThePageAlsoWhenItChanges() => RunSta(() =>
    {
        // The kit's style, as on 98SE: a selection at full strength with letters of its own.
        var style = new Style(typeof(TextBox));
        style.Setters.Add(new Setter(TextBox.SelectionTextBrushProperty, Brushes.White));
        style.Setters.Add(new Setter(TextBox.SelectionOpacityProperty, 1.0));
        var box = new TextBox { Style = style, Foreground = Brushes.Black };

        InkSelection.Follow(box);
        Assert.Equal(Brushes.Black, box.SelectionTextBrush);
        Assert.InRange(box.SelectionOpacity, 0.2, 0.5);

        box.Foreground = Brushes.Red;
        Assert.Equal(Brushes.Red, box.SelectionTextBrush);
    });

    [Fact]
    public void AMaskedFieldsSelectedDotsKeepItsInk() => RunSta(() =>
    {
        // At full strength, as WPF has it once selected words are drawn over their selection (SelectedWords).
        var box = new PasswordBox { Style = null, Foreground = Brushes.Black };
        box.SetCurrentValue(PasswordBox.SelectionOpacityProperty, 1.0);
        InkSelection.Follow(box);
        Assert.Equal(Brushes.Black, box.SelectionTextBrush);
        Assert.InRange(box.SelectionOpacity, 0.2, 0.5);
    });

    [Fact]
    public void ACombFieldsHiddenLettersStayHiddenWhenSelected() => RunSta(() =>
    {
        var editor = new TextBox { Width = 120, Height = 20, Text = "1234", SelectionTextBrush = Brushes.Black };
        _ = new CombTextBox(editor, 4, 12);
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)editor.SelectionTextBrush).Color);
    });

    [Theory]
    [InlineData("Shell/TextSettingsBar.cs", "InkSelection.Follow(tb);")]
    [InlineData("Controls/Viewer/PdfViewer.Forms.cs", "InkSelection.Follow(tb);")]
    [InlineData("Controls/Viewer/PdfViewer.Forms.cs", "InkSelection.Follow(pb);")]
    [InlineData("Shell/MainWindow.xaml", "SelectionBrush=\"Transparent\" SelectionTextBrush=\"{DynamicResource TextBrush}\"")]
    public void BoxesWithALookOfTheirOwnSayTheColorOfSelectedWords(string file, string call) =>
        Assert.Contains(call, File.ReadAllText(Path.Combine(Root(), file)));

    // The kit's style for every text box brings a selection and letters that belong together.
    [Fact]
    public void TheSearchBarTakesTheThemesSelection() =>
        Assert.DoesNotContain("SelectionBrush", File.ReadAllText(Path.Combine(Root(), "Shell", "Search.cs")));

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "KillerPDF.csproj"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("KillerPDF.csproj was not found above the test output.");
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { error = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
