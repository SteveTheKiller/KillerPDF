using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Writing;

namespace KillerPDF.Screens
{
    /// <summary>Document Info, as F4 shows it on Windows: the five details a person writes, and who made
    /// the file. A file locked against changes shows them without letting them be changed.</summary>
    internal sealed class InfoPage : Page
    {
        private static readonly string[] Keys = ["Title", "Author", "Subject", "Keywords", "Creator"];
        private readonly PdfDocumentInformation? _info;
        private readonly Dictionary<string, TextBox> _boxes = [];

        internal InfoPage(AppView app) : base(app)
        {
            var file = app.Reading!.File;
            try { _info = PdfDocumentInformation.Read(file.Document); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); }
            bool editable = _info != null && Marks.CanEdit(file.Document);
            var body = new StackPanel();
            foreach (string key in Keys)
            {
                var box = K.Box("");
                box.Text = Value(key) ?? "";
                box.IsReadOnly = !editable;
                Avalonia.Automation.AutomationProperties.SetName(box, W["DocInfo_" + key]);
                _boxes[key] = box;
                body.Children.Add(Label("DocInfo_" + key));
                var field = K.Field(box);
                field.Margin = new(0, 4, 0, 0);
                body.Children.Add(field);
            }
            body.Children.Add(Label("DocInfo_Producer"));
            var producer = K.Text(_info?.Producer ?? "", 16);
            producer.Margin = new(0, 6, 0, 0);
            body.Children.Add(producer);
            if (_info?.UnreadableKeys.Count > 0)
            {
                var kept = K.Text(W["DocInfo_UnreadableKept"], 14, "MutedTextBrush");
                kept.Margin = new(0, 16, 0, 0);
                body.Children.Add(kept);
            }
            Child = Titled(W["DocInfo_Suffix"], body, editable ? K.Act("tick", W["DocInfo_Save"], Save) : null);
        }

        /// <summary>Done when what was typed is in the file.</summary>
        internal Task Saving { get; private set; } = Task.CompletedTask;

        private string? Value(string key) => key switch
        {
            "Title" => _info?.Title,
            "Author" => _info?.Author,
            "Subject" => _info?.Subject,
            "Keywords" => _info?.Keywords,
            _ => _info?.Creator,
        };

        private string? Typed(string key) => _boxes[key].Text is { Length: > 0 } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

