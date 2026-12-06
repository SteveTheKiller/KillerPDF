using System.Globalization;
using System.IO;
using System.Text.Json;

namespace KillerPDF.Services
{
    // The text stamp library (#542), kept like the signature library: a damaged file is moved aside instead of
    // overwritten, the last good copy stays as a .bak, and every write goes through one atomic replace.
    internal sealed class TextStampStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        private readonly string _dir;
        private readonly string _file;

        public TextStampStore() : this(AppDataPaths.UserRoot, AppDataPaths.TextStampsFile) { }

        internal TextStampStore(string dir, string file)
        {
            _dir = dir;
            _file = file;
        }

        public TextStampLibrary Library { get; private set; } = new();

        /// <summary>The path a damaged library was moved aside to by the last <see cref="Load"/>, or null.</summary>
        public string? PreservedDamagedFile { get; private set; }

        private static readonly Lazy<TextStampStore> SharedStore = new(() => new TextStampStore());

        /// <summary>
        /// The one library every window edits. A store per window read the file once each, so the later save of
        /// one window wrote its stale copy over the stamps another window had added (BF-B03).
        /// </summary>
        internal static TextStampStore Shared => SharedStore.Value;

        private bool _loaded;

        /// <summary>Reads the library the first time only; true on that first read, so a damaged file is reported once.</summary>
        public bool EnsureLoaded()
        {
            if (_loaded) return false;
            Load();
            _loaded = true;
            return true;
        }

        public void Load()
        {
            PreservedDamagedFile = null;
            Library = new TextStampLibrary();
            if (!File.Exists(_file)) return;
            try
            {
                var library = JsonSerializer.Deserialize<TextStampLibrary>(File.ReadAllText(_file))
                    ?? throw new JsonException("The text stamp library must be an object.");
                if (!IsUsable(library)) throw new JsonException("The text stamp library contains an invalid entry.");
                Library = library;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                try
                {
                    string aside = _file + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                    File.Copy(_file, aside, overwrite: false);
                    PreservedDamagedFile = aside;
                }
                catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
                {
                    PreservedDamagedFile = _file;
                }
            }
        }

        private static bool IsUsable(TextStampLibrary library)
        {
            if (library.Variables is null || library.Templates is null) return false;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (TextStampVariable? variable in library.Variables)
                if (variable is null || !TextStampTokens.IsValidVariableName(variable.Name) || !names.Add(variable.Name)
                    || variable.Values is null || variable.Values.Any(value => value is null) || variable.Default is null)
                    return false;
            return library.Templates.All(template => template is not null && template.Id is { Length: > 0 }
                && template.Name is not null && template.Text is not null && template.FontName is not null
                && double.IsFinite(template.FontSize) && template.FontSize is >= 4 and <= 200);
        }

        /// <summary>Writes the library; false when it could not be saved, with the in-memory library unchanged.</summary>
        public bool Persist()
        {
            try
            {
                if (PreservedDamagedFile == _file) return false;
                Directory.CreateDirectory(_dir);
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(Library, JsonOptions);
                if (File.Exists(_file) && PreservedDamagedFile is null)
                    File.Copy(_file, _file + ".bak", overwrite: true);
                AtomicFileOutput.Write(_file, json);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return false;
            }
        }
    }
}
