using System.Globalization;
using System.Text;
using Avalonia;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>A total in a form follows the fields it adds up, as on the desktop, in the same change.</summary>
    public sealed class FormTotalTests
    {
        // One letter page. From the top: fields "a" and "b", then "total", which adds them up.
        private static byte[] Sum()
        {
            string field(string name, int bottom, string more = "") =>
                $"<< /Type /Annot /Subtype /Widget /P 3 0 R /FT /Tx /T ({name}) /V () /DA (/Helv 12 Tf 0 g) /Rect [72 {bottom} 372 {bottom + 40}] /F 4{more} >>";
            string[] objects =
            [
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 5 0 R 6 0 R] /CO [6 0 R] /DA (/Helv 12 Tf 0 g) /DR << /Font << /Helv 7 0 R >> >> >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 612 792] >>",
                "<< /Type /Page /Parent 2 0 R /Resources << >> /Annots [4 0 R 5 0 R 6 0 R] >>",
                field("a", 650),
                field("b", 560),
                field("total", 470, " /AA << /C << /S /JavaScript /JS (AFSimple_Calculate\\(\"SUM\", new Array\\(\"a\", \"b\"\\)\\);) >> >>"),
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            ];
            var file = new StringBuilder("%PDF-1.7\n");
            var offsets = new List<int>();
            for (int i = 0; i < objects.Length; i++)
            {
                offsets.Add(file.Length);
                file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }
            int xref = file.Length;
            file.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
            foreach (int offset in offsets) file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
            file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return Encoding.Latin1.GetBytes(file.ToString());
        }

        private static Point On(Phone phone, double bottom) => phone.At(phone.App.Viewer!.Slots[0], 200 / 612.0, 1 - (bottom + 20) / 792.0);

        private static string Value(Phone phone, string name) =>
            PdfFormWidgetReader.ReadPage(phone.App.Reading!.File.Document, 0).Single(w => w.FieldName == name).Value;

        private static async Task Type(Phone phone, string name, double bottom, string text)
        {
            phone.TapAt(On(phone, bottom));
            ((Avalonia.Controls.TextBox)phone.Find(name)).Text = text;
            phone.Tap(phone.App.Kit.W["Btn_OK"]);
            await phone.App.Viewer!.Marking;
            await phone.Done();
        }

        [Fact]
        public Task ATotalFollowsItsFieldsAndUndoTakesBothBack() => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Sum.pdf", Sum(), "key-sum").Picked);
            await Type(phone, "a", 650, "2");
            Assert.Equal("2", Value(phone, "total"));
            await Type(phone, "b", 560, "3");
            Assert.Equal("5", Value(phone, "total"));
            phone.App.Viewer!.Undo();
            await phone.App.Viewer!.Marking;
            await phone.Done();
            Assert.Equal("", Value(phone, "b"));
            Assert.Equal("2", Value(phone, "total"));
        });
    }
}
