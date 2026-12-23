using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerPDF.Controls;

// Text stamps (#542). The editor writes one template, the lists window keeps the list variables, and the picker
// asks for each list a template uses before the stamp is placed. Nothing is written until Save or Place.
internal static class TextStampPreview
{
    // The stamp as it will land: its text in its font and color, inside its frame, on white paper.
    internal static Border Build(TextStampTemplate template, string text)
    {
        var block = new TextBlock
        {
            Text = text.Length == 0 ? " " : text,
            FontFamily = new FontFamily(Services.FontCoverage.PickFamily(
                string.IsNullOrWhiteSpace(template.FontName) ? "Segoe UI" : template.FontName, text)),
            FontSize = Math.Clamp(double.IsFinite(template.FontSize) ? template.FontSize : 14, 4, 48),
            FontWeight = template.Bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = new SolidColorBrush(template.GetColor()),
            Margin = new Thickness(2),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var stamp = new Border
        {
            Child = block,
            Padding = new Thickness(4),
            BorderBrush = new SolidColorBrush(template.GetColor()),
            BorderThickness = new Thickness(template.Frame ? Math.Max(1, Math.Round(template.FontSize / 10, 1)) : 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return new Border
        {
            Background = Brushes.White,
            CornerRadius = UiKit.RadControl,
            Padding = new Thickness(8),
            MinHeight = 56,
            Child = stamp
        };
    }

    internal static Dictionary<string, string> Defaults(IEnumerable<TextStampVariable> variables)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (TextStampVariable variable in variables) values.TryAdd(variable.Name, variable.Default);
        return values;
    }

    internal static string L(string key) => Application.Current?.TryFindResource(key) as string ?? key;

    internal static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = UiKit.UiFont, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        return note;
    }

    internal static ComboBox Combo(Window owner)
    {
        var combo = new ComboBox { Height = PageWindowLayout.ControlHeight, MaxDropDownHeight = 320 };
        if (owner.TryFindResource("DarkComboBox") is Style style) combo.Style = style;
        return combo;
    }

    internal static TextBox Field(string text)
    {
        TextBox field = UiKit.Field();
        field.Text = text;
        field.Height = PageWindowLayout.ControlHeight;
        field.VerticalContentAlignment = VerticalAlignment.Center;
        field.Padding = new Thickness(6, 0, 6, 0);
        return field;
    }

    // Two cells side by side with 4 between them, the family's spacing for a pair of controls.
    internal static Grid Pair(UIElement left, UIElement right)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }
}

internal sealed class TextStampEditorDialog : Window
{
    private readonly TextStampLibrary _library;
    private readonly TextStampTemplate _template;
    private readonly TextBox _name;
    private readonly TextBox _text;
    private readonly ComboBox _font;
    private readonly TextBox _size;
    private readonly CheckBox _bold;
    private readonly CheckBox _frame;
    private readonly Border _swatch;
    private readonly WrapPanel _insert = new();
    private readonly ContentControl _preview = new();

    internal bool Saved { get; private set; }
    internal TextStampTemplate Result => _template;

    internal TextStampEditorDialog(Window owner, TextStampLibrary library, TextStampTemplate? existing)
    {
        _library = library;
        _template = existing is null ? new TextStampTemplate { Name = NextName(library), Text = "{date:yyyy/MM/dd}" } : existing with { };
        Title = "KillerPDF - " + TextStampPreview.L("Str_TStamp_EditorTitle");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        DialogFrame.Configure(this, owner);
        System.Windows.Automation.AutomationProperties.SetAutomationId(this, "TextStampEditor");

        var body = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };
        body.Children.Add(TextStampPreview.Note(TextStampPreview.L("Str_TStamp_Hint")));

