using System.Globalization;
using Avalonia.Controls;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Signing;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's guided tasks (Shell/GuidedTasks.cs and Controls/GuidedTasksDialog.cs): a smaller copy to
    /// email, a searchable copy of a scan, private content taken out and form fields found, each in one place. The two
    /// copies are written as new files the way the desktop writes them; the privacy and form tasks go through the
    /// phone's own redaction and form pages, which change the open file and which Undo takes back.</summary>
    internal sealed class GuidedPage : Page
    {
        internal enum Kind { Email, Scan, Privacy, Form }

        private static readonly string[] Names = ["Guided_Email", "Guided_Scan", "Guided_Privacy", "Guided_Form"];
        private static readonly string[] Hints = ["Guided_EmailHint", "Guided_ScanHint", "Guided_PrivacyHint", "Guided_FormHint"];
        private readonly StackPanel _body = new();
        private readonly TextBlock _wrong;
        private readonly int _marks;
        private Kind _kind;
        private bool _flatten, _ocr = true, _search;

        /// <summary>The guided tasks, or what keeps them from a file that is locked or signed, as on the desktop.</summary>
        internal static void Open(AppView app)
        {
            var document = app.Reading!.File.Document;
            bool signed;
            try { signed = PdfSignatureReader.Read(document).Any(item => item.IsSigned); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); signed = false; }
            if (!Marks.CanEdit(document) || signed) { app.Toast(app.Kit.W["Guided_Unavailable"]); return; }
            app.Show(new GuidedPage(app));
        }

        internal GuidedPage(AppView app) : base(app)
        {
            _marks = Redacting.Marks(app.Reading!.File).Sum(mark => mark.Areas.Count);
            _search = _marks == 0;
            _wrong = Wrong();
            Fill();
            Child = Titled(W["Guided_Title"], _body, K.Act("right", W["Btn_Run"], () => _ = Run()));
        }

        internal void Choose(Kind kind, bool flatten = false, bool ocr = true, bool search = false)
        {
            (_kind, _flatten, _ocr, _search) = (kind, flatten, ocr, search);
            Fill();
        }

        private void Fill()
        {
            _body.Children.Clear();
            _body.Children.Add(Pick(W["Guided_Title"], Enum.GetValues<Kind>(), () => _kind, k => W[Names[(int)k]], k => { _kind = k; Fill(); }));
            var hint = K.Text(W[Hints[(int)_kind]], 14, "MutedTextBrush");
            hint.Margin = new(0, 8, 0, 4);
            _body.Children.Add(hint);
            if (_kind == Kind.Email) _body.Children.Add(Line(W["Guided_Flatten"], null, K.Switch(_flatten, W["Guided_Flatten"], on => _flatten = on)));
            if (_kind == Kind.Scan) _body.Children.Add(Line(W["Guided_Ocr"], null, K.Switch(_ocr, W["Guided_Ocr"], on => _ocr = on)));
            if (_kind == Kind.Privacy)
            {
                _body.Children.Add(Line(W["Guided_Search"], null, K.Switch(_search, W["Guided_Search"], on => _search = on)));
                var marks = K.Text(string.Format(CultureInfo.CurrentCulture, W["Guided_Marks"], _marks), 14, "MutedTextBrush");
                marks.Margin = new(0, 4, 0, 0);
                _body.Children.Add(marks);
            }
            // Only the two copies are made by a macro, so only they can be kept as one, as on the desktop.
            if (_kind is Kind.Email or Kind.Scan)
            {
                var save = K.Act("save", W["Guided_SaveMacro"], SaveMacro, "PrimaryBrush", words: true);
                save.Margin = new(0, 12, 0, 0);
                _body.Children.Add(save);
            }
            _body.Children.Add(_wrong);
        }

        private PdfMacro Macro(string name)
        {
            var steps = new List<PdfMacroStep>();
            if (_kind == Kind.Scan && _ocr) steps.Add(new(PdfMacroOperation.Ocr));
            steps.Add(new(PdfMacroOperation.Optimize));
            if (_kind == Kind.Email && _flatten) steps.Add(new(PdfMacroOperation.Flatten));
            steps.Add(new(PdfMacroOperation.Save));
            return new PdfMacro(name, steps);
        }

        internal void SaveMacro()
        {
            try
            {
                var store = Macros.Store(App);
                var names = store.LoadAll().Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                string basis = W[Names[(int)_kind]], name = basis;
                for (int number = 2; names.Contains(name); number++) name = basis + " (" + number.ToString(CultureInfo.CurrentCulture) + ")";
                store.Save(Macro(name));
                App.Toast(string.Format(CultureInfo.CurrentCulture, W["Guided_SavedMacro"], name));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _wrong.Say(W["Macro_SaveFailed"] + " " + ex.Message);
            }
        }

        internal Task Running { get; private set; } = Task.CompletedTask;

        internal Task Run()
        {
            _wrong.IsVisible = false;
            switch (_kind)
            {
                case Kind.Privacy:
                    App.Close(this);
                    // Found words become marks, which the redaction page then takes out; marks already made go straight there.
                    App.Show(_search ? new RedactFindPage(App) : new RedactPage(App));
                    return Task.CompletedTask;
                case Kind.Form:
                    App.Close(this);
                    return Running = FormRecognitionPage.Show(App);
                default:
                    return Running = Copy();
            }
        }

        private async Task Copy()
        {
            if (App.Reading is not { } reading) return;
            var macro = Macro(W[Names[(int)_kind]]);
            var dispatcher = Macros.Dispatcher(App);
            if (macro.Steps.Any(s => !dispatcher.SupportedOperations.Contains(s.Operation)))
            {
                // Reading text needs a language downloaded on the text recognition page first.
                _wrong.Say(W["Macro_Unavailable"] + " " + W["Lbl_Ocr"]);
                return;
            }
            byte[] source = reading.File.Bytes;
            App.Toast(W[Names[(int)_kind]] + "...");
            PdfMacroFileResult result;
            try { result = (await Task.Run(() => dispatcher.RunReport(macro, [new ReadOnlyMemory<byte>(source)]))).Results.Single(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(ex.Message);
                return;
            }
            if (!result.Succeeded || result.Data is not { } data) { _wrong.Say(result.Error ?? W["Macro_Failed"]); return; }
            string name = ToolCards.Stem(App) + "-" + _kind.ToString().ToLowerInvariant() + ".pdf";
            byte[] made = data.ToArray();
            if (!await ToolCards.Write(App, name, made)) return;
            App.Close(this);
            App.Toast(string.Format(CultureInfo.CurrentCulture, W["Guided_Complete"], name, Size(source.LongLength), Size(made.LongLength)));
        }

        private static string Size(long bytes) => (bytes / 1024d).ToString("N1", CultureInfo.CurrentCulture) + " KB";
    }
}
