using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>The desktop sidebar's Comments and measurements panel as a phone screen: the comments with their
    /// replies and the measurements, by page, with the desktop's All, Comments and Measurements filter. A tap on a
    /// comment offers Go to Page, Edit, Reply and Delete, as the desktop's comment editor does; a measurement goes to
    /// its page.</summary>
    internal sealed class CommentsPage : Page
    {
        internal enum Showing { All, Comments, Measurements }

        private IReadOnlyList<PdfCommentThread> _threads = [];
        private IReadOnlyList<PdfMeasurementAnnotationInfo> _measurements = [];
        private readonly StackPanel _list = new();
        private readonly WrapPanel _filter = Chips();

        internal CommentsPage(AppView app) : base(app)
        {
            _filter.Margin = new(0, 4, 0, 8);
            Load();
            Child = Titled(W["Rail_Comments"], _list, under: new Border { Child = _filter, Padding = new(18, 0) });
        }

        /// <summary>Done when the last change asked for is in the file and listed.</summary>
        internal Task Changing { get; private set; } = Task.CompletedTask;

        internal IReadOnlyList<PdfCommentThread> Threads => _threads;

        private void Load()
        {
            var file = App.Reading!.File;
            (_threads, _measurements) = ([], []);
            try
            {
                _threads = [.. Services.CommentParts.Join(PdfCommentReader.ReadThreads(file.Document)).Select(c => c.Thread)];
                _measurements = PdfMeasurementAnnotationReader.Read(file.Document);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
            // Measurements are comments too to the reader, so they are listed once, as measurements.
            var measured = _measurements.Select(m => (m.PageIndex, m.AnnotationIndex)).ToHashSet();
            _threads = [.. _threads.Where(t => Marks.IsMark(t.Comment) && !measured.Contains((t.Comment.PageIndex, t.Comment.AnnotationIndex)))];
            Fill();
        }

        internal Task Change(Func<PdfFile, byte[]?> change)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(change);
                Load();
            }
        }

        private void Choose(PdfCommentInfo c)
        {
            var choices = new List<(string, string?, bool, Action)> { (W["Comments_GoTo"], "page", false, () => Go(c.PageIndex)) };
            if (Marks.CanMark(App.Reading!.File.Document))
            {
                choices.Add((W["Ctx_Edit"], "draw", false, () => _ = MarkCards.Ask(App, MarkCards.Called(W, c.Subtype), W["Comments_Text"], c.Contents ?? "", true, 0,
                    text => { if (text != c.Contents) _ = Change(f => Marks.Comment(f, c, text.Trim())); })));
                if (!string.IsNullOrEmpty(c.Name))
                    choices.Add((W["Comments_Reply"], "comments", false, () => _ = MarkCards.Ask(App, W["Comments_Reply"], W["Comments_Text"], "", true, 0,
                        text => { if (text.Trim().Length > 0) _ = Change(f => Marks.Reply(f, c, text.Trim(), Marks.NameOnComments)); })));
                choices.Add((W["Ctx_BmDelete"], "trash", false, () => _ = Change(f => Marks.RemoveComment(f, c))));
            }
            Dialogs.List(App, MarkCards.Called(W, c.Subtype), choices);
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
                // Without an author the row says what kind of comment it is, once.
                string kind = MarkCards.Called(W, c.Subtype);
                string text = string.IsNullOrWhiteSpace(c.Contents) ? kind : Snippet(c.Contents);
                string? who = !string.IsNullOrWhiteSpace(c.Author) ? c.Author : text == kind ? null : kind;
                var row = K.Row(text, () => Choose(c), "comments", hint: who);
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
    /// A tap offers Save As, Rename and Remove, and the plus at the top attaches a file, as the desktop's attachment
    /// editor does. Nothing is opened or run.</summary>
    internal sealed class AttachmentsPage : Page
    {
        private IReadOnlyList<PdfAttachmentInfo> _files = [];
        private readonly StackPanel _list = new();

        internal AttachmentsPage(AppView app) : base(app)
        {
            Fill();
            var add = K.IconButton("plus", W["Attachment_Add"], () => Changing = Add(), 19);
            add.IsVisible = Marks.CanEdit(app.Reading!.File.Document);
            Child = Titled(W["Rail_Attachments"], _list, add);
        }

        internal IReadOnlyList<PdfAttachmentInfo> Files => _files;

        /// <summary>Done when the last change asked for is in the file and listed.</summary>
        internal Task Changing { get; private set; } = Task.CompletedTask;

        private void Fill()
        {
            _files = [];
            try { _files = PdfAttachmentReader.Read(App.Reading!.File.Document); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
            _list.Children.Clear();
            if (_files.Count == 0)
            {
                var none = K.Text(W["Attachment_None"], 15, "MutedTextBrush");
                none.Margin = new(0, 18, 0, 0);
                _list.Children.Add(none);
            }
            foreach (var file in _files)
            {
                string size = Size(file.Data.Length);
                string hint = string.IsNullOrWhiteSpace(file.Description) ? size : size + " · " + file.Description;
                _list.Children.Add(K.Row(file.FileName, () => Choose(file), "attach", hint: hint));
            }
        }

        private void Choose(PdfAttachmentInfo file)
        {
            var choices = new List<(string, string?, bool, Action)> { (W.Name("TT_SaveAs"), "saveas", false, () => Saving = Save(file)) };
            if (Marks.CanEdit(App.Reading!.File.Document) && file.AttachmentKey is { } key)
            {
                choices.Add((W["Ctx_BmRename"], "draw", false, () => _ = Rename(file, key)));
                choices.Add((W["Attachment_Remove"], "trash", false, () => Changing = Change(f =>
                    new PdfIncrementalPageEditor(f.Document).RemoveAttachmentByKey(key).Build())));
            }
            Dialogs.List(App, file.FileName, choices);
        }

        internal Task Change(Func<PdfFile, byte[]?> change)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(change);
                Fill();
            }
        }

        private async Task Rename(PdfAttachmentInfo file, string key)
        {
            string? name = await Dialogs.Line(App, W["Ctx_BmRename"], file.FileName, W["Btn_OK"], text =>
                text.Trim().Length == 0 || _files.Any(f => f.AttachmentKey != key && string.Equals(f.FileName, text.Trim(), StringComparison.OrdinalIgnoreCase))
                    ? W["Attachment_Invalid"] : null);
            if (name == null || name.Trim() == file.FileName) return;
            await Change(f => new PdfIncrementalPageEditor(f.Document).RenameAttachmentByKey(key, name.Trim()).Build());
        }

        internal Task Attach(string name, byte[] data) =>
            Change(f => new PdfIncrementalPageEditor(f.Document).AddAttachment(name, data, "application/octet-stream").Build());

        private async Task Add()
        {
            if (await App.PickAnyFile() is not { } picked) return;
            byte[] data;
            try
            {
                await using var stream = await picked.Read();
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                data = copy.ToArray();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Attachment_Failed"] + " " + ex.Message);
                return;
            }
            await Attach(picked.Name, data);
        }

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
                // A tap on the row renames or locks the layer, as the desktop's Edit layers does.
                _list.Children.Add(Line(group.Name, W[group.IsLocked ? "Panel_LayerLocked" : "Panel_LayerToggle"], toggle,
                    editable ? () => Choose(group) : null));
            }
        }

        private void Choose(PdfOptionalContentGroupInfo group) => Dialogs.List(App, group.Name,
        [
            (W["Ctx_BmRename"], "draw", false, () => _ = Rename(group)),
            (W["DocumentTools_LayerLocked"], group.IsLocked ? "lock" : "unlock", group.IsLocked, () => Lock(group, !group.IsLocked)),
        ]);

        internal Task Lock(PdfOptionalContentGroupInfo group, bool locked) =>
            Change(file => PdfOptionalContentEditor.SetLocked(file.Document, group.ObjectNumber, locked));

        internal Task Rename(PdfOptionalContentGroupInfo group, string name) =>
            Change(file => PdfOptionalContentEditor.RenameGroup(file.Document, group.ObjectNumber, name));

        private async Task Rename(PdfOptionalContentGroupInfo group)
        {
            string? name = await Dialogs.Line(App, W["DocumentTools_LayerName"], group.Name, W["Btn_OK"], text => text.Trim().Length == 0 ? W["DocumentTools_LayerName"] : null);
            if (name != null && name.Trim() != group.Name) await Rename(group, name.Trim());
        }

        private Task Change(Func<PdfFile, byte[]?> change)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(change);
                Fill();
            }
        }

        internal Task Set(PdfOptionalContentGroupInfo group, bool visible) =>
            Change(file => PdfOptionalContentEditor.SetInitialVisibility(file.Document, group.ObjectNumber, visible));
    }

    /// <summary>App Settings, as on Windows and laid out as KillerNotes' phone settings: what a phone has of the
    /// desktop's, and Full screen, which only a phone has.</summary>
    internal sealed class SettingsPage : Page
    {
        /// <summary>Set to "1" when the warning before a page becomes a picture is turned off (desktop RotateWarnAck).</summary>
        internal const string RasterWarnOff = "RotateWarnAck";

        /// <summary>Set to "1" when opened documents are not remembered (desktop NoRecent).</summary>
        internal const string NoRecent = "NoRecent";

        /// <summary>What Clear all Data is doing, to wait for.</summary>
        internal Task Clearing { get; private set; } = Task.CompletedTask;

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
                if (on) { Recents.Clear(); Views.Clear(); }
            });

            all.Children.Add(Heading(W["DocumentTools_Comments"]));
            all.Children.Add(Line(W["Settings_CommentName"], Marks.NameOnComments ?? W["Comments_NoAuthor"], null, () => Naming = AskName()));

            var clear = K.Button(K.Text(W["ClearAllData"], 16, "WarnBrush", TextWrapping.NoWrap), W["ClearAllData"], () => Clearing = ClearAll(), 48);
            clear.Margin = new(0, 24, 0, 0);
            clear.Padding = new(16, 0);
            (clear.BorderBrush, clear.BorderThickness) = (K.P["WarnBrush"], new(1));
            all.Children.Add(clear);
            Child = Titled(W["Settings_Title"], all);
        }

        /// <summary>The question about the name on new comments, to wait for.</summary>
        internal Task Naming { get; private set; } = Task.CompletedTask;

        // Left empty, new comments carry no name.
        private async Task AskName()
        {
            if (await Dialogs.Line(App, W["Settings_CommentName"], Marks.NameOnComments ?? "", W["Btn_Save"]) is not { } name) return;
            Settings.Set(Services.CommentName.OwnSetting, name);
            Fill();
        }

        private async Task ClearAll()
        {
            // As on Windows: the settings and the downloaded OCR languages go, the PDFs stay.
            if (!await Dialogs.Ask(App, W["ClearAllData"], W["ClearDataConfirm"], "trash", W["ClearAllData"])) return;
            Settings.Clear();
            // Which certificate file was picked is a setting, so without this the key would stay with nothing to find it by.
            try { File.Delete(SignPage.KeptIn(App.Host)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); }
            try { if (Directory.Exists(OcrLanguages.Folder(App.Host))) Directory.Delete(OcrLanguages.Folder(App.Host), recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); }
            App.Close(this);
            App.ApplyFullScreen();
            App.Restyle();
            App.Toast(W["St_DataCleared"]);
        }
    }
}