        private void Save()
        {
            if (_info is not { } info || App.Viewer is not { } viewer) return;
            App.Close(this);
            if (Keys.All(key => Typed(key) == (Value(key) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null))) return;
            // As the Windows app keeps them: a detail that could not be read stays unless something was
            // typed in its place, and the dates and language carry through.
            var metadata = new PdfDocumentMetadata
            {
                Title = Typed("Title"), Author = Typed("Author"), Subject = Typed("Subject"), Keywords = Typed("Keywords"), Creator = Typed("Creator"),
                Producer = info.Producer, Language = info.Language, CreationDate = info.CreationDate, ModificationDate = DateTimeOffset.Now,
                PreservedInfoKeys = [.. info.UnreadableKeys.Where(key => !Keys.Contains(key) || Typed(key) == null)],
            };
            Saving = viewer.Change(file =>
            {
                var editor = new PdfIncrementalPageEditor(file.Document);
                try { editor.SetMetadata(metadata); }
                catch (ArgumentException ex) when (metadata.Language != null && ex.ParamName == "metadata")
                {
                    editor.SetMetadata(metadata with { Language = null, PreservedInfoKeys = [.. metadata.PreservedInfoKeys.Append("Lang").Distinct(StringComparer.Ordinal)] });
                }
                return editor.Build();
            });
        }
    }

    /// <summary>A page that writes a new file beside the open one, which stays as it is. Back while it works
    /// stops it.</summary>
    internal abstract class CopyPage : Page
    {
        private CancellationTokenSource? _stop;
        protected readonly TextBlock Status;
        protected readonly TextBlock Problem;

        protected CopyPage(AppView app) : base(app)
        {
            Status = K.Text("", 14, "MutedTextBrush");
            Status.Margin = new(0, 12, 0, 0);
            Problem = Wrong();
        }

        /// <summary>Done when the copy is written, or was not.</summary>
        internal Task Writing { get; private set; } = Task.CompletedTask;

        /// <summary>The name of the open file without its ending, for the copy's name.</summary>
        protected string Stem => Path.GetFileNameWithoutExtension(App.Reading!.File.Name);

        protected void Write(string name, string working, Func<PdfFile, Action<string>, CancellationToken, byte[]> make, Func<Picked, byte[], string> done)
        {
            if (!Writing.IsCompleted || App.Reading is not { } reading) return;
            Writing = Run(reading.File, name, working, make, done);
        }

        private async Task Run(PdfFile file, string name, string working, Func<PdfFile, Action<string>, CancellationToken, byte[]> make, Func<Picked, byte[], string> done)
        {
            Problem.IsVisible = false;
            if (await App.PickSaveTarget(name) is not { Write: { } into } target) return;
            _stop = new CancellationTokenSource();
            var stop = _stop.Token;
            Status.Text = working;
            void Said(string text) => Dispatcher.UIThread.Post(() => Status.Text = text);
            try
            {
                var bytes = await Task.Run(() => make(file, Said, stop), stop);
                await AppView.WriteTo(into, bytes);
                Status.Text = "";
                App.Close(this);
                App.Toast(done(target, bytes));
            }
            catch (OperationCanceledException) { Status.Text = ""; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                Status.Text = "";
                Problem.Say(Failed + " " + ex.Message);
            }
        }

        /// <summary>What says the copy was not written.</summary>
        protected abstract string Failed { get; }

        internal override void Leave()
        {
            _stop?.Cancel();
            App.Close(this);
        }

        protected static bool IsSigned(PdfFile file) => Signing.Read(file).Any(s => s.Signature.IsSigned);

        protected static string Megabytes(long bytes) =>
            (bytes / 1048576.0).ToString(bytes < 10 * 1048576 ? "0.00" : "0.0", System.Globalization.CultureInfo.CurrentCulture) + " MB";
    }

    /// <summary>Protect Document: a copy that needs a password to open, limits on what it may be used for,
    /// or both, encrypted with AES-256 as the Windows app writes it.</summary>
    internal sealed class ProtectPage : CopyPage
    {
        private readonly TextBox _open, _confirm, _owner;
        private bool _print = true, _copy = true, _edit = true;

        internal ProtectPage(AppView app) : base(app)
        {
            var body = new StackPanel();
            var about = K.Text(W.Of("Protect_Desc", "⁨" + app.Reading!.File.Name + "⁩"), 14, "MutedTextBrush");
            body.Children.Add(about);
            (Border field, _open) = K.Password(W["Protect_Password"]);
            body.Children.Add(Label("Protect_Password"));
            body.Children.Add(Spaced(field));
            (field, _confirm) = K.Password(W["Protect_Confirm"]);
            body.Children.Add(Label("Protect_Confirm"));
            body.Children.Add(Spaced(field));
            (field, _owner) = K.Password(W["Protect_OwnerPassword"]);
            body.Children.Add(Label("Protect_OwnerPassword"));
            body.Children.Add(Spaced(field));
            var hint = K.Text(W["Protect_OwnerHint"], 13, "DimTextBrush");
            hint.Margin = new(0, 6, 0, 0);
            body.Children.Add(hint);
            body.Children.Add(Heading(W["Protect_Allow"]));
            body.Children.Add(Line(W["Protect_AllowPrint"], null, K.Switch(_print, W["Protect_AllowPrint"], on => _print = on)));
            body.Children.Add(Line(W["Protect_AllowCopy"], null, K.Switch(_copy, W["Protect_AllowCopy"], on => _copy = on)));
            body.Children.Add(Line(W["Protect_AllowEdit"], null, K.Switch(_edit, W["Protect_AllowEdit"], on => _edit = on)));
            body.Children.Add(Problem);
            body.Children.Add(Status);
            var go = K.Primary("lock", W["Protect_Protect"], Protect, words: true);
            go.Margin = new(0, 20, 0, 0);
            body.Children.Add(go);
            Child = Titled(W.Short("Menu_ProtectDocument"), body);
        }

        private static Border Spaced(Border field)
        {
            field.Margin = new(0, 4, 0, 0);
            return field;
        }

        protected override string Failed => W["Protect_Failed"];

        private async void Protect()
        {
            string open = _open.Text ?? "", owner = _owner.Text ?? "";
            if (open.Length == 0 && owner.Length == 0) { Problem.Say(W["Protect_NeedPassword"]); return; }
            if (open != (_confirm.Text ?? "")) { Problem.Say(W["Protect_Mismatch"]); return; }
            var file = App.Reading!.File;
            if (IsSigned(file) && !await Dialogs.Ask(App, W.Short("Menu_ProtectDocument"), W["Protect_SignedWarning"], "lock", W["Btn_OK"])) return;
            // Left empty, the permissions password is one nobody knows, so the limits stay.
            var options = new PdfPasswordEncryptionOptions
            {
                Algorithm = PdfPasswordEncryptionAlgorithm.Aes256Cbc,
                UserPassword = open,
                OwnerPassword = owner.Length > 0 ? owner : Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
                AllowLowQualityPrinting = _print, AllowHighQualityPrinting = _print,
                AllowContentCopying = _copy,
                AllowDocumentModification = _edit, AllowAnnotationModification = _edit, AllowFormFilling = _edit, AllowDocumentAssembly = _edit,
            };
            Write(Stem + "-protected.pdf", W["Phone_Working"],
                (file, _, _) => PdfDocumentEncryptionWriter.EncryptWithPasswordsWithReport(file.Document, options, allowSignatureInvalidation: true, replaceDanglingReferences: true).Data.ToArray(),
                (target, _) => W["Protect_SavedTo"] + " " + target.Name);
        }
    }

    /// <summary>Reduce File Size: a smaller copy, with pictures drawn finer than the page needs made smaller
    /// as the Windows app does it. A file with a password keeps it.</summary>
    internal sealed class ReducePage : CopyPage
    {
        private static readonly int[] Resolutions = [72, 96, 150, 200, 300];
        private static readonly int[] Qualities = [50, 65, 80, 95];
        private readonly WrapPanel _dpis = Chips(), _qualities = Chips();
        private readonly StackPanel _pictures;
        private bool _downsample = true;
        private int _dpi = 150, _quality = 80;

        internal ReducePage(AppView app) : base(app)
        {
            var body = new StackPanel();
            body.Children.Add(K.Text(W["Reduce_Hint"], 14, "MutedTextBrush"));
            var line = Line(W["Reduce_Downsample"], null, K.Switch(_downsample, W["Reduce_Downsample"], on => { _downsample = on; _pictures!.IsVisible = on; }));
            line.Margin = new(0, 10, 0, 0);
            body.Children.Add(line);
            _dpis.Margin = _qualities.Margin = new(0, 6, 0, 0);
            _pictures = new StackPanel { Children = { Label("ExportImg_Dpi"), _dpis, Label("Reduce_Quality"), _qualities } };
            body.Children.Add(_pictures);
            body.Children.Add(Problem);
            body.Children.Add(Status);
            var go = K.Primary("shrink",W["Reduce_Title"], Reduce, words: true);
            go.Margin = new(0, 20, 0, 0);
            body.Children.Add(go);
            Child = Titled(W["Reduce_Title"], body);
            Choices();
        }

        private void Choices()
        {
            _dpis.Children.Clear();
            foreach (int dpi in Resolutions) _dpis.Children.Add(K.Chip(dpi.ToString(App.Host.Region), dpi == _dpi, () => { _dpi = dpi; Choices(); }));
            _qualities.Children.Clear();
            foreach (int quality in Qualities) _qualities.Children.Add(K.Chip(quality.ToString(App.Host.Region), quality == _quality, () => { _quality = quality; Choices(); }));
        }

        protected override string Failed => W["Reduce_Failed"];

        private async void Reduce()
        {
            var file = App.Reading!.File;
            string name = Stem + "-reduced.pdf";
            if (IsSigned(file) && !await Dialogs.Ask(App, W["Reduce_Title"], W.Of("Reduce_ClearsSignature", "⁨" + name + "⁩"), "compress", W["Btn_OK"])) return;
            var images = _downsample
                ? new PdfImageDownsampleOptions { TargetDpi = _dpi, ThresholdDpi = _dpi * 1.5, JpegQuality = _quality, JpegEncoder = Jpeg.Encode }
                : null;
            int resampled = 0;
            Write(name, W["Reduce_Working"], (file, _, stop) => Smaller(file, images, out resampled, stop),
                (target, bytes) => W.Of("Reduce_Done", "⁨" + target.Name + "⁩", Megabytes(file.Bytes.Length), Megabytes(bytes.Length), resampled));
        }

        /// <summary>The file made smaller. One that is encrypted is read plain, made smaller and encrypted again
        /// under the same key, so its password and limits come through.</summary>
        internal static byte[] Smaller(PdfFile file, PdfImageDownsampleOptions? images, out int resampled, CancellationToken stop)
        {
            var document = file.Document;
            var key = document.IsEncrypted ? document.CaptureEncryption() : null;
            if (key != null)
                document = PdfDocument.Open(PdfDocumentWriter.Write(document, new PdfDocumentWriteOptions { RemoveEncryption = true, ForRestrictedViewing = true, AllowSignatureInvalidation = true }));
            resampled = 0;
            if (images != null)
            {
                var smaller = PdfImageDownsampler.Downsample(document, images, stop);
                if (smaller.ImagesResampled > 0) (document, resampled) = (PdfDocument.Open(smaller.Data), smaller.ImagesResampled);
            }
            stop.ThrowIfCancellationRequested();
            var settings = PdfOptimizationOptions.ForDocument(document) with
            {
                RepairHarmlessArtifacts = true, ReplaceDanglingReferences = true, AllowSignatureInvalidation = true,
            };
            byte[] data = PdfOptimizer.CreatePlan(document, settings).Apply().Data.ToArray();
            stop.ThrowIfCancellationRequested();
            return key == null ? data : PdfDocumentEncryptionWriter.EncryptUnder(PdfDocument.Open(data), key);
        }
    }

    /// <summary>Save Flattened PDF: every page drawn as a picture, so nothing on it can be changed, at the
    /// resolution and in the colors chosen, and if asked, looking as if it went through a scanner.</summary>
    internal sealed class FlattenPage : CopyPage
    {
        private static readonly int[] Resolutions = [100, 150, 200, 300];
        private readonly WrapPanel _dpis = Chips(), _looks = Chips();
        private int _dpi = 150;
        private ScanLook _look = ScanLook.Original;
        private bool _tilt, _paper, _grain, _soft, _shadow;

        internal FlattenPage(AppView app) : base(app)
        {
            var body = new StackPanel();
            body.Children.Add(K.Text(W["Phone_FlattenHint"], 14, "MutedTextBrush"));
            _dpis.Margin = _looks.Margin = new(0, 6, 0, 0);
            body.Children.Add(Label("ExportImg_Dpi"));
            body.Children.Add(_dpis);
            body.Children.Add(Label("Tf_ColorMode"));
            body.Children.Add(_looks);
            body.Children.Add(Heading(W["Flatten_ScanLook"]));
            body.Children.Add(Line(W["Flatten_Tilt"], null, K.Switch(_tilt, W["Flatten_Tilt"], on => _tilt = on)));
            body.Children.Add(Line(W["Flatten_PaperTone"], null, K.Switch(_paper, W["Flatten_PaperTone"], on => _paper = on)));
            body.Children.Add(Line(W["Flatten_Grain"], null, K.Switch(_grain, W["Flatten_Grain"], on => _grain = on)));
            body.Children.Add(Line(W["Flatten_SoftFocus"], null, K.Switch(_soft, W["Flatten_SoftFocus"], on => _soft = on)));
            body.Children.Add(Line(W["Flatten_EdgeShadow"], null, K.Switch(_shadow, W["Flatten_EdgeShadow"], on => _shadow = on)));
            body.Children.Add(Problem);
            body.Children.Add(Status);
            var go = K.Primary("flatten", W["Dlg_SaveFlattened"], Flatten, words: true);
            go.Margin = new(0, 20, 0, 0);
            body.Children.Add(go);
            Child = Titled(W["Dlg_SaveFlattened"], body);
            Choices();
        }

        private void Choices()
        {
            _dpis.Children.Clear();
            foreach (int dpi in Resolutions) _dpis.Children.Add(K.Chip(dpi.ToString(App.Host.Region), dpi == _dpi, () => { _dpi = dpi; Choices(); }));
            _looks.Children.Clear();
            foreach (var (look, key) in new[] { (ScanLook.Original, "Paragraph_Original"), (ScanLook.Gray, "Tf_Grayscale"), (ScanLook.BlackWhite, "Tf_BlackWhite") })
                _looks.Children.Add(K.Chip(W[key], look == _look, () => { _look = look; Choices(); }));
        }

        protected override string Failed => W["Err_FlattenFailed"];

        private void Flatten()
        {
            var effects = new KillerPDF.Services.ScanLookOptions(_tilt, _paper, _grain, _soft, _shadow);
            int dpi = _dpi;
            var look = _look;
            var jpeg = App.Host.Jpeg ?? ((bgra, w, h) => Jpeg.FromBgra(bgra, w, h));
            Write(Stem + "-flattened.pdf", W.Of("Busy_FlattenPage", 1, App.Reading!.File.Pages.Count),
                (file, said, stop) => Flattened(file, dpi, look, effects, jpeg, (page, count) => said(W.Of("Busy_FlattenPage", page, count)), stop),
                (target, _) => W.Of("St_FlattenedSaved", "⁨" + target.Name + "⁩"));
        }

        /// <summary>Each page as it is shown, marks and all, drawn at a resolution and put on a page of its
        /// own size in a new document.</summary>
        internal static byte[] Flattened(PdfFile file, int dpi, ScanLook look, KillerPDF.Services.ScanLookOptions effects,
            Func<byte[], int, int, byte[]>? jpeg, Action<int, int> progress, CancellationToken stop)
        {
            var builder = new PdfDocumentBuilder();
            for (int i = 0; i < file.Pages.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                progress(i + 1, file.Pages.Count);
                var size = file.Pages[i];
                var page = file.Render(i, (int)Math.Round(size.Width * dpi / 72.0), stop);
                if (effects.Any) page = page with { Pixels = KillerPDF.Services.ScanLook.Apply(page.Pixels, page.Width, page.Height, dpi, effects, i) };
                builder.AddPage(size.Width, size.Height, new PdfContentStreamBuilder().DrawImage(ScanPictures.Image(page, look, jpeg), 0, 0, size.Width, size.Height));
            }
            return builder.Build();
        }
    }

    /// <summary>Remove Password: the document written without its encryption, then saved. A file whose
    /// author set limits needs the owner's password for it, as on Windows.</summary>
    internal static class Unprotect
    {
        internal static async Task Run(AppView app)
        {
            if (app.Reading is not { } reading || app.Viewer is not { } viewer) return;
            var file = reading.File;
            var w = app.Kit.W;
            bool wrong = false;
            while (Marks.IsLimited(file.Document))
            {
                if (await Dialogs.Password(app, file.Name, wrong, w.Of("Protection_Prompt", "⁨" + file.Name + "⁩")) is not { } password) return;
                try { file = file.Unlocked(password); }
                catch (PasswordNeeded) { }
                wrong = true;
            }
            var unlocked = file;
            await viewer.Replace(_ => PdfFile.Open(
                PdfDocumentWriter.Write(unlocked.Document, new PdfDocumentWriteOptions { RemoveEncryption = true }), unlocked.Name));
            if (app.Reading?.File.Document.IsEncrypted == false) await app.Save();
        }
    }
}
