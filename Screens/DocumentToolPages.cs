using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's Document tools that are a card of commands: Preflight, Form data and Bookmark data.
    /// Each is one row in the panel that opens a list of its commands, as the desktop opens its card of tiles.</summary>
    internal static class ToolCards
    {
        internal static void Show(AppView app, string titleKey, params (string Key, string Icon, Action Run)[] commands) =>
            Dialogs.List(app, app.Kit.W[titleKey], commands.Select(c => (app.Kit.W[c.Key], (string?)c.Icon, false, c.Run)));

        internal static void Preflight(AppView app)
        {
            var w = app.Kit.W;
            bool editable = Marks.CanEdit(app.Reading!.File.Document);
            var commands = new List<(string, string, Action)>
            {
                ("DocumentTools_Preflight", "tick", () => ReportPage.Show(app, w["DocumentTools_Preflight"],
                    (document, words) => LocalizedReports.Preflight(PdfPreflightRunner.Run(document, PdfPreflightProfile.PrintProduction), words))),
                ("DocumentTools_PreflightProfile", "open", () => _ = Repairs.ProfileFile(app)),
            };
            if (editable)
            {
                commands.Add(("Repair_Language", "language", () => _ = Repairs.Language(app)));
                commands.Add(("Repair_Metadata", "info", () => Repairs.Metadata(app)));
                commands.Add(("Repair_PageBox", "crop", () => Repairs.PageBox(app)));
                commands.Add(("Repair_OutputIntent", "theme", () => _ = Repairs.OutputIntent(app)));
            }
            Show(app, "DocumentTools_Preflight", [.. commands]);
        }

        internal static void FormData(AppView app)
        {
            bool editable = Marks.CanEdit(app.Reading!.File.Document);
            var commands = new List<(string, string, Action)> { ("Exchange_ExportForms", "export", () => Exchange.ExportForms(app)) };
            if (editable)
            {
                commands.Add(("Exchange_ImportForms", "import", () => _ = Exchange.ImportForms(app)));
                commands.Add(("FormTools_Recognize", "textbox", () => _ = FormRecognitionPage.Show(app)));
                commands.Add(("FormTools_ConvertXfa", "transform", () => app.Show(new XfaPage(app))));
                commands.Add(("FormTools_Flatten", "flatten", () => _ = Exchange.FlattenForms(app)));
            }
            Show(app, "DocumentTools_FormData", [.. commands]);
        }

        internal static void BookmarkData(AppView app)
        {
            var commands = new List<(string, string, Action)> { ("Exchange_ExportBookmarks", "export", () => _ = Exchange.ExportBookmarks(app)) };
            if (Marks.CanEdit(app.Reading!.File.Document))
                commands.Add(("Exchange_ImportBookmarks", "import", () => _ = Exchange.ImportBookmarks(app)));
            Show(app, "DocumentTools_BookmarkData", [.. commands]);
        }

        /// <summary>The bytes of a file the person picked, or null when they picked none or it could not be read.</summary>
        internal static async Task<(string Name, byte[] Bytes)?> Read(AppView app)
        {
            if (await app.PickAnyFile() is not { } picked) return null;
            try
            {
                await using var stream = await picked.Read();
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                return (picked.Name, copy.ToArray());
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["DocumentTools_Failed"] + " " + ex.Message);
                return null;
            }
        }

        /// <summary>Writes bytes where the person says, named as asked.</summary>
        internal static async Task<bool> Write(AppView app, string name, byte[] bytes)
        {
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
            if (await app.PickSaveTarget(name) is not { Write: { } into } target) return false;
            try
            {
                await AppView.WriteTo(into, bytes);
                app.Toast(app.Kit.W.Of("St_Saved", target.Name));
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["DocumentTools_Failed"] + " " + ex.Message);
                return false;
            }
        }

        /// <summary>The open file's name without its kind, for the name of what is made from it.</summary>
        internal static string Stem(AppView app) => Path.GetFileNameWithoutExtension(app.Reading!.File.Name) is { Length: > 0 } stem ? stem : "document";
    }

    /// <summary>The desktop's preflight repairs. Each shows the report before and after, and is made again on the
    /// file as it is when it is applied.</summary>
    internal static class Repairs
    {
        internal static async Task ProfileFile(AppView app)
        {
            var w = app.Kit.W;
            if (await ToolCards.Read(app) is not { } file) return;
            PdfPreflightProfile profile;
            try { profile = PdfPreflightProfile.FromJson(Encoding.UTF8.GetString(file.Bytes)); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException)
            {
                app.Toast(w["Err_PreflightProfile"] + " " + ex.Message);
                return;
            }
            ReportPage.Show(app, w["DocumentTools_PreflightProfile"], (document, words) => LocalizedReports.Preflight(PdfPreflightRunner.Run(document, profile), words));
        }

        internal static async Task Language(AppView app)
        {
            var w = app.Kit.W;
            string? language = await Dialogs.Line(app, w["Repair_Language"], "", w["Btn_OK"], text => text.Trim().Length == 0 ? w["Repair_Language"] : null);
            if (language == null) return;
            language = language.Trim();
            RepairPage.Show(app, w["Repair_Language"] + ": " + language, document => PdfPreflightCorrectionPlan.SetDocumentLanguage(document, language).Apply());
        }

        internal static void Metadata(AppView app)
        {
            var w = app.Kit.W;
            var info = PdfDocumentInformation.Read(app.Reading!.File.Document);
            var missing = new (string Key, PdfPreflightMetadataField Field, string? Now)[]
            {
                ("DocInfo_Title", PdfPreflightMetadataField.Title, info.Title),
                ("DocInfo_Author", PdfPreflightMetadataField.Author, info.Author),
                ("DocInfo_Subject", PdfPreflightMetadataField.Subject, info.Subject),
                ("DocInfo_Keywords", PdfPreflightMetadataField.Keywords, info.Keywords),
            }.Where(m => string.IsNullOrWhiteSpace(m.Now)).ToArray();
            if (missing.Length == 0) { app.Toast(w["Repair_NoChanges"]); return; }
            Dialogs.List(app, w["Repair_Metadata"], missing.Select(m => (w[m.Key], (string?)null, false, (Action)(() => _ = Fill(m.Key, m.Field)))));

            async Task Fill(string key, PdfPreflightMetadataField field)
            {
                string? value = await Dialogs.Line(app, w[key], "", w["Btn_OK"], text => text.Trim().Length == 0 ? w[key] : null);
                if (value == null) return;
                value = value.Trim();
                RepairPage.Show(app, w[key] + ": " + value, document => PdfPreflightCorrectionPlan.SetDocumentMetadata(document, field, value).Apply());
            }
        }

        internal static void PageBox(AppView app)
        {
            var w = app.Kit.W;
            int page = app.Reading!.Page;
            void Clear(string key, PdfPageBox box) => RepairPage.Show(app,
                w["Repair_PageBox"] + ": " + w[key] + " (" + w["AutoBookmarks_Page"] + " " + (page + 1).ToString(CultureInfo.CurrentCulture) + ")",
                document => PdfPreflightCorrectionPlan.ClearProductionPageBox(document, page, box).Apply());
            Dialogs.List(app, w["Repair_PageBox"],
            [
                (w["Repair_Bleed"], null, false, () => Clear("Repair_Bleed", PdfPageBox.Bleed)),
                (w["Repair_Trim"], null, false, () => Clear("Repair_Trim", PdfPageBox.Trim)),
                (w["Repair_Art"], null, false, () => Clear("Repair_Art", PdfPageBox.Art)),
            ]);
        }

        internal static async Task OutputIntent(AppView app)
        {
            var w = app.Kit.W;
            if (await ToolCards.Read(app) is not { } file) return;
            PdfIccProfile profile;
            try { profile = PdfIccProfile.Load(file.Bytes); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Toast(w["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            string? condition = await Dialogs.Line(app, w["Repair_OutputCondition"], Path.GetFileNameWithoutExtension(file.Name), w["Btn_OK"],
                text => text.Trim().Length == 0 ? w["Repair_OutputCondition"] : null);
            if (condition == null) return;
            condition = condition.Trim();
            RepairPage.Show(app, w["Repair_OutputIntent"] + ": " + condition, document => PdfPreflightCorrectionPlan.SetOutputIntent(document, profile, condition).Apply());
        }
    }

    /// <summary>A repair before it is made: what it does, and the report before and after it, as the desktop's
    /// review shows them. Apply makes it again on the file as it is then, as one change.</summary>
    internal sealed class RepairPage : Page
    {
        private readonly Func<PdfDocument, byte[]> _build;

        private RepairPage(AppView app, string title, string text, Func<PdfDocument, byte[]> build) : base(app)
        {
            _build = build;
            Text = text;
            var words = new SelectableTextBlock
            {
                Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap,
                Foreground = K.P["TextBrush"] as IBrush, Margin = new(0, 8, 0, 0),
            };
            AutomationProperties.SetName(words, title);
            Child = Titled(title, words, K.Act("tick", W["Repair_Apply"], () => _ = Apply()));
        }

        internal string Text { get; }
        internal Task Changing { get; private set; } = Task.CompletedTask;

        /// <summary>Opens the review, or says the repair would change nothing.</summary>
        internal static void Show(AppView app, string title, Func<PdfDocument, byte[]> build, bool accessibility = false)
        {
            var w = app.Kit.W;
            var words = ReportPage.Words(w);
            string text;
            try
            {
                byte[] original = app.Reading!.File.Bytes;
                byte[] proposed = build(PdfDocument.Open(original));
                if (original.AsSpan().SequenceEqual(proposed)) { app.Toast(w["Repair_NoChanges"]); return; }
                string Report(byte[] bytes) => accessibility
                    ? LocalizedReports.Accessibility(PdfAccessibilityInspector.Inspect(PdfDocument.Open(bytes)), words)
                    : LocalizedReports.Preflight(PdfPreflightRunner.Run(bytes, PdfPreflightProfile.PrintProduction), words);
                text = title + "\n\n" + w["Repair_Before"] + "\n" + Report(original) + "\n\n" + w["Repair_After"] + "\n" + Report(proposed);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            app.Show(new RepairPage(app, title, text, build));
        }

        internal Task Apply()
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = viewer.Change(file => _build(file.Document));
        }
    }

    /// <summary>The desktop's form and bookmark data: written to a file, and read from one after a look at what it
    /// will change.</summary>
    internal static class Exchange
    {
        private static readonly string[] FormKinds = ["xfdf", "fdf", "json"];

        internal static void ExportForms(AppView app) =>
            Dialogs.List(app, app.Kit.W["Exchange_ExportForms"], FormKinds.Select(kind => (kind.ToUpperInvariant(), (string?)null, false, (Action)(() => _ = Export(app, kind)))));

        internal static Task<bool> Export(AppView app, string kind)
        {
            byte[] bytes;
            try { bytes = FormBytes(app.Reading!.File.Document, kind, app.Reading.File.Name); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["DocumentTools_Failed"] + " " + ex.Message);
                return Task.FromResult(false);
            }
            return ToolCards.Write(app, ToolCards.Stem(app) + "-forms." + kind, bytes);
        }

        // As the desktop's PdfEngineIntegration writes and reads them.
        internal static byte[] FormBytes(PdfDocument document, string kind, string? sourceName)
        {
            PdfFormDataSet data = PdfFormDataExporter.Export(document, sourceName, includeAnnotations: true);
            return kind switch
            {
                "fdf" => PdfFdfFormData.Write(data),
                "xfdf" => PdfXfdfFormData.Write(data),
                _ => Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions { WriteIndented = true })),
            };
        }

        internal static PdfFormDataSet ReadForms(byte[] bytes, string name) =>
            Path.GetExtension(name).ToLowerInvariant() switch
            {
                ".fdf" => PdfFdfFormData.Read(bytes),
                ".xfdf" => PdfXfdfFormData.Read(bytes),
                _ => throw new ArgumentException("Expected FDF or XFDF.", nameof(name)),
            };

        internal static async Task ImportForms(AppView app)
        {
            if (await ToolCards.Read(app) is not { } file) return;
            ImportForms(app, file.Name, file.Bytes);
        }

        internal static void ImportForms(AppView app, string name, byte[] bytes)
        {
            var w = app.Kit.W;
            try
            {
                var data = ReadForms(bytes, name);
                var preview = PdfFormDataImporter.CreateReport(app.Reading!.File.Document, data);
                string report = string.Format(CultureInfo.CurrentCulture, w["Exchange_Preview"], preview.ApplicableFieldCount, preview.BlockedFieldCount, data.Annotations.Count)
                    + "\n\n" + string.Join("\n", preview.Fields.Select(f => (f.Status == PdfFormDataMatchStatus.Matched ? "✓ " : "× ") + f.FieldName));
                if (preview.ApplicableFieldCount == 0 && data.Annotations.Count == 0)
                {
                    app.Show(new ReportPage(app, w["Exchange_ImportForms"], report));
                    return;
                }
                app.Show(new ImportPage(app, w["Exchange_ImportForms"], report, w["Exchange_Flatten"], (file, flatten) =>
                    PdfFormDataImporter.Apply(file.Document, data, flatten ? PdfFormDataImportOutputMode.Flattened : PdfFormDataImportOutputMode.Editable)));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w["DocumentTools_Failed"] + " " + ex.Message);
            }
        }

        internal static Task<bool> ExportBookmarks(AppView app)
        {
            byte[] bytes;
            try { bytes = Encoding.UTF8.GetBytes(PdfBookmarkExchange.ToJson(app.Reading!.File.Document, indented: true)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["DocumentTools_Failed"] + " " + ex.Message);
                return Task.FromResult(false);
            }
            return ToolCards.Write(app, ToolCards.Stem(app) + "-bookmarks.json", bytes);
        }

        internal static async Task ImportBookmarks(AppView app)
        {
            if (await ToolCards.Read(app) is not { } file) return;
            ImportBookmarks(app, Encoding.UTF8.GetString(file.Bytes));
        }

        internal static void ImportBookmarks(AppView app, string json)
        {
            var w = app.Kit.W;
            try
            {
                // Made in memory first, so a file that is not right cannot reach the document.
                var preview = PdfDocument.Open(PdfBookmarkExchange.Import(app.Reading!.File.Document, json, replaceExisting: true));
                string report = string.Join("\n", Titles(PdfBookmarkReader.Read(preview)));
                app.Show(new ImportPage(app, w["Exchange_ImportBookmarks"], report, w["Exchange_ReplaceBookmarks"],
                    (file, replace) => PdfBookmarkExchange.Import(file.Document, json, replace)));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w["DocumentTools_Failed"] + " " + ex.Message);
            }
        }

        private static IEnumerable<string> Titles(IEnumerable<PdfBookmarkInfo> bookmarks, int level = 0)
        {
            foreach (var bookmark in bookmarks)
            {
                yield return new string(' ', level * 2) + bookmark.Title;
                foreach (string child in Titles(bookmark.Children, level + 1)) yield return child;
            }
        }

        internal static async Task FlattenForms(AppView app)
        {
            var w = app.Kit.W;
            if (!await Dialogs.Ask(app, w["FormTools_Flatten"], w["FormTools_FlattenConfirm"], "flatten", w["FormTools_Flatten"])) return;
            if (app.Viewer is { } viewer) await viewer.Change(file => PdfFormFlattener.Flatten(file.Document));
        }
    }

    /// <summary>What an import will do, with the desktop's one choice about it, and Apply.</summary>
    internal sealed class ImportPage : Page
    {
        private readonly Func<PdfFile, bool, byte[]> _apply;
        private bool _option;

        internal ImportPage(AppView app, string title, string report, string option, Func<PdfFile, bool, byte[]> apply) : base(app)
        {
            _apply = apply;
            var body = new StackPanel
            {
                Children =
                {
                    new SelectableTextBlock { Text = report, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = K.P["TextBrush"] as IBrush, Margin = new(0, 8, 0, 8) },
                    Line(option, null, K.Switch(false, option, on => _option = on)),
                },
            };
            Child = Titled(title, body, K.Act("tick", W["Tf_Apply"], () => _ = Apply(_option)));
        }

        internal Task Changing { get; private set; } = Task.CompletedTask;

        internal Task Apply(bool option)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = viewer.Change(file => _apply(file, option));
        }
    }

    /// <summary>The desktop's Convert XFA form: what it does, a switch for flat fields, and Convert.</summary>
    internal sealed class XfaPage : Page
    {
        private bool _flat;

        internal XfaPage(AppView app) : base(app)
        {
            var body = new StackPanel
            {
                Children =
                {
                    new SelectableTextBlock { Text = W["FormTools_XfaConfirm"], FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = K.P["TextBrush"] as IBrush, Margin = new(0, 8, 0, 8) },
                    Line(W["FormTools_FlattenOutput"], null, K.Switch(false, W["FormTools_FlattenOutput"], on => _flat = on)),
                },
            };
            Child = Titled(W["FormTools_ConvertXfa"], body, K.Act("tick", W["FormTools_ConvertXfa"], () => _ = Convert(_flat)));
        }

        internal Task Changing { get; private set; } = Task.CompletedTask;

        internal Task Convert(bool flat)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = viewer.Change(file => PdfXfaAcroFormConverter.Convert(file.Document, flat ? PdfXfaConversionMode.Flattened : PdfXfaConversionMode.Editable));
        }
    }

    /// <summary>The desktop's Recognize form fields: the fields found, each kept or left out by a switch and named
    /// with a tap, added as one change.</summary>
    internal sealed class FormRecognitionPage : Page
    {
        private readonly PdfFormRecognitionReview _review;
        private readonly bool[] _kept;
        private readonly string[] _names;
        private readonly StackPanel _list = new();
        private readonly TextBlock _wrong;

        private FormRecognitionPage(AppView app, PdfFormRecognitionReview review) : base(app)
        {
            _review = review;
            _kept = [.. review.Proposals.Select(p => !p.CoversPrintedText)];
            _names = [.. review.Proposals.Select(p => p.SuggestedName)];
            _wrong = Wrong();
            Fill();
            Child = Titled(W["FormTools_Recognize"], new StackPanel { Children = { _list, _wrong } }, K.Act("tick", W["AutoBookmarks_AddSelected"], () => _ = Add()));
        }

        internal Task Changing { get; private set; } = Task.CompletedTask;
        internal int Count => _kept.Length;

        /// <summary>Looks for fields on another thread, then shows them or says there are none.</summary>
        internal static async Task Show(AppView app)
        {
            var document = app.Reading!.File.Document;
            PdfFormRecognitionReview review;
            try { review = await Task.Run(() => PdfFormRecognizer.Recognize(document)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            if (review.Proposals.Count == 0) { app.Toast(app.Kit.W["FormTools_None"]); return; }
            app.Show(new FormRecognitionPage(app, review));
        }

        private void Fill()
        {
            _list.Children.Clear();
            for (int i = 0; i < _names.Length; i++)
            {
                int at = i;
                string hint = W["AutoBookmarks_Page"] + " " + (_review.Proposals[i].PageIndex + 1).ToString(CultureInfo.CurrentCulture);
                _list.Children.Add(Line(_names[at], hint, K.Switch(_kept[at], _names[at], on => _kept[at] = on), () => _ = Rename(at)));
            }
        }

        private async Task Rename(int at)
        {
            string? name = await Dialogs.Line(App, W["FieldPreset_Name"], _names[at], W["Btn_OK"], text => text.Trim().Length == 0 ? W["FormTools_InvalidNames"] : null);
            if (name == null) return;
            _names[at] = name.Trim();
            Fill();
        }

        internal void Keep(int at, bool keep) => _kept[at] = keep;

        internal Task Add()
        {
            var chosen = Enumerable.Range(0, _names.Length).Where(i => _kept[i]).ToArray();
            if (chosen.Length == 0 || chosen.Select(i => _names[i]).Distinct(StringComparer.Ordinal).Count() != chosen.Length)
            {
                _wrong.Say(W["FormTools_InvalidNames"]);
                return Task.CompletedTask;
            }
            var result = _review;
            for (int i = 0; i < _names.Length; i++)
                result = _kept[i] ? result.Accept(_review.Proposals[i].Id, name: _names[i]) : result.Reject(_review.Proposals[i].Id);
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = viewer.Change(file => result.ApplyAccepted(file.Document));
        }
    }
}
