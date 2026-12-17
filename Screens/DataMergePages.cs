using System.Globalization;
using Avalonia.Controls;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's Data merge (Shell/DocumentTools.cs RunDataMerge and Controls/DataMergeDialog.cs): the
    /// records of a CSV, JSON or XLSX file fill one copy of the open form each, written into a folder.</summary>
    internal sealed class DataMergePage : Page
    {
        private const string OutputNameField = "__KillerPDFOutputFileName";

        // Services/PdfDataMergeWorkflow.cs's plan and its no-columns error, which sit beside the desktop's picture loading.
        internal sealed record MergePlan(PdfDataMergeProfile Profile, IReadOnlyList<IReadOnlyDictionary<string, string?>> Records,
            IReadOnlyList<string> OutputFileNames, int MatchedFieldCount);

        internal sealed class NoColumnsException() : InvalidOperationException("No merge-data columns match the PDF form field names or mapping names.");

        private readonly IReadOnlyList<IReadOnlyDictionary<string, string?>> _records;
        private readonly string[] _sources, _targets;
        private readonly StackPanel _list = new();
        private readonly TextBlock _wrong;
        private readonly TextBox _name, _output, _conditionField, _conditionValue;
        private List<PdfDataMergeImageMapping> _images = [];
        private PdfMissingMergeValueBehavior _missing = PdfMissingMergeValueBehavior.Error;
        private bool _flatten;

        internal List<PdfDataMergeFieldMapping> Mappings { get; private set; } = [];

        /// <summary>Asks for the data, then shows what fills what.</summary>
        internal static async Task Start(AppView app)
        {
            var w = app.Kit.W;
            if (await ToolCards.Read(app) is not { } data) return;
            IReadOnlyList<IReadOnlyDictionary<string, string?>> records;
            try { records = Records(data.Name, data.Bytes); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Toast(w["DataMerge_Failed"] + " " + ex.Message);
                return;
            }
            if (records.Count == 0) { app.Toast(w["DataMerge_NoRecords"]); return; }
            app.Show(new DataMergePage(app, records));
        }

        // Services/PdfDataMergeWorkflow.LoadRecords, from bytes.
        internal static IReadOnlyList<IReadOnlyDictionary<string, string?>> Records(string name, byte[] bytes) =>
            Path.GetExtension(name).ToLowerInvariant() switch
            {
                ".csv" => PdfDataRecordReader.FromCsv(System.Text.Encoding.UTF8.GetString(bytes)),
                ".json" => PdfDataRecordReader.FromJson(System.Text.Encoding.UTF8.GetString(bytes)),
                ".xlsx" => PdfDataRecordReader.FromXlsx(bytes),
                _ => throw new NotSupportedException("Merge data must be CSV, JSON, or XLSX."),
            };

        internal DataMergePage(AppView app, IReadOnlyList<IReadOnlyDictionary<string, string?>> records) : base(app)
        {
            _records = records;
            var template = app.Reading!.File.Document;
            _sources = [.. records.SelectMany(r => r.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order()];
            _targets = [.. PdfFormDataExporter.Export(template, includeAnnotations: false).Fields.Select(f => f.Name)];
            // The columns named as fields are matched to start with, as on the desktop.
            try { Mappings = [.. Plan(template, records, Stem(app), null).Profile.Mappings]; }
            catch (InvalidOperationException) { }
            _wrong = Wrong();
            // Each box has its label over it, so it needs no placeholder saying the same thing.
            _name = Named(K, W["Attachment_Name"]);
            _name.Text = W["DocumentTools_DataMerge"];
            _output = Named(K, W["Merge_OutputTemplate"]);
            _conditionField = Named(K, W["Merge_ConditionField"]);
            _conditionValue = Named(K, W["Merge_ConditionValue"]);
            var add = K.Act("plus", W["Merge_AddField"], () => _ = AddField(), "PrimaryBrush", words: true);
            var profiles = new StackPanel
            {
                Spacing = 4, Margin = new(0, 12, 0, 0),
                Children = { K.Act("open", W["Merge_LoadProfile"], () => _ = LoadProfile(), "PrimaryBrush", words: true), K.Act("save", W["Merge_SaveProfile"], () => _ = SaveProfile(), "PrimaryBrush", words: true) },
            };
            Fill();
            Child = Titled(W["DocumentTools_DataMerge"], new StackPanel
            {
                Children =
                {
                    _list, add,
                    Heading(W["Merge_Profile"]),
                    Labeled("Attachment_Name", _name), Labeled("Merge_OutputTemplate", _output),
                    Labeled("Merge_ConditionField", _conditionField), Labeled("Merge_ConditionValue", _conditionValue),
                    Line(W["FormTools_Flatten"], null, K.Switch(false, W["FormTools_Flatten"], on => _flatten = on)),
                    profiles, _wrong,
                },
            }, K.Act("tick", W["Btn_Run"], () => _ = Run()));
        }

        // A box named for a screen reader by its label, with no placeholder under the label repeating it.
        internal static TextBox Named(Kit k, string name)
        {
            var box = k.Box(name);
            box.PlaceholderText = null;
            return box;
        }

        private StackPanel Labeled(string key, TextBox box) => new() { Children = { Label(key), K.Field(box) } };

        private static string Stem(AppView app) => ToolCards.Stem(app) + "-merged.pdf";

        private void Fill()
        {
            _list.Children.Clear();
            foreach (var mapping in Mappings)
            {
                var map = mapping;
                _list.Children.Add(Line(map.SourceField + " > " + map.TargetField, Kind(map.ValueKind), null, () => Dialogs.List(App, map.SourceField + " > " + map.TargetField,
                [
                    (W["Redact_Properties"], "settings", false, () => App.Show(new MappingPage(App, map, changed => { Mappings[Mappings.IndexOf(map)] = changed; Fill(); }))),
                    (W["Portfolio_Remove"], "trash", false, () => { Mappings.Remove(map); Fill(); }),
                ])));
            }
            foreach (var image in _images)
            {
                var picture = image;
                string title = picture.SourceField + " > " + W["Repair_Figure"] + " (" + W["AutoBookmarks_Page"] + " " + (picture.PageIndex + 1).ToString(CultureInfo.CurrentCulture) + ")";
                _list.Children.Add(Line(title, null, null, () => Dialogs.List(App, title,
                    [(W["Portfolio_Remove"], "trash", false, () => { _images.Remove(picture); Fill(); })])));
            }
        }

        private string Kind(PdfDataMergeValueKind kind) => W[kind switch { PdfDataMergeValueKind.Number => "Merge_Number", PdfDataMergeValueKind.Date => "Merge_Date", _ => "Lbl_Text" }];

        private async Task AddField()
        {
            var source = new TaskCompletionSource<string?>();
            Dialogs.List(App, W["Merge_Source"], _sources.Select(s => (s, (string?)null, false, (Action)(() => source.TrySetResult(s)))));
            // A list closed without a choice leaves the source unset, and nothing is added.
            if (await source.Task is not { } column) return;
            Dialogs.List(App, W["Merge_Target"], _targets.Select(t => (t, (string?)null, false, (Action)(() => Edit(new(column, t)))))
                .Append((W["Merge_Placeholder"], (string?)null, false, (Action)(() => _ = Placeholder(column)))));
        }

        private async Task Placeholder(string column)
        {
            string? name = await Dialogs.Line(App, W["Merge_Placeholder"], "", W["Btn_OK"], t => t.Trim().Length == 0 ? "" : null);
            if (name != null) Edit(new(column, name.Trim(), TargetKind: PdfDataMergeTargetKind.TextPlaceholder));
        }

        private void Edit(PdfDataMergeFieldMapping mapping) => App.Show(new MappingPage(App, mapping, made => { Mappings.Add(made); Fill(); }));

        internal void Add(PdfDataMergeFieldMapping mapping) { Mappings.Add(mapping); Fill(); }

        internal void Flatten(bool on) => _flatten = on;

        internal PdfDataMergeProfile Profile() => new(_name.Text?.Trim() ?? "", Mappings,
            string.IsNullOrWhiteSpace(_output.Text) ? "{{" + OutputNameField + "}}" : _output.Text.Trim(), _missing, _images,
            Null(_conditionField.Text), Null(_conditionValue.Text));

        private static string? Null(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        private async Task LoadProfile()
        {
            if (await ToolCards.Read(App) is not { } file) return;
            try { Use(PdfDataMergeProfile.FromJson(System.Text.Encoding.UTF8.GetString(file.Bytes))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _wrong.Say(W["DataMerge_Failed"] + " " + ex.Message); }
        }

        internal void Use(PdfDataMergeProfile profile)
        {
            _name.Text = profile.Name;
            Mappings = [.. profile.Mappings];
            _images = [.. profile.ImageMappings];
            _output.Text = profile.OutputFileNameTemplate == "{{" + OutputNameField + "}}" ? "" : profile.OutputFileNameTemplate;
            (_conditionField.Text, _conditionValue.Text) = (profile.IncludeWhenField, profile.IncludeWhenValue);
            _missing = profile.MissingValueBehavior;
            Fill();
        }

        private Task SaveProfile() => ToolCards.Write(App, "merge-profile.json", System.Text.Encoding.UTF8.GetBytes(Profile().ToJson(indented: true)));

        internal Task Making { get; private set; } = Task.CompletedTask;

        /// <summary>Fills a copy per record, writes each into the folder picked, and shows the desktop's report.</summary>
        internal Task Run() => Making = Merge();

        private async Task Merge()
        {
            byte[] template = App.Reading!.File.Bytes;
            MergePlan plan;
            try { plan = Plan(PdfDocument.Open(template), _records, Stem(App), Profile()); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _wrong.Say(W["DataMerge_Failed"] + " " + (ex is NoColumnsException ? W["DataMerge_NoColumns"] : ex.Message));
                return;
            }
            if (plan.OutputFileNames.Count == 0) { App.Toast(W["Repair_NoChanges"]); return; }
            if (await App.PickFolder() is not { } folder) return;
            var mode = _flatten ? PdfDataMergeOutputMode.Flattened : PdfDataMergeOutputMode.Editable;
            var written = new List<PdfDataMergeDocumentResult>();
            try
            {
                // Pictures are named by files beside the data, which a phone cannot open, so a record that needs
                // one is reported as failed.
                var made = await Task.Run(() => PdfDataMerge.RunFormBatch(PdfDocument.Open(template), plan.Records, plan.Profile,
                    _ => throw new NotSupportedException(W["Repair_Figure"]), mode, CancellationToken.None));
                foreach (var result in made)
                {
                    if (!result.Succeeded || result.Data is null || result.OutputFileName is null) { written.Add(result); continue; }
                    try
                    {
                        await using var stream = await folder.Create(result.OutputFileName);
                        await stream.WriteAsync(result.Data.Value);
                        await stream.FlushAsync();
                        written.Add(result);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        written.Add(new PdfDataMergeDocumentResult(result.RecordIndex, result.OutputFileName, null, ex.Message));
                    }
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["DataMerge_Failed"] + " " + ex.Message);
                return;
            }
            var report = PdfDataMergeBatchReport.Create(written);
            App.Close(this);
            App.Toast(W.Of("DataMerge_Complete", report.SucceededRecords, report.FailedRecords));
            App.Show(new ReportPage(App, W["DocumentTools_DataMerge"], LocalizedReports.DataMerge(report, ReportPage.Words(W))));
        }

        // Services/PdfDataMergeWorkflow.CreatePlan, which sits beside the desktop's picture loading.
        internal static MergePlan Plan(PdfDocument template, IReadOnlyList<IReadOnlyDictionary<string, string?>> records,
            string firstOutputFileName, PdfDataMergeProfile? configuredProfile)
        {
            if (records.Count == 0) throw new ArgumentException("Merge data has no records.", nameof(records));
            var sourceNames = new List<string>();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var record in records)
                foreach (string sourceName in record.Keys)
                    if (known.Add(sourceName)) sourceNames.Add(sourceName);
            if (known.Contains(OutputNameField)) throw new ArgumentException("Merge data uses a reserved field name.", nameof(records));
            var mappings = new List<PdfDataMergeFieldMapping>();
            foreach (var field in PdfFormDataExporter.Export(template, includeAnnotations: false).Fields)
            {
                string? sourceName = sourceNames.FirstOrDefault(name => string.Equals(name, field.Name, StringComparison.OrdinalIgnoreCase));
                sourceName ??= sourceNames.FirstOrDefault(name => !string.IsNullOrWhiteSpace(field.MappingName)
                    && string.Equals(name, field.MappingName, StringComparison.OrdinalIgnoreCase));
                if (sourceName is not null) mappings.Add(new PdfDataMergeFieldMapping(sourceName, field.Name));
            }
            if (mappings.Count == 0 && configuredProfile is null) throw new NoColumnsException();
            string extension = Path.GetExtension(firstOutputFileName);
            if (!extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) extension = ".pdf";
            string stem = Path.GetFileNameWithoutExtension(firstOutputFileName);
            if (string.IsNullOrWhiteSpace(stem)) stem = "merged";
            var outputNames = new string[records.Count];
            var prepared = new IReadOnlyDictionary<string, string?>[records.Count];
            for (int index = 0; index < records.Count; index++)
            {
                outputNames[index] = index == 0 ? stem + extension : $"{stem}-{index + 1}{extension}";
                prepared[index] = new Dictionary<string, string?>(records[index], StringComparer.OrdinalIgnoreCase) { [OutputNameField] = outputNames[index] };
            }
            var profile = configuredProfile ?? new PdfDataMergeProfile("Desktop data merge", mappings, "{{" + OutputNameField + "}}");
            string[] planned = [.. prepared.Where(profile.Includes).Select(record => profile.Map(record).OutputFileName)];
            if (planned.Any(name => string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name)
                || !string.Equals(Path.GetExtension(name), ".pdf", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Every output name must be a PDF filename.", nameof(configuredProfile));
            if (planned.Distinct(StringComparer.OrdinalIgnoreCase).Count() != planned.Length)
                throw new ArgumentException("Data-merge output filenames must be unique.", nameof(configuredProfile));
            if (configuredProfile is not null)
                foreach (var record in prepared.Where(profile.Includes))
                    if (PdfDataMerge.PreviewFormRecord(template, record, profile).Error is { } error) throw new ArgumentException(error, nameof(configuredProfile));
            return new MergePlan(profile, prepared, planned, profile.Mappings.Count);
        }
    }

    /// <summary>One column's way into the form: its value type, a default, a format and culture, and the record
    /// value it needs to be used at all.</summary>
    internal sealed class MappingPage : Page
    {
        private readonly PdfDataMergeFieldMapping _mapping;
        private readonly Action<PdfDataMergeFieldMapping> _done;
        private readonly TextBox _default, _format, _culture, _field, _value;
        private PdfDataMergeValueKind _kind;

        internal MappingPage(AppView app, PdfDataMergeFieldMapping mapping, Action<PdfDataMergeFieldMapping> done) : base(app)
        {
            (_mapping, _done, _kind) = (mapping, done, mapping.ValueKind);
            TextBox Box(string key, string? value) { var box = DataMergePage.Named(K, W[key]); box.Text = value ?? ""; return box; }
            (_default, _format, _culture) = (Box("Merge_Default", mapping.DefaultValue), Box("Merge_Format", mapping.Format), Box("Merge_Culture", mapping.CultureName));
            (_field, _value) = (Box("Merge_ConditionField", mapping.IncludeWhenField), Box("Merge_ConditionValue", mapping.IncludeWhenValue));
            (string Key, PdfDataMergeValueKind Kind)[] kinds = [("Lbl_Text", PdfDataMergeValueKind.Text), ("Merge_Number", PdfDataMergeValueKind.Number), ("Merge_Date", PdfDataMergeValueKind.Date)];
            var body = new StackPanel { Children = { Pick(W["Merge_ValueKind"], kinds.Select(k => k.Kind), () => _kind, v => W[kinds.First(k => k.Kind == v).Key], v => _kind = v) } };
            foreach (var (key, box) in new[] { ("Merge_Default", _default), ("Merge_Format", _format), ("Merge_Culture", _culture), ("Merge_ConditionField", _field), ("Merge_ConditionValue", _value) })
                body.Children.Add(new StackPanel { Children = { Label(key), K.Field(box) } });
            Child = Titled(mapping.SourceField + " > " + mapping.TargetField, body, K.Act("tick", W["Btn_OK"], Save));
        }

        internal void Save()
        {
            static string? Null(string? text) => string.IsNullOrEmpty(text) ? null : text;
            App.Close(this);
            _done(_mapping with
            {
                ValueKind = _kind, DefaultValue = Null(_default.Text), Format = Null(_format.Text), CultureName = Null(_culture.Text),
                IncludeWhenField = Null(_field.Text), IncludeWhenValue = Null(_value.Text),
            });
        }
    }
}
