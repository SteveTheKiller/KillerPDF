using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's Production layouts: n-up, booklet, step and repeat, cut stack, manual order and
    /// poster, each a new PDF made from the open one and saved where the person says.</summary>
    internal sealed class ProductionPage : Page
    {
        private readonly PdfMacroOperation _operation;
        private readonly Dictionary<string, TextBox> _fields = [];
        private readonly Dictionary<string, bool> _flags = [];
        private readonly StackPanel _body = new();
        private readonly TextBlock _wrong;
        private string _presetName = "Desktop";
        private PdfImpositionSourceBox _source;

        internal static void Card(AppView app)
        {
            var w = app.Kit.W;
            (string, string, Action) Layout(PdfMacroOperation operation) => (TitleKey(operation), "pages", () => app.Show(new ProductionPage(app, operation)));
            var commands = new List<(string, string, Action)>
            {
                Layout(PdfMacroOperation.ImposeNUp), Layout(PdfMacroOperation.ImposeBooklet), Layout(PdfMacroOperation.ImposeStepAndRepeat),
                Layout(PdfMacroOperation.ImposeCutStack), Layout(PdfMacroOperation.ImposeManualSequence), Layout(PdfMacroOperation.ImposePoster),
            };
            // The desktop numbers a batch of files; the phone has one open, and numbers that.
            if (Marks.CanEdit(app.Reading!.File.Document)) commands.Add(("Phone_Bates", "numbers", () => app.Show(new BatesPage(app))));
            ToolCards.Show(app, "DocumentTools_ProductionLayouts", [.. commands]);
        }

        internal static string TitleKey(PdfMacroOperation operation) => "Production_" + (operation switch
        {
            PdfMacroOperation.ImposeBooklet => "Booklet", PdfMacroOperation.ImposeStepAndRepeat => "Repeat",
            PdfMacroOperation.ImposeCutStack => "CutStack", PdfMacroOperation.ImposeManualSequence => "Manual",
            PdfMacroOperation.ImposePoster => "Poster", _ => "NUp",
        });

        /// <summary>The layout page for a macro step, seeded from <paramref name="current"/> as the desktop's layout dialog
        /// is, which hands the step made back to <paramref name="done"/> instead of making a file.</summary>
        internal static ProductionPage ForStep(AppView app, PdfMacroOperation operation, PdfMacroStep? current, Action<PdfMacroStep> done)
        {
            var loaded = current?.Settings?.TryGetValue("preset", out string? json) == true ? PdfImpositionPreset.FromJson(json) : null;
            var page = new ProductionPage(app, operation, loaded) { _done = done };
            string? Setting(string key) => current?.Settings?.GetValueOrDefault(key);
            if (Setting("signaturePages") is { } signature && page._fields.ContainsKey("signaturePages")) page.Set("signaturePages", signature);
            if (Setting("sourcePage") is { } source && page._fields.ContainsKey("sourcePage"))
                page.Set("sourcePage", (int.Parse(source, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.CurrentCulture));
            if (Setting("copyCount") is { } copies && page._fields.ContainsKey("copyCount")) page.Set("copyCount", copies);
            if (Setting("overlap") is { } overlap && page._fields.ContainsKey("overlap"))
                page.Set("overlap", double.Parse(overlap, CultureInfo.InvariantCulture).ToString(CultureInfo.CurrentCulture));
            return page;
        }

        private Action<PdfMacroStep>? _done;

        internal ProductionPage(AppView app, PdfMacroOperation operation, PdfImpositionPreset? loaded = null) : base(app)
        {
            _operation = operation;
            _wrong = Wrong();
            _presetName = loaded?.Name ?? _presetName;
            // The desktop dialog's first values.
            var preset = loaded ?? new PdfImpositionPreset("Desktop", operation == PdfMacroOperation.ImposePoster ? 1 : 2, 1,
                842, 595, margin: 18, gutter: 12, duplex: operation == PdfMacroOperation.ImposeBooklet);
            _body.Children.Add(Heading(W["Print_SecLayout"]));
            Add("columns", "Production_Columns", preset.Columns);
            Add("rows", "Production_Rows", preset.Rows);
            Add("width", "Sign_Width", preset.SheetWidth, points: true);
            Add("height", "Sign_Height", preset.SheetHeight, points: true);
            Add("margin", "Print_Margins", preset.Margin, points: true);
            Add("gutter", "Production_Gutter", preset.Gutter, points: true);
            Add("creep", "Production_Creep", preset.CreepPerSheet, points: true);
            if (operation == PdfMacroOperation.ImposeBooklet) Add("signaturePages", "Production_Signature", 0);
            if (operation is PdfMacroOperation.ImposeStepAndRepeat or PdfMacroOperation.ImposePoster) Add("sourcePage", "AutoBookmarks_Page", (app.Reading?.Page ?? 0) + 1);
            if (operation == PdfMacroOperation.ImposeStepAndRepeat) Add("copyCount", "Print_Copies", 1);
            if (operation == PdfMacroOperation.ImposePoster) Add("overlap", "Production_Overlap", 0, points: true);
            if (operation == PdfMacroOperation.ImposeManualSequence)
                Add("sequence", "Production_Sequence", string.Join(",", Enumerable.Range(1, app.Reading?.File.Pages.Count ?? 1)));
            _body.Children.Add(Heading(W["Print_SecOutput"]));
            Flag("duplex", "Print_TwoSided", preset.Duplex);
            Flag("short", "Production_BindingShort", preset.BindingEdge == PdfImpositionBindingEdge.Short);
            Flag("rotate", "Production_Rotate", preset.RotateToFit);
            Flag("crop", "Production_Marks", preset.IncludeCropMarks);
            Flag("register", "Production_Registration", preset.IncludeRegistrationMarks);
            Flag("fold", "Production_Fold", preset.IncludeFoldMarks);
            Flag("color", "Production_ColorBars", preset.IncludeColorBars);
            Flag("info", "Production_PageInfo", preset.IncludePageInformation);
            _source = preset.SourceBox;
            string[] boxes = [W["Crop_Apply"], W["Repair_Bleed"], W["Repair_Trim"], W["Repair_Art"]];
            _body.Children.Add(Pick(W["Production_SourceBox"], Enum.GetValues<PdfImpositionSourceBox>().Take(boxes.Length), () => _source, b => boxes[(int)b], b => _source = b));
            var load = K.Act("open", W["Merge_LoadProfile"], () => _ = Load(), "PrimaryBrush", words: true);
            var save = K.Act("save", W["Merge_SaveProfile"], () => _ = SaveProfile(), "PrimaryBrush", words: true);
            _body.Children.Add(new StackPanel { Spacing = 4, Margin = new(0, 12, 0, 0), Children = { load, save } });
            _body.Children.Add(_wrong);
            Child = Titled(W[TitleKey(operation)], _body, K.Act("tick", W["Tf_Apply"], () => _ = Make()));
        }

        private void Add(string key, string labelKey, object value, bool points = false)
        {
            string label = W[labelKey] + (points ? " (pt)" : "");
            var box = K.Box("");
            box.Text = Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
            AutomationProperties.SetName(box, label);
            var caption = K.Text(label, 14, "MutedTextBrush");
            caption.Margin = new(0, 10, 0, 0);
            _body.Children.Add(caption);
            var field = K.Field(box);
            field.Margin = new(0, 4, 0, 0);
            _body.Children.Add(field);
            _fields[key] = box;
        }

        private void Flag(string key, string labelKey, bool value)
        {
            _flags[key] = value;
            _body.Children.Add(Line(W[labelKey], null, K.Switch(value, W[labelKey], on => _flags[key] = on)));
        }

        /// <summary>Sets a field as the person would type it.</summary>
        internal void Set(string key, string text) => _fields[key].Text = text;

        private double D(string key) => double.Parse(_fields[key].Text ?? "", CultureInfo.CurrentCulture);
        private int I(string key) => int.Parse(_fields[key].Text ?? "", CultureInfo.CurrentCulture);

        private PdfImpositionPreset Preset() => new(_presetName, I("columns"), I("rows"), D("width"), D("height"),
            D("margin"), D("gutter"), _flags["duplex"], _flags["rotate"], _flags["crop"], _flags["register"], D("creep"),
            _flags["fold"], _flags["color"], _flags["info"], _source,
            _flags["short"] ? PdfImpositionBindingEdge.Short : PdfImpositionBindingEdge.Long);

        // As the desktop dialog builds it.
        internal PdfMacroStep Step()
        {
            var preset = Preset();
            if (_operation == PdfMacroOperation.ImposeStepAndRepeat && I("copyCount") < 1) throw new ArgumentOutOfRangeException("copyCount");
            return _operation switch
            {
                PdfMacroOperation.ImposeBooklet => PdfImpositionMacro.BookletStep(preset, I("signaturePages")),
                PdfMacroOperation.ImposeStepAndRepeat => PdfImpositionMacro.StepAndRepeatStep(preset, I("sourcePage") - 1, I("copyCount")),
                PdfMacroOperation.ImposeCutStack => PdfImpositionMacro.CutStackStep(preset),
                PdfMacroOperation.ImposePoster => PdfImpositionMacro.PosterStep(preset, I("sourcePage") - 1, D("overlap")),
                PdfMacroOperation.ImposeManualSequence => PdfImpositionMacro.ManualSequenceStep(preset, Sequence()),
                _ => PdfImpositionMacro.NUpStep(preset),
            };
        }

        private int?[] Sequence()
        {
            int?[] pages = [.. (_fields["sequence"].Text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(text => int.Parse(text, CultureInfo.CurrentCulture)).Select(page => page == 0 ? (int?)null : page - 1)];
            if (pages.Length == 0) throw new ArgumentException(W["Production_Sequence"]);
            return pages;
        }

        /// <summary>The layout made from the file as it is now, or null with what was wrong said.</summary>
        internal async Task<byte[]?> Build()
        {
            PdfMacroStep step;
            try { step = Step(); }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidOperationException)
            {
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                return null;
            }
            byte[] source = App.Reading!.File.Bytes;
            // Imposition makes pages from their content and leaves annotations behind, and every mark made on
            // the phone is one, so they are painted into a copy first, as the desktop draws its marks in.
            try { return await Task.Run(() => PdfImpositionMacro.Execute(step, KillerPdf.Engine.Editing.PdfAnnotationFlattener.Flatten(PdfDocument.Open(source))).ToArray()); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                return null;
            }
        }

        internal Task Making { get; private set; } = Task.CompletedTask;

        private Task Make() => Making = Run();

        private async Task Run()
        {
            if (_done != null)
            {
                try { var step = Step(); App.Close(this); _done(step); }
                catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidOperationException)
                {
                    _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                }
                return;
            }
            if (await Build() is not { } result) return;
            if (await ToolCards.Write(App, ToolCards.Stem(App) + "-layout.pdf", result)) App.Close(this);
        }

        private async Task Load()
        {
            if (await ToolCards.Read(App) is not { } file) return;
            try { Use(PdfImpositionPreset.FromJson(Encoding.UTF8.GetString(file.Bytes))); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or JsonException or NotSupportedException)
            {
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
            }
        }

        private async Task SaveProfile()
        {
            PdfImpositionPreset preset;
            try { preset = Preset(); }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
            {
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            await ToolCards.Write(App, "layout.json", Encoding.UTF8.GetBytes(preset.ToJson(indented: true)));
        }

        // The page is made again with the loaded values, so its switches show them; the fields only for this
        // layout's own settings keep what was typed.
        private void Use(PdfImpositionPreset preset)
        {
            var again = new ProductionPage(App, _operation, preset);
            foreach (var (key, box) in _fields)
                if (key is "signaturePages" or "sourcePage" or "copyCount" or "overlap" or "sequence") again._fields[key].Text = box.Text;
            App.Close(this);
            App.Show(again);
        }
    }
}