        _name = TextStampPreview.Field(_template.Name);
        System.Windows.Automation.AutomationProperties.SetAutomationId(_name, "TextStampName");
        body.Children.Add(PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Name"), _name));

        _text = TextStampPreview.Field(_template.Text);
        System.Windows.Automation.AutomationProperties.SetAutomationId(_text, "TextStampText");
        _text.TextChanged += (_, _) => Refresh();
        body.Children.Add(PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Text"), _text));

        // Tokens go in at the caret, so nobody has to remember the braces or the format letters.
        _insert.Margin = new Thickness(0, 4, 0, 4);
        body.Children.Add(_insert);

        _font = TextStampPreview.Combo(owner);
        System.Windows.Automation.AutomationProperties.SetName(_font, TextStampPreview.L("Str_TStamp_Font"));
        foreach (string family in Shell.MainWindow.SystemFontNames) _font.Items.Add(family);
        if (!_font.Items.Contains(_template.FontName)) _font.Items.Insert(0, _template.FontName);
        _font.SelectedItem = _template.FontName;
        _font.SelectionChanged += (_, _) => Refresh();
        _size = TextStampPreview.Field(_template.FontSize.ToString("0.#", CultureInfo.CurrentCulture));
        System.Windows.Automation.AutomationProperties.SetName(_size, TextStampPreview.L("Str_TStamp_Size"));
        _size.TextChanged += (_, _) => Refresh();
        body.Children.Add(TextStampPreview.Pair(
            PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Font"), _font),
            PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Size"), _size)));

        _swatch = new Border
        {
            Width = 44, Height = 22, CornerRadius = UiKit.RadControl, BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(_template.GetColor()), SnapsToDevicePixels = true
        };
        _swatch.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        var colorButton = new Button
        {
            Content = _swatch, Cursor = Cursors.Hand, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }
        };
        System.Windows.Automation.AutomationProperties.SetName(colorButton, TextStampPreview.L("Str_Stamp_Color"));
        colorButton.Click += (_, _) =>
        {
            var picker = new ColorPickerDialog(this, _template.GetColor());
            picker.ShowDialog();
            _template.SetColor(picker.SelectedColor);
            _swatch.Background = new SolidColorBrush(picker.SelectedColor);
            Refresh();
            colorButton.Focus();
        };
        _bold = UiKit.CheckBox(TextStampPreview.L("Str_TStamp_Bold"));
        _bold.IsChecked = _template.Bold;
        _bold.Checked += (_, _) => Refresh();
        _bold.Unchecked += (_, _) => Refresh();
        _frame = UiKit.CheckBox(TextStampPreview.L("Str_TStamp_Frame"));
        _frame.IsChecked = _template.Frame;
        _frame.Margin = new Thickness(12, 0, 0, 0);
        _frame.Checked += (_, _) => Refresh();
        _frame.Unchecked += (_, _) => Refresh();
        var checks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, MinHeight = PageWindowLayout.ControlHeight };
        checks.Children.Add(_bold);
        checks.Children.Add(_frame);
        body.Children.Add(TextStampPreview.Pair(
            PageWindowLayout.Labeled(TextStampPreview.L("Str_Stamp_Color"), colorButton),
            PageWindowLayout.Labeled(" ", checks)));

        _preview.Margin = new Thickness(0, 4, 0, 0);
        System.Windows.Automation.AutomationProperties.SetAutomationId(_preview, "TextStampEditorPreview");
        body.Children.Add(PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Preview"), _preview));

        var cancel = UiKit.Make(TextStampPreview.L("Str_Btn_Cancel"), accent: false);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        var save = UiKit.Make(TextStampPreview.L("Str_Btn_Save"), accent: true);
        save.IsDefault = true;
        System.Windows.Automation.AutomationProperties.SetAutomationId(save, "TextStampSave");
        save.Click += (_, _) => Save();
        var lists = PageWindowLayout.LinkButton(TextStampPreview.L("Str_TStamp_Lists"), EditLists);
        body.Children.Add(DialogParts.Footer([cancel, save], lists));

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
        BuildInsertRow();
        Refresh();
        Loaded += (_, _) => { _text.Focus(); _text.CaretIndex = _text.Text.Length; };
    }

    private static string NextName(TextStampLibrary library)
    {
        string stem = TextStampPreview.L("Str_TStamp_DefaultName");
        for (int number = library.Templates.Count + 1; ; number++)
        {
            string name = stem + " " + number.ToString(CultureInfo.CurrentCulture);
            if (!library.Templates.Any(template => template.Name == name)) return name;
        }
    }

    private void BuildInsertRow()
    {
        _insert.Children.Clear();
        var label = new TextBlock
        {
            Text = TextStampPreview.L("Str_TStamp_Insert"), FontFamily = UiKit.UiFont, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        _insert.Children.Add(label);
        AddToken(TextStampPreview.L("Str_TStamp_InsDate"), "{date:yyyy/MM/dd}");
        AddToken(TextStampPreview.L("Str_TStamp_InsTime"), "{date:HH:mm}");
        foreach (TextStampVariable variable in _library.Variables) AddToken(variable.Name, "{" + variable.Name + "}");
    }

    private void AddToken(string label, string token)
    {
        var link = PageWindowLayout.LinkButton(label, () =>
        {
            int caret = _text.CaretIndex;
            string before = _text.Text[..caret];
            string spaced = before.Length > 0 && !char.IsWhiteSpace(before[^1]) ? " " + token : token;
            _text.Text = before + spaced + _text.Text[caret..];
            _text.Focus();
            _text.CaretIndex = caret + spaced.Length;
        });
        link.Margin = new Thickness(0, 0, 12, 0);
        _insert.Children.Add(link);
    }

    private void EditLists()
    {
        var dialog = new TextStampListsDialog(this, _library.Variables);
        dialog.ShowDialog();
        if (!dialog.Saved) return;
        _library.Variables = dialog.Result;
        // The library's templates are the window's own list, so a rename reaches them now; the stamp open here
        // is a copy, so its text box is rewritten too, or saving it would put the old name back.
        TextStampTokens.RenameVariables(_library, dialog.Renames);
        _text.Text = TextStampTokens.RenameVariables(_text.Text, dialog.Renames);
        BuildInsertRow();
        Refresh();
    }

    private void Read()
    {
        _template.Name = _name.Text.Trim();
        _template.Text = _text.Text;
        _template.FontName = _font.SelectedItem as string ?? _template.FontName;
        if (double.TryParse(_size.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double size) && double.IsFinite(size))
            _template.FontSize = Math.Clamp(size, 4, 200);
        _template.Bold = _bold.IsChecked == true;
        _template.Frame = _frame.IsChecked == true;
    }

    private void Refresh()
    {
        if (_preview is null || _frame is null) return;
        Read();
        _preview.Content = TextStampPreview.Build(_template,
            TextStampTokens.Resolve(_template.Text, DateTime.Now, TextStampPreview.Defaults(_library.Variables)));
    }

    private void Save()
    {
        Read();
        if (_template.Name.Length == 0) { _name.Focus(); return; }
        if (_template.Text.Trim().Length == 0) { _text.Focus(); return; }
        Saved = true;
        Close();
    }
}

internal sealed class TextStampListsDialog : Window
{
    private readonly List<TextStampVariable> _variables;
    private readonly ListBox _list = new();
    private readonly TextBlock _empty;
    private readonly TextBox _name;
    private readonly TextBox _values;
    private readonly ComboBox _default;
    private readonly Button _delete;
    private TextStampVariable? _shown;
    private bool _loading;

    // Each list's name when the dialog opened, so a save knows which lists were renamed, however many times.
    private readonly Dictionary<TextStampVariable, string> _openedNames = [];

    internal bool Saved { get; private set; }
    internal List<TextStampVariable> Result => _variables;

    /// <summary>Old name to new name for every list renamed and kept, for rewriting the templates' tokens.</summary>
    internal IReadOnlyDictionary<string, string> Renames => _variables
        .Where(variable => _openedNames.TryGetValue(variable, out string? opened) && opened != variable.Name)
        .ToDictionary(variable => _openedNames[variable], variable => variable.Name, StringComparer.Ordinal);

    internal TextStampListsDialog(Window owner, IEnumerable<TextStampVariable> variables)
    {
        _variables = [.. variables.Select(variable => new TextStampVariable
            { Name = variable.Name, Values = [.. variable.Values], Default = variable.Default })];
        foreach (TextStampVariable variable in _variables) _openedNames[variable] = variable.Name;
        Title = "KillerPDF - " + TextStampPreview.L("Str_TStamp_ListsTitle");
        Width = 460;
        Height = 460;
        MinWidth = 400;
        MinHeight = 380;
        DialogFrame.Configure(this, owner, resizable: true);
        System.Windows.Automation.AutomationProperties.SetAutomationId(this, "TextStampLists");

        var body = new DockPanel { Margin = new Thickness(8, 6, 8, 8), LastChildFill = true };
        var hint = TextStampPreview.Note(TextStampPreview.L("Str_TStamp_ListsHint"));
        DockPanel.SetDock(hint, Dock.Top);
        body.Children.Add(hint);

        var cancel = UiKit.Make(TextStampPreview.L("Str_Btn_Cancel"), accent: false);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        var save = UiKit.Make(TextStampPreview.L("Str_Btn_Save"), accent: true);
        save.Click += (_, _) => Save();
        DockPanel footer = DialogParts.Footer([cancel, save]);
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);

        _name = TextStampPreview.Field("");
        System.Windows.Automation.AutomationProperties.SetAutomationId(_name, "TextStampListName");
        _name.LostKeyboardFocus += (_, _) => CommitName();
        _values = UiKit.Field();
        _values.AcceptsReturn = true;
        _values.TextWrapping = TextWrapping.NoWrap;
        _values.Height = 96;
        _values.Padding = new Thickness(6, 3, 6, 3);
        _values.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        System.Windows.Automation.AutomationProperties.SetAutomationId(_values, "TextStampListValues");
        _values.TextChanged += (_, _) => ValuesChanged();
        _default = TextStampPreview.Combo(owner);
        System.Windows.Automation.AutomationProperties.SetName(_default, TextStampPreview.L("Str_TStamp_Default"));
        _default.SelectionChanged += (_, _) => { if (!_loading && _shown is not null) _shown.Default = _default.SelectedItem as string ?? ""; };
        var editor = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        editor.Children.Add(TextStampPreview.Pair(
            PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_ListName"), _name),
            PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Default"), _default)));
        editor.Children.Add(PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Values"), _values));
        DockPanel.SetDock(editor, Dock.Bottom);
        body.Children.Add(editor);

        Button add = DialogParts.IconAction("Str_TStamp_NewList", 0xE710, (_, _) => AddList());
        _delete = DialogParts.IconAction("Str_Ctx_BmDelete", 0xE74D, (_, _) => DeleteList());
        DockPanel header = DialogParts.Header(TextStampPreview.L("Str_TStamp_ListsTitle"), add, _delete);
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);

        _list.SelectionChanged += (_, _) => { CommitName(); Show((_list.SelectedItem as ListBoxItem)?.Tag as TextStampVariable); };
        _empty = new TextBlock { Text = TextStampPreview.L("Str_TStamp_ListsEmpty"), Margin = new Thickness(12), TextWrapping = TextWrapping.Wrap, FontFamily = UiKit.UiFont, FontSize = 12 };
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        body.Children.Add(DialogParts.Well(_list, _empty));

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
        Reload(_variables.FirstOrDefault());
    }

    private void Reload(TextStampVariable? select)
    {
        _list.Items.Clear();
        foreach (TextStampVariable variable in _variables)
        {
            var item = new ListBoxItem
            {
                Content = new TextBlock { Text = variable.Name, FontFamily = UiKit.UiFont, FontSize = 12 },
                Tag = variable, Padding = new Thickness(8, 5, 8, 5)
            };
            _list.Items.Add(item);
            if (ReferenceEquals(variable, select)) _list.SelectedItem = item;
        }
        _empty.Visibility = _variables.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Show((_list.SelectedItem as ListBoxItem)?.Tag as TextStampVariable);
    }

    private void Show(TextStampVariable? variable)
    {
        _loading = true;
        _shown = variable;
        _name.Text = variable?.Name ?? "";
        _values.Text = variable is null ? "" : string.Join(Environment.NewLine, variable.Values);
        FillDefaults();
        _name.IsEnabled = _values.IsEnabled = _default.IsEnabled = _delete.IsEnabled = variable is not null;
        _loading = false;
    }

    private void FillDefaults()
    {
        _default.Items.Clear();
        if (_shown is null) return;
        foreach (string value in _shown.Values) _default.Items.Add(value);
        _default.SelectedItem = _shown.Values.Contains(_shown.Default) ? _shown.Default : _shown.Values.FirstOrDefault();
        _shown.Default = _default.SelectedItem as string ?? "";
    }

    private void ValuesChanged()
    {
        if (_loading || _shown is null) return;
        _shown.Values = [.. _values.Text.Replace("\r\n", "\n").Split('\n').Select(value => value.Trim()).Where(value => value.Length > 0).Distinct()];
        _loading = true;
        FillDefaults();
        _loading = false;
    }

    // False when the typed name cannot be used; the list keeps its old name and the field is put back.
    private bool CommitName()
    {
        if (_loading || _shown is null) return true;
        string name = _name.Text.Trim();
        if (name == _shown.Name) return true;
        string? problem = !TextStampTokens.IsValidVariableName(name) ? TextStampPreview.L("Str_TStamp_BadListName")
            : _variables.Any(variable => !ReferenceEquals(variable, _shown) && variable.Name == name)
                ? string.Format(CultureInfo.CurrentCulture, TextStampPreview.L("Str_TStamp_ListNameTaken"), name) : null;
        if (problem is not null)
        {
            KillerDialog.Show(this, problem, "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Information);
            _loading = true;
            _name.Text = _shown.Name;
            _loading = false;
            return false;
        }
        _shown.Name = name;
        if (_list.SelectedItem is ListBoxItem { Content: TextBlock label }) label.Text = name;
        return true;
    }

    private void AddList()
    {
        if (!CommitName()) return;
        string stem = TextStampPreview.L("Str_TStamp_DefaultList");
        string name = stem;
        for (int number = 2; _variables.Any(variable => variable.Name == name) || !TextStampTokens.IsValidVariableName(name); number++)
            name = stem + number.ToString(CultureInfo.InvariantCulture);
        var variable = new TextStampVariable { Name = name };
        _variables.Add(variable);
        Reload(variable);
        _name.Focus();
        _name.SelectAll();
    }

    private void DeleteList()
    {
        if (_shown is null) return;
        int index = _variables.IndexOf(_shown);
        _variables.Remove(_shown);
        _shown = null;
        Reload(_variables.Count == 0 ? null : _variables[Math.Min(index, _variables.Count - 1)]);
    }

    private void Save()
    {
        if (!CommitName()) return;
        Saved = true;
        Close();
    }
}

// Asks for each list a stamp uses, with its default already picked; a value can also be typed for this stamp only.
internal sealed class TextStampPickDialog : Window
{
    private readonly TextStampTemplate _template;
    private readonly List<(TextStampVariable Variable, ComboBox Combo)> _choices = [];
    private readonly ContentControl _preview = new();
    private readonly DateTime _now;

    internal string? Resolved { get; private set; }

    internal TextStampPickDialog(Window owner, TextStampTemplate template, IReadOnlyList<TextStampVariable> variables, DateTime now)
    {
        _template = template;
        _now = now;
        Title = "KillerPDF - " + template.Name;
        Width = 360;
        SizeToContent = SizeToContent.Height;
        DialogFrame.Configure(this, owner);
        System.Windows.Automation.AutomationProperties.SetAutomationId(this, "TextStampPicker");

        var body = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };
        foreach (TextStampVariable variable in variables)
        {
            ComboBox combo = TextStampPreview.Combo(owner);
            combo.IsEditable = true;
            System.Windows.Automation.AutomationProperties.SetName(combo, variable.Name);
            System.Windows.Automation.AutomationProperties.SetAutomationId(combo, "TextStampPick_" + variable.Name);
            foreach (string value in variable.Values) combo.Items.Add(value);
            combo.Text = variable.Default;
            combo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Refresh()));
            combo.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);
            body.Children.Add(PageWindowLayout.Labeled(variable.Name, combo));
            _choices.Add((variable, combo));
        }
        _preview.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(PageWindowLayout.Labeled(TextStampPreview.L("Str_TStamp_Preview"), _preview));

        var cancel = UiKit.Make(TextStampPreview.L("Str_Btn_Cancel"), accent: false);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        var place = UiKit.Make(TextStampPreview.L("Str_TStamp_Place"), accent: true);
        place.IsDefault = true;
        System.Windows.Automation.AutomationProperties.SetAutomationId(place, "TextStampPlace");
        place.Click += (_, _) => { Resolved = Text(); Close(); };
        body.Children.Add(DialogParts.Footer([cancel, place]));

        Content = DialogFrame.Frame(this, owner, Title, Close, body);
        Refresh();
        Loaded += (_, _) => _choices.FirstOrDefault().Combo?.Focus();
    }

    private string Text() => TextStampTokens.Resolve(_template.Text, _now,
        _choices.ToDictionary(choice => choice.Variable.Name, choice => choice.Combo.Text ?? "", StringComparer.Ordinal));

    private void Refresh() => _preview.Content = TextStampPreview.Build(_template, Text());
}
