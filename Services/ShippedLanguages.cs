using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;

namespace KillerPDF.Services
{
    /// <summary>
    /// Which interface languages an app builds in, read from its own compiled resources. The language
    /// menu lists only these, so an app that ships fewer languages than the family enum names shows no
    /// row that would quietly leave it on English. A strings file compiles to strings/&lt;code&gt;.baml
    /// as a page or stays strings/&lt;code&gt;.xaml as a plain resource; either counts.
    /// </summary>
    internal static class ShippedLanguages
    {
        private static IReadOnlyCollection<string>? _own;

        /// <summary>True when the app ships the strings file <paramref name="file"/> (LocaleManager.FileFor).
        /// A null file is English, the base every app carries.</summary>
        internal static bool Ships(string? file) =>
            Contains(_own ??= ResourceNames(typeof(ShippedLanguages).Assembly), file);

        internal static bool Contains(IEnumerable<string> resourceNames, string? file)
        {
            if (file is null) return true;
            string stem = "strings/" + file.ToLowerInvariant();
            return resourceNames.Any(name => name == stem + ".baml" || name == stem + ".xaml");
        }

        /// <summary>The names in an assembly's WPF resource table, lowercased the way WPF stores them.</summary>
        internal static IReadOnlyCollection<string> ResourceNames(Assembly assembly)
        {
            string table = assembly.GetName().Name + ".g.resources";
            using Stream? stream = assembly.GetManifestResourceStream(table);
            if (stream is null) return Array.Empty<string>();
            using var reader = new ResourceReader(stream);
            var names = new List<string>();
            foreach (System.Collections.DictionaryEntry entry in reader)
                if (entry.Key is string name) names.Add(name.ToLowerInvariant());
            return names;
        }
    }
}
