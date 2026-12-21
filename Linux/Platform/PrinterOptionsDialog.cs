// The printer's own options, as CUPS lists them (lpoptions -l), behind the print window's "..." button: what Windows reaches
// through the driver's dialog, such as stapling, paper type and quality. Each option is a list of the printer's choices,
// opened on the one in use, and only the ones changed from the printer's default go on the job.
using System.Printing;

namespace KillerPDF;

internal sealed class PrinterOptionsDialog : Window
{
    private readonly List<(PrinterOption Option, ComboBox Box)> _rows = [];

    /// <summary>The options that differ from the printer's defaults, or null when the dialog was canceled.</summary>
    internal Dictionary<string, string>? Chosen { get; private set; }

    internal PrinterOptionsDialog(Window owner, string printer, IReadOnlyList<PrinterOption> options,
        IReadOnlyDictionary<string, string> chosen, Action<ComboBox> style)
    {
        // "Printer options: PDF", so a printer named like a document still reads as a printer.
        Title = "KillerPDF - " + string.Format(L("Str_Print_OptionsTitle"), printer);
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        DialogFrame.Configure(this, owner);

        // Two columns, filled across, so an odd last option sits on the left; one option takes one column. Each column is as
        // wide as its longest choice, with 4 between the boxes.
        int columns = options.Count > 1 ? 2 : 1;
        var list = new Grid { ColumnSpacing = 4 };
        for (int c = 0; c < columns; c++) list.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (int r = 0; r < (options.Count + columns - 1) / columns; r++) list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var option in options)
        {
            var shown = option.Choices.Select(option.Show).ToArray();
            var box = new ComboBox { ItemsSource = shown, Margin = new Thickness(0, 3, 0, 8), HorizontalAlignment = HorizontalAlignment.Stretch };
            style(box);
            // A box is as wide as the item shown in it; this keeps it wide enough for any of them, plus its padding and arrow.
            box.MinWidth = shown.Max(s => { var t = new TextBlock { Text = s, FontSize = box.FontSize, FontFamily = box.FontFamily }; t.Measure(Size.Infinity); return t.DesiredSize.Width; }) + 44;
            var cell = new StackPanel();
            cell.Children.Add(UiKit.GroupLabel(option.Label));
            cell.Children.Add(box);
            Grid.SetRow(cell, _rows.Count / columns);
            Grid.SetColumn(cell, _rows.Count % columns);
            list.Children.Add(cell);
            box.SelectedIndex = Math.Max(0, Array.IndexOf(option.Choices, chosen.TryGetValue(option.Key, out var was) ? was : option.Default));
            System.Windows.Automation.AutomationProperties.SetName(box, option.Label);
            _rows.Add((option, box));
        }
        if (options.Count == 0) list.Children.Add(new TextBlock { Text = L("Str_Print_NoPrinterOptions"), TextWrapping = TextWrapping.Wrap, MaxWidth = 300, Foreground = UiKit.Brush("MutedTextBrush") });
        // A printer can list dozens of options: the list scrolls and the buttons stay put.
        var body = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var cancel = UiKit.Make(L("Str_Tf_Cancel"), accent: false);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        var ok = UiKit.Make(L("Str_Btn_OK"), accent: true);
        ok.IsDefault = true;
        ok.IsEnabled = options.Count > 0;
        ok.Click += (_, _) => Commit();
        var buttons = UiKit.ButtonRow(cancel, ok);
        buttons.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(buttons);

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
    }

    private void Commit()
    {
        Chosen = [];
        foreach (var (option, box) in _rows)
            // The box shows the driver's names in the same order as the keywords lp takes.
            if (box.SelectedIndex >= 0 && option.Choices[box.SelectedIndex] is var value && value != option.Default) Chosen[option.Key] = value;
        Close();
    }

    private static string L(string key) => Application.Current?.TryFindResource(key) as string ?? key;
}
