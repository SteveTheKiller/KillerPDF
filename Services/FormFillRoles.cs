using System.Text.RegularExpressions;

namespace KillerPDF.Services
{
    /// <summary>What a fillable field asks for in guided signing.</summary>
    internal enum FormFillRole { None, Signature, Initials, Date }

    internal static class FormFillRoles
    {
        /// <summary>The role a text field's name gives it. The name is matched on whole words, so labels like
        /// "Computer Assigned" (contains the letters "sign") or "candidate"/"update" (contain "date") are not
        /// mistaken for sign/date zones.</summary>
        internal static FormFillRole OfName(string? fieldName)
        {
            string n = (fieldName ?? string.Empty).ToLowerInvariant();
            bool Word(string pattern) => Regex.IsMatch(n, pattern);

            if (Word(@"\binitials?\b")) return FormFillRole.Initials;
            if (Word(@"\b(signature|signed|sign)\b")) return FormFillRole.Signature;
            if (Word(@"\bdated?\b")) return FormFillRole.Date;
            return FormFillRole.None;
        }
    }
}
