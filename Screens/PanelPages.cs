using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>The desktop sidebar's Comments and measurements panel as a phone screen: the comments with their
    /// replies and the measurements, by page, with the desktop's All, Comments and Measurements filter. A tap goes
    /// to the page.</summary>
    internal sealed class CommentsPage : Page
    {
        internal enum Showing { All, Comments, Measurements }

        private readonly IReadOnlyList<PdfCommentThread> _threads = [];
        private readonly IReadOnlyList<PdfMeasurementAnnotationInfo> _measurements = [];
        private readonly StackPanel _list = new();
        private readonly WrapPanel _filter = Chips();

        internal CommentsPage(AppView app) : base(app)
        {
            var file = app.Reading!.File;
            try
            {
                _threads = PdfCommentReader.ReadThreads(file.Document);
                _measurements = PdfMeasurementAnnotationReader.Read(file.Document);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); }
            // Measurements are comments too to the reader, so they are listed once, as measurements.
            var measured = _measurements.Select(m => (m.PageIndex, m.AnnotationIndex)).ToHashSet();
            _threads = [.. _threads.Where(t => !measured.Contains((t.Comment.PageIndex, t.Comment.AnnotationIndex)))];
            _filter.Margin = new(0, 4, 0, 8);
            Fill();
            Child = Titled(W["Rail_Comments"], _list, under: new Border { Child = _filter, Padding = new(18, 0) });
        }

        internal Showing Filter { get; private set; } = Showing.All;

        /// <summary>How many rows are listed, comments and replies and measurements.</summary>
        internal int Rows { get; private set; }

        internal void Show(Showing filter)
        {
            Filter = filter;
            Fill();
        }

        private void Fill()
        {
            _filter.Children.Clear();
            foreach (var (value, key) in new[] { (Showing.All, "Panel_FilterAll"), (Showing.Comments, "DocumentTools_Comments"), (Showing.Measurements, "DocumentTools_Measurements") })
            {
                var chip = K.Button(K.Text(W[key], 14, value == Filter ? K.OnPrimary : "TextBrush", TextWrapping.NoWrap), W[key], () => Show(value), 40);
                chip.Padding = new(14, 0);
                if (value == Filter) chip.Colors(K.P["PrimaryBrush"], K.P["PrimaryBrush"]);
                _filter.Children.Add(chip);
            }

            _list.Children.Clear();
            Rows = 0;
            var pages = new SortedDictionary<int, List<Control>>();
            List<Control> On(int page) => pages.TryGetValue(page, out var rows) ? rows : pages[page] = [];
            void Comment(PdfCommentThread thread, int depth)
            {
                var c = thread.Comment;
                string text = string.IsNullOrWhiteSpace(c.Contents) ? c.Subtype : Snippet(c.Contents);
                string who = string.IsNullOrWhiteSpace(c.Author) ? c.Subtype : c.Author!;
                var row = K.Row(text, () => Go(c.PageIndex), "comments", hint: who);
                row.Margin = new(depth * 20, 0, 0, 0);
                On(c.PageIndex).Add(row);
                Rows++;
                foreach (var reply in thread.Replies) Comment(reply, depth + 1);
            }
            if (Filter != Showing.Measurements) foreach (var thread in _threads) Comment(thread, 0);
            if (Filter != Showing.Comments)
                foreach (var m in _measurements)
                {
                    On(m.PageIndex).Add(K.Row(Kind(m.Kind), () => Go(m.PageIndex), Icon(m.Kind), hint: m.Contents));
                    Rows++;
                }

            if (pages.Count == 0)
            {
                var none = K.Text(W[Filter switch { Showing.Comments => "Panel_NoComments", Showing.Measurements => "Panel_NoMeasurements", _ => "Panel_NoCommentsOrMeasurements" }], 15, "MutedTextBrush");
                none.Margin = new(0, 18, 0, 0);
                _list.Children.Add(none);
                return;
            }
            foreach (var (page, rows) in pages)
            {
                _list.Children.Add(Heading(string.Format(CultureInfo.CurrentCulture, W["MeasureReport_Page"], page + 1)));
                foreach (var row in rows) _list.Children.Add(row);
            }
        }

        private string Kind(PdfMeasurementKind kind) => W[kind switch
        {
            PdfMeasurementKind.Perimeter => "Measure_Perimeter",
            PdfMeasurementKind.Area => "Measure_Area",
            PdfMeasurementKind.Angle => "Measure_Angle",
            _ => "Measure_Distance",
        }];

        private static string Icon(PdfMeasurementKind kind) => kind switch
        {
            PdfMeasurementKind.Perimeter => "perimeter",
            PdfMeasurementKind.Area => "area",
            PdfMeasurementKind.Angle => "angle",
            _ => "distance",
        };

        private static string Snippet(string text, int length = 60)
        {
            string flat = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return flat.Length <= length ? flat : flat[..(length - 1)].TrimEnd() + "…";
        }

        private void Go(int page)
        {
            App.Close(this);
            App.Viewer?.GoTo(page);
        }
    }

    /// <summary>The desktop sidebar's Attachments panel as a phone screen: each file the PDF carries, with its size.
    /// A tap saves a copy where the person picks. Nothing is opened or run.</summary>
    internal sealed class AttachmentsPage : Page
    {
        private readonly IReadOnlyList<PdfAttachmentInfo> _files = [];

        internal AttachmentsPage(AppView app) : base(app)
        {
            try { _files = PdfAttachmentReader.Read(app.Reading!.File.Document); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); }
            var list = new StackPanel();
            if (_files.Count == 0)
            {
                var none = K.Text(W["Attachment_None"], 15, "MutedTextBrush");
                none.Margin = new(0, 18, 0, 0);
                list.Children.Add(none);
            }
            foreach (var file in _files)
            {
                string size = Size(file.Data.Length);
                string hint = string.IsNullOrWhiteSpace(file.Description) ? size : size + " · " + file.Description;
                list.Children.Add(K.Row(file.FileName, () => Saving = Save(file), "attach", hint: hint));
            }
            Child = Titled(W["Rail_Attachments"], list);
        }

        internal IReadOnlyList<PdfAttachmentInfo> Files => _files;

        /// <summary>Done when the last copy asked for is written, or was not.</summary>
        internal Task Saving { get; private set; } = Task.CompletedTask;

        internal Task Save(PdfAttachmentInfo file) => Saving = Copy(file);

        private async Task Copy(PdfAttachmentInfo file)
        {
            string name = Path.GetFileName(file.FileName);
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
            if (await App.PickSaveTarget(string.IsNullOrWhiteSpace(name) ? "attachment" : name) is not { Write: { } into } target) return;
            try
            {
                await AppView.WriteTo(into, file.Data.ToArray());
                App.Toast(W.Of("Panel_AttachmentSaved", target.Name));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["DocumentTools_Failed"] + " " + ex.Message);
            }
        }

        private static string Size(long bytes)
        {
            string[] units = ["B", "KB", "MB", "GB"];
            double size = bytes;
            int unit = 0;
            while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
            return size.ToString(unit == 0 ? "N0" : "N1", CultureInfo.CurrentCulture) + " " + units[unit];
        }
    }

    /// <summary>The desktop sidebar's Layers panel as a phone screen: each layer with a switch that shows or hides
    /// it in the document, one change at a time that Undo takes back. A locked layer cannot be switched.</summary>
    internal sealed class LayersPage : Page
    {
        private PdfOptionalContentInfo? _layers;
        private readonly StackPanel _list = new();

        internal LayersPage(AppView app) : base(app)
        {
            Fill();
            Child = Titled(W["Rail_Layers"], _list);
        }

        /// <summary>Done when the last switch is in the file.</summary>
        internal Task Changing { get; private set; } = Task.CompletedTask;

        internal PdfOptionalContentInfo? Layers => _layers;

        private void Fill()
        {
            var file = App.Reading!.File;
            _layers = null;
            try { _layers = PdfOptionalContentReader.Read(file.Document); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
            _list.Children.Clear();
            if (_layers is not { Groups.Count: > 0 } layers)
            {
                var none = K.Text(W["DocumentTools_NoLayers"], 15, "MutedTextBrush");
                none.Margin = new(0, 18, 0, 0);
                _list.Children.Add(none);
                return;
            }
            bool editable = Marks.CanEdit(file.Document);
            foreach (var group in layers.Groups)
            {
                bool on = layers.ViewVisibleGroupObjectNumbers.Contains(group.ObjectNumber);
                var toggle = K.Switch(on, group.Name, visible => Set(group, visible));
                toggle.IsEnabled = editable && !group.IsLocked;
                _list.Children.Add(Line(group.Name, W[group.IsLocked ? "Panel_LayerLocked" : "Panel_LayerToggle"], toggle));
            }
        }

        internal Task Set(PdfOptionalContentGroupInfo group, bool visible)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            Changing = Apply(viewer, group, visible);
            return Changing;
        }

        private async Task Apply(DocumentView viewer, PdfOptionalContentGroupInfo group, bool visible)
        {
            await viewer.Change(file => PdfOptionalContentEditor.SetInitialVisibility(file.Document, group.ObjectNumber, visible));
            Fill();
        }
    }

    /// <summary>App Settings, as on Windows and laid out as KillerNotes' phone settings: what a phone has of the
    /// desktop's, and Full screen, which only a phone has.</summary>
    internal sealed class SettingsPage : Page
    {
        /// <summary>Set to "1" when the warning before a page becomes a picture is turned off (desktop RotateWarnAck).</summary>
        internal const string RasterWarnOff = "RotateWarnAck";

        /// <summary>Set to "1" when opened documents are not remembered (desktop NoRecent).</summary>
        internal const string NoRecent = "NoRecent";

        internal SettingsPage(AppView app) : base(app) => Fill();

        private void Fill()
        {
            var all = new StackPanel();
            void Switch(string title, string? hint, bool on, Action<bool> changed) => all.Children.Add(Line(title, hint, K.Switch(on, title, changed)));

            all.Children.Add(Heading(W["Phone_Display"]));
            Switch(W["Phone_FullScreen"], W["Phone_FullScreenHint"], Options.Is("FullScreen"), on => { Options.Set("FullScreen", on); App.ApplyFullScreen(); });

            all.Children.Add(Heading(W["Settings_Behavior"]));
            Switch(W["Settings_RasterWarn"], null, !Options.Is(RasterWarnOff), on => Options.Set(RasterWarnOff, !on));

            all.Children.Add(Heading(W["Settings_Privacy"]));
            Switch(W["NoRecentSetting"], null, Options.Is(NoRecent), on =>
            {
                Options.Set(NoRecent, on);
                if (on) Recents.Clear();
            });

            var clear = K.Button(K.Text(W["ClearAllData"], 16, "WarnBrush", TextWrapping.NoWrap), W["ClearAllData"], () => _ = ClearAll(), 48);
            clear.Margin = new(0, 24, 0, 0);
            clear.Padding = new(16, 0);
            (clear.BorderBrush, clear.BorderThickness) = (K.P["WarnBrush"], new(1));
            all.Children.Add(clear);
            Child = Titled(W["Settings_Title"], all);
        }

        private async Task ClearAll()
        {
            // As on Windows: the settings and the downloaded OCR languages go, the PDFs stay.
            if (!await Dialogs.Ask(App, W["ClearAllData"], W["ClearDataConfirm"], "trash", W["ClearAllData"])) return;
            Settings.Clear();
            try { if (Directory.Exists(OcrLanguages.Folder(App.Host))) Directory.Delete(OcrLanguages.Folder(App.Host), recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); }
            App.Close(this);
            App.ApplyFullScreen();
            App.Restyle();
            App.Toast(W["St_DataCleared"]);
        }
    }
}
