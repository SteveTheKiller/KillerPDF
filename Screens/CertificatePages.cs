using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using KillerPDF.Services.Signing;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's certificate catalog: the certificates KillerPDF checks signatures against, kept in the
    /// app's own folder. A tap shows one, and offers trust, distrust and remove for those KillerPDF keeps.</summary>
    internal sealed class CertificatesPage : Page
    {
        private readonly CertificateCatalog _catalog;
        private readonly StackPanel _list = new();
        private readonly TextBox _search;

        internal CertificatesPage(AppView app) : base(app)
        {
            _catalog = Catalog(app);
            _search = K.Box(W["CertCatalog_Search"]);
            AutomationProperties.SetName(_search, W["CertCatalog_Search"]);
            _search.TextChanged += (_, _) => Fill();
            Fill();
            Child = Titled(W["CertCatalog_Title"], new StackPanel { Children = { K.Field(_search), _list } }, K.Act("plus", W["CertCatalog_Import"], () => _ = Import()));
        }

        internal static CertificateCatalog Catalog(AppView app) => new(app.Host.DataFolder);

        internal IReadOnlyList<CertificateCatalogEntry> Entries { get; private set; } = [];
        internal Task Changing { get; private set; } = Task.CompletedTask;

        private void Fill()
        {
            _list.Children.Clear();
            // A phone has no Windows store; the tests run on Windows, so it is never asked for.
            try { Entries = _catalog.Read(includeWindows: false); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                Entries = [];
                _list.Children.Add(K.Text(Describe(ex), 14, "WarnBrush"));
                return;
            }
            // As the desktop searches: the subject, the issuer, or the fingerprint without its separators.
            string search = (_search.Text ?? "").Trim();
            string print = string.Concat(search.Where(c => !char.IsWhiteSpace(c) && c != ':' && c != '-'));
            var shown = Entries.Where(e => search.Length == 0 || e.Subject.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || e.Issuer.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || print.Length > 0 && e.Fingerprint.Contains(print, StringComparison.OrdinalIgnoreCase)).ToList();
            if (shown.Count == 0)
            {
                var empty = K.Text(W["CertCatalog_Empty"], 15, "MutedTextBrush");
                empty.Margin = new(0, 16);
                _list.Children.Add(empty);
                return;
            }
            foreach (var entry in shown)
                _list.Children.Add(Line(entry.Subject.Length == 0 ? entry.Fingerprint : entry.Subject, Source(entry.Source) + " · " + Status(entry), null, () => Open(entry)));
        }

        private void Open(CertificateCatalogEntry entry)
        {
            var more = new List<Control>();
            if (!entry.IsReadOnly)
            {
                if (entry.IsTrustedRoot) more.Add(K.Act("x", W["CertCatalog_Untrust"], () => { App.Close(App.Front!); Changing = Trust(entry, false); }, "PrimaryBrush", words: true));
                else if (entry.IsCertificateAuthority) more.Add(K.Act("tick", W["CertCatalog_Trust"], () => { App.Close(App.Front!); Changing = Ask(entry); }, "PrimaryBrush", words: true));
                more.Add(K.Act("trash", W["Protect_Remove"], () => { App.Close(App.Front!); Changing = Remove(entry); }, "WarnBrush", words: true));
            }
            App.Show(new ReportPage(App, entry.Subject.Length == 0 ? entry.Fingerprint : entry.Subject, Details(entry), more.Count == 0 ? null : Stack(more)));
        }

        private static StackPanel Stack(IEnumerable<Control> controls)
        {
            var stack = new StackPanel { Spacing = 4, Margin = new(0, 12, 0, 0) };
            stack.Children.AddRange(controls);
            return stack;
        }

        private async Task Ask(CertificateCatalogEntry entry)
        {
            if (await Dialogs.Ask(App, W["CertCatalog_Trust"], string.Format(CultureInfo.CurrentCulture, W["CertCatalog_TrustPrompt"], entry.Subject), "tick", W["CertCatalog_Trust"]))
                await Trust(entry, true);
        }

        internal Task Trust(CertificateCatalogEntry entry, bool trusted) => Update(() => _catalog.SetTrusted(entry.Fingerprint, trusted));

        private async Task Remove(CertificateCatalogEntry entry)
        {
            if (await Dialogs.Ask(App, W["Protect_Remove"], string.Format(CultureInfo.CurrentCulture, W["CertCatalog_RemovePrompt"], entry.Subject), "trash", W["Protect_Remove"]))
                await Update(() => _catalog.Remove(entry.Fingerprint));
        }

        private async Task Import()
        {
            if (await ToolCards.Read(App) is not { } file) return;
            await Import(file.Name, file.Bytes);
        }

        /// <summary>Takes a certificate file in. The catalog reads files, so it goes there by way of the cache.</summary>
        internal Task Import(string name, byte[] bytes)
        {
            int added = 0;
            return Update(() =>
            {
                string folder = Path.Combine(Path.GetTempPath(), "killerpdf-certificates");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + Path.GetExtension(name));
                try
                {
                    File.WriteAllBytes(path, bytes);
                    added = _catalog.Import(path);
                }
                finally { File.Delete(path); }
            }, () => string.Format(CultureInfo.CurrentCulture, W["CertCatalog_Imported"], added));
        }

        private async Task Update(Action update, Func<string>? done = null)
        {
            try { await Task.Run(update); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["CertCatalog_Error"] + " " + Describe(ex));
                return;
            }
            Fill();
            if (done != null) App.Toast(done());
        }

        private string Describe(Exception ex) => CertificateCatalog.ProblemOf(ex) is { } problem
            ? problem switch
            {
                CertificateCatalogProblem.WrongFileType => W["CertCatalog_WrongFileType"],
                CertificateCatalogProblem.NotACertificate => W["CertCatalog_NotACertificate"],
                CertificateCatalogProblem.PrivateKey => W["CertCatalog_PrivateKey"],
                CertificateCatalogProblem.TooLarge => W["CertCatalog_TooLarge"],
                CertificateCatalogProblem.CatalogFull => string.Format(CultureInfo.CurrentCulture, W["CertCatalog_Full"], CertificateCatalog.MaximumCertificates),
                _ => string.Format(CultureInfo.CurrentCulture, W["CertCatalog_Damaged"], _catalog.CatalogPath),
            }
            : ex.Message;

        // As the desktop's catalog shows them.
        private string Details(CertificateCatalogEntry entry)
        {
            var text = new StringBuilder();
            void Add(string key, string value) => text.AppendLine(W[key] + ":").AppendLine(value).AppendLine();
            Add("CertCatalog_Subject", entry.Subject);
            Add("CertCatalog_Issuer", entry.Issuer);
            Add("CertCatalog_Type", W[entry.IsCertificateAuthority ? "CertCatalog_CA" : "CertCatalog_Leaf"]);
            Add("CertCatalog_ValidFrom", entry.NotBefore.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
            Add("CertCatalog_ValidUntil", entry.NotAfter.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
            Add("CertCatalog_Fingerprint", entry.Fingerprint);
            Add("CertCatalog_Source", Source(entry.Source));
            Add("CertCatalog_Status", Status(entry));
            if (entry.IsReadOnly) text.AppendLine(W["CertCatalog_ReadOnly"]);
            return text.ToString().TrimEnd();
        }

        private string Status(CertificateCatalogEntry entry)
        {
            string status = W[entry.IsTrustedRoot ? "CertCatalog_Trusted" : "CertCatalog_Untrusted"];
            var now = DateTime.UtcNow;
            if (entry.NotAfter.ToUniversalTime() < now) status += ", " + W["CertCatalog_Expired"];
            else if (entry.NotBefore.ToUniversalTime() > now) status += ", " + W["CertCatalog_NotYetValid"];
            return status;
        }

        private string Source(CertificateCatalogSource source) => W[source switch
        {
            CertificateCatalogSource.WindowsCurrentUserRoot => "CertCatalog_WindowsUserRoots",
            CertificateCatalogSource.WindowsLocalMachineRoot => "CertCatalog_WindowsMachineRoots",
            CertificateCatalogSource.WindowsCurrentUserIntermediate => "CertCatalog_WindowsUserIntermediates",
            CertificateCatalogSource.WindowsLocalMachineIntermediate => "CertCatalog_WindowsMachineIntermediates",
            _ => "CertCatalog_Local",
        }];
    }

    /// <summary>The desktop's Measurements report: each measurement by page, its kind, value and scale, to copy
    /// or save as CSV or JSON.</summary>
    internal sealed class MeasurementsPage : Page
    {
        internal MeasurementsPage(AppView app) : base(app)
        {
            string name = ToolCards.Stem(app);
            Results = Read(app.Reading!.File.Document, name, app.Kit.W);
            Text = Report(Results);
            var body = new StackPanel
            {
                Children = { new SelectableTextBlock { Text = Text, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = K.P["TextBrush"] as IBrush, Margin = new(0, 8, 0, 0) } },
            };
            if (Results.Count > 0)
            {
                var csv = K.Act("export", W["MeasureReport_SaveCsv"], () => _ = Save("csv"), "PrimaryBrush", words: true);
                var json = K.Act("export", W["MeasureReport_SaveJson"], () => _ = Save("json"), "PrimaryBrush", words: true);
                body.Children.Add(new StackPanel { Spacing = 4, Margin = new(0, 12, 0, 0), Children = { csv, json } });
            }
            Child = Titled(W["MeasureReport_Title"], body);
        }

        internal IReadOnlyList<PdfMeasurementResult> Results { get; }
        internal string Text { get; }

        internal Task<bool> Save(string kind) => ToolCards.Write(App, ToolCards.Stem(App) + "-measurements." + kind,
            Encoding.UTF8.GetBytes(kind == "csv" ? PdfMeasurementReport.ToCsv(Results) : PdfMeasurementReport.ToJson(Results)));

        // The phone writes every measurement into the file, with its label, so they are read back from there.
        internal static IReadOnlyList<PdfMeasurementResult> Read(PdfDocument document, string name, Words w)
        {
            var results = new List<PdfMeasurementResult>();
            foreach (var m in PdfMeasurementAnnotationReader.Read(document).OrderBy(m => m.PageIndex))
            {
                bool angle = m.Kind == PdfMeasurementKind.Angle;
                double perPoint = m.Profile?.UnitsPerPoint ?? 1;
                string unit = m.Profile?.UnitSymbol ?? "pt";
                results.Add(new PdfMeasurementResult
                {
                    Document = name,
                    PageIndex = m.PageIndex,
                    Kind = w[m.Kind switch
                    {
                        PdfMeasurementKind.Perimeter => "Measure_Perimeter",
                        PdfMeasurementKind.Area => "Measure_Area",
                        PdfMeasurementKind.Angle => "Measure_Angle",
                        _ => "Measure_Distance",
                    }],
                    Label = m.Contents,
                    Value = Value(m, perPoint),
                    Unit = angle ? "deg" : m.Kind == PdfMeasurementKind.Area ? "sq " + unit : unit,
                    Profile = angle ? "-" : m.Profile?.Name ?? "-",
                    UnitsPerPoint = angle ? null : perPoint,
                    Points = m.Points,
                });
            }
            return results;
        }

        private static double Value(PdfMeasurementAnnotationInfo m, double perPoint)
        {
            var p = m.Points;
            double Length(int a, int b) => Math.Sqrt(Math.Pow(p[a].X - p[b].X, 2) + Math.Pow(p[a].Y - p[b].Y, 2));
            switch (m.Kind)
            {
                case PdfMeasurementKind.Angle when p.Count >= 3:
                    double first = Math.Atan2(p[0].Y - p[1].Y, p[0].X - p[1].X), second = Math.Atan2(p[2].Y - p[1].Y, p[2].X - p[1].X);
                    double degrees = Math.Abs((first - second) * 180 / Math.PI) % 360;
                    return degrees > 180 ? 360 - degrees : degrees;
                case PdfMeasurementKind.Area when p.Count >= 3:
                    double twice = 0;
                    for (int i = 0; i < p.Count; i++) twice += p[i].X * p[(i + 1) % p.Count].Y - p[(i + 1) % p.Count].X * p[i].Y;
                    return Math.Abs(twice) / 2 * perPoint * perPoint;
                default:
                    double sum = 0;
                    for (int i = 1; i < p.Count; i++) sum += Length(i - 1, i);
                    if (m.Closed && p.Count > 2) sum += Length(p.Count - 1, 0);
                    return sum * perPoint;
            }
        }

        // As the desktop's report reads as text.
        private string Report(IReadOnlyList<PdfMeasurementResult> results)
        {
            if (results.Count == 0) return W["MeasureReport_None"];
            var text = new StringBuilder();
            text.AppendLine(string.Format(CultureInfo.CurrentCulture, W["MeasureReport_Count"], results.Count));
            foreach (var page in results.GroupBy(r => r.PageIndex))
            {
                text.AppendLine();
                text.AppendLine(string.Format(CultureInfo.CurrentCulture, W["MeasureReport_Page"], page.Key + 1));
                foreach (var result in page)
                {
                    text.Append(result.Kind).Append("   ").Append(result.Label ?? "");
                    if (result.Profile != "-") text.Append("   ").Append(result.Profile);
                    text.AppendLine();
                }
            }
            return text.ToString().TrimEnd();
        }
    }
}
