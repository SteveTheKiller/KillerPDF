using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KillerPDF.Services.Signing
{
    /// <summary>A visible signature's look, kept to sign with again. It holds the text with its placeholders and
    /// never a signer's name, reason or certificate. The handwritten signature stays in the app's own signatures and
    /// is only named here.</summary>
    internal sealed class SavedLook
    {
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public double FontSize { get; set; } = 10;
        public double Width { get; set; } = 240;
        public double Height { get; set; } = 84;
        public string? SignatureId { get; set; }

        internal bool IsUsable => !string.IsNullOrWhiteSpace(Name) && Text is not null
            && double.IsFinite(FontSize) && FontSize is >= SignatureFace.MinFontSize and <= SignatureFace.MaxFontSize
            && double.IsFinite(Width) && Width >= SignatureFace.MinWidth && double.IsFinite(Height) && Height >= SignatureFace.MinHeight;
    }

    /// <summary>The saved looks, in one file beside the app's saved signatures.</summary>
    internal sealed class SignatureLooks(string file)
    {
        /// <summary>The file's name in the app's data folder, the same on every system.</summary>
        internal const string FileName = "signature-looks.json";

        internal IReadOnlyList<SavedLook> All()
        {
            try
            {
                if (!File.Exists(file)) return [];
                var all = JsonSerializer.Deserialize(File.ReadAllText(file), SignatureLooksJson.Default.ListSavedLook) ?? [];
                return [.. all.Where(look => look is { IsUsable: true })];
            }
            // Looks that can't be read are no reason to keep somebody from signing.
            catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { return []; }
        }

        /// <summary>Keeps a look. One with the same name is replaced.</summary>
        internal void Save(SavedLook look) => Write([.. All().Where(other => !Same(other.Name, look.Name)).Append(look)
            .OrderBy(other => other.Name, StringComparer.CurrentCultureIgnoreCase)]);

        internal void Delete(string name) => Write([.. All().Where(look => !Same(look.Name, name))]);

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

        private void Write(List<SavedLook> looks)
        {
            if (Path.GetDirectoryName(file) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            string part = file + ".part";
            File.WriteAllText(part, JsonSerializer.Serialize(looks, SignatureLooksJson.Default.ListSavedLook));
            File.Move(part, file, overwrite: true);
        }
    }

    // Written ahead of time, so a trimmed phone build reads and writes it without reflection.
    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(List<SavedLook>))]
    internal sealed partial class SignatureLooksJson : JsonSerializerContext;
}
