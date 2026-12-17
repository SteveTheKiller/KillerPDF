using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's portfolio tools: the report, and when the file can be edited, its presentation and its
    /// structure (Controls/PortfolioEditorDialog.cs and Controls/PortfolioStructureDialog.cs).</summary>
    internal static class Portfolio
    {
        internal static void Card(AppView app)
        {
            var w = app.Kit.W;
            var report = ("DocumentTools_Portfolio", "attach", (Action)(() => ReportPage.Show(app, w["DocumentTools_Portfolio"],
                (document, words) => Services.LocalizedReports.Portfolio(PdfCollectionReader.Read(document), words))));
            if (!Marks.CanEdit(app.Reading!.File.Document)) { report.Item3(); return; }
            ToolCards.Show(app, "DocumentTools_Portfolio", report,
                ("DocumentTools_EditPortfolio", "rename", () => app.Show(new PortfolioPage(app))),
                ("DocumentTools_EditPortfolioStructure", "table", () => app.Show(new PortfolioStructurePage(app))));
        }

        /// <summary>Applies a portfolio change as one change Undo takes back.</summary>
        internal static Task Change(AppView app, Func<byte[], byte[]> build, string doneKey, string failedKey)
        {
            if (app.Viewer is not { } viewer) return Task.CompletedTask;
            return Run();
            async Task Run()
            {
                try { await viewer.Change(file => build(file.Bytes)); app.Toast(app.Kit.W[doneKey]); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    app.Host.Log(ex);
                    app.Toast(app.Kit.W[failedKey]);
                }
            }
        }
    }

    /// <summary>How a portfolio opens: its view and the file it shows first, or no portfolio settings at all.</summary>
    internal sealed class PortfolioPage : Page
    {
        private PdfCollectionView _view;
        private string? _initial;
        private bool _remove;

        internal PortfolioPage(AppView app) : base(app)
        {
            var document = app.Reading!.File.Document;
            var collection = PdfCollectionReader.Read(document);
            string[] names = [.. PdfAttachmentReader.Read(document).Select(a => a.FileName)];
            _view = collection?.View is PdfCollectionView view && Views.Any(v => v.View == view) ? view : PdfCollectionView.Details;
            _initial = collection?.InitialDocument is string first && names.Contains(first, StringComparer.Ordinal) ? first : null;
            string?[] documents = [null, .. names];
            var body = new StackPanel
            {
                Children =
                {
                    Pick(W["Portfolio_View"], Views.Select(v => v.View), () => _view, v => W[Views.First(x => x.View == v).Key], v => _view = v),
                    Pick(W["Portfolio_InitialDocument"], documents, () => _initial, n => n ?? W["Portfolio_None"], n => _initial = n),
                },
            };
            // Without portfolio settings there is nothing to remove.
            if (collection != null)
                body.Children.Add(Line(W["Portfolio_RemoveMetadata"], null, K.Switch(false, W["Portfolio_RemoveMetadata"], on => _remove = on)));
            Child = Titled(W["DocumentTools_EditPortfolio"], body, K.Act("tick", W["DocInfo_Save"], () => _ = Save()));
        }

        private static readonly (string Key, PdfCollectionView View)[] Views =
            [("Portfolio_Details", PdfCollectionView.Details), ("Portfolio_Tile", PdfCollectionView.Tile), ("Portfolio_Hidden", PdfCollectionView.Hidden)];

        internal void Choose(PdfCollectionView view, string? initial, bool remove) { (_view, _initial, _remove) = (view, initial, remove); Picked(); }

        internal Task Save()
        {
            var (view, initial, remove) = (_view, _initial, _remove);
            App.Close(this);
            return Portfolio.Change(App, bytes => PdfCollectionMacro.Execute(remove ? PdfCollectionMacro.ClearStep()
                : PdfCollectionMacro.PresentationStep(view, initial), bytes).ToArray(), "Portfolio_Updated", "Portfolio_Failed");
        }
    }

    /// <summary>A portfolio's columns, sort order, folders and each file's values, as rows that are added, changed
    /// and removed, then checked and saved together as on the desktop.</summary>
    internal sealed class PortfolioStructurePage : Page
    {
        private static readonly string[] Subtypes = ["S", "D", "N", "F", "Desc", "ModDate", "CreationDate", "Size"];

        internal sealed class FieldRow { internal TextBox Key = null!, Name = null!, Order = null!; internal string Subtype = "S"; internal bool Visible = true, Editable = true; }
        internal sealed class SortRow { internal TextBox Key = null!; internal bool Ascending = true; }
        internal sealed class FolderRow { internal TextBox Id = null!, Name = null!, Parent = null!, Description = null!; }
        internal sealed class ValueRow { internal string Attachment = ""; internal TextBox Key = null!, Value = null!, Prefix = null!; internal bool Number; }

        internal readonly List<FieldRow> Fields = [];
        internal readonly List<SortRow> Sorts = [];
        internal readonly List<FolderRow> Folders = [];
        internal readonly List<ValueRow> Values = [];
        private readonly StackPanel _fields = new(), _sorts = new(), _folders = new(), _values = new();
        private readonly string[] _names;
        private readonly TextBlock _wrong;
        private readonly List<long> _removedFolders = [];
        private int _fieldsAdded;

        internal PortfolioStructurePage(AppView app) : base(app)
        {
            var document = app.Reading!.File.Document;
            var collection = PdfCollectionReader.Read(document);
            var attachments = PdfAttachmentReader.Read(document);
            _names = [.. attachments.Select(a => a.FileName)];
            _wrong = Wrong();
            foreach (var field in collection?.Fields ?? []) AddField(field);
            foreach (var rule in collection?.Sort ?? []) AddSort(rule);
            foreach (var folder in collection?.Folders ?? []) AddFolder(folder);
            foreach (var attachment in attachments)
                foreach (var value in attachment.CollectionValues) AddValue(attachment.FileName, value);
            var body = new StackPanel
            {
                Children =
                {
                    Section("Portfolio_Fields", _fields, () => AddField(null), true),
                    Section("Portfolio_Sort", _sorts, () => AddSort(null), true),
                    Section("Portfolio_Folders", _folders, () => AddFolder(null), true),
                    // Values belong to attachments, so without any there is nothing to add.
                    Section("Portfolio_ItemValues", _values, () => AddValue(null, null), _names.Length > 0),
                    _wrong,
                },
            };
            if (_names.Length == 0) body.Children.Insert(4, Hint("Attachment_None"));
            Child = Titled(W["DocumentTools_EditPortfolioStructure"], body, K.Act("tick", W["DocInfo_Save"], () => _ = Save()));
        }

        private TextBlock Hint(string key)
        {
            var hint = K.Text(W[key], 13, "MutedTextBrush");
            hint.Margin = new(0, 4, 0, 0);
            return hint;
        }

        private StackPanel Section(string key, StackPanel rows, Action add, bool canAdd)
        {
            var head = new DockPanel { Margin = new(0, 18, 0, 2) };
            if (canAdd)
            {
                var plus = K.IconButton("plus", W["Portfolio_AddRow"] + ": " + W[key], add, 18);
                DockPanel.SetDock(plus, Dock.Right);
                head.Children.Add(plus);
            }
            var title = Heading(W[key]);
            title.Margin = new(0);
            title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(title);
            return new StackPanel { Children = { head, rows } };
        }

        // One row: its fields stacked, with Remove at its end, in a frame of its own.
        private Border Row(StackPanel rows, Action removed, params Control[] parts)
        {
            Border? frame = null;
            var remove = K.Act("trash", W["Portfolio_Remove"], () => { removed(); rows.Children.Remove(frame!); }, "MutedTextBrush", words: true);
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            var stack = new StackPanel { Spacing = 2 };
            foreach (var part in parts) stack.Children.Add(part);
            stack.Children.Add(remove);
            frame = new Border { Child = stack, Padding = new(0, 4, 0, 8), BorderBrush = K.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 0, 0, 1) };
            rows.Children.Add(frame);
            return frame;
        }

        private (Control Part, TextBox Box) Text(string key, string value)
        {
            var box = K.Box(W[key]);
            box.Text = value;
            var label = Label(key);
            label.Margin = new(0, 6, 0, 2);
            return (new StackPanel { Children = { label, K.Field(box) } }, box);
        }

        private Border Toggle(string key, bool on, Action<bool> changed) => Line(W[key], null, K.Switch(on, W[key], changed));

        internal void AddField(PdfCollectionFieldInfo? field)
        {
            _fieldsAdded++;
            var row = new FieldRow { Subtype = field?.Subtype is string s && Subtypes.Contains(s) ? s : "S", Visible = field?.IsVisible ?? true, Editable = field?.IsEditable ?? true };
            var key = Text("Portfolio_Key", field?.Key ?? "field" + _fieldsAdded.ToString(CultureInfo.InvariantCulture));
            var name = Text("Portfolio_DisplayName", field?.DisplayName ?? W["Portfolio_CustomField"]);
            var order = Text("Portfolio_Order", field?.Order?.ToString(CultureInfo.CurrentCulture) ?? "");
            (row.Key, row.Name, row.Order) = (key.Box, name.Box, order.Box);
            Row(_fields, () => Fields.Remove(row), key.Part, name.Part,
                Pick(W["Portfolio_Type"], Subtypes, () => row.Subtype, s => s, s => row.Subtype = s), order.Part,
                Toggle("Portfolio_Visible", row.Visible, on => row.Visible = on), Toggle("Portfolio_Editable", row.Editable, on => row.Editable = on));
            Fields.Add(row);
        }

        internal void AddSort(PdfCollectionSortInfo? rule)
        {
            var row = new SortRow { Ascending = rule?.Ascending ?? true };
            var key = Text("Portfolio_Key", rule?.Key ?? "");
            row.Key = key.Box;
            Row(_sorts, () => Sorts.Remove(row), key.Part, Toggle("Portfolio_Ascending", row.Ascending, on => row.Ascending = on));
            Sorts.Add(row);
        }

        internal void AddFolder(PdfCollectionFolderInfo? folder)
        {
            long next = Folders.Count == 0 && _removedFolders.Count == 0 ? 1
                : Folders.Select(f => long.TryParse(f.Id.Text, out long id) ? id : 0).Concat(_removedFolders).Max() + 1;
            var id = Text("Portfolio_Id", (folder?.Id ?? next).ToString(CultureInfo.CurrentCulture));
            var name = Text("Attachment_Name", folder?.Name ?? W["Portfolio_NewFolder"]);
            var parent = Text("Portfolio_Parent", folder?.ParentId?.ToString(CultureInfo.CurrentCulture) ?? "");
            var description = Text("Attachment_Description", folder?.Description ?? "");
            var row = new FolderRow { Id = id.Box, Name = name.Box, Parent = parent.Box, Description = description.Box };
            Row(_folders, () => { _removedFolders.Add(long.TryParse(row.Id.Text, out long gone) ? gone : 0); Folders.Remove(row); },
                id.Part, name.Part, parent.Part, description.Part);
            Folders.Add(row);
        }

        internal void AddValue(string? attachment, PdfCollectionItemValue? value)
        {
            if (_names.Length == 0) return;
            bool number = value?.Number.HasValue == true;
            var row = new ValueRow
            {
                Attachment = attachment != null && _names.Contains(attachment, StringComparer.Ordinal) ? attachment : _names[0],
                Number = number,
            };
            var key = Text("Portfolio_Key", value?.Key ?? "");
            var data = Text("Portfolio_Value", number ? value!.Number!.Value.ToString("R", CultureInfo.CurrentCulture) : value?.Text ?? "");
            var prefix = Text("Portfolio_Prefix", value?.Prefix ?? "");
            (row.Key, row.Value, row.Prefix) = (key.Box, data.Box, prefix.Box);
            Row(_values, () => Values.Remove(row), Pick(W["Portfolio_Attachment"], _names, () => row.Attachment, n => n, n => row.Attachment = n),
                key.Part, data.Part, Toggle("Portfolio_Number", row.Number, on => row.Number = on), prefix.Part);
            Values.Add(row);
        }

        /// <summary>Checks every row as the desktop does and saves them, or says the structure is not valid.</summary>
        internal Task Save()
        {
            PdfCollectionFieldInfo[] fields;
            PdfCollectionSortInfo[] sort;
            PdfCollectionFolder[] folders;
            Dictionary<string, IReadOnlyList<PdfCollectionItemValue>> values;
            try
            {
                fields = [.. Fields.Select(r => new PdfCollectionFieldInfo
                {
                    Key = Required(r.Key.Text), DisplayName = Required(r.Name.Text), Subtype = r.Subtype,
                    Order = OptionalInt(r.Order.Text), IsVisible = r.Visible, IsEditable = r.Editable,
                })];
                if (fields.Length == 0 || fields.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count() != fields.Length) throw new FormatException();
                var keys = fields.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
                sort = [.. Sorts.Select(r => new PdfCollectionSortInfo(Required(r.Key.Text), r.Ascending))];
                if (sort.Any(s => !keys.Contains(s.Key)) || sort.Select(s => s.Key).Distinct(StringComparer.Ordinal).Count() != sort.Length) throw new FormatException();
                folders = [.. Folders.Select(r => new PdfCollectionFolder(RequiredLong(r.Id.Text), Required(r.Name.Text), OptionalLong(r.Parent.Text), EmptyToNull(r.Description.Text)))];
                if (folders.Select(f => f.Id).Distinct().Count() != folders.Length) throw new FormatException();
                var seen = new HashSet<long>();
                foreach (var folder in folders)
                {
                    if (folder.Id < 0 || folder.ParentId.HasValue && !seen.Contains(folder.ParentId.Value)) throw new FormatException();
                    seen.Add(folder.Id);
                }
                values = _names.ToDictionary(name => name, name => (IReadOnlyList<PdfCollectionItemValue>)[.. Values
                    .Where(r => string.Equals(r.Attachment, name, StringComparison.Ordinal)).Select(r => Value(r, keys))], StringComparer.Ordinal);
                if (values.Values.Any(items => items.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != items.Count)) throw new FormatException();
            }
            catch (FormatException)
            {
                _wrong.Say(W["Portfolio_StructureInvalid"]);
                return Task.CompletedTask;
            }
            App.Close(this);
            return Portfolio.Change(App, bytes =>
            {
                byte[] result = PdfCollectionEditor.SetSchema(PdfDocument.Open(bytes), fields, sort);
                result = PdfCollectionEditor.SetFolders(PdfDocument.Open(result), folders);
                foreach (var (name, items) in values) result = PdfCollectionEditor.SetItemValues(PdfDocument.Open(result), name, items);
                return result;
            }, "Portfolio_StructureUpdated", "Portfolio_StructureFailed");
        }

        private static PdfCollectionItemValue Value(ValueRow row, HashSet<string> keys)
        {
            string key = Required(row.Key.Text);
            if (!keys.Contains(key)) throw new FormatException();
            string data = Required(row.Value.Text);
            string? prefix = EmptyToNull(row.Prefix.Text);
            if (!row.Number) return new PdfCollectionItemValue(key, data, null, prefix);
            if (!double.TryParse(data, NumberStyles.Float, CultureInfo.CurrentCulture, out double number) || !double.IsFinite(number)) throw new FormatException();
            return new PdfCollectionItemValue(key, null, number, prefix);
        }

        private static string Required(string? value) => (value ?? "").Trim() is { Length: > 0 } trimmed ? trimmed : throw new FormatException();
        private static string? EmptyToNull(string? value) => (value ?? "").Trim() is { Length: > 0 } trimmed ? trimmed : null;
        private static int? OptionalInt(string? value) => string.IsNullOrWhiteSpace(value) ? null
            : int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out int n) ? n : throw new FormatException();
        private static long RequiredLong(string? value) => long.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out long n) ? n : throw new FormatException();
        private static long? OptionalLong(string? value) => string.IsNullOrWhiteSpace(value) ? null : RequiredLong(value);
    }
}
