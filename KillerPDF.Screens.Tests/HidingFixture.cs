using System.Globalization;
using System.Text;

namespace KillerPDF.Screens.Tests
{
    /// <summary>A page of words with another word in every place a file can hide one.</summary>
    internal static class HidingFixture
    {
        internal static readonly string[] Words =
            ["SECRETCOMMENT", "SECRETATTACHED", "SECRETFIELD", "SECRETLAYER", "SECRETSCRIPT", "SECRETLINK", "SECRETBOOKMARK", "SECRETNAME", "SECRETTITLE"];

        internal static byte[] Build(string bookmark = "SECRETBOOKMARK") => Raw(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 6 0 R /OpenAction 13 0 R /AcroForm << /Fields [9 0 R] /DR << /Font << /F1 5 0 R >> >> /DA (/F1 12 Tf 0 g) >> "
                + "/OCProperties << /OCGs [12 0 R] /D << /OFF [12 0 R] /Order [12 0 R] >> >> "
                + "/Names << /EmbeddedFiles << /Names [(a.txt) 10 0 R] >> /JavaScript << /Names [(run) 13 0 R] >> /Dests << /Names [(SECRETNAME) [3 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Annots [8 0 R 9 0 R 14 0 R] "
                + "/Resources << /Font << /F1 5 0 R >> /Properties << /L1 12 0 R >> >> >>",
            Stream("BT /F1 18 Tf 72 700 Td (Call Jordan today) Tj ET BT /F1 18 Tf 72 640 Td (These words stay) Tj ET /OC /L1 BDC BT /F1 18 Tf 72 580 Td (SECRETLAYER) Tj ET EMC"),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /Outlines /First 7 0 R /Last 7 0 R /Count 1 >>",
            $"<< /Title ({bookmark}) /Parent 6 0 R /Dest [3 0 R /Fit] >>",
            "<< /Type /Annot /Subtype /Text /Rect [500 700 520 720] /Contents (SECRETCOMMENT) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (note) /V (SECRETFIELD) /DA (/F1 12 Tf 0 g) /Rect [72 500 272 520] /P 3 0 R /F 4 >>",
            "<< /Type /Filespec /F (a.txt) /UF (a.txt) /EF << /F 11 0 R >> >>",
            Stream("SECRETATTACHED", "/Type /EmbeddedFile "),
            "<< /Type /OCG /Name (Layer) >>",
            "<< /S /JavaScript /JS (app.alert('SECRETSCRIPT')) >>",
            "<< /Type /Annot /Subtype /Link /Rect [72 440 172 460] /A << /S /URI /URI (https://example.com/SECRETLINK) >> >>",
            "<< /Title (SECRETTITLE) >>");

        internal static string Stream(string data, string more = "") => $"<< {more}/Length {data.Length} >>\nstream\n{data}\nendstream";

        /// <summary>A file of the objects given, numbered from 1. The first is the catalog, and the last the document information.</summary>
        internal static byte[] Raw(params string[] objects)
        {
            var pdf = new StringBuilder("%PDF-1.7\n");
            var offsets = new List<int>();
            for (int i = 0; i < objects.Length; i++)
            {
                offsets.Add(pdf.Length);
                pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }
            int start = pdf.Length;
            pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
            foreach (int offset in offsets) pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
            pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /Info {objects.Length} 0 R >>\nstartxref\n{start}\n%%EOF\n");
            return Encoding.Latin1.GetBytes(pdf.ToString());
        }
    }
}
