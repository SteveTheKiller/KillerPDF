using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;

namespace KillerPDF
{
    // Read/edit the PDF Document Info dictionary (Title, Author, Subject, Keywords, Creator). Themed via
    // DialogChrome, no preview pane. Producer/dates/structure are shown read-only.
    internal sealed class DocumentInfoDialog : Window
    {
        private readonly PdfDocumentInformation _info;
        private readonly Action<PdfDocumentMetadata> _save;
        private TextBox _title = null!, _author = null!, _subject = null!, _keywords = null!, _creator = null!;

        public bool Saved { get; private set; }

        public DocumentInfoDialog(Window owner, PdfDocumentInformation info,
            Action<PdfDocumentMetadata> save, string? filePath)
        {
            _info = info;
            _save = save;
            Title = "KillerPDF - " + L("Str_DocInfo_Suffix");
            Width = 460;
            SizeToContent = SizeToContent.Height;
            UseLayoutRounding = true;
            DialogFrame.Configure(this, owner);
            BuildUi(owner, filePath);
        }

        private void BuildUi(Window owner, string? filePath)
        {
            var body = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };

            _title    = AddField(owner, body, L("Str_DocInfo_Title"),    _info.Title);
            _author   = AddField(owner, body, L("Str_DocInfo_Author"),   _info.Author);
            _subject  = AddField(owner, body, L("Str_DocInfo_Subject"),  _info.Subject);
            _keywords = AddField(owner, body, L("Str_DocInfo_Keywords"), _info.Keywords, wrap: true);
            _creator  = AddField(owner, body, L("Str_DocInfo_Creator"),  _info.Creator);

            if (_info.UnreadableKeys.Count > 0)
                body.Children.Add(new TextBlock
                {
                    Text = L("Str_DocInfo_UnreadableKept"),
                    FontSize = 11,
                    Foreground = UiKit.Brush("MutedTextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });

            body.Children.Add(new TextBlock
            {
                Text = BuildSummary(filePath),
                FontFamily = UiKit.MonoFont, FontSize = 11,
                Foreground = UiKit.Brush("MutedTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0)
            });

            var cancel = UiKit.Make(L("Str_DocInfo_Cancel"), accent: false);
            cancel.Click += (_, _2) => { DialogResult = false; Close(); };
            cancel.IsCancel = true;   // Esc
            var save = UiKit.Make(L("Str_DocInfo_Save"), accent: true);
            save.Click += (_, _2) => SaveAndClose();
            save.IsDefault = true;    // Enter
            var row = UiKit.ButtonRow(cancel, save);
            row.Margin = new Thickness(0, 16, 0, 0);
            body.Children.Add(row);

            Content = DialogFrame.Frame(this, Owner, "KillerPDF - " + L("Str_DocInfo_Suffix"),
                () => { DialogResult = false; Close(); }, body);

            Loaded += (_, _2) => _title.Focus();
        }

        private static TextBox AddField(Window owner, StackPanel host, string label, string? value, bool wrap = false)
        {
            host.Children.Add(UiKit.GroupLabel(label));
            var f = UiKit.Field();
            System.Windows.Automation.AutomationProperties.SetName(f, label);
            f.Text = value ?? "";
            f.Margin = new Thickness(0, 0, 0, 8);
            // Every field wraps and grows with its content up to a cap, then scrolls - so long titles,
            // subjects, or keyword lists aren't cramped on a single line. Enter is not a newline (each value
            // stays a single metadata string). The `wrap` hint just gives the long-form fields more room.
            f.TextWrapping = TextWrapping.Wrap;
            f.AcceptsReturn = false;
            f.VerticalContentAlignment = VerticalAlignment.Top;
            f.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            f.MaxHeight = wrap ? 110 : 72;   // grow up to ~5 lines (keywords) / ~3 lines (others), then scroll
            var menu = (ContextMenu)owner.FindResource("TextInputContextMenu");
            menu.Style = (Style)owner.FindResource(typeof(ContextMenu));
            Style itemStyle = (Style)owner.FindResource(typeof(MenuItem));
            Style separatorStyle = (Style)owner.FindResource(typeof(Separator));
            foreach (object item in menu.Items)
            {
                if (item is MenuItem menuItem)
                {
                    menuItem.Style = itemStyle;
                    menuItem.CommandTarget = f;
                }
                else if (item is Separator separator)
                    separator.Style = separatorStyle;
            }
            f.ContextMenu = menu;
            host.Children.Add(f);
            return f;
        }

        private string BuildSummary(string? filePath)
        {
            var parts = new List<string>();
            string producer = _info.Producer ?? "";
            if (producer.Length > 0) parts.Add($"{L("Str_DocInfo_Producer")}: {producer}");
            parts.Add($"{L("Str_Print_Pages")}: {_info.PageCount}");
            parts.Add($"PDF {_info.Version.Major}.{_info.Version.Minor}");
            try { if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath)) parts.Add(Services.ByteSizeText.Kilobytes(new FileInfo(filePath).Length)); } catch { }
            return string.Join("\n", parts);
        }

        private void SaveAndClose()
        {
            _save(new PdfDocumentMetadata
            {
                Title = _title.Text,
                Author = _author.Text,
                Subject = _subject.Text,
                Keywords = _keywords.Text,
                Creator = _creator.Text,
                Producer = _info.Producer
            });
            Saved = true;
            Close();
        }

        private static string L(string key) => Application.Current?.TryFindResource(key) as string ?? key;
    }
}
