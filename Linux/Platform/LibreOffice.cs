// The older binary .doc and .xls formats, which KillerPDF does not read itself, converted through LibreOffice as Windows converts
// them through Word or Excel. LibreOffice runs headless with a profile of its own, so it never opens a window, never touches the
// user's own LibreOffice settings, and works while the user has LibreOffice open.
using System.Diagnostics;
using KillerPDF.Services;

namespace KillerPDF;

internal static class LibreOffice
{
    /// <summary>The PDF LibreOffice makes of <paramref name="path"/>. Throws <see cref="OfficeNotInstalledException"/> when it is not installed.</summary>
    internal static byte[] ToPdf(string path, TimeSpan timeout)
    {
        bool spreadsheet = Path.GetExtension(path).StartsWith(".xl", StringComparison.OrdinalIgnoreCase);
        string module = spreadsheet ? "LibreOffice Calc" : "LibreOffice Writer";
        string program = Find() ?? throw new OfficeNotInstalledException(module);
        // Distributions split LibreOffice into packages, and soffice is there with only the core installed. Writer and Calc
        // are each one library beside it.
        string folder = Path.GetDirectoryName(new FileInfo(program).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? program)!;
        if (!File.Exists(Path.Combine(folder, spreadsheet ? "libsclo.so" : "libswlo.so"))) throw new OfficeNotInstalledException(module);
        string work = Directory.CreateTempSubdirectory("KillerPDF-convert-").FullName;
        try
        {
            // A copy under a plain name: LibreOffice names its output after the input, and some names it reads as options.
            string input = Path.Combine(work, "document" + Path.GetExtension(path).ToLowerInvariant());
            File.Copy(path, input);
            var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in new[] { "-env:UserInstallation=" + new Uri(Path.Combine(work, "profile")).AbsoluteUri,
                "--headless", "--norestore", "--nolockcheck", "--convert-to", "pdf", "--outdir", work, input })
                start.ArgumentList.Add(argument);
            using var office = Process.Start(start) ?? throw new OfficeNotInstalledException("LibreOffice");
            var output = office.StandardOutput.ReadToEndAsync();
            var error = office.StandardError.ReadToEndAsync();
            if (!office.WaitForExit(timeout))
            {
                try { office.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw new OfficeConversionTimeoutException(!spreadsheet);
            }
            string pdf = Path.ChangeExtension(input, ".pdf");
            if (office.ExitCode != 0 || !File.Exists(pdf))
                throw new IOException("LibreOffice did not produce a PDF. " + (error.Result + output.Result).Trim());
            return File.ReadAllBytes(pdf);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // soffice is the name every distribution's package and LibreOffice's own installs give it; libreoffice is a common link.
    private static string? Find()
    {
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Concat(["/usr/bin", "/usr/local/bin", "/opt/libreoffice/program", "/snap/bin"]);
        foreach (string folder in folders)
            foreach (string name in new[] { "soffice", "libreoffice" })
            {
                string candidate = Path.Combine(folder, name);
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }
}
