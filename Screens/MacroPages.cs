using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>What the desktop's macros (Shell/Macros.cs, Controls/MacroDialog.cs and Controls/MacroStepEditor.cs)
    /// need on the phone: where they are kept, what each step is called and the steps the phone can run.</summary>
    internal static class Macros
    {
        internal static PdfMacroStore Store(AppView app) => new(Path.Combine(app.Host.DataFolder, "macros"));

        /// <summary>The steps that can be added, as the desktop offers them.</summary>
        internal static readonly PdfMacroOperation[] Addable =
        [
            PdfMacroOperation.Optimize, PdfMacroOperation.AuditNavigation, PdfMacroOperation.RemoveUnsafeLinks,
            PdfMacroOperation.AuditAttachments, PdfMacroOperation.RemoveAttachments, PdfMacroOperation.Flatten,
            PdfMacroOperation.FlattenLayers, PdfMacroOperation.EditLayers, PdfMacroOperation.EditPortfolio,
            PdfMacroOperation.SetPageLabels, PdfMacroOperation.EditAttachments, PdfMacroOperation.Validate,
            PdfMacroOperation.RemoveUnresolvedLinks, PdfMacroOperation.Ocr, PdfMacroOperation.Redact,
            PdfMacroOperation.Watermark, PdfMacroOperation.DataMerge, PdfMacroOperation.Resize,
            PdfMacroOperation.ConvertColor, PdfMacroOperation.Export, PdfMacroOperation.Rename, PdfMacroOperation.Save,
            PdfMacroOperation.NumberPages, PdfMacroOperation.GenerateBookmarks, PdfMacroOperation.GenerateTableOfContents,
            PdfMacroOperation.ImposeNUp, PdfMacroOperation.ImposeBooklet, PdfMacroOperation.ImposeStepAndRepeat,
            PdfMacroOperation.ImposeCutStack, PdfMacroOperation.ImposeManualSequence, PdfMacroOperation.ImposePoster,
        ];

        /// <summary>The string naming a step, as the desktop names it.</summary>
        internal static string TitleKey(PdfMacroOperation operation) => operation switch
        {
            PdfMacroOperation.EditLayers => "DocumentTools_EditLayers",
            PdfMacroOperation.EditAttachments => "DocumentTools_EditAttachments",
            PdfMacroOperation.EditPortfolio => "DocumentTools_EditPortfolio",
            PdfMacroOperation.SetPageLabels => "DocumentTools_PageLabels",
            PdfMacroOperation.Watermark => "Stamp_SecWatermark",
            PdfMacroOperation.Rename => "Ctx_BmRename",
            PdfMacroOperation.DataMerge => "DocumentTools_DataMerge",
            PdfMacroOperation.Resize => "Tf_ResizePage",
            PdfMacroOperation.ConvertColor => "Tf_ColorMode",
            PdfMacroOperation.Export => "ExportDoc_Suffix",
            PdfMacroOperation.Ocr => "Lbl_Ocr",
            PdfMacroOperation.Optimize => "Reduce_Title",
            PdfMacroOperation.Redact => "Lbl_Redact",
            PdfMacroOperation.Save => "Btn_Save",
            PdfMacroOperation.Flatten => "Lbl_Flatten",
            PdfMacroOperation.FlattenLayers => "Watch_FlattenLayers",
            PdfMacroOperation.Validate => "DocumentTools_Preflight",
            PdfMacroOperation.NumberPages => "Stamp_SecNumbers",
            PdfMacroOperation.AuditNavigation => "DocumentTools_NavigationAudit",
            PdfMacroOperation.RemoveUnsafeLinks => "Navigation_RemoveUnsafe",
            PdfMacroOperation.RemoveUnresolvedLinks => "Navigation_RemoveUnresolved",
            PdfMacroOperation.GenerateBookmarks => "DocumentTools_AutoBookmarks",
            PdfMacroOperation.GenerateTableOfContents => "DocumentTools_InsertToc",
            PdfMacroOperation.AuditAttachments => "Watch_AuditAttachments",
            PdfMacroOperation.RemoveAttachments => "Watch_RemoveAttachments",
            _ => ProductionPage.TitleKey(operation),
        };

        internal static string StarterKey(PdfMacroStarterKind kind) => kind switch
        {
            PdfMacroStarterKind.Archival => "Macro_StarterArchival",
            PdfMacroStarterKind.Scanning => "Macro_StarterScanning",
            PdfMacroStarterKind.Privacy => "Macro_StarterPrivacy",
            _ => "Macro_StarterSharing",
        };

        /// <summary>The engine's own steps and the ones the desktop hands to the app, done the phone's way: text is
        /// read with the downloaded languages, a redaction takes out the areas marked in the file, and a merge reads
        /// the records chosen when the macro runs.</summary>
        internal static PdfMacroDispatcher Dispatcher(AppView app, IReadOnlyList<IReadOnlyDictionary<string, string?>>? records = null,
            IReadOnlyCollection<string>? terms = null)
        {
            var fonts = app.Host.FontFiles;
            var registrations = new List<PdfMacroOperationRegistration>
            {
                new(PdfMacroOperation.Save, (_, source, _, token) => { token.ThrowIfCancellationRequested(); return new PdfMacroOperationResult(source); }),
                new(PdfMacroOperation.Redact, (_, source, _, token) => Redact(source, terms ?? [], token)),
                new(PdfMacroOperation.Watermark, (step, source, _, token) => Watermark(step, source, fonts, app.Host.Jpeg, token)),
                new(PdfMacroOperation.Resize, PdfResizeMacro.Execute),
                new(PdfMacroOperation.ConvertColor, (step, source, values, token) => PdfColorConversionMacro.Execute(step, source, values, token)),
                new(PdfMacroOperation.Rename, PdfRenameMacro.Execute),
            };
            if (records != null)
                registrations.Add(new(PdfMacroOperation.DataMerge, (step, source, _, token) => PdfDataMergeMacro.Execute(step, source, records, token,
                    _ => throw new NotSupportedException(app.Kit.W["Repair_Figure"]))));
            // The languages are downloaded at the start of a run when they are missing, so the step is there whenever
            // the phone can read text.
            string languages = string.Join("+", OcrLanguages.Chosen(app.Kit.W).Where(c => OcrLanguages.Has(app.Host, c)));
            if (app.Host.Reader is { } make)
                registrations.Add(new(PdfMacroOperation.Ocr, (_, source, _, token) => languages.Length == 0
                    ? throw new InvalidOperationException(app.Kit.W["Lbl_Ocr"] + " (" + app.Kit.W["Macro_NotAvailable"] + ")")
                    : Recognize(source, make(OcrLanguages.Folder(app.Host), languages), fonts, token)));
            return new PdfMacroDispatcher(registrations) { Letters = Services.ContentsLetters.Layout() };
        }

        /// <summary>The words asked for at the start of the run, one a line, as the desktop splits them.</summary>
        internal static string[] Terms(string text) =>
            [.. text.Replace("\r", "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).Distinct(StringComparer.Ordinal)];

        // The words asked for at the start of the run and the areas marked with the Redact tool, as the desktop's
        // Redact step removes them (Services/MacroRedactionPass.cs), found with the phone's Find and Redact search.
        private static PdfMacroOperationResult Redact(ReadOnlyMemory<byte> source, IReadOnlyCollection<string> terms, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var file = PdfFile.Open(source.ToArray(), "macro.pdf");
            var regions = Redacting.Regions(file);
            if (terms.Count > 0)
            {
                var reader = new PdfPageContentReader(file.Document);
                var pages = new List<PdfPageContent?>(file.Pages.Count);
                for (int i = 0; i < file.Pages.Count; i++) pages.Add(reader.Read(i));
                foreach (string term in terms)
                    foreach (var match in PdfRedactionSearch.Find(pages, new PdfRedactionSearchOptions { Kind = PdfRedactionSearchKind.ExactText, Query = term }, token).Matches)
                        foreach (var area in match.Areas.Count > 0 ? match.Areas : [match.Bounds])
                            regions.Add(new PdfRedactionRegion(match.PageIndex, area));
            }
            if (regions.Count == 0) return new PdfMacroOperationResult(source);
            return new PdfMacroOperationResult(Redacting.Apply(file, regions, [.. Redacting.PicturePages(file, regions).Select(page => page.PageIndex)]).Bytes);
        }

        // As the desktop's watermark step stores it (Services/PdfEngineBurn.cs), written on every page the way the
        // phone's Stamp Pages writes its watermark.
        private static PdfMacroOperationResult Watermark(PdfMacroStep step, ReadOnlyMemory<byte> source, IReadOnlyList<string> fonts,
            Func<byte[], int, int, byte[]>? jpeg, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var options = ReadWatermark(step);
            var file = PdfFile.Open(source.ToArray(), "macro.pdf");
            var stamp = new Stamp("{n}", 1, Spot.BottomCenter, 12, Colors.Black, false, options.Text, null, Spot.Center,
                options.FontSize, 1, options.Rotation, options.Opacity, Color.FromUInt32(0xFF888888));
            var pages = Enumerable.Range(0, file.Pages.Count).ToHashSet();
            return new PdfMacroOperationResult(stamp.Write(file, new HashSet<int>(), pages, text => Marks.FontFor(fonts, text), jpeg));
        }

        private static PdfMacroOperationResult Recognize(ReadOnlyMemory<byte> source, IPageReader reader, IReadOnlyList<string> fonts, CancellationToken token)
        {
            using (reader)
            {
                var file = PdfFile.Open(source.ToArray(), "macro.pdf");
                var pages = new List<PdfOcrPixelPage>(file.Pages.Count);
                for (int page = 0; page < file.Pages.Count; page++)
                {
                    var size = file.Pages[page];
                    int width = (int)Math.Round(size.Width >= size.Height ? OcrPage.Largest : OcrPage.Largest * size.Width / size.Height);
                    var picture = file.Render(page, width, token);
                    pages.Add(new PdfOcrPixelPage(picture.Width, picture.Height, reader.Read(picture.Pixels, picture.Width, picture.Height, token).Words));
                }
                return new PdfMacroOperationResult(PdfOcrSearchableTextWriter.Write(file.Document, pages, text => Marks.FontFor(fonts, text)).Document);
            }
        }

        internal sealed record WatermarkOptions(string Text, double FontSize, double Opacity, double Rotation);

        internal static PdfMacroStep WatermarkStep(WatermarkOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.Text) || options.Text.Length > 4096 || options.Text.Any(char.IsControl))
                throw new ArgumentException("Watermark text must be a nonempty single line of at most 4096 characters.");
            if (!double.IsFinite(options.FontSize) || options.FontSize is <= 0 or > 1000
                || !double.IsFinite(options.Opacity) || options.Opacity is <= 0 or > 1
                || !double.IsFinite(options.Rotation) || options.Rotation is < -360 or > 360)
                throw new ArgumentOutOfRangeException(nameof(options), "Watermark size, opacity or rotation is outside its supported range.");
            return new(PdfMacroOperation.Watermark, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["text"] = options.Text,
                ["fontSize"] = options.FontSize.ToString("R", CultureInfo.InvariantCulture),
                ["opacity"] = options.Opacity.ToString("R", CultureInfo.InvariantCulture),
                ["rotation"] = options.Rotation.ToString("R", CultureInfo.InvariantCulture),
            });
        }

        internal static WatermarkOptions ReadWatermark(PdfMacroStep step)
        {
            if (step.Operation != PdfMacroOperation.Watermark || step.Settings is null || !step.Settings.TryGetValue("text", out string? text)
                || step.Settings.Keys.Any(key => key is not ("text" or "fontSize" or "opacity" or "rotation")))
                throw new ArgumentException("The text watermark settings are invalid.", nameof(step));
            double Number(string key, double fallback) => step.Settings.TryGetValue(key, out string? value)
                ? double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture) : fallback;
            var options = new WatermarkOptions(text, Number("fontSize", 64), Number("opacity", .25), Number("rotation", 45));
            _ = WatermarkStep(options);
            return options;
        }

        internal static PdfMacroStep Copy(PdfMacroStep step) => new(step.Operation,
            step.Settings is null ? null : new Dictionary<string, string>(step.Settings, StringComparer.Ordinal));

        internal static string SafeFileName(string value)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new([.. value.Select(c => invalid.Contains(c) ? '_' : c)]);
            return safe.Trim().Length == 0 ? "macro" : safe.Trim();
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        };

        /// <summary>The steps that open their settings when they are added, as on the desktop.</summary>
        internal static bool AsksFirst(PdfMacroOperation operation) => operation is PdfMacroOperation.NumberPages
            or PdfMacroOperation.GenerateBookmarks or PdfMacroOperation.GenerateTableOfContents or PdfMacroOperation.ImposeNUp
            or PdfMacroOperation.ImposeBooklet or PdfMacroOperation.ImposeStepAndRepeat or PdfMacroOperation.ImposeCutStack
            or PdfMacroOperation.ImposeManualSequence or PdfMacroOperation.ImposePoster or PdfMacroOperation.EditLayers
            or PdfMacroOperation.EditPortfolio or PdfMacroOperation.SetPageLabels or PdfMacroOperation.EditAttachments
            or PdfMacroOperation.Watermark or PdfMacroOperation.Rename or PdfMacroOperation.DataMerge or PdfMacroOperation.Resize
            or PdfMacroOperation.ConvertColor or PdfMacroOperation.Export;

        /// <summary>A step's settings, asked the way the desktop's step editor asks them, handed to
        /// <paramref name="done"/> when they are set.</summary>
        internal static void Edit(AppView app, PdfMacroStep step, Action<PdfMacroStep> done)
        {
            var w = app.Kit.W;
            var culture = CultureInfo.CurrentCulture;
            string Current(string key, string fallback = "") => step.Settings?.GetValueOrDefault(key) ?? fallback;
            void Choose(string title, int selected, string[] labels, Action<int> picked) =>
                Dialogs.List(app, w[title], labels.Select((label, index) => (label, (string?)null, index == selected, (Action)(() => picked(index)))));
            void Values(string title, (string Label, string Value)[] fields, Func<string[], PdfMacroStep> make) =>
                app.Show(new StepValuesPage(app, w[title], fields, make, done));
            string[] Keys(params string[] keys) => [.. keys.Select(k => w[k])];
            try
            {
                switch (step.Operation)
                {
                    case PdfMacroOperation.Export:
                    {
                        (string Label, PdfStructuredExportFormat Format)[] formats =
                        [
                            ("Word (.docx)", PdfStructuredExportFormat.WordDocument), ("Excel (.xlsx)", PdfStructuredExportFormat.Spreadsheet),
                            ("PowerPoint (.pptx)", PdfStructuredExportFormat.Presentation), ("HTML (.html)", PdfStructuredExportFormat.Html),
                            ("Markdown (.md)", PdfStructuredExportFormat.Markdown), ("Plain text (.txt)", PdfStructuredExportFormat.PlainText),
                            ("JSON (.json)", PdfStructuredExportFormat.Json), ("EPUB (.epub)", PdfStructuredExportFormat.Epub),
                        ];
                        var format = step.Settings is null ? PdfStructuredExportFormat.WordDocument : PdfStructuredExportMacro.ReadFormat(step);
                        var mode = step.Settings is null ? PdfOfficeExportMode.Editable : PdfStructuredExportMacro.ReadOfficeMode(step);
                        Choose("ExportImg_Format", Array.FindIndex(formats, f => f.Format == format), [.. formats.Select(f => f.Label)], index =>
                        {
                            var chosen = formats[index].Format;
                            PdfMacroStep Made(PdfOfficeExportMode office) => step.Settings is null ? PdfStructuredExportMacro.Step(chosen, officeMode: office)
                                : PdfStructuredExportMacro.WithOfficeMode(PdfStructuredExportMacro.WithFormat(step, chosen), office);
                            if (chosen is not (PdfStructuredExportFormat.WordDocument or PdfStructuredExportFormat.Presentation)) { done(Made(mode)); return; }
                            Choose("ExportDoc_Layout", mode == PdfOfficeExportMode.PageImages ? 1 : 0, Keys("ExportDoc_Editable", "ExportDoc_PageImages"),
                                layout => done(Made(layout == 1 ? PdfOfficeExportMode.PageImages : PdfOfficeExportMode.Editable)));
                        });
                        return;
                    }
                    case PdfMacroOperation.ConvertColor:
                    {
                        var current = step.Settings is null ? new PdfMacroColorOptions(PdfMacroColorMode.Grayscale) : PdfColorConversionMacro.ReadOptions(step);
                        Choose("Tf_ColorMode", current.Mode == PdfMacroColorMode.Grayscale ? 0 : 1, Keys("Tf_Grayscale", "Tf_BlackWhite"), index =>
                        {
                            if (index == 0) { done(PdfColorConversionMacro.ConvertStep(PdfMacroColorMode.Grayscale, current.Threshold)); return; }
                            Values("Tf_ColorMode", [(w["Tf_Threshold"] + " (0-255)", current.Threshold.ToString(culture))],
                                v => PdfColorConversionMacro.ConvertStep(PdfMacroColorMode.BlackAndWhite, int.Parse(v[0], culture)));
                        });
                        return;
                    }
                    case PdfMacroOperation.Resize:
                    {
                        double percent = step.Settings is null ? 100 : PdfResizeMacro.ReadPercent(step);
                        Values("Tf_ResizePage", [(w["Tf_Scale"] + " (%)", percent.ToString(culture))], v => PdfResizeMacro.ScaleStep(double.Parse(v[0], culture)));
                        return;
                    }
                    case PdfMacroOperation.DataMerge:
                        _ = LoadMergeProfile(app, done);
                        return;
                    case PdfMacroOperation.Rename:
                    {
                        string template = step.Settings is null ? "{name}-renamed" : PdfRenameMacro.ReadTemplate(step);
                        Values("Ctx_BmRename", [(w["Attachment_Name"] + " ({name}, {index})", template)], v => PdfRenameMacro.RenameStep(v[0]));
                        return;
                    }
                    case PdfMacroOperation.Watermark:
                    {
                        var current = step.Settings is null || step.Settings.Count == 0 ? new WatermarkOptions(w["Stamp_DefaultText"], 64, .25, 45) : ReadWatermark(step);
                        Values("Stamp_SecWatermark",
                        [
                            (w["Stamp_WmTextLabel"], current.Text), (w["Stamp_FontSize"], current.FontSize.ToString(culture)),
                            (w["Stamp_Opacity"] + " (%)", (current.Opacity * 100).ToString(culture)), (w["Stamp_Angle"] + " (°)", current.Rotation.ToString(culture)),
                        ], v => WatermarkStep(new(v[0], double.Parse(v[1], culture), double.Parse(v[2], culture) / 100, double.Parse(v[3], culture))));
                        return;
                    }
                }
                if ((step.Operation == PdfMacroOperation.EditLayers && Current("action") is not ("" or "rename" or "visibility" or "lock"))
                    || (step.Operation == PdfMacroOperation.EditAttachments && Current("action") is not ("" or "rename" or "description"))
                    || (step.Operation == PdfMacroOperation.EditPortfolio && Current("action") is not ("" or "presentation" or "clear")))
                {
                    app.Toast(w["Macro_NoSettings"]);
                    return;
                }
                switch (step.Operation)
                {
                    case PdfMacroOperation.EditLayers:
                        Choose("DocumentTools_EditLayers", Current("action") switch { "visibility" => 1, "lock" => 2, _ => 0 },
                            Keys("Ctx_BmRename", "DocumentTools_LayerVisible", "DocumentTools_LayerLocked"), action =>
                            {
                                if (action == 0)
                                {
                                    Values("DocumentTools_EditLayers", [(w["DocumentTools_LayerName"], Current("layer")),
                                        (w["Attachment_Name"], Current("action") == "rename" ? Current("value") : "")], v => PdfLayerMacro.RenameStep(v[0], v[1]));
                                    return;
                                }
                                string key = action == 1 ? "visibility" : "lock";
                                Choose(action == 1 ? "DocumentTools_LayerVisible" : "DocumentTools_LayerLocked",
                                    Current("action") == key && Current("value") == "false" ? 1 : 0, Keys("Btn_Yes", "Btn_No"), enabled =>
                                        Values("DocumentTools_EditLayers", [(w["DocumentTools_LayerName"], Current("layer"))], v => action == 1
                                            ? PdfLayerMacro.VisibilityStep(v[0], enabled == 0) : PdfLayerMacro.LockStep(v[0], enabled == 0)));
                            });
                        return;
                    case PdfMacroOperation.EditAttachments:
                        Choose("DocumentTools_EditAttachments", Current("action") == "description" ? 1 : 0, Keys("Ctx_BmRename", "Attachment_Description"), action =>
                        {
                            string key = action == 0 ? "newFileName" : "description";
                            Values("DocumentTools_EditAttachments", [(w["Attachment_Name"], Current("fileName")),
                                (w[action == 0 ? "Ctx_BmRename" : "Attachment_Description"], Current(key))], v => action == 0
                                    ? PdfAttachmentMacro.RenameStep(v[0], v[1])
                                    : PdfAttachmentMacro.DescriptionStep(v[0], string.IsNullOrWhiteSpace(v[1]) ? null : v[1]));
                        });
                        return;
                    case PdfMacroOperation.EditPortfolio:
                        Choose("DocumentTools_EditPortfolio", Current("action") == "clear" ? 3
                            : Current("view").ToLowerInvariant() switch { "tile" => 1, "hidden" => 2, _ => 0 },
                            Keys("Portfolio_Details", "Portfolio_Tile", "Portfolio_Hidden", "Portfolio_RemoveMetadata"), view =>
                            {
                                if (view == 3) { done(PdfCollectionMacro.ClearStep()); return; }
                                Values("DocumentTools_EditPortfolio", [(w["Portfolio_InitialDocument"], Current("initialDocument"))], v =>
                                    PdfCollectionMacro.PresentationStep(new[] { PdfCollectionView.Details, PdfCollectionView.Tile, PdfCollectionView.Hidden }[view],
                                        string.IsNullOrWhiteSpace(v[0]) ? null : v[0]));
                            });
                        return;
                    case PdfMacroOperation.SetPageLabels:
                    {
                        var ranges = step.Settings?.TryGetValue("ranges", out string? json) == true
                            ? JsonSerializer.Deserialize<PdfPageLabelMacroRange[]>(json, JsonOptions) : null;
                        app.Show(PageLabelsPage.ForStep(app, ranges, chosen => done(PdfNavigationMacro.PageLabelsStep(chosen))));
                        return;
                    }
                    case PdfMacroOperation.ImposeNUp or PdfMacroOperation.ImposeBooklet or PdfMacroOperation.ImposeStepAndRepeat
                        or PdfMacroOperation.ImposeCutStack or PdfMacroOperation.ImposeManualSequence or PdfMacroOperation.ImposePoster:
                        app.Show(ProductionPage.ForStep(app, step.Operation, step, done));
                        return;
                    case PdfMacroOperation.Validate:
                    {
                        List<PdfPreflightProfile> profiles = [PdfPreflightProfile.General, PdfPreflightProfile.PrintProduction, PdfPreflightProfile.Attachments];
                        var current = step.Settings?.TryGetValue("profileJson", out string? json) == true ? PdfPreflightProfile.FromJson(json) : PdfPreflightProfile.General;
                        string currentJson = current.ToJson();
                        int selected = profiles.FindIndex(profile => profile.ToJson() == currentJson);
                        List<string> labels = [w["DocumentTools_Preflight"], w["DocumentTools_PrintProduction"], w["DocumentTools_EditAttachments"]];
                        if (selected < 0)
                        {
                            selected = profiles.Count;
                            profiles.Add(current);
                            labels.Add(w["Blank_Custom"] + ": " + current.Name);
                        }
                        Choose("DocumentTools_Preflight", selected, [.. labels], index =>
                        {
                            var settings = step.Settings is null ? new Dictionary<string, string>() : new Dictionary<string, string>(step.Settings);
                            settings["profileJson"] = profiles[index].ToJson();
                            done(new PdfMacroStep(step.Operation, settings));
                        });
                        return;
                    }
                    case PdfMacroOperation.NumberPages:
                    {
                        if (step.Settings?.ContainsKey("batesOptions") == true) { app.Toast(w["Macro_NoSettings"]); return; }
                        var current = step.Settings?.TryGetValue("options", out string? json) == true
                            ? JsonSerializer.Deserialize<PdfPageNumberMacroOptions>(json, JsonOptions) ?? throw new JsonException("Empty page-numbering options.")
                            : new PdfPageNumberMacroOptions { Date = DateOnly.FromDateTime(DateTime.Today) };
                        Values("Ctx_StampPages", [(w["Lbl_Text"] + " ({page}, {pages}, {date}, {filename})", current.Template),
                            (w["Stamp_FontSize"], current.FontSize.ToString(culture))], v =>
                                PdfPageFurnitureMacro.NumberPagesStep(current with { Template = v[0], FontSize = double.Parse(v[1], culture) }));
                        return;
                    }
                    case PdfMacroOperation.GenerateBookmarks or PdfMacroOperation.GenerateTableOfContents:
                    {
                        var fields = new List<(string, string)> { (w["AutoBookmarks_MaximumDepth"], Current("maximumDepth", "6")) };
                        if (step.Operation == PdfMacroOperation.GenerateBookmarks) fields.Add((w["AutoBookmarks_MinimumSize"], Current("minimumPointSize", "12")));
                        Values("DocumentTools_AutoBookmarks", [.. fields], v =>
                        {
                            int depth = int.Parse(v[0], culture);
                            if (depth < 1 || depth > 256) throw new ArgumentOutOfRangeException(nameof(depth));
                            if (step.Operation == PdfMacroOperation.GenerateTableOfContents) return PdfNavigationMacro.TableOfContentsStep(depth);
                            double size = double.Parse(v[1], culture);
                            if (!double.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
                            var settings = step.Settings is null ? new Dictionary<string, string>() : new Dictionary<string, string>(step.Settings);
                            settings["maximumDepth"] = depth.ToString(CultureInfo.InvariantCulture);
                            settings["minimumPointSize"] = size.ToString(CultureInfo.InvariantCulture);
                            settings.TryAdd("maximumTitleLength", "160");
                            settings["acceptDetectedHeadings"] = "true";
                            return new PdfMacroStep(step.Operation, settings);
                        });
                        return;
                    }
                }
                app.Toast(w["Macro_NoSettings"]);
            }
            catch (Exception error) when (error is ArgumentException or FormatException or OverflowException
                or JsonException or InvalidOperationException or NotSupportedException)
            {
                app.Toast(w["Macro_Invalid"] + " " + error.Message);
            }
        }

        private static async Task LoadMergeProfile(AppView app, Action<PdfMacroStep> done)
        {
            if (await ToolCards.Read(app) is not { } file) return;
            try { done(PdfDataMergeProfile.FromJson(Encoding.UTF8.GetString(file.Bytes)).ToMacroStep()); }
            catch (Exception error) when (error is ArgumentException or FormatException or JsonException or InvalidOperationException or NotSupportedException)
            {
                app.Toast(app.Kit.W["Macro_Invalid"] + " " + error.Message);
            }
        }
    }

    /// <summary>The saved macros, a new one from the desktop's starters, and macros brought in from a file.</summary>
    internal sealed class MacroListPage : Page
    {
        private readonly StackPanel _list = new();

        internal MacroListPage(AppView app) : base(app)
        {
            var create = K.Act("plus", W["Lbl_New"], () => Dialogs.List(App, W["Lbl_New"], Enum.GetValues<PdfMacroStarterKind>().Select(kind =>
                (W[Macros.StarterKey(kind)], (string?)null, false, (Action)(() => App.Show(MacroPage.Starter(App, kind)))))), "PrimaryBrush", words: true);
            var import = K.Act("open", W["Exchange_Import"], () => _ = Import(), "PrimaryBrush", words: true);
            Fill();
            Child = Titled(W["DocumentTools_Macros"], new StackPanel { Children = { _list, new StackPanel { Spacing = 4, Margin = new(0, 12, 0, 0), Children = { create, import } } } });
        }

        internal void Fill()
        {
            _list.Children.Clear();
            IReadOnlyList<PdfMacro> macros;
            try { macros = Macros.Store(App).LoadAll(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _list.Children.Add(K.Text(W["Macro_LoadFailed"] + " " + ex.Message, 14, "MutedTextBrush"));
                return;
            }
            if (macros.Count == 0) _list.Children.Add(K.Text(W["Macro_NoneSaved"], 14, "MutedTextBrush"));
            foreach (var macro in macros)
                _list.Children.Add(K.Row(macro.Name, () => App.Show(new MacroPage(App, macro, this)), "right", hint: W["Macro_Steps"] + ": " + macro.Steps.Count.ToString(CultureInfo.CurrentCulture)));
        }

        internal Task Importing { get; private set; } = Task.CompletedTask;

        private Task Import() => Importing = Run();

        private async Task Run()
        {
            if (await ToolCards.Read(App) is not { } file) return;
            try
            {
                var macro = PdfMacro.FromJson(Encoding.UTF8.GetString(file.Bytes));
                Macros.Store(App).Save(macro);
                Fill();
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
            {
                App.Toast(W["Macro_ImportFailed"] + " " + ex.Message);
            }
        }
    }

    /// <summary>One macro: its name and steps, each set, moved and removed as in the desktop's editor, and run on the
    /// open document into a new file, as the desktop runs one on the current document.</summary>
    internal sealed class MacroPage : Page
    {
        private readonly MacroListPage? _list;
        private readonly HashSet<PdfMacroOperation> _supported;
        private readonly TextBox _name;
        private readonly StackPanel _steps = new();
        private readonly TextBlock _availability;
        private readonly TextBlock _wrong;
        private readonly List<PdfMacroStep> _current;
        private string? _original;

        internal static MacroPage Starter(AppView app, PdfMacroStarterKind kind)
        {
            var macro = PdfMacro.CreateStarter(kind);
            // Named in the phone's language; the engine's starter names are English.
            var page = new MacroPage(app, new PdfMacro(Unique(app, app.Kit.W[Macros.StarterKey(kind)]), macro.Steps), app.Front as MacroListPage) { _original = null };
            return page;
        }

        internal MacroPage(AppView app, PdfMacro macro, MacroListPage? list) : base(app)
        {
            _list = list;
            _original = macro.Name;
            _current = [.. macro.Steps.Select(Macros.Copy)];
            // OCR counts only when a language is ready; a merge always reads its records when the macro runs.
            _supported = [.. Macros.Dispatcher(app, []).SupportedOperations];
            _name = K.Box("");
            _name.Text = macro.Name;
            AutomationProperties.SetName(_name, W["Attachment_Name"]);
            _name.TextChanged += (_, _) => Shown();
            _availability = K.Text("", 14, "MutedTextBrush");
            _availability.Margin = new(0, 8, 0, 0);
            _wrong = Wrong();
            var name = K.Field(_name);
            name.Margin = new(0, 4, 0, 0);
            var add = K.Act("plus", W["AutoBookmarks_Include"], AddStep, "PrimaryBrush", words: true);
            add.Margin = new(0, 8, 0, 0);
            var save = K.Act("save", W["DocInfo_Save"], () => Save(), "PrimaryBrush", words: true);
            var duplicate = K.Act("page", W["Macro_Duplicate"], Duplicate, "PrimaryBrush", words: true);
            var export = K.Act("saveas", W["ExportImg_Export"], () => _ = Export(), "PrimaryBrush", words: true);
            var delete = K.Act("trash", W["Ctx_BmDelete"], () => _ = Delete(), "MutedTextBrush", words: true);
            var batch = K.Act("open", W["Macro_Batch"], Batch, "PrimaryBrush", words: true);
            var actions = new StackPanel { Spacing = 4, Margin = new(0, 12, 0, 0), Children = { batch, save, duplicate, export, delete } };
            Fill();
            Child = Titled(W["DocumentTools_Macros"], new StackPanel
            {
                Children = { Label("Attachment_Name"), name, Heading(W["Macro_Steps"]), _steps, add, _availability, _wrong, actions },
            }, K.Act("right", W["Btn_Run"], Run));
        }

        internal IReadOnlyList<PdfMacroStep> Steps => _current;

        internal void Rename(string name) => _name.Text = name;

        private void Fill(int? chosen = null)
        {
            _steps.Children.Clear();
            for (int index = 0; index < _current.Count; index++)
            {
                int at = index;
                var operation = _current[at].Operation;
                string text = (at + 1).ToString(CultureInfo.CurrentCulture) + ". " + W[Macros.TitleKey(operation)]
                    + (_supported.Contains(operation) ? "" : " (" + W["Macro_NotAvailable"] + ")");
                _steps.Children.Add(K.Row(text, () => StepActions(at), "more", isChosen: chosen == at));
            }
            Shown();
        }

        private void Shown()
        {
            var unavailable = _current.Select(s => s.Operation).Distinct().Where(o => !_supported.Contains(o)).ToArray();
            _availability.Text = unavailable.Length == 0 ? W["Macro_Ready"]
                : W["Macro_Unavailable"] + " " + string.Join(", ", unavailable.Select(o => W[Macros.TitleKey(o)]));
        }

        private void StepActions(int at)
        {
            var choices = new List<(string, string?, bool, Action)>
            {
                (W["Redact_Properties"], "settings", false, () => Macros.Edit(App, _current[at], edited => { _current[at] = edited; Fill(at); })),
            };
            if (at > 0) choices.Add((W["Ctx_BmMoveUp"], "up", false, () => Move(at, -1)));
            if (at < _current.Count - 1) choices.Add((W["Ctx_BmMoveDown"], "down", false, () => Move(at, 1)));
            // A macro keeps at least one step, as on the desktop.
            if (_current.Count > 1) choices.Add((W["Portfolio_Remove"], "trash", false, () => { _current.RemoveAt(at); Fill(); }));
            Dialogs.List(App, (at + 1).ToString(CultureInfo.CurrentCulture) + ". " + W[Macros.TitleKey(_current[at].Operation)], choices);
        }

        internal void Move(int at, int offset)
        {
            int to = at + offset;
            if (to < 0 || to >= _current.Count) return;
            (_current[at], _current[to]) = (_current[to], _current[at]);
            Fill(to);
        }

        private void AddStep() => Dialogs.List(App, W["AutoBookmarks_Include"], Macros.Addable.Where(_supported.Contains)
            .OrderBy(o => W[Macros.TitleKey(o)], StringComparer.CurrentCulture)
            .Select(o => (W[Macros.TitleKey(o)], (string?)null, false, (Action)(() => Add(o)))));

        internal void Add(PdfMacroOperation operation)
        {
            var step = new PdfMacroStep(operation);
            if (!Macros.AsksFirst(operation)) { _current.Add(step); Fill(_current.Count - 1); return; }
            Macros.Edit(App, step, made => { _current.Add(made); Fill(_current.Count - 1); });
        }

        private bool Build(out PdfMacro macro)
        {
            string name = (_name.Text ?? "").Trim();
            if (name.Length == 0 || _current.Count == 0) { _wrong.Say(W["Macro_Invalid"]); macro = null!; return false; }
            macro = new PdfMacro(name, _current.Select(Macros.Copy));
            return true;
        }

        internal bool Save()
        {
            if (!Build(out var macro)) return false;
            try
            {
                var store = Macros.Store(App);
                store.Save(macro);
                if (_original is not null && !string.Equals(_original, macro.Name, StringComparison.OrdinalIgnoreCase)) store.Remove(_original);
                _original = macro.Name;
                _list?.Fill();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _wrong.Say(W["Macro_SaveFailed"] + " " + ex.Message);
                return false;
            }
        }

        private void Duplicate()
        {
            if (!Build(out var macro)) return;
            var copy = macro.Duplicate(Unique(App, macro.Name + " " + W["Macro_Copy"]));
            Macros.Store(App).Save(copy);
            _list?.Fill();
            App.Close(this);
            App.Show(new MacroPage(App, copy, _list));
        }

        private static string Unique(AppView app, string requested)
        {
            var names = Macros.Store(app).LoadAll().Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(requested)) return requested;
            for (int suffix = 2; ; suffix++)
                if (!names.Contains(requested + " " + suffix)) return requested + " " + suffix;
        }

        private async Task Export()
        {
            if (!Build(out var macro)) return;
            await ToolCards.Write(App, Macros.SafeFileName(macro.Name) + ".json", Encoding.UTF8.GetBytes(macro.ToJson(indented: true)));
        }

        private async Task Delete()
        {
            if (_original is null) { App.Close(this); return; }
            if (!await Dialogs.Ask(App, W["DocumentTools_Macros"], string.Format(CultureInfo.CurrentCulture, W["Macro_DeleteConfirm"], _original), "trash", W["Ctx_BmDelete"])) return;
            Macros.Store(App).Remove(_original);
            _list?.Fill();
            App.Close(this);
        }

        internal Task Running { get; private set; } = Task.CompletedTask;

        internal void Run()
        {
            if (!Save() || !Build(out var macro)) return;
            if (macro.Steps.Any(s => !_supported.Contains(s.Operation))) { Shown(); return; }
            Running = Go(macro);
        }

        private async Task Go(PdfMacro macro)
        {
            if (App.Reading is not { } reading) return;
            _wrong.IsVisible = false;
            IReadOnlyList<IReadOnlyDictionary<string, string?>>? records = null;
            if (macro.Steps.Any(s => s.Operation == PdfMacroOperation.DataMerge))
            {
                if (await ToolCards.Read(App) is not { } data) return;
                try { records = DataMergePage.Records(data.Name, data.Bytes); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { _wrong.Say(W["Macro_Failed"] + " " + ex.Message); return; }
            }
            if (macro.Steps.Any(s => s.Operation == PdfMacroOperation.Ocr) && !await Languages()) return;
            string[]? terms = null;
            if (macro.Steps.Any(s => s.Operation == PdfMacroOperation.Redact))
            {
                // As on the desktop: the words come first, then the run; areas marked on this document count too.
                if (await Dialogs.Lines(App, W["Lbl_Redact"], W["Macro_RedactPrompt"], W["Btn_OK"]) is not { } text) return;
                terms = Macros.Terms(text);
                if (terms.Length == 0 && Redacting.Regions(reading.File).Count == 0) { _wrong.Say(W["Macro_RedactNothing"]); return; }
            }
            string name = reading.File.Name;
            bool renames = macro.Steps.Any(s => s.Operation == PdfMacroOperation.Rename);
            var dispatcher = Macros.Dispatcher(App, records, terms);
            byte[] source = reading.File.Bytes;
            App.Toast(W["Macro_Running"]);
            PdfMacroRunReport report;
            try { report = await Task.Run(() => dispatcher.RunReport(macro, [new ReadOnlyMemory<byte>(source)], renames ? PdfRenameMacro.CreateContext(name, 1) : null)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["Macro_Failed"] + " " + ex.Message);
                return;
            }
            var result = report.Results.Single();
            if (result.Succeeded)
            {
                string fallback = (Path.GetFileNameWithoutExtension(name) is { Length: > 0 } stem ? stem : "document") + "-" + Macros.SafeFileName(macro.Name) + ".pdf";
                IReadOnlyList<PdfMacroOutput> made = result.Outputs
                    ?? [new PdfMacroOutput(result.Data, result.OutputFileName ?? fallback) { Exports = result.Exports }];
                var files = made.SelectMany(PdfMacroExportFiles.Expand).Where(o => o.Succeeded).ToList();
                if (!await Write(files)) return;
                App.Toast(W.Of("Macro_Complete", files.Count == 1 ? files[0].OutputFileName! : files.Count.ToString(CultureInfo.CurrentCulture)));
            }
            string told = LocalizedReports.MacroRun(report, o => W[Macros.TitleKey(o)], ReportPage.Words(W));
            if (Survivors(result, terms) is { } left) told += Environment.NewLine + left;
            App.Show(new ReportPage(App, W["DocumentTools_Macros"], told));
        }

        // As on the desktop, the words a Redact step took out that what the whole macro made still holds, such as in a bookmark.
        private string? Survivors(PdfMacroFileResult result, string[]? terms) =>
            terms != null && result.Succeeded && result.Data is { } made && Services.PdfEngineIntegration.SurvivingWords(made, terms) is { Length: > 0 } left
                ? W.Of("Redact_TextSurvives", left) : null;

        /// <summary>Runs the macro over several picked PDFs, each result into one picked folder, as the desktop's
        /// Run on selected PDFs does. A merge reads its own records, so it runs on the open document only.</summary>
        internal void Batch()
        {
            if (!Save() || !Build(out var macro)) return;
            if (macro.Steps.Any(s => !_supported.Contains(s.Operation))) { Shown(); return; }
            if (macro.Steps.Any(s => s.Operation == PdfMacroOperation.DataMerge))
            {
                _wrong.Say(W[Macros.TitleKey(PdfMacroOperation.DataMerge)] + " (" + W["Macro_NotAvailable"] + ")");
                return;
            }
            Running = Batching(macro);
        }

        private async Task Batching(PdfMacro macro)
        {
            _wrong.IsVisible = false;
            var inputs = await App.PickDocuments();
            if (inputs.Count == 0) return;
            if (macro.Steps.Any(s => s.Operation == PdfMacroOperation.Ocr) && !await Languages()) return;
            string[]? terms = null;
            if (macro.Steps.Any(s => s.Operation == PdfMacroOperation.Redact))
            {
                // Marked areas belong to the open document, so a batch redacts only the words, as on the desktop.
                if (await Dialogs.Lines(App, W["Lbl_Redact"], W["Macro_RedactPrompt"], W["Btn_OK"]) is not { } text) return;
                terms = Macros.Terms(text);
                if (terms.Length == 0) { _wrong.Say(W["Macro_RedactNothing"]); return; }
            }
            if (await App.PickFolder() is not { } folder) return;
            var dispatcher = Macros.Dispatcher(App, null, terms);
            bool renames = macro.Steps.Any(s => s.Operation == PdfMacroOperation.Rename);
            var report = new System.Text.StringBuilder();
            App.Toast(W["Macro_Running"]);
            for (int index = 0; index < inputs.Count; index++)
            {
                var input = inputs[index];
                report.AppendLine(input.Name);
                try
                {
                    byte[] source;
                    await using (var from = await input.Read())
                    {
                        using var copy = new MemoryStream();
                        await from.CopyToAsync(copy);
                        source = copy.ToArray();
                    }
                    int number = index + 1;
                    var run = await Task.Run(() => dispatcher.RunReport(macro, [new ReadOnlyMemory<byte>(source)],
                        renames ? PdfRenameMacro.CreateContext(input.Name, number) : null));
                    var result = run.Results.Single();
                    if (!result.Succeeded)
                    {
                        report.AppendLine(LocalizedReports.MacroRun(run, o => W[Macros.TitleKey(o)], ReportPage.Words(W)));
                        continue;
                    }
                    string fallback = (Path.GetFileNameWithoutExtension(input.Name) is { Length: > 0 } stem ? stem : "document") + "-" + Macros.SafeFileName(macro.Name) + ".pdf";
                    IReadOnlyList<PdfMacroOutput> made = result.Outputs
                        ?? [new PdfMacroOutput(result.Data, result.OutputFileName ?? fallback) { Exports = result.Exports }];
                    foreach (var file in made.SelectMany(PdfMacroExportFiles.Expand).Where(o => o.Succeeded))
                    {
                        await using var stream = await folder.Create(file.OutputFileName!);
                        await stream.WriteAsync(file.Data!.Value);
                        report.AppendLine(W.Of("Macro_Complete", file.OutputFileName!));
                    }
                    if (result.RemovedContentStays) report.AppendLine(W["Removed_Stays"]);
                    if (result.MissingCharacters.Count > 0) report.AppendLine(LocalizedReports.MissingCharacters(result.MissingCharacters, ReportPage.Words(W)));
                    if (Survivors(result, terms) is { } left) report.AppendLine(left);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    App.Host.Log(ex);
                    report.AppendLine(W["Macro_Failed"] + " " + ex.Message);
                }
                report.AppendLine();
            }
            App.Show(new ReportPage(App, W["Macro_Batch"], report.ToString().TrimEnd()));
        }

        // The OCR step's languages that are not on the phone are asked for and downloaded first, as the OCR screen
        // and the desktop's run do.
        private async Task<bool> Languages()
        {
            var missing = OcrLanguages.Chosen(W).Where(c => !OcrLanguages.Has(App.Host, c)).ToList();
            if (missing.Count == 0) return true;
            string names = string.Join(", ", missing.Select(OcrLanguages.NameOf));
            if (!await Dialogs.Ask(App, W["Lbl_Ocr"], W.Of("Dlg_LangDownloadAsk", names), "tick", W["Btn_OK"])) return false;
            bool best = OcrLanguages.Best;
            Directory.CreateDirectory(OcrLanguages.Folder(App.Host));
            foreach (string code in missing)
            {
                string name = OcrLanguages.NameOf(code);
                App.Toast(W.Of("Busy_Downloading", name));
                try { await App.Download(OcrLanguages.Address(code, best), OcrLanguages.File(App.Host, code), (_, _) => { }, CancellationToken.None); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _wrong.Say(W.Of("Err_LangDataFailed", name) + " " + ex.Message);
                    return false;
                }
                OcrLanguages.MarkBest(code, best);
            }
            return true;
        }

        // One file is saved where the person picks, as on the desktop; a merge or a step that also exports makes
        // several, which go into one folder.
        private async Task<bool> Write(IReadOnlyList<PdfMacroOutput> files)
        {
            if (files.Count == 1) return await ToolCards.Write(App, files[0].OutputFileName!, files[0].Data!.Value.ToArray());
            if (files.Count == 0 || await App.PickFolder() is not { } folder) return false;
            try
            {
                foreach (var file in files)
                {
                    await using var stream = await folder.Create(file.OutputFileName!);
                    await stream.WriteAsync(file.Data!.Value);
                }
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["Macro_Failed"] + " " + ex.Message);
                return false;
            }
        }
    }

    /// <summary>A step's typed settings, as the desktop's values dialog asks them, checked when they are set.</summary>
    internal sealed class StepValuesPage : Page
    {
        private readonly List<TextBox> _boxes = [];
        private readonly TextBlock _wrong;
        private readonly Func<string[], PdfMacroStep> _make;
        private readonly Action<PdfMacroStep> _done;

        internal StepValuesPage(AppView app, string title, (string Label, string Value)[] fields, Func<string[], PdfMacroStep> make, Action<PdfMacroStep> done) : base(app)
        {
            (_make, _done) = (make, done);
            _wrong = Wrong();
            var body = new StackPanel();
            foreach (var (label, value) in fields)
            {
                var box = K.Box("");
                box.Text = value;
                AutomationProperties.SetName(box, label);
                var caption = K.Text(label, 14, "MutedTextBrush");
                caption.Margin = new(0, 10, 0, 0);
                var field = K.Field(box);
                field.Margin = new(0, 4, 0, 0);
                body.Children.Add(caption);
                body.Children.Add(field);
                _boxes.Add(box);
            }
            body.Children.Add(_wrong);
            Child = Titled(title, body, K.Act("tick", W["Tf_Apply"], Apply));
        }

        internal void Set(int at, string text) => _boxes[at].Text = text;

        internal void Apply()
        {
            PdfMacroStep step;
            try { step = _make([.. _boxes.Select(b => b.Text ?? "")]); }
            catch (Exception error) when (error is ArgumentException or FormatException or OverflowException
                or JsonException or InvalidOperationException or NotSupportedException)
            {
                _wrong.Say(W["Macro_Invalid"] + " " + error.Message);
                return;
            }
            App.Close(this);
            _done(step);
        }
    }
}
