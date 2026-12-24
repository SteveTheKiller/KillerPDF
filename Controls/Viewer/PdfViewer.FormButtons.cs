using System.Windows;
using System.Windows.Controls;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    // Push buttons in a form. Nothing here runs when a file opens or a page is drawn: a button acts only when
    // somebody clicks it, presses Enter or Space on it, or a screen reader invokes it. Which actions are carried
    // out is in Services/FormButtons.cs, the same on every system.
    public partial class PdfViewer
    {
        private FormPushButton BuildFormPushButton(FormFieldInfo field, int pageIndex)
        {
            IReadOnlyList<PdfFormButtonStep> steps = EnsureEngineDocumentSession().ReadButtonSteps(pageIndex, field.AnnotationIndex);
            bool acts = !field.IsReadOnly && steps.Count > 0;
            // An address shows before it is opened, as a link's does.
            string? address = FormButtons.ToRun(steps)?.FirstOrDefault(step => step.Kind == PdfFormButtonStepKind.OpenUri)?.Uri;
            return new FormPushButton(acts ? () => PressFormButton(field, pageIndex, steps) : null)
            {
                FieldName = field.FieldName,
                Width = field.Cw,
                Height = field.Ch,
                ToolTip = !string.IsNullOrEmpty(address) ? address : string.IsNullOrEmpty(field.Label) ? null : field.Label,
                IsHitTestVisible = FormButtonsTakeThePointer,
            };
        }

        // The other tools draw on the page and reach it through a button, which the page itself paints.
        private bool FormButtonsTakeThePointer => _currentTool is EditTool.Select or EditTool.Pan or EditTool.FormField;

        private void PressFormButton(FormFieldInfo field, int pageIndex, IReadOnlyList<PdfFormButtonStep> steps)
        {
            if (_currentTool is not (EditTool.Select or EditTool.Pan) || _doc is null) return;
            if (FormButtons.ToRun(steps) is not { } run)
            {
                SetStatus(Loc("Str_FormButton_Unsupported"));
                return;
            }
            foreach (PdfFormButtonStep step in run)
            {
                if (step.Kind == PdfFormButtonStepKind.ResetForm) ResetFormFields(step.Fields, field.FieldName);
                // The same way as a link on the page, with its check of the address and its question.
                else if (step.Kind == PdfFormButtonStepKind.OpenUri) FollowLinkTarget(step.Uri);
                else if (FormButtons.PageAfter(step, pageIndex, _doc.PageCount) is int page) FollowLinkTarget(page);
            }
        }

        private void ResetFormFields(IReadOnlyList<string> names, string buttonName)
        {
            if (names.Count == 0) return;
            PdfEngineIntegration.FormEdits defaults = PdfEngineIntegration.FormDefaults(EnsureEngineDocumentSession().Document, names);
            PushUndo(new UndoEntry(UndoKind.FormValues, WasDirty: _isDirty,
                FormSnapshot: SnapshotFormValuesForPrint(), FormFields: [.. names]));
            PutFormValues(defaults, names, buttonName);
            MarkDirty(true);
            SetStatus(Loc("Str_FormButton_Reset"));
        }

        // Gives the named fields the values of a set and draws them again. Every other field keeps what it holds.
        private void PutFormValues(PdfEngineIntegration.FormEdits from, IReadOnlyList<string> names, string? buttonName = null)
        {
            bool hadFocus = AllPageCanvases().SelectMany(canvas => canvas.Children.OfType<FormPushButton>())
                .Any(button => button.IsKeyboardFocusWithin);
            FormButtons.Put(_formTextValues, from.TextValues, names);
            FormButtons.Put(_formChoiceValues, from.ChoiceValues, names);
            FormButtons.Put(_formMultiChoiceValues, from.MultiChoiceValues, names);
            FormButtons.Put(_formCheckValues, from.CheckBoxValues, names);
            FormButtons.Put(_formRadioValues, from.RadioValues, names);
            RenderAnnotationsOnAllVisiblePages();
            RecalculateFormFields();
            // The button was drawn again with its page, so somebody on the keyboard stays where they were.
            if (hadFocus && buttonName is not null)
                AllPageCanvases().SelectMany(canvas => canvas.Children.OfType<FormPushButton>())
                    .FirstOrDefault(button => button.FieldName == buttonName)?.Focus();
        }

        // A mark that lies on a button is picked up first, as one on a link is.
        private bool IsMarkOverFormButton(object source, Point position, int pageIndex)
        {
            if (_currentTool is not (EditTool.Select or EditTool.Pan)) return false;
            for (DependencyObject? at = source as DependencyObject; at is not null; at = GetAnyParent(at))
                if (at is FormPushButton)
                    return _annotations.TryGetValue(pageIndex, out var marks)
                        && marks.Any(mark => HitTestAnnotation(mark, position, out _));
            return false;
        }
    }
}
