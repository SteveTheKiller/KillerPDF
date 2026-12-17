using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>Fillable text fields made on a page, as the Windows Forms tool makes them: named answer_001
    /// and on, white with a red edge, one line or more by their height.</summary>
    internal static class Fields
    {
        internal static void Show(AppView app)
        {
            if (app.Reading == null) return;
            var w = app.Kit.W;
            string tooltip = w["FormField_AnswerTooltip"];
            string? made = null;
            var face = new Border { Background = Brushes.White, BorderBrush = Brushes.Red, BorderThickness = new(1.5) };
            app.Show(new PlacePage(app, w["KS_FormField"], face, 0, 0.5,
                (file, page, part) =>
                {
                    var (bytes, name) = Add(file, page, part, tooltip);
                    made = name;
                    return bytes;
                },
                start: new Rect(0.2, 0.2, 0.5, 0.05),
                said: () => made == null ? w["St_FormFieldCreateFailed"] : w.Of("St_FormFieldCreated", made)));
        }

        /// <summary>The first answer name no field of the document has.</summary>
        internal static string Name(PdfFile file)
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            for (int page = 0; page < file.Pages.Count; page++)
                foreach (var widget in PdfFormWidgetReader.ReadPage(file.Document, page))
                    if (!string.IsNullOrWhiteSpace(widget.FieldName)) taken.Add(widget.FieldName);
            int number = 1;
            string name;
            do name = $"answer_{number++:000}";
            while (taken.Contains(name));
            return name;
        }

        /// <summary>A field over a part of a page as it is shown.</summary>
        internal static (byte[] Bytes, string Name) Add(PdfFile file, int page, Rect part, string tooltip)
        {
            var box = Redacting.Area(file.Info[page], part);
            string name = Name(file);
            string number = name[(name.IndexOf('_') + 1)..].TrimStart('0');
            var style = new PdfFormFieldAppearanceStyle
            {
                BackgroundColor = new PdfRgbColor(1, 1, 1),
                BorderColor = new PdfRgbColor(1, 0, 0),
                TextColor = new PdfRgbColor(0, 0, 0),
                BorderWidth = 1,
            };
            // As tall as it is shown: a turned page's field is as tall as its shown height.
            double height = file.Info[page].Rotation is 90 or 270 ? box.Width : box.Height;
            byte[] bytes = new PdfIncrementalPageEditor(file.Document).AddTextField(
                page, name, box.Left, box.Bottom, box.Width, box.Height, fontSize: Math.Clamp(height * 0.5, 12, 24),
                options: new PdfTextFieldOptions { Multiline = height >= 32 },
                fieldMetadata: new PdfFormFieldMetadata { Tooltip = tooltip.Contains("{0}", StringComparison.Ordinal) ? tooltip.Replace("{0}", number, StringComparison.Ordinal) : tooltip + " " + number },
                appearanceStyle: style).Build();
            return (bytes, name);
        }
    }
}
