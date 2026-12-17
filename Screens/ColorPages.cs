using Avalonia.Controls;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.ColorManagement;
using KillerPdf.Engine.Rendering;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>Where the phone keeps the desktop's color profiles and proof presets, and the working CMYK profile
    /// every page is drawn with.</summary>
    internal static class Proofing
    {
        private static string _folder = "";

        internal static void Use(Host host)
        {
            _folder = host.DataFolder;
            WorkingCmykProfiles.Source = () => Profiles().ResolveWorkingCmykProfile();
            WorkingCmykProfiles.Stamp = () => Profiles().GetWorkingCmykChoiceStamp();
            WorkingCmykProfiles.Invalidate();
        }

        internal static ProofProfileLibrary Profiles() => new(Path.Combine(_folder, "proof-profiles"));
        internal static ProofPresetLibrary Presets() => new(Path.Combine(_folder, "proof-presets"));

        /// <summary>The working CMYK profile chosen here, or the built-in one.</summary>
        internal static PdfRenderOptions Apply(PdfRenderOptions options)
        {
            if (_folder.Length == 0) return options;
            try { return WorkingCmykProfiles.Apply(options); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException)
            {
                return options;
            }
        }
    }

    /// <summary>The desktop's Color management (Controls/ColorManagementDialog.cs): a soft proof of how the document
    /// prints through a printer profile, the working CMYK profile, and saved proof presets.</summary>
    internal sealed class ColorManagementPage : Page
    {
        private static readonly (PdfRenderingIntent Intent, string Key, string Json)[] Intents =
        [
            (PdfRenderingIntent.Perceptual, "CM_Perceptual", "perceptual"), (PdfRenderingIntent.RelativeColorimetric, "CM_Relative", "relativeColorimetric"),
            (PdfRenderingIntent.Saturation, "CM_Saturation", "saturation"), (PdfRenderingIntent.AbsoluteColorimetric, "CM_Absolute", "absoluteColorimetric"),
        ];

        private readonly StackPanel _body = new();
        private readonly TextBlock _wrong;
        private readonly PdfDocumentProofSettings _start;
        private List<ProofProfileEntry> _entries = [], _cmyk = [];
        private List<PdfProofPreset> _presets = [];
        private bool _readable = true, _presetsReadable = true;
        private string? _working, _savedWorking;

        private bool _enabled, _bpc, _paper, _black, _gamut;
        private string? _profile;
        private PdfRenderingIntent _intent;

        internal ColorManagementPage(AppView app) : base(app)
        {
            _start = app.Reading!.File.Proof ?? new PdfDocumentProofSettings();
            Take(PdfProofPreset.Capture("Document", _start));
            _wrong = Wrong();
            Read();
            _working = _savedWorking;
            Fill();
            Child = Titled(W["CM_Title"], _body, K.Act("tick", W["Tf_Apply"], () => _ = Apply()));
        }

        private void Take(PdfProofPreset preset)
        {
            _enabled = preset.Enabled;
            _profile = preset.PrinterProfileSha256;
            _intent = preset.Options.RenderingIntent;
            _bpc = preset.Options.BlackPointCompensation;
            _paper = preset.Options.SimulatePaper;
            _black = preset.Options.SimulateBlack;
            _gamut = preset.GamutWarnings;
        }

        private void Read()
        {
            var library = Proofing.Profiles();
            try
            {
                _entries = [.. library.GetProfiles()];
                _cmyk = [.. library.GetCmykProfiles()];
                _savedWorking = library.GetWorkingCmykProfileSha256();
                _readable = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException)
            {
                (_entries, _cmyk, _savedWorking, _readable) = ([], [], null, false);
            }
            try { _presets = [.. Proofing.Presets().GetPresets()]; _presetsReadable = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException)
            {
                (_presets, _presetsReadable) = ([], false);
            }
        }

        private string ProfileName(string? sha) => sha == null ? W["CM_NoProfile"]
            : _entries.FirstOrDefault(e => e.ContentSha256 == sha)?.Name ?? W["CM_UnavailableProfile"];

        private void Fill()
        {
            _body.Children.Clear();
            var hint = K.Text(W["CM_Hint"], 14, "MutedTextBrush");
            hint.Margin = new(0, 4, 0, 8);
            _body.Children.Add(hint);
            _body.Children.Add(Line(W["CM_Enable"], null, K.Switch(_enabled, W["CM_Enable"], on => _enabled = on)));
            string?[] profiles = [null, .. _entries.Select(e => e.ContentSha256)];
            if (_profile != null && !profiles.Contains(_profile)) profiles = [.. profiles, _profile];
            _body.Children.Add(Pick(W["CM_Profile"], profiles, () => _profile, ProfileName, p => _profile = p));
            if (!_readable) _body.Children.Add(K.Text(W["CM_LibraryUnavailable"], 14, "MutedTextBrush"));
            var import = K.Act("open", W["CM_ImportProfile"], () => _ = Import(), "PrimaryBrush", words: true);
            import.Margin = new(0, 8, 0, 4);
            _body.Children.Add(import);

            string?[] working = [null, .. _cmyk.Select(e => e.ContentSha256)];
            _body.Children.Add(Pick(W["CM_WorkingCmyk"], working, () => _working,
                sha => sha == null ? W["CM_WorkingCmykBuiltIn"] : _cmyk.First(e => e.ContentSha256 == sha).Name, sha => _working = sha));
            var workingHint = K.Text(W["CM_WorkingCmykHint"], 14, "MutedTextBrush");
            workingHint.Margin = new(0, 4, 0, 4);
            _body.Children.Add(workingHint);
            _body.Children.Add(Pick(W["CM_Intent"], Intents.Select(i => i.Intent), () => _intent, i => W[Intents.First(x => x.Intent == i).Key], i => _intent = i));
            _body.Children.Add(Line(W["CM_Bpc"], null, K.Switch(_bpc, W["CM_Bpc"], on => _bpc = on)));
            _body.Children.Add(Line(W["CM_Paper"], null, K.Switch(_paper, W["CM_Paper"], on => _paper = on)));
            _body.Children.Add(Line(W["CM_Black"], null, K.Switch(_black, W["CM_Black"], on => _black = on)));
            _body.Children.Add(Line(W["CM_Gamut"], null, K.Switch(_gamut, W["CM_Gamut"], on => _gamut = on)));

            _body.Children.Add(Heading(W["CM_Preset"]));
            if (_presets.Count > 0)
                _body.Children.Add(Pick(W["CM_LoadPreset"], () => W["CM_NoPreset"], () => _presets.Select(p =>
                    (p.Name, false, (Action)(() => { Take(p); Fill(); })))));
            if (!_presetsReadable) _body.Children.Add(K.Text(W["CM_PresetLibraryUnavailable"], 14, "MutedTextBrush"));
            var save = K.Act("save", W["CM_SavePreset"], () => _ = SavePreset(), "PrimaryBrush", words: true);
            save.Margin = new(0, 8, 0, 0);
            _body.Children.Add(save);
            var presetHint = K.Text(W["CM_PresetHint"], 14, "MutedTextBrush");
            presetHint.Margin = new(0, 4, 0, 0);
            _body.Children.Add(presetHint);
            _body.Children.Add(_wrong);
        }

        /// <summary>Sets the choices as the person would.</summary>
        internal void Choose(bool enabled, string? profile, PdfRenderingIntent intent, bool gamut = false)
        {
            (_enabled, _profile, _intent, _gamut) = (enabled, profile, intent, gamut);
            Fill();
        }

        internal void UseWorking(string? sha) { _working = sha; Fill(); }

        internal IReadOnlyList<ProofProfileEntry> Entries => _entries;

        // As the desktop captures one from its controls: the document's settings with the choices made here.
        private PdfProofPreset Capture(string name)
        {
            var preset = System.Text.Json.Nodes.JsonNode.Parse(PdfProofPreset.Capture("Document", _start).ToJson())!;
            preset["name"] = name;
            var proof = preset["proof"]!;
            proof["enabled"] = _enabled;
            proof["printerProfileSha256"] = _profile;
            proof["renderingIntent"] = Intents.First(i => i.Intent == _intent).Json;
            proof["blackPointCompensation"] = _bpc;
            proof["simulatePaper"] = _paper;
            proof["simulateBlack"] = _black;
            proof["gamutWarnings"] = _gamut;
            return PdfProofPreset.FromJson(preset.ToJsonString());
        }

        internal Task Importing { get; private set; } = Task.CompletedTask;

        private Task Import() => Importing = ImportProfile();

        private async Task ImportProfile()
        {
            if (await ToolCards.Read(App) is not { } file) return;
            try
            {
                if (file.Bytes.Length < 128 || file.Bytes.Length > 32 * 1024 * 1024) throw new FormatException("The ICC profile size is unsupported.");
                var entry = await Task.Run(() => Proofing.Profiles().Import(Path.GetFileNameWithoutExtension(file.Name), file.Bytes));
                Read();
                _profile = entry.ContentSha256;
                Fill();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
                or NotSupportedException or ArgumentException or InvalidOperationException)
            {
                _wrong.Say(W["CM_ImportFailed"]);
            }
        }

        private async Task SavePreset()
        {
            string? name = await Dialogs.Line(App, W["CM_PresetName"], "", W["DocInfo_Save"], text => text.Trim().Length == 0 ? W["CM_PresetName"] : null);
            if (name == null) return;
            try
            {
                var preset = Capture(name.Trim());
                await Task.Run(() => Proofing.Presets().Save(preset));
                Read();
                Fill();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
                or NotSupportedException or ArgumentException or InvalidOperationException)
            {
                _wrong.Say(W["CM_PresetSaveFailed"]);
            }
        }

        internal Task Applying { get; private set; } = Task.CompletedTask;

        internal Task Apply() => Applying = Applied();

        private async Task Applied()
        {
            if (App.Reading is not { } reading || App.Viewer is not { } viewer) return;
            var library = Proofing.Profiles();
            if (_readable && _working != _savedWorking)
            {
                try
                {
                    library.SetWorkingCmykProfile(_working);
                    WorkingCmykProfiles.Invalidate();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException)
                {
                    _wrong.Say(W["CM_LibraryUnavailable"]);
                    return;
                }
            }
            var chosen = Capture("Document");
            ProofProfileResolution resolved;
            try { resolved = await Task.Run(() => library.Resolve(chosen)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException)
            {
                _wrong.Say(W["CM_ProfileUnavailable"]);
                return;
            }
            // Proofing with a profile that cannot be read shows nothing different, which is said rather than applied.
            if (resolved.Settings.Enabled && _profile != null && resolved.Kind != ProofProfileResolutionKind.Matched)
            {
                _wrong.Say(W["CM_ProfileUnavailable"]);
                return;
            }
            // A profile that converts only one way cannot proof; a small page drawn first finds that out before the
            // pages are shown through it.
            if (resolved.Settings.Enabled && resolved.Settings.PrinterProfile != null)
            {
                var file = reading.File;
                var previous = file.Proof;
                try { file.Proof = resolved.Settings; await Task.Run(() => file.Render(0, 32, CancellationToken.None)); }
                catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
                {
                    file.Proof = previous;
                    _wrong.Say(W["CM_ProfileUnavailable"]);
                    return;
                }
            }
            reading.File.Proof = resolved.Settings;
            App.Close(this);
            viewer.Repaint();
        }
    }
}
