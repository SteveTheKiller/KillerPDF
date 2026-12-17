using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>The cards that ask for what a mark or a field says, and the one that changes a mark that is
    /// already on the page. Touching beside a card or Back calls it off, as Cancel does.</summary>
    internal static class MarkCards
    {
        /// <summary>A box for text on a card, with Cancel and OK. Done with what was typed, unless it was
        /// called off or left empty.</summary>
        internal static Task Ask(AppView app, string title, string name, string text, bool lines, int most, Action<string> done, params Control[] more)
        {
            var k = app.Kit;
            var finished = new TaskCompletionSource();
            var box = k.Box("");
            (box.Text, box.AcceptsReturn, box.TextWrapping) = (text, lines, lines ? TextWrapping.Wrap : TextWrapping.NoWrap);
            if (most > 0) box.MaxLength = most;
            if (lines) (box.MinHeight, box.MaxHeight, box.VerticalContentAlignment) = (90, 180, VerticalAlignment.Top);
            AutomationProperties.SetName(box, name);
            TextInputOptions.SetMultiline(box, lines);
            string? answer = null;
            Dialog dialog = null!;
            void Accept()
            {
                answer = box.Text ?? "";
                app.Close(dialog);
            }
            if (!lines) box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { e.Handled = true; Accept(); } };
            var content = new StackPanel { Children = { k.Field(box) } };
            content.Children.Add(Dialogs.Answers([.. more, Dialogs.Cancel(app, () => app.Close(dialog)), k.Act("tick", k.W["Btn_OK"], Accept)]));
            dialog = Dialogs.Custom(app, title, content, closed: () =>
            {
                if (answer != null && (answer.Trim().Length > 0 || text.Length > 0)) done(answer);
                finished.TrySetResult();
            });
            box.CaretIndex = box.Text?.Length ?? 0;
            Kit.Focus(box);
            return finished.Task;
        }

        /// <summary>The text of a new comment.</summary>
        internal static Task Note(AppView app, Action<string> done) =>
            Ask(app, MarkBar.Called(app.Kit.W, Tool.Note), app.Kit.W["Comments_Text"], "", true, 0, text => { if (text.Trim().Length > 0) done(text.Trim()); });

        /// <summary>The words of a new text box.</summary>
        internal static Task Words(AppView app, Action<string> done) =>
            Ask(app, MarkBar.Called(app.Kit.W, Tool.TextBox), app.Kit.W["Annot_TextBox"], "", true, 0, text => { if (text.Trim().Length > 0) done(text.TrimEnd()); });

        /// <summary>What a text field holds. Its name in the file is what it is called, unless it has a
        /// description for people.</summary>
        /// <param name="delete">Takes the field out of the document, where it can be changed; otherwise null.</param>
        internal static Task Field(AppView app, PdfFormWidgetInfo field, Action<string> done, Action? delete = null)
        {
            string name = field.Tooltip.Length > 0 ? field.Tooltip : field.FieldName;
            bool lines = (field.Flags & (1 << 12)) != 0;
            var k = app.Kit;
            var remove = delete == null ? null : k.Act("trash", k.W["Ctx_BmDelete"], () =>
            {
                if (app.Front is Dialog open) app.Close(open);
                delete();
            }, "MutedTextBrush");
            return Ask(app, name, name, field.Value, lines, field.MaximumLength, value => { if (value != field.Value) done(value); }, remove == null ? [] : [remove]);
        }

        /// <summary>One of a choice field's choices.</summary>
        internal static void Choice(AppView app, PdfFormWidgetInfo field, Action<string> done)
        {
            string name = field.Tooltip.Length > 0 ? field.Tooltip : field.FieldName;
            Dialogs.List(app, name, field.Options.Select(o => (o.DisplayValue.Length > 0 ? o.DisplayValue : o.ExportValue, (string?)null, o.ExportValue == field.Value,
                (Action)(() => { if (o.ExportValue != field.Value) done(o.ExportValue); }))));
        }

        /// <summary>A mark that is on the page: what it says, and Delete.</summary>
        internal static void Mark(AppView app, PdfCommentInfo mark, Action<string> said, Action delete)
        {
            var k = app.Kit;
            // The card is the one in front when its button is pressed.
            var remove = k.Act("trash", k.W["Ctx_BmDelete"], () =>
            {
                if (app.Front is Dialog open) app.Close(open);
                delete();
            }, "MutedTextBrush");
            _ = Ask(app, Called(k.W, mark.Subtype), k.W["Comments_Text"], mark.Contents, true, 0, text => { if (text != mark.Contents) said(text.Trim()); }, remove);
        }

        /// <summary>What the desktop calls a kind of mark.</summary>
        internal static string Called(Words w, string subtype) => subtype switch
        {
            "Ink" => MarkBar.Called(w, Tool.Draw),
            "Highlight" => MarkBar.Called(w, Tool.Highlight),
            "Underline" => MarkBar.Called(w, Tool.Underline),
            "StrikeOut" => MarkBar.Called(w, Tool.Strike),
            "Line" => MarkBar.Called(w, Tool.Line),
            "Square" => MarkBar.Called(w, Tool.Box),
            "Circle" => MarkBar.Called(w, Tool.Ellipse),
            "FreeText" => MarkBar.Called(w, Tool.TextBox),
            "Text" => MarkBar.Called(w, Tool.Note),
            _ => w["Annot_Item"],
        };
    }
}
