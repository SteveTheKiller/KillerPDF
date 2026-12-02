using KillerPDF.Shell;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPDF.Services;
using KillerPDF.Controls;

namespace KillerPDF
{
    /// <summary>
    /// KillerPDF's own print dialog with a working preview. WPF's built-in PrintDialog
    /// reports "This app doesn't support print preview", so we render the rasterized
    /// pages ourselves, expose printer / orientation / copies / page-range settings,
    /// and drive the spooler via a non-UI PrintDialog when the user clicks Print.
    /// </summary>
    internal sealed partial class PrintPreviewWindow : Window
    {
        private readonly BitmapSource?[] _pages;   // filled lazily as pages render in the background
        private readonly int[] _rasterW;
        private readonly int[] _rasterH;
        private readonly double[] _pageDipW;   // true physical page size in DIPs (for exact scaling)
        private readonly double[] _pageDipH;
        private readonly string  _renderPath;  // annotation-burned source PDF, re-read to rasterize at 300 DPI on print
        private readonly double  _printDpi;    // 300, or 150 for a PDF whose owner allows only low quality printing
        private readonly string? _cleanupPath; // temp flattened file owned by this window; deleted on close

        private int _loadedCount;              // pages rendered so far
        private bool _isLoading = true;        // true until every page has rendered
        private Button _printBtn = null!;      // disabled while pages are still loading
        // Set while a job is rasterizing and spooling. The print scrim blocks the mouse but takes no
        // keyboard focus, so a keystroke in the Pages box (or an arrow key in a combo) still re-runs
        // UpdatePreview mid-job; without this it would re-enable Print and Enter (IsDefault) would
        // spool a second copy behind the scrim. Only the failure path clears it - success closes.
        private bool _printing;
        private readonly CancellationTokenSource _printCancellation = new();
        public volatile bool Canceled;        // set on close so the background render stops

        private readonly List<PrintQueue> _queues = [];
        private PrintQueue? _queue;
        // Process-local only: Windows defaults are used again after the application exits.
        private sealed record SessionPrintSettings(string? Printer, bool Duplex, int Binding,
            int Color, int Orientation, int Paper, int Source, int Position, int Margins,
            int PagesPerSheet, int Scale, string ScalePercent, string Copies, int Subset,
            bool Reverse, int ColorHandling, int ColorProfile, int ColorIntent, bool ColorBpc,
            PrintTicket? DriverTicket);
        private static SessionPrintSettings? _sessionPrintSettings;
        private ComboBox _positionCombo = null!, _marginsCombo = null!, _nupCombo = null!, _scaleCombo = null!;
        private CheckBox _reverseCheck = null!;
        private LocalPrintServer? _server;   // kept alive: queues reference their server
        private bool _landscape;
        private int _previewIndex;
        // Page position on the sheet: 0 = left/top, 1 = center, 2 = right/bottom.
        private int _alignH = 1;
        private int _alignV = 1;
        // Scale mode: 0 = fit to page, 1 = actual size (100%), 2 = custom percentage.
        private int _scaleMode = 0;
        private double _customPct = 100;
        private TextBox _scaleBox = null!;
        private double _marginPx;            // extra inset inside the printable area (DIPs)
        private int _nUp = 1;                // pages per sheet (1, 2, 4, 6, 9)
        private bool _duplex;                // two-sided printing (when the printer supports it)
        private bool _duplexShort;           // flip on short edge instead of long edge
        private bool _documentDuplex;        // driver advertises document-level duplex instead of job-level
        private CheckBox _duplexCheck = null!;
        private ComboBox _flipCombo = null!;     // long-edge / short-edge binding; only meaningful while duplex is on
        private ComboBox _subsetCombo = null!;   // all / odd only / even only (#134, manual duplex)
        private bool _reverse;               // last page first - trays hate this, people love it
        private HashSet<int> _shownPages = [];   // source pages on the sheet the preview shows
        private bool _grayscale;             // send the job as grayscale/B&W rather than color

        // Color-managed printing (#520): when KillerPDF manages colors, every page is converted to
        // the chosen RGB printer profile before it reaches the driver, and the preview shows the
        // profile's prediction of the print. Null while the printer manages colors.
        private bool _appManagesColor;
        private string? _colorProfileSha;
        private KillerPdf.Engine.Authoring.PdfRenderingIntent _colorIntent =
            KillerPdf.Engine.Authoring.PdfRenderingIntent.RelativeColorimetric;
        private bool _colorBpc = true;
        private KillerPdf.Engine.ColorManagement.PdfColorProfile? _colorProfile;
        private KillerPdf.Engine.ColorManagement.PdfPrinterColorConversion? _printerColor;
        private readonly List<ProofProfileEntry> _rgbPrinterProfiles = [];
        private readonly List<KillerPdf.Engine.Authoring.PdfRenderingIntent> _intentChoices = [];
        private ComboBox _handlingCombo = null!;
        private ComboBox _colorProfileCombo = null!;
        private ComboBox _intentCombo = null!;
        private CheckBox _bpcCheck = null!;
        private TextBlock _colorNote = null!;
        private bool _driverConfirmsNoColor;
        private bool _updatingColorControls;
        // Proofed preview pages, kept per page until the page or the conversion changes.
        private readonly Dictionary<int, (BitmapSource Page, KillerPdf.Engine.ColorManagement.PdfPrinterColorConversion Color,
            BitmapSource Proof)> _proofedPages = [];

        // Immutable copy of every layout choice used while composing a print job. The progress
        // scrim blocks the mouse but deliberately does not steal keyboard focus, so controls can
        // still receive keys while the 300-DPI pages are rendering. A job must not observe those
        // changes halfway through (especially N-up, which controls the page-loop increment).
        // PrinterColor is the color-managed conversion; ProofColor is true for the preview, which
        // shows the profile's prediction, and false for the job, whose pages are already converted.
        private readonly record struct PrintLayout(
            bool Landscape, int AlignH, int AlignV, int ScaleMode, double CustomPct,
            double MarginPx, int NUp, bool Duplex, bool Grayscale, bool DuplexShort, bool Reverse,
            KillerPdf.Engine.ColorManagement.PdfPrinterColorConversion? PrinterColor = null, bool ProofColor = false);

        private PrintLayout CurrentLayout() => new(
            _landscape, _alignH, _alignV, _scaleMode, _customPct, _marginPx,
            _nUp, _duplex, _grayscale, _duplexShort, _reverse,
            _grayscale ? null : _printerColor, ProofColor: true);

        // Printable area in DIPs for the currently selected printer + orientation.
        private double _areaW = 816;   // Letter portrait fallback (8.5in * 96)
        private double _areaH = 1056;  // (11in * 96)

        private readonly Grid _previewHost = new();
        private FrameworkElement _previewColumn = null!;
        // 1 / 2 / Book, from the title-bar switch. Spreads pair printed sheets.
        private PreviewLayout _layout;
        private readonly List<FrameworkElement> _shownSheets = [];
        private readonly Dictionary<PreviewLayout, RadioButton> _layoutButtons = [];
        private readonly TextBlock _pageLabel = new();
        private readonly TextBlock _renderLabel = new();   // "Rendering X / Y" line shown above the page nav
        private IReadOnlyList<int> _incompletePages = [];   // pages that print as shown, named after loading
        // The warning follows the Pages box at once, but is announced only once the range settles.
        private readonly System.Windows.Threading.DispatcherTimer _announceWarning = new() { Interval = TimeSpan.FromMilliseconds(600) };
        private Button _previousPage = null!;
        private Button _nextPage = null!;
        private ComboBox _printerCombo = null!;
        // #186: manual paper pick. Index 0 = "Match document" (the automatic MediaSizeForDocument
        // behavior); the rest are the driver's supported sizes, repopulated on printer change.
        private ComboBox _paperCombo = null!;
        private readonly System.Collections.Generic.List<PageMediaSize> _paperSizes = [];
        private PageMediaSize? _paperOverride;
        // #186 follow-up (adeit): paper SOURCE. Index 0 = printer default (ticket untouched);
        // the rest are the driver's reported input bins. WPF's InputBin enum is coarse - named
        // trays would need raw PrintTicket XML, which is not worth the driver roulette.
        private ComboBox _sourceCombo = null!;
        private readonly System.Collections.Generic.List<InputBin> _sourceBins = [];
        private InputBin? _sourceOverride;
        // Settings chosen in the printer driver's own dialog (finishing, named trays, secure
        // print and the rest). When set, a job starts from this ticket instead of the printer's
        // defaults. Cleared when the printer changes.
        private PrintTicket? _driverTicket;
        private ComboBox _orientCombo = null!;
        private ComboBox _colorCombo = null!;
        private TextBox _copiesBox = null!;
        private TextBox _pagesBox = null!;
        private Grid _rootGrid = null!;   // body host; the print-progress scrim is layered here

        /// <summary>Number of pages sent to the printer (set when the user prints).</summary>
        public int PrintedPageCount { get; private set; }

        public PrintPreviewWindow(Window? owner, int pageCount, double[] pageDipW, double[] pageDipH,
                                  int currentPageIndex, string renderPath, string? cleanupPath,
                                  double printDpi = PrintPermission.FullDpi)
        {
            _printDpi = printDpi;
            // Pages render lazily on a background thread (fed in via SetRenderedPage), so the
            // window opens instantly and shows a spinner instead of blocking on large files.
            _pages   = new BitmapSource?[pageCount];
            _rasterW = new int[pageCount];
            _rasterH = new int[pageCount];
            _pageDipW = pageDipW;
            _pageDipH = pageDipH;
            _landscape = PrintOrientationPolicy.IsLandscape(pageDipW, pageDipH, currentPageIndex);
            _renderPath  = renderPath;
            _cleanupPath = cleanupPath;

            // The name rides after the hyphen in code, so no translation can bring a colon back.
            Title  = "KillerPDF - " + S("Str_Ctx_Print");
            DialogFrame.Configure(this, owner, resizable: true);
            UseLayoutRounding = true;
            _layout = InitialLayout(owner);
            // The current page opens on the spread that holds it (every page is selected at open).
            _previewIndex = Math.Max(0, Math.Min(currentPageIndex, pageCount - 1));

            // Reuse the main window's themed scrollbar (per-theme thumb) for this dialog's scrollers.
            if (owner?.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) is Style sbStyle)
                Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = sbStyle;
            BuildUi();
            LoadPrinters();
            UpdateDuplexAvailability();
            RestoreSessionPrintSettings();
            Closed += (_, _) => SaveSessionPrintSettings();
            RefreshArea();
            UpdatePreview();
            // Opens exactly as tall as the open options and the buttons, wide enough for the
            // pages to fill that height, at the size it was last left at otherwise.
            DialogFrame.EnablePageSizing(this, "Print", _previewColumn, fittedExtraWidth: FittedExtraWidth);
            Loaded += (_, _) => _printerCombo.Focus();
        }

        // The preview opens as the document is read: a two-page view shows spreads (Book when the
        // viewer's book layout is on), anything else one sheet. The choice stays in this window.
        private static PreviewLayout InitialLayout(Window? owner)
        {
            try
            {
                if (owner is MainWindow main && main.ActiveViewer is { } viewer)
                {
                    ViewMode mode = viewer.CaptureComparisonViewStateExt().View;
                    return PreviewSpreads.FromViewer(
                        mode is ViewMode.TwoPage or ViewMode.TwoPageContinuous, PdfViewer.BookMode);
                }
            }
            catch { /* no viewer state: one sheet */ }
            return PreviewLayout.Single;
        }

        // The width beyond the minimum that lets the preview's pages fill its height.
        private double FittedExtraWidth()
        {
            double frameH = _previewHost.ActualHeight, frameW = _previewHost.ActualWidth;
            if (frameH <= 0 || _areaW <= 0) return 0;
            int pages = _layout == PreviewLayout.Single ? 1 : 2;
            return PreviewSpreads.FrameWidthFor(frameH, _areaH / _areaW, pages) - frameW;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            Canceled = true;
            _printCancellation.Cancel();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            Canceled = true;   // stop any in-flight background page rendering
            _announceWarning.Stop();
            base.OnClosed(e);
            _printCancellation.Dispose();
            try { _server?.Dispose(); } catch { }
            // We own the flattened temp (kept alive so Print could re-rasterize at 300 DPI); clean it up.
            if (_cleanupPath != null) try { System.IO.File.Delete(_cleanupPath); } catch { }
        }

        // Brush, NOT SolidColorBrush: gradient themes (98SE's title bar, and any theme free to
        // define a surface as a gradient) made the old hard cast throw InvalidCastException the
        // moment the print preview opened.
        private static Brush R(string key)
            => Application.Current.Resources[key] as Brush ?? Brushes.Transparent;

        // For the one place that needs a raw COLOR (the busy-scrim veil): gradients fall back to
        // their first stop.
        private static Color RColor(string key) => Application.Current.Resources[key] switch
        {
            SolidColorBrush s => s.Color,
            LinearGradientBrush { GradientStops.Count: > 0 } g => g.GradientStops[0].Color,
            _ => Colors.Transparent,
        };

        private static string S(string key)
            => Application.Current.TryFindResource(key) as string ?? key;

        // Wires a TextBox as a positive-integer field: digits only, clamped to [min,max], steppable with
        // the Up/Down arrow keys and the mouse wheel. Returns get/set so a spinner can drive the same value.
        private static (Func<int> Get, Action<int> Set) NumericField(TextBox box, int min, int max)
        {
            int Get() => int.TryParse(box.Text?.Trim(), out int n) ? Math.Min(Math.Max(n, min), max) : min;
            void Set(int n)
            {
                n = Math.Min(Math.Max(n, min), max);
                box.Text = n.ToString();
                box.CaretIndex = box.Text.Length;
            }
            box.PreviewTextInput += (_, ev) => ev.Handled = !ev.Text.All(char.IsDigit);
            DataObject.AddPastingHandler(box, (_, ev) =>
            {
                if (ev.DataObject.GetData(typeof(string)) is string s && !s.All(char.IsDigit))
                    ev.CancelCommand();
            });
            box.PreviewKeyDown += (_, ev) =>
            {
                if (ev.Key == Key.Up)   { Set(Get() + 1); ev.Handled = true; }
                if (ev.Key == Key.Down) { Set(Get() - 1); ev.Handled = true; }
            };
            box.PreviewMouseWheel += (_, ev) => { Set(Get() + (ev.Delta > 0 ? 1 : -1)); ev.Handled = true; };
            box.LostFocus += (_, _) => Set(Get());
            return (Get, Set);
        }

        // Two stacked up/down stepper buttons (each half the field height) bound to the given get/set, sized to
        // sit flush against the right edge of a field inside a DockPanel/StackPanel row.
        private static Grid BuildStepper(Func<int> get, Action<int> set)
        {
            var g = new Grid { Width = 18, Margin = new Thickness(-1, 0, 0, 0) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var stepTemplate = BuildStepperTemplate();
            System.Windows.Controls.Primitives.RepeatButton Step(string glyph, int delta, int row)
            {
                var b = new System.Windows.Controls.Primitives.RepeatButton
                {
                    Content         = glyph,
                    Padding         = new Thickness(0),
                    FontSize        = 7,
                    Foreground      = R("TextBrush"),
                    Background      = R("ComboButtonBrush"),
                    BorderBrush     = R("ButtonEdgeBrush"),
                    BorderThickness = new Thickness(1),
                    Cursor          = Cursors.Hand,
                    Focusable       = false,
                    OverridesDefaultStyle = true,
                    Template        = stepTemplate
                };
                b.Click += (_, _) => set(get() + delta);
                Grid.SetRow(b, row);
                return b;
            }
            g.Children.Add(Step("▲", +1, 0));
            g.Children.Add(Step("▼", -1, 1));
            return g;
        }

        // The stock RepeatButton template paints a white system spinner regardless of the active
        // palette. This template uses the same guaranteed combo-face and button-bevel resources as
        // the rest of the app; the bevel resources are zero-width outside classic themes.
        private static ControlTemplate BuildStepperTemplate()
        {
            var grid = new FrameworkElementFactory(typeof(Grid));
            var face = new FrameworkElementFactory(typeof(Border)) { Name = "face" };
            face.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            face.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            face.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            face.SetValue(Border.CornerRadiusProperty, UiKit.RadControl);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            face.AppendChild(content);
            grid.AppendChild(face);

            var light = new FrameworkElementFactory(typeof(Border)) { Name = "light" };
            light.SetResourceReference(Border.BorderBrushProperty, "BevelLightBrush");
            light.SetResourceReference(Border.BorderThicknessProperty, "ButtonBevelLightThickness");
            grid.AppendChild(light);
            var dark = new FrameworkElementFactory(typeof(Border)) { Name = "dark" };
            dark.SetResourceReference(Border.BorderBrushProperty, "BevelDarkBrush");
            dark.SetResourceReference(Border.BorderThicknessProperty, "ButtonBevelDarkThickness");
            grid.AppendChild(dark);

            var template = new ControlTemplate(typeof(System.Windows.Controls.Primitives.RepeatButton)) { VisualTree = grid };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, R("ComboButtonHoverBrush"), "face"));
            template.Triggers.Add(hover);
            var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BorderBrushProperty, R("BevelDarkBrush"), "light"));
            pressed.Setters.Add(new Setter(Border.BorderBrushProperty, R("BevelLightBrush"), "dark"));
            template.Triggers.Add(pressed);
            return template;
        }

        // Pulls a named Style from the owning MainWindow so this dialog reuses the
        // app's themed ComboBox / chrome-close-button styling verbatim.
        private Style? FindOwnerStyle(string key) => Owner?.TryFindResource(key) as Style;

        private void ApplyComboStyle(ComboBox combo)
        {
            // Every page-window control is 26 high.
            combo.Height = PageWindowLayout.ControlHeight;
            if (FindOwnerStyle("DarkComboBox") is Style s)
            {
                combo.Style = s;
            }
            else
            {
                combo.Foreground  = R("TextBrush");
                combo.BorderBrush = R("CardBorderBrush");
                combo.Background  = R("ComboFieldBrush");
            }
        }

        // Builds a film-grain overlay matching the main window's texture and per-theme
        // opacity, or null if the owner hasn't generated a grain tile yet.
        private Border? MakeGrainLayer()
        {
            if ((Owner as MainWindow)?.GrainTextureSource is not ImageSource grain) return null;
            double op = Application.Current.TryFindResource("GrainOpacity") is double g ? g : 0.30;
            return new Border
            {
                IsHitTestVisible = false,
                Opacity          = op,
                Background = new ImageBrush(grain)
                {
                    TileMode      = TileMode.Tile,
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport      = new Rect(0, 0, 256, 256),
                    Stretch       = Stretch.None
                }
            };
        }

        // Raster-pixels -> DIP scale factor for a page under the current scale mode.
        // Fit shrinks the page to the printable area; actual/custom use the true physical size.
        private double ScaleFor(int idx, double areaW, double areaH, int[] rw, int[] rh, PrintLayout layout)
        {
            double actual = _pageDipW[idx] / Math.Max(1, rw[idx]);
            return layout.ScaleMode switch
            {
                1 => actual,
                2 => actual * (layout.CustomPct / 100.0),
                3 => PrintJobTicket.ShrinkOversized(actual, Math.Min(areaW / rw[idx], areaH / rh[idx])),
                _ => Math.Min(areaW / rw[idx], areaH / rh[idx])
            };
        }

        // Space between N-up cells, in DIPs.
        private const double NupGap = 6;

        // The page's printed size on an aw x ah sheet: the scale mode inside the margins for 1-up,
        // its grid cell for N-up. The print raster is sized from this (#481), and a 1-up page whose
        // orientation differs from the sheet's turns to fill it under Fit to page (#482).
        private PrintPagePlacement.Placement PlacementFor(int idx, double aw, double ah, PrintLayout layout)
        {
            double m = layout.MarginPx;
            if (layout.NUp <= 1)
                return PrintPagePlacement.Place(_pageDipW[idx], _pageDipH[idx], aw - 2 * m, ah - 2 * m,
                    layout.ScaleMode, layout.CustomPct, autoRotate: true);
            var (cols, rows) = NupGrid(layout);
            return PrintPagePlacement.Place(_pageDipW[idx], _pageDipH[idx],
                Math.Max(1, (aw - 2 * m) / cols - NupGap), Math.Max(1, (ah - 2 * m) / rows - NupGap),
                PrintPagePlacement.FitToPage, 100, autoRotate: false);
        }

        // Page offset within the printable area for the current alignment selection.
        private static double OffsetH(double areaW, double imgW, PrintLayout layout)
            => layout.AlignH == 0 ? 0 : layout.AlignH == 2 ? areaW - imgW : (areaW - imgW) / 2;
        private static double OffsetV(double areaH, double imgH, PrintLayout layout)
            => layout.AlignV == 0 ? 0 : layout.AlignV == 2 ? areaH - imgH : (areaH - imgH) / 2;

        // Column/row grid for the current pages-per-sheet count, oriented to the sheet.
        private static (int cols, int rows) NupGrid(PrintLayout layout) => layout.NUp switch
        {
            2 => layout.Landscape ? (2, 1) : (1, 2),
            4 => (2, 2),
            6 => layout.Landscape ? (3, 2) : (2, 3),
            9 => (3, 3),
            _ => (1, 1)
        };

        // The page indices the preview walks AND the Print button sends - whatever range is typed in the
        // Pages box (blank = every page; a range that matches no page = empty, which the preview and the
        // print guard both surface). Driving the preview off this keeps it showing exactly the pages that
        // will print (type "6" -> preview page 6).
        private List<int> SelectedIndices()
        {
            var list = ParseRange(_pagesBox.Text, _pages.Length);
            // Odd/even subset (#134): filters by 1-based page NUMBER on top of the typed range,
            // so "print odds, flip the stack, print evens" works like Word's manual duplex.
            // The preview follows, since everything drives off this list.
            int subset = _subsetCombo?.SelectedIndex ?? 0;
            if (subset != 0)
            {
                var filtered = new List<int>(list.Count);
                foreach (var i in list)
                    if ((i % 2 == 0) == (subset == 1)) filtered.Add(i);   // 0-based even index = odd page number
                list = filtered;
            }
            return list;
        }

        // The sheets the preview shows and the job prints. Reverse applies after the subset and
        // flips whole sheets, so "odds reversed" reads 99, 97, 95, ... and N-up stays readable.
        private List<List<int>> SelectedSheets() => PrintJobTicket.Sheets(SelectedIndices(), _nUp, _reverse);

        private int SheetCount() => _pages.Length == 0 ? 0 : (SelectedIndices().Count + _nUp - 1) / _nUp;

        // Builds one sheet (aw x ah DIPs, white) holding the given source pages. 1-up honors the
        // scale mode + alignment + margin; N-up fits each page into its grid cell. Shared by the
        // preview and the print path so what you see is what prints.
        private Grid ComposeSheet(System.Collections.Generic.List<int> idxs, double aw, double ah,
                                  BitmapSource?[] pages, int[] rw, int[] rh)
            => ComposeSheet(idxs, aw, ah, pages, rw, rh, CurrentLayout());

        private Grid ComposeSheet(System.Collections.Generic.List<int> idxs, double aw, double ah,
                                  BitmapSource?[] pages, int[] rw, int[] rh, PrintLayout layout)
        {
            var sheet = new Grid
            {
                Width = aw, Height = ah, Background = Brushes.White, ClipToBounds = true,
                UseLayoutRounding = true, SnapsToDevicePixels = true
            };
            var canvas = new Canvas();
            double m = layout.MarginPx;

            if (layout.NUp <= 1)
            {
                if (idxs.Count > 0)
                {
                    int idx = idxs[0];
                    double s = ScaleFor(idx, aw - 2 * m, ah - 2 * m, rw, rh, layout);
                    double iw = rw[idx] * s, ih = rh[idx] * s;
                    // A landscape page on a portrait sheet (or the reverse) turns to fill it (#482).
                    PrintPagePlacement.Placement placement = PlacementFor(idx, aw, ah, layout);
                    if (placement.Rotated) (iw, ih) = (placement.Width, placement.Height);
                    // Snap to the printable area when the page is within a pixel of filling it, so the
                    // white sheet doesn't peek through as a 1px hairline at the page edge (float seam).
                    (iw, ih) = PageWindowLayout.PrintedImageBox(iw, ih, aw - 2 * m, ah - 2 * m);
                    BitmapSource source = SheetSource(idx, pages, layout);
                    if (placement.Rotated) source = PrintPagePlacement.Turn(source);
                    var img = new Image { Source = source, Width = iw, Height = ih };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    Canvas.SetLeft(img, m + OffsetH(aw - 2 * m, iw, layout));
                    Canvas.SetTop(img, m + OffsetV(ah - 2 * m, ih, layout));
                    canvas.Children.Add(img);
                }
            }
            else
            {
                var (cols, rows) = NupGrid(layout);
                const double gap = NupGap;
                double cellW = (aw - 2 * m) / cols, cellH = (ah - 2 * m) / rows;
                for (int i = 0; i < idxs.Count && i < cols * rows; i++)
                {
                    int idx = idxs[i];
                    int row = i / cols, col = i % cols;
                    double availW = Math.Max(1, cellW - gap), availH = Math.Max(1, cellH - gap);
                    double s = Math.Min(availW / rw[idx], availH / rh[idx]);
                    double iw = rw[idx] * s, ih = rh[idx] * s;
                    BitmapSource source = SheetSource(idx, pages, layout);
                    var img = new Image { Source = source, Width = iw, Height = ih };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    Canvas.SetLeft(img, m + col * cellW + (cellW - iw) / 2);
                    Canvas.SetTop(img, m + row * cellH + (cellH - ih) / 2);
                    canvas.Children.Add(img);
                }
            }

            sheet.Children.Add(canvas);
            return sheet;
        }

        // The bitmap a sheet draws for one page: grayscale for black and white, the printer
        // profile's prediction in a color-managed preview, otherwise the page as rendered.
        private BitmapSource SheetSource(int idx, BitmapSource?[] pages, PrintLayout layout)
        {
            BitmapSource page = pages[idx]!;
            if (layout.Grayscale) return PrintColorConverter.CreateGrayscaleBitmap(page);
            if (layout.PrinterColor is not { } color || !layout.ProofColor) return page;
            // Only the preview proofs, on the UI thread, so the cache needs no lock.
            if (_proofedPages.TryGetValue(idx, out var cached)
                && ReferenceEquals(cached.Page, page) && ReferenceEquals(cached.Color, color))
                return cached.Proof;
            BitmapSource proof;
            try { proof = PrintColorConverter.CreateProofBitmap(page, color); }
            catch (NotSupportedException) { return page; }
            _proofedPages[idx] = (page, color, proof);
            return proof;
        }

        // #520: asks the driver, the same way the job will, whether it takes the request to skip its
        // own color management. Only a driver that offers the option and keeps it after validation
        // counts as confirmed; anything else keeps the warning to turn it off by hand.
        private void UpdateDriverColorConfirmation()
        {
            bool confirmed = false;
            try
            {
                if (_queue is not null)
                {
                    PrintTicket current = _driverTicket?.Clone() ?? _queue.UserPrintTicket ?? _queue.DefaultPrintTicket;
                    PrintTicket asked = PrintJobTicket.WithoutDriverColorManagement(current);
                    PrintTicket validated = _queue.MergeAndValidatePrintTicket(current, asked).ValidatedPrintTicket;
                    using var xml = _queue.GetPrintCapabilitiesAsXml();
                    confirmed = PrintJobTicket.ConfirmsNoColorManagement(xml, validated);
                }
            }
            catch { /* driver cannot answer: treat as unconfirmed */ }
            _driverConfirmsNoColor = confirmed;
            if (_colorNote is not null) UpdateColorControls();
        }

        // Enables the two-sided checkbox only when the selected printer reports duplex support.
        private void UpdateDuplexAvailability()
        {
            bool ok = false;
            _documentDuplex = false;
            try
            {
                var caps = _queue?.GetPrintCapabilities();
                ok = caps?.DuplexingCapability?.Contains(Duplexing.TwoSidedLongEdge) == true;
                if (!ok && _queue is not null)
                {
                    using var xml = _queue.GetPrintCapabilitiesAsXml();
                    _documentDuplex = PrintJobTicket.SupportsDocumentDuplex(xml);
                    ok = _documentDuplex;
                }
            }
            catch { /* capability query not supported: leave disabled */ }

            if (_duplexCheck is null) return;
            _duplexCheck.IsEnabled = ok;
            if (!ok) { _duplexCheck.IsChecked = false; _duplex = false; }
            _duplexCheck.Opacity = ok ? 1.0 : 0.4;
            _duplexCheck.ToolTip = ok ? null : S("Str_Print_NoTwoSidedSupport");
            UpdateFlipAvailability();
        }

        // The binding side only means something on a two-sided job, so the picker follows the checkbox.
        private void UpdateFlipAvailability()
        {
            if (_flipCombo is null) return;
            _flipCombo.IsEnabled = _duplexCheck.IsEnabled && _duplex;
            _flipCombo.Opacity = _flipCombo.IsEnabled ? 1.0 : 0.4;
        }

        // ---- UI construction -------------------------------------------------

        private void BuildUi()
        {
            // Print Preview used to rebuild the dialog frame, title bar, bevels and clipping here.
            // That private shell drifted from every other dialog. Keep only its body and put it in
            // the canonical shared frame.
            // The page-window family layout with the options on the LEFT: Print is a different
            // kind of tool from the editing windows (Steve, 2026-11-08). Every group opens, and
            // the window is exactly as tall as they are plus the buttons.
            var options = BuildOptions(out FrameworkElement footer);
            _previewColumn = BuildPreviewColumn();
            int columns = SystemParameters.WorkArea.Width < 820 ? 1 : 2;
            // Body orders Tab as the options, the footer, then the preview's page arrows.
            var body = PageWindowLayout.Body(options, footer, _previewColumn, out _, columns, optionsLeft: true);

            _rootGrid = new Grid();
            _rootGrid.Children.Add(body);
            Content = DialogFrame.Frame(this, Owner, Title,
                () => { DialogResult = false; Close(); }, _rootGrid, titleAccessory: BuildLayoutSwitch());
        }

        // A labelled cell of the two-column grid; a spanning cell takes the whole row.
        private static StackPanel Cell(TwoColumnPanel grid, string label, UIElement control, bool span = false)
        {
            var cell = PageWindowLayout.Labeled(label, control);
            if (span) TwoColumnPanel.SetSpan(cell, true);
            grid.Children.Add(cell);
            return cell;
        }

        private StackPanel BuildOptions(out FrameworkElement footer)
        {
            // Essentials: no header, always open. PRINTER, PAGES TO PRINT and OUTPUT dissolve here.
            var essentials = new TwoColumnPanel();
            var paperGrid = new TwoColumnPanel();
            var layoutGrid = new TwoColumnPanel();

            var printerCombo = new ComboBox();
            ApplyComboStyle(printerCombo);
            printerCombo.SelectionChanged += (s, _) =>
            {
                int i = ((ComboBox)s).SelectedIndex;
                if (i >= 0 && i < _queues.Count)
                {
                    _queue = _queues[i];
                    _driverTicket = null;                              // and its own settings dialog
                    if (_paperCombo != null) PopulatePaperSizes();     // new driver, new paper list
                    if (_sourceCombo != null) PopulatePaperSources();  // and new input bins
                    RefreshArea(); UpdateDuplexAvailability(); UpdateDriverColorConfirmation(); UpdatePreview();
                }
            };
            _printerCombo = printerCombo;
            System.Windows.Automation.AutomationProperties.SetName(printerCombo, S("Str_Print_Printer"));

            // The driver's own dialog reaches what this window has no control for: finishing,
            // named trays, secure print, and quality panels. A 26 square "..." docked right.
            var properties = MakeButton("…", false);
            properties.Width = PageWindowLayout.ControlHeight;
            properties.Height = PageWindowLayout.ControlHeight;
            properties.Padding = new Thickness(0);
            properties.Margin = new Thickness(4, 0, 0, 0);
            properties.ToolTip = S("Str_Print_Properties");
            System.Windows.Automation.AutomationProperties.SetName(properties, S("Str_Print_Properties"));
            properties.Click += (_, _) => ShowPrinterProperties();
            // The combo fills, the button sits right of it, and Tab reaches them in that order.
            var printerRow = new Grid();
            printerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            printerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(properties, 1);
            printerRow.Children.Add(printerCombo);
            printerRow.Children.Add(properties);
            Cell(essentials, S("Str_Print_Printer"), printerRow, span: true);

            // #186: paper size. "Match document" keeps the automatic pick; anything else
            // overrides both the preview sheet and the spooled ticket.
            var paper = new ComboBox();
            ApplyComboStyle(paper);
            _paperCombo = paper;
            PopulatePaperSizes();
            paper.SelectionChanged += (s, _) =>
            {
                int i = ((ComboBox)s).SelectedIndex;
                _paperOverride = i > 0 && i - 1 < _paperSizes.Count ? _paperSizes[i - 1] : null;
                RefreshArea();
                UpdatePreview();
            };
            System.Windows.Automation.AutomationProperties.SetName(paper, S("Str_Print_Paper"));
            Cell(paperGrid, S("Str_Print_Paper"), paper);

            // Paper source (adeit's #186 follow-up). Default leaves the ticket alone.
            var source = new ComboBox();
            ApplyComboStyle(source);
            _sourceCombo = source;
            PopulatePaperSources();
            source.SelectionChanged += (s, _) =>
            {
                int i = ((ComboBox)s).SelectedIndex;
                _sourceOverride = i > 0 && i - 1 < _sourceBins.Count ? _sourceBins[i - 1] : null;
            };
            System.Windows.Automation.AutomationProperties.SetName(source, S("Str_Print_Source"));
            Cell(paperGrid, S("Str_Print_Source"), source);

            // Pages to print: the typed range plus the odd/even subset (#134) that Word-style
            // manual duplex lives in - print the odds, flip the stack, print the evens.
            _pagesBox = UiKit.Field();
            _pagesBox.Text = "";
            _pagesBox.Height = PageWindowLayout.ControlHeight;
            _pagesBox.VerticalContentAlignment = VerticalAlignment.Center;
            // The range hint is the field's placeholder and tooltip.
            _pagesBox.ToolTip = S("Str_Print_PagesHint");
            System.Windows.Automation.AutomationProperties.SetName(_pagesBox, S("Str_Print_Pages"));
            System.Windows.Automation.AutomationProperties.SetHelpText(_pagesBox, S("Str_Print_PagesHint"));
            var pagesHint = new TextBlock
            {
                Text = S("Str_Print_PagesHint"), FontSize = 12, IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            pagesHint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            // Typing a range re-filters the preview to just those pages (jump back to the first one).
            _pagesBox.TextChanged += (_, _) =>
            {
                pagesHint.Visibility = string.IsNullOrEmpty(_pagesBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                _previewIndex = 0; UpdatePreview();
            };
            var pagesHost = new Grid();
            pagesHost.Children.Add(_pagesBox);
            pagesHost.Children.Add(pagesHint);
            Cell(essentials, S("Str_Print_Pages"), pagesHost);

            _subsetCombo = new ComboBox();
            ApplyComboStyle(_subsetCombo);
            _subsetCombo.Items.Add(S("Str_Print_AllPages"));
            _subsetCombo.Items.Add(S("Str_Print_OddOnly"));
            _subsetCombo.Items.Add(S("Str_Print_EvenOnly"));
            _subsetCombo.SelectedIndex = 0;
            _subsetCombo.SelectionChanged += (_, _) => { _previewIndex = 0; UpdatePreview(); };
            System.Windows.Automation.AutomationProperties.SetName(_subsetCombo, S("Str_Print_OddEvenPages"));
            Cell(essentials, " ", _subsetCombo);

            var reverseCheck = UiKit.CheckBox(S("Str_Print_Reverse"));
            _reverseCheck = reverseCheck;
            reverseCheck.Checked   += (_, _) => { _reverse = true;  _previewIndex = 0; UpdatePreview(); };
            reverseCheck.Unchecked += (_, _) => { _reverse = false; _previewIndex = 0; UpdatePreview(); };

            var orient = new ComboBox();
            ApplyComboStyle(orient);
            orient.Items.Add(S("Str_Print_Portrait"));
            orient.Items.Add(S("Str_Print_Landscape"));
            orient.SelectedIndex = _landscape ? 1 : 0;
            orient.SelectionChanged += (s, _) =>
            {
                _landscape = ((ComboBox)s).SelectedIndex == 1;
                RefreshArea();
                UpdatePreview();
            };
            _orientCombo = orient;
            System.Windows.Automation.AutomationProperties.SetName(orient, S("Str_Print_Orientation"));
            Cell(layoutGrid, S("Str_Print_Orientation"), orient);

            var position = new ComboBox();
            _positionCombo = position;
            ApplyComboStyle(position);
            // (resource key, horizontal 0/1/2, vertical 0/1/2)
            var positions = new (string key, int h, int v)[]
            {
                ("Str_Pos_Center", 1, 1), ("Str_Pos_Top", 1, 0), ("Str_Pos_Bottom", 1, 2),
                ("Str_Pos_Left", 0, 1), ("Str_Pos_Right", 2, 1),
                ("Str_Pos_TopLeft", 0, 0), ("Str_Pos_TopRight", 2, 0),
                ("Str_Pos_BottomLeft", 0, 2), ("Str_Pos_BottomRight", 2, 2)
            };
            foreach (var (key, _, _) in positions) position.Items.Add(S(key));
            position.SelectedIndex = 0;
            position.SelectionChanged += (s, _) =>
            {
                int i = ((ComboBox)s).SelectedIndex;
                if (i >= 0 && i < positions.Length)
                {
                    _alignH = positions[i].h;
                    _alignV = positions[i].v;
                    UpdatePreview();
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(position, S("Str_Stamp_Position"));
            Cell(layoutGrid, S("Str_Stamp_Position"), position);

            // Margins: an extra inset applied inside the printable area.
            var margins = new ComboBox();
            _marginsCombo = margins;
            ApplyComboStyle(margins);
            var marginOpts = new (string name, double inches)[]
            {
                (S("Str_Margin_None"), 0),
                ($"{S("Str_Margin_Narrow")} (0.25\")", 0.25),
                ($"{S("Str_Margin_Normal")} (0.5\")", 0.5),
                ($"{S("Str_Margin_Wide")} (1\")", 1.0)
            };
            foreach (var (name, _) in marginOpts) margins.Items.Add(name);
            margins.SelectedIndex = 0;
            margins.SelectionChanged += (s, _) =>
            {
                int i = ((ComboBox)s).SelectedIndex;
                if (i >= 0 && i < marginOpts.Length) { _marginPx = marginOpts[i].inches * 96.0; UpdatePreview(); }
            };
            System.Windows.Automation.AutomationProperties.SetName(margins, S("Str_Print_Margins"));
            Cell(layoutGrid, S("Str_Print_Margins"), margins);

            // Pages per sheet (N-up): KillerPDF composes the sheet itself.
            var nup = new ComboBox();
            _nupCombo = nup;
            ApplyComboStyle(nup);
            foreach (var n in new[] { "1", "2", "4", "6", "9" }) nup.Items.Add(n);
            nup.SelectedIndex = 0;
            nup.SelectionChanged += (s, _) =>
            {
                _nUp = int.TryParse((string)((ComboBox)s).SelectedItem, out int n) && n > 0 ? n : 1;
                _previewIndex = 0;
                UpdatePreview();
            };
            System.Windows.Automation.AutomationProperties.SetName(nup, S("Str_Print_PagesPerSheet"));
            Cell(layoutGrid, S("Str_Print_PagesPerSheet"), nup);

            var scale = new ComboBox();
            _scaleCombo = scale;
            ApplyComboStyle(scale);
            scale.Items.Add(S("Str_Print_Fit"));
            scale.Items.Add(S("Str_Print_Actual"));
            scale.Items.Add(S("Str_Print_Custom"));
            scale.Items.Add(S("Str_Print_Shrink"));
            if (int.TryParse(App.GetSetting("PrintScaleMode"), out int savedScale) && savedScale is >= 0 and <= 3)
                _scaleMode = savedScale;
            if (double.TryParse(App.GetSetting("PrintCustomPct"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double savedPct) && savedPct > 0)
                _customPct = savedPct;
            scale.SelectedIndex = _scaleMode;
            System.Windows.Automation.AutomationProperties.SetName(scale, S("Str_Print_Scale"));
            Cell(layoutGrid, S("Str_Print_Scale"), scale);

            // Custom percentage: a compact box (always 1-100ish) with a "%" suffix, revealed only
            // when "Custom" is chosen - it slides down into place instead of always taking space.
            _scaleBox = UiKit.Field();
            _scaleBox.Text = "100";
            _scaleBox.VerticalContentAlignment = VerticalAlignment.Center;
            _scaleBox.ToolTip = S("Str_Print_ScaleHint");
            // Same numeric treatment as Copies: digits only, 1-1000 %, arrow-key / wheel / spinner stepping.
            var (getScale, setScale) = NumericField(_scaleBox, 1, 1000);
            _scaleBox.TextChanged += (s, _) =>
            {
                if (int.TryParse(((TextBox)s).Text?.Trim(), out int p) && p > 0)
                {
                    _customPct = p;
                    if (_scaleMode == 2) UpdatePreview();
                }
            };

            // Full-width row matching the Copies field: the box fills the column, with the stepper and the
            // "%" suffix docked at the right edge.
            // It sits beside Scale, so revealing it never changes the window's height.
            _scaleBox.Height = PageWindowLayout.ControlHeight;
            var scaleRow = new DockPanel
            {
                Height        = PageWindowLayout.ControlHeight,
                LastChildFill = true,
                Visibility    = Visibility.Collapsed
            };
            var scalePct = new TextBlock
            {
                Text = "%", Foreground = R("MutedTextBrush"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(scalePct, Dock.Right);
            var scaleSpin = BuildStepper(getScale, setScale);
            DockPanel.SetDock(scaleSpin, Dock.Right);
            scaleRow.Children.Add(scalePct);    // rightmost
            scaleRow.Children.Add(scaleSpin);   // left of %
            scaleRow.Children.Add(_scaleBox);   // fills the rest of the column width
            var scaleSlide = new TranslateTransform();
            scaleRow.RenderTransform = scaleSlide;
            if (_scaleMode == 2)
            {
                _scaleBox.Text = _customPct.ToString(System.Globalization.CultureInfo.InvariantCulture);
                scaleRow.Visibility = Visibility.Visible;
            }

            scale.SelectionChanged += (s, _) =>
            {
                _scaleMode = ((ComboBox)s).SelectedIndex;
                if (_scaleMode == 1) { _customPct = 100; _scaleBox.Text = "100"; }
                if (_scaleMode == 2)
                {
                    scaleRow.Visibility = Visibility.Visible;
                    scaleRow.BeginAnimation(UIElement.OpacityProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(0, 1,
                            new Duration(TimeSpan.FromMilliseconds(140))));
                    scaleSlide.BeginAnimation(TranslateTransform.YProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(-8, 0,
                            new Duration(TimeSpan.FromMilliseconds(140)))
                        { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
                    _scaleBox.Focus();
                    _scaleBox.SelectAll();
                }
                else
                {
                    scaleRow.Visibility = Visibility.Collapsed;
                }
                UpdatePreview();
            };
            System.Windows.Automation.AutomationProperties.SetName(_scaleBox, S("Str_Print_ScaleHint"));
            Cell(layoutGrid, " ", scaleRow);

            _copiesBox = UiKit.Field();
            _copiesBox.Text = "1";
            _copiesBox.Height = PageWindowLayout.ControlHeight;
            _copiesBox.VerticalContentAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(_copiesBox, S("Str_Print_Copies"));
            // Copies is replicated `copies` times in DoPrint, so 1 means exactly one printout; min 1.
            var (getCopies, setCopies) = NumericField(_copiesBox, 1, 9999);

            // Stepper flush against the right edge of the full-width field, so the row lines up with the
            // Printer / Pages fields above and below it.
            var copiesSpin = BuildStepper(getCopies, setCopies);
            var copiesRow = new DockPanel { Height = PageWindowLayout.ControlHeight, LastChildFill = true };
            DockPanel.SetDock(copiesSpin, Dock.Right);
            copiesRow.Children.Add(copiesSpin);   // docked right, full field height
            copiesRow.Children.Add(_copiesBox);   // fills the rest of the column width
            Cell(essentials, S("Str_Print_Copies"), copiesRow);

            // Two-sided: the printer does the flipping; we just set the ticket when it's supported.
            _duplexCheck = UiKit.CheckBox(S("Str_Print_TwoSided"));
            _duplexCheck.Checked   += (_, _) => { _duplex = true;  UpdateFlipAvailability(); };
            _duplexCheck.Unchecked += (_, _) => { _duplex = false; UpdateFlipAvailability(); };
            // Print on both sides with Reverse order directly under it: a compact pair of two 22
            // high rows, level with the labelled Flip pages on beside it.
            ToolTipService.SetShowOnDisabled(_duplexCheck, true);
            var sidesPair = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            System.Windows.Automation.AutomationProperties.SetName(_duplexCheck, S("Str_Print_TwoSided"));
            System.Windows.Automation.AutomationProperties.SetName(reverseCheck, S("Str_Print_Reverse"));
            foreach (var check in new[] { _duplexCheck, reverseCheck })
            {
                check.MinHeight = 22;
                check.VerticalContentAlignment = VerticalAlignment.Center;
                check.Margin = new Thickness(0);
                sidesPair.Children.Add(check);
            }

            // Long edge (books) or short edge (notepads): which side the back of the sheet lands on.
            _flipCombo = new ComboBox();
            ApplyComboStyle(_flipCombo);
            _flipCombo.Items.Add(S("Str_Print_FlipLong"));
            _flipCombo.Items.Add(S("Str_Print_FlipShort"));
            System.Windows.Automation.AutomationProperties.SetName(_flipCombo, S("Str_Print_FlipOn"));
            _duplexShort = App.GetSetting("PrintDuplexBinding") == "1";   // restore last binding
            _flipCombo.SelectedIndex = _duplexShort ? 1 : 0;
            _flipCombo.SelectionChanged += (_, _) =>
            {
                _duplexShort = _flipCombo.SelectedIndex == 1;
                UpdatePreview();
            };

            // Color vs black & white. Sent on the print ticket so color-restricted print policies
            // (e.g. "B&W needs no password") see the job correctly instead of treating it as color.
            var colorMode = new ComboBox();
            ApplyComboStyle(colorMode);
            colorMode.Items.Add(S("Str_Print_Color"));
            colorMode.Items.Add(S("Str_Print_BW"));
            _grayscale = App.GetSetting("PrintGrayscale") == "1";   // restore last color choice
            colorMode.SelectedIndex = _grayscale ? 1 : 0;
            colorMode.SelectionChanged += (s, _) =>
            {
                _grayscale = ((ComboBox)s).SelectedIndex == 1;
                UpdateColorControls();
                UpdatePreview();
            };
            _colorCombo = colorMode;
            System.Windows.Automation.AutomationProperties.SetName(colorMode, S("Str_Print_Color"));
            Cell(essentials, S("Str_Print_Color"), colorMode);
            essentials.Children.Add(sidesPair);
            Cell(essentials, S("Str_Print_FlipOn"), _flipCombo);
            UpdateDuplexAvailability();

            var colorGrid = BuildColorOptions();

            // Cancel then Print, the family order, with Print as the accent button on the right.
            var cancel = MakeButton(S("Str_Stamp_Cancel"), false);
            cancel.Click += (_, _) => { DialogResult = false; Close(); };
            cancel.IsCancel = true;          // Esc cancels the dialog
            var print = MakeButton(S("Str_Ctx_Print"), true);
            print.Click += (_, _) => DoPrint();
            print.IsDefault = true;          // Enter prints
            print.IsEnabled = !_isLoading;   // enabled once all pages have rendered
            _printBtn = print;
            footer = PageWindowLayout.Footer(null, cancel, print);

            // Essentials, then PAPER and LAYOUT, both open on every open.
            var options = new StackPanel();
            options.Children.Add(essentials);
            options.Children.Add(PageWindowLayout.Divider());
            options.Children.Add(PageWindowLayout.Section(S("Str_Print_SecPaper"), paperGrid, out _));
            options.Children.Add(PageWindowLayout.Divider());
            options.Children.Add(PageWindowLayout.Section(S("Str_Print_SecLayout"), layoutGrid, out _));
            options.Children.Add(PageWindowLayout.Divider());
            options.Children.Add(PageWindowLayout.Section(S("Str_Print_SecColor"), colorGrid, out _));
            return options;
        }

        // COLOR (#520): who manages print colors, and for KillerPDF, the RGB printer profile from
        // the Color Management library, the rendering intent and black-point compensation.
        // Every row stays in place when it does not apply, so the window keeps its height.
        private TwoColumnPanel BuildColorOptions()
        {
            var grid = new TwoColumnPanel();
            _appManagesColor = App.GetSetting("PrintColorManaged") == "1";
            _colorProfileSha = App.GetSetting("PrintColorProfile") is { Length: > 0 } sha ? sha : null;
            if (int.TryParse(App.GetSetting("PrintColorIntent"), out int savedIntent)
                && Enum.IsDefined((KillerPdf.Engine.Authoring.PdfRenderingIntent)savedIntent))
                _colorIntent = (KillerPdf.Engine.Authoring.PdfRenderingIntent)savedIntent;
            _colorBpc = App.GetSetting("PrintColorBpc") != "0";

            _handlingCombo = new ComboBox();
            ApplyComboStyle(_handlingCombo);
            _handlingCombo.Items.Add(S("Str_Print_PrinterManagesColor"));
            _handlingCombo.Items.Add(S("Str_Print_AppManagesColor"));
            ToolTipService.SetShowOnDisabled(_handlingCombo, true);
            System.Windows.Automation.AutomationProperties.SetName(_handlingCombo, S("Str_Print_ColorHandling"));
            _handlingCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingColorControls) return;
                _appManagesColor = _handlingCombo.SelectedIndex == 1;
                UpdateColorControls();
                UpdatePreview();
            };
            Cell(grid, S("Str_Print_ColorHandling"), _handlingCombo, span: true);

            _colorProfileCombo = new ComboBox();
            ApplyComboStyle(_colorProfileCombo);
            System.Windows.Automation.AutomationProperties.SetName(_colorProfileCombo, S("Str_CM_Profile"));
            _colorProfileCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingColorControls) return;
                int i = _colorProfileCombo.SelectedIndex;
                if (i >= 0 && i < _rgbPrinterProfiles.Count) _colorProfileSha = _rgbPrinterProfiles[i].ContentSha256;
                UpdateColorControls();
                UpdatePreview();
            };
            Cell(grid, S("Str_CM_Profile"), _colorProfileCombo, span: true);

            _intentCombo = new ComboBox();
            ApplyComboStyle(_intentCombo);
            System.Windows.Automation.AutomationProperties.SetName(_intentCombo, S("Str_CM_Intent"));
            _intentCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingColorControls) return;
                int i = _intentCombo.SelectedIndex;
                if (i >= 0 && i < _intentChoices.Count) _colorIntent = _intentChoices[i];
                UpdateColorControls();
                UpdatePreview();
            };
            Cell(grid, S("Str_CM_Intent"), _intentCombo);

            _bpcCheck = UiKit.CheckBox(S("Str_CM_Bpc"));
            _bpcCheck.IsChecked = _colorBpc;
            _bpcCheck.MinHeight = PageWindowLayout.ControlHeight;
            _bpcCheck.VerticalContentAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(_bpcCheck, S("Str_CM_Bpc"));
            _bpcCheck.Checked += (_, _) => { if (_updatingColorControls) return; _colorBpc = true; UpdateColorControls(); UpdatePreview(); };
            _bpcCheck.Unchecked += (_, _) => { if (_updatingColorControls) return; _colorBpc = false; UpdateColorControls(); UpdatePreview(); };
            Cell(grid, " ", _bpcCheck);

            _colorNote = new TextBlock
            {
                FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6)
            };
            _colorNote.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            TwoColumnPanel.SetSpan(_colorNote, true);
            grid.Children.Add(_colorNote);

            LoadRgbPrinterProfiles();
            UpdateColorControls();
            return grid;
        }

        // The library's RGB output profiles, the only kind the Windows print path can drive.
        private void LoadRgbPrinterProfiles()
        {
            _rgbPrinterProfiles.Clear();
            try { _rgbPrinterProfiles.AddRange(new ProofProfileLibrary().GetRgbPrinterProfiles()); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        // Brings the color rows and the conversion in line with the current choices: the profile
        // list, the intents that profile has actual tables for, and the note under them.
        private void UpdateColorControls()
        {
            if (_handlingCombo is null) return;
            _updatingColorControls = true;
            try
            {
                bool haveProfiles = _rgbPrinterProfiles.Count > 0;
                bool available = !_grayscale && haveProfiles;
                bool managed = _appManagesColor && available;
                _handlingCombo.SelectedIndex = managed ? 1 : 0;
                _handlingCombo.IsEnabled = available;
                _handlingCombo.Opacity = available ? 1.0 : 0.4;
                _handlingCombo.ToolTip = haveProfiles ? null : S("Str_Print_NoRgbPrinterProfile");

                _colorProfileCombo.Items.Clear();
                foreach (var entry in _rgbPrinterProfiles) _colorProfileCombo.Items.Add(entry.Name);
                int chosen = _rgbPrinterProfiles.FindIndex(entry =>
                    string.Equals(entry.ContentSha256, _colorProfileSha, StringComparison.OrdinalIgnoreCase));
                if (chosen < 0 && haveProfiles) chosen = 0;
                _colorProfileCombo.SelectedIndex = chosen;
                string? sha = chosen >= 0 ? _rgbPrinterProfiles[chosen].ContentSha256 : null;
                if (managed && sha is not null && (_colorProfile is null || _colorProfile.ContentSha256 != sha))
                {
                    try { _colorProfile = new ProofProfileLibrary().LoadProfile(sha); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _colorProfile = null; }
                }

                _intentChoices.Clear();
                if (_colorProfile is { } profile && profile.ContentSha256 == sha)
                    foreach (var intent in new[]
                    {
                        KillerPdf.Engine.Authoring.PdfRenderingIntent.Perceptual,
                        KillerPdf.Engine.Authoring.PdfRenderingIntent.RelativeColorimetric,
                        KillerPdf.Engine.Authoring.PdfRenderingIntent.Saturation,
                        KillerPdf.Engine.Authoring.PdfRenderingIntent.AbsoluteColorimetric
                    })
                        if (KillerPdf.Engine.ColorManagement.PdfPrinterColorConversion.Supports(profile, intent))
                            _intentChoices.Add(intent);
                _intentCombo.Items.Clear();
                foreach (var intent in _intentChoices) _intentCombo.Items.Add(S(IntentKey(intent)));
                int intentIndex = _intentChoices.IndexOf(_colorIntent);
                if (intentIndex < 0 && _intentChoices.Count > 0)
                    intentIndex = Math.Max(0, _intentChoices.IndexOf(KillerPdf.Engine.Authoring.PdfRenderingIntent.RelativeColorimetric));
                _intentCombo.SelectedIndex = intentIndex;
                KillerPdf.Engine.Authoring.PdfRenderingIntent? intentInUse = intentIndex >= 0 ? _intentChoices[intentIndex] : null;

                KillerPdf.Engine.ColorManagement.PdfPrinterColorConversion? conversion = null;
                if (managed && _colorProfile is { } printer && printer.ContentSha256 == sha && intentInUse is { } use)
                {
                    if (_printerColor is { } current && ReferenceEquals(current.Printer, printer)
                        && current.RenderingIntent == use
                        && current.BlackPointCompensation == (_colorBpc && use != KillerPdf.Engine.Authoring.PdfRenderingIntent.AbsoluteColorimetric))
                        conversion = current;
                    else
                    {
                        try { conversion = new(printer, use, _colorBpc); }
                        catch (NotSupportedException) { conversion = null; }
                    }
                }
                _printerColor = conversion;

                bool absolute = intentInUse == KillerPdf.Engine.Authoring.PdfRenderingIntent.AbsoluteColorimetric;
                foreach (var control in new Control[] { _colorProfileCombo, _intentCombo })
                {
                    control.IsEnabled = managed;
                    control.Opacity = managed ? 1.0 : 0.4;
                }
                _bpcCheck.IsChecked = _colorBpc && !absolute;
                _bpcCheck.IsEnabled = managed && !absolute;
                _bpcCheck.Opacity = _bpcCheck.IsEnabled ? 1.0 : 0.4;

                _colorNote.Text = !haveProfiles ? S("Str_Print_NoRgbPrinterProfile")
                    : managed && conversion is null ? S("Str_Print_PrinterProfileUnusable")
                    : managed ? S(_driverConfirmsNoColor ? "Str_Print_DriverColorOffConfirmed" : "Str_Print_TurnOffDriverColor")
                    : "";
                _colorNote.Visibility = _colorNote.Text.Length > 0 && !_grayscale ? Visibility.Visible : Visibility.Hidden;
            }
            finally
            {
                _updatingColorControls = false;
            }
        }

        private static string IntentKey(KillerPdf.Engine.Authoring.PdfRenderingIntent intent) => intent switch
        {
            KillerPdf.Engine.Authoring.PdfRenderingIntent.Perceptual => "Str_CM_Perceptual",
            KillerPdf.Engine.Authoring.PdfRenderingIntent.Saturation => "Str_CM_Saturation",
            KillerPdf.Engine.Authoring.PdfRenderingIntent.AbsoluteColorimetric => "Str_CM_Absolute",
            _ => "Str_CM_Relative"
        };

        // The title-bar 1 / 2 / Book switch. Its names are the View menu's; it never writes back
        // to the document's view mode or to the book-layout setting.
        private FrameworkElement BuildLayoutSwitch()
        {
            var strip = new Border { BorderThickness = new Thickness(1), CornerRadius = UiKit.RadControl, Height = 24 };
            strip.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(row, KeyboardNavigationMode.Cycle);
            var segments = new (PreviewLayout Layout, string Key, string Icon)[]
            {
                (PreviewLayout.Single, "Str_View_Single", "M4,1.5 h6 v11 h-6 Z"),
                (PreviewLayout.TwoPage, "Str_View_TwoPage", "M1.5,1.5 h6 v11 h-6 Z M8.5,1.5 h6 v11 h-6 Z"),
                (PreviewLayout.Book, "Str_View_BookMode", "M1,3 h4 v8 h-4 Z M8,1.5 h5 v11 h-5 Z M13,1.5 h5 v11 h-5 Z"),
            };
            for (int i = 0; i < segments.Length; i++)
            {
                var (layout, key, icon) = segments[i];
                var button = new RadioButton
                {
                    GroupName = "PrintPreviewLayout",
                    Width = 28, Height = 22,
                    IsChecked = layout == _layout,
                    Template = SegmentTemplate(i > 0),
                    Content = new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse(icon), StrokeThickness = 1, Fill = Brushes.Transparent,
                        Stretch = Stretch.None, SnapsToDevicePixels = true,
                        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                    },
                    ToolTip = S(key),
                    Cursor = Cursors.Hand,
                };
                ((System.Windows.Shapes.Path)button.Content).SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
                    new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = button });
                ToolTipService.SetShowOnDisabled(button, true);
                System.Windows.Automation.AutomationProperties.SetName(button, S(key));
                // Tab lands on the chosen segment; the arrow keys move between segments.
                // Only the chosen segment is a Tab stop, so Tab lands on it.
                button.IsTabStop = layout == _layout;
                button.Checked += (_, _) =>
                {
                    foreach (var other in _layoutButtons.Values) other.IsTabStop = ReferenceEquals(other, button);
                    if (_layout != layout) { _layout = layout; UpdatePreview(); }
                };
                _layoutButtons[layout] = button;
                row.Children.Add(button);
            }
            strip.Child = row;
            return strip;
        }

        // A switch segment: the selection fill when chosen, a 2px accent ring for keyboard focus.
        private static ControlTemplate SegmentTemplate(bool leftEdge)
        {
            var face = new FrameworkElementFactory(typeof(Border)) { Name = "face" };
            face.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            face.SetValue(Border.BorderThicknessProperty, new Thickness(leftEdge ? 1 : 0, 0, 0, 0));
            face.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            var ring = new FrameworkElementFactory(typeof(Border)) { Name = "ring" };
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            ring.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            ring.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush");
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            var grid = new FrameworkElementFactory(typeof(Grid));
            face.AppendChild(content);
            grid.AppendChild(face);
            grid.AppendChild(ring);
            var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = grid };
            var normal = new Setter(Control.ForegroundProperty, new DynamicResourceExtension("MutedTextBrush"));
            var baseStyle = new Trigger { Property = UIElement.IsEnabledProperty, Value = true };
            baseStyle.Setters.Add(normal);
            template.Triggers.Add(baseStyle);
            var on = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("SelectionAccent"), "face"));
            on.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("OnPrimaryBrush")));
            template.Triggers.Add(on);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "ring"));
            template.Triggers.Add(focus);
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.35));
            off.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("MutedTextBrush")));
            template.Triggers.Add(off);
            return template;
        }

        // Spreads need room for two 162 wide pages; a narrower frame shows one, and the two-page
        // segments say why.
        private PreviewLayout EffectiveLayout()
        {
            bool room = _previewHost.ActualWidth <= 0 || PreviewSpreads.FitsTwo(_previewHost.ActualWidth);
            foreach (var (layout, button) in _layoutButtons)
            {
                if (layout == PreviewLayout.Single) continue;
                button.IsEnabled = room;
                button.ToolTip = room ? S(layout == PreviewLayout.Book ? "Str_View_BookMode" : "Str_View_TwoPage")
                                      : S("Str_Print_NoRoomForTwo");
            }
            return room ? _layout : PreviewLayout.Single;
        }

        private DockPanel BuildPreviewColumn()
        {
            var wrap = new Border
            {
                Background       = R("BgCanvas"),
                BorderBrush      = R("PaneBorderBrush"),   // 1px frame, matching the main document pane
                BorderThickness  = new Thickness(1),
                // Flush under the title bar and 4 from the sides (8 until 1.9.7); the nav row sits
                // directly under the frame.
                Margin           = new Thickness(4, 0, 4, 0),
                CornerRadius     = UiKit.RadCard
            };

            var grid = new Grid();
            grid.Children.Add(_previewHost);
            // The pages re-fit on every size change; crossing the two-page floor rebuilds the spread.
            bool lastRoom = true;
            _previewHost.SizeChanged += (_, _) =>
            {
                bool room = PreviewSpreads.FitsTwo(_previewHost.ActualWidth);
                if (room != lastRoom && _layout != PreviewLayout.Single) { lastRoom = room; UpdatePreview(); }
                else { lastRoom = room; FitSheets(); }
            };

            // The page turners sit 4 from the frame and the window's corners (8 until 1.9.7).
            var navigation = new Grid { MinHeight = PageWindowLayout.ControlHeight, Margin = new Thickness(4) };
            navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navigation.ColumnDefinitions.Add(new ColumnDefinition());
            navigation.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _previousPage = PageNavButtons.Previous(() => StepSpread(-1));
            Grid.SetColumn(_previousPage, 0);
            navigation.Children.Add(_previousPage);
            _nextPage = PageNavButtons.Next(() => StepSpread(+1));
            Grid.SetColumn(_nextPage, 2);
            navigation.Children.Add(_nextPage);

            _pageLabel.Foreground = R("TextBrush");
            _pageLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _pageLabel.FontSize = 12;
            _pageLabel.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            // "Pages 4-5 of 71" is announced as the spread changes.
            System.Windows.Automation.AutomationProperties.SetLiveSetting(_pageLabel,
                System.Windows.Automation.AutomationLiveSetting.Polite);

            // Rendering progress stays with the counter, but the compact strip now lives below the
            // framed content pane instead of consuming document-preview height.
            _renderLabel.Foreground = R("MutedTextBrush");
            _renderLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _renderLabel.FontSize = 11;
            _renderLabel.TextWrapping = TextWrapping.Wrap;
            _renderLabel.TextAlignment = TextAlignment.Center;
            // The incomplete-pages warning is announced, so screen-reader users hear it before Print.
            System.Windows.Automation.AutomationProperties.SetLiveSetting(_renderLabel,
                System.Windows.Automation.AutomationLiveSetting.Polite);
            _renderLabel.Visibility = Visibility.Collapsed;
            _announceWarning.Tick += (_, _) =>
            {
                _announceWarning.Stop();
                if (_renderLabel.Visibility == Visibility.Visible && !_isLoading
                    && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_renderLabel) is { } peer)
                    peer.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
            };
            var navCenter = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            navCenter.Children.Add(_renderLabel);
            navCenter.Children.Add(_pageLabel);
            Grid.SetColumn(navCenter, 1);
            navigation.Children.Add(navCenter);

            // Film grain over the preview canvas, behind the page so it textures the margins
            // around the sheet rather than the document itself.
            var previewGrain = MakeGrainLayer();
            if (previewGrain != null)
            {
                Panel.SetZIndex(previewGrain, 0);
                Panel.SetZIndex(_previewHost, 1);
                grid.Children.Add(previewGrain);
            }

            wrap.Child = grid;
            var previewColumn = new DockPanel();
            DockPanel.SetDock(navigation, Dock.Bottom);
            // Above the preview pane, so its shadow never paints over the page turners.
            System.Windows.Controls.Panel.SetZIndex(navigation, 1);
            previewColumn.Children.Add(navigation);
            previewColumn.Children.Add(UiKit.PaneWithShadow(wrap));
            return previewColumn;
        }

        // Steps the preview by one spread (or one sheet in the single layout).
        private void StepSpread(int delta)
        {
            int sheets = SheetCount();
            if (sheets == 0) return;
            var layout = EffectiveLayout();
            var spreads = PreviewSpreads.Spreads(sheets, layout);
            int at = PreviewSpreads.SpreadOf(Math.Max(0, Math.Min(_previewIndex, sheets - 1)), sheets, layout);
            int next = Math.Max(0, Math.Min(at + delta, spreads.Count - 1));
            if (next == at) return;
            _previewIndex = spreads[next].First;
            UpdatePreview();
        }

        // Sizes the shown sheet or spread to fill the frame less the 16 margins, 12 apart.
        private void FitSheets()
        {
            if (_shownSheets.Count == 0 || _areaW <= 0) return;
            Size frame = new(_previewHost.ActualWidth, _previewHost.ActualHeight);
            if (frame.Width <= 0 || frame.Height <= 0) return;
            Size page = PreviewSpreads.PageSize(frame, _areaH / _areaW, _shownSheets.Count);
            foreach (var sheet in _shownSheets)
            {
                sheet.Width = Math.Floor(page.Width);
                sheet.Height = Math.Floor(page.Height);
            }
        }

        // ---- Behavior --------------------------------------------------------

        private void RestoreSessionPrintSettings()
        {
            var saved = _sessionPrintSettings;
            if (saved is null)
            {
                if (_duplexCheck.IsEnabled) _duplexCheck.IsChecked = true;
                return;
            }

            int printer = _queues.FindIndex(q => q.FullName == saved.Printer);
            if (printer >= 0) _printerCombo.SelectedIndex = printer;
            bool samePrinter = printer >= 0;
            if (samePrinter)
            {
                SelectAvailable(_paperCombo, saved.Paper);
                SelectAvailable(_sourceCombo, saved.Source);
                _driverTicket = saved.DriverTicket?.Clone();
            }
            _duplexCheck.IsChecked = _duplexCheck.IsEnabled && saved.Duplex;
            SelectAvailable(_flipCombo, saved.Binding);
            SelectAvailable(_colorCombo, saved.Color);
            SelectAvailable(_orientCombo, saved.Orientation);
            SelectAvailable(_positionCombo, saved.Position);
            SelectAvailable(_marginsCombo, saved.Margins);
            SelectAvailable(_nupCombo, saved.PagesPerSheet);
            SelectAvailable(_scaleCombo, saved.Scale);
            _scaleBox.Text = saved.ScalePercent;
            _copiesBox.Text = saved.Copies;
            SelectAvailable(_subsetCombo, saved.Subset);
            _reverseCheck.IsChecked = saved.Reverse;
            SelectAvailable(_handlingCombo, saved.ColorHandling);
            SelectAvailable(_colorProfileCombo, saved.ColorProfile);
            SelectAvailable(_intentCombo, saved.ColorIntent);
            _bpcCheck.IsChecked = saved.ColorBpc;
            UpdateDriverColorConfirmation();
        }

        private static void SelectAvailable(ComboBox combo, int index)
        {
            if (index >= 0 && index < combo.Items.Count) combo.SelectedIndex = index;
        }

        private void SaveSessionPrintSettings()
        {
            _sessionPrintSettings = new SessionPrintSettings(_queue?.FullName, _duplex,
                _flipCombo.SelectedIndex, _colorCombo.SelectedIndex, _orientCombo.SelectedIndex,
                _paperCombo.SelectedIndex, _sourceCombo.SelectedIndex, _positionCombo.SelectedIndex,
                _marginsCombo.SelectedIndex, _nupCombo.SelectedIndex, _scaleCombo.SelectedIndex,
                _scaleBox.Text, _copiesBox.Text, _subsetCombo.SelectedIndex, _reverse,
                _handlingCombo.SelectedIndex, _colorProfileCombo.SelectedIndex,
                _intentCombo.SelectedIndex, _bpcCheck.IsChecked == true,
                _driverTicket?.Clone());
        }

        private void LoadPrinters()
        {
            try
            {
                _server = new LocalPrintServer();
                var found = _server.GetPrintQueues(
                [
                    EnumeratedPrintQueueTypes.Local,
                    EnumeratedPrintQueueTypes.Connections
                ]);
                foreach (var q in found) _queues.Add(q);
            }
            catch { /* spooler unavailable; fall back to default below */ }

            PrintQueue? def = null;
            try { def = LocalPrintServer.GetDefaultPrintQueue(); } catch { }
            if (def != null && !_queues.Any(q => q.FullName == def.FullName))
                _queues.Insert(0, def);

            foreach (var q in _queues) _printerCombo.Items.Add(q.FullName);

            int sel = def != null ? _queues.FindIndex(q => q.FullName == def.FullName) : 0;
            if (_queues.Count > 0)
            {
                _printerCombo.SelectedIndex = sel >= 0 ? sel : 0;
                _queue = _queues[_printerCombo.SelectedIndex];
            }
        }

        /// <summary>
        /// Picks the printer paper that matches the DOCUMENT page size (Acrobat's
        /// "choose paper source by PDF page size"). A printer defaulting to Letter under
        /// an A4 document letterboxes every sheet with white side margins; selecting the
        /// supported paper that matches the page removes them, in the preview and in the
        /// spooled output alike. Orientation-agnostic compare in DIPs with a 6-DIP
        /// (~1/16 inch) tolerance; the first page is the reference. Returns null when the
        /// printer stocks no matching paper - the printer default stays and fit-to-page
        /// letterboxing is then genuinely unavoidable.
        /// </summary>
        // #186: fill the paper combo from the current queue's capabilities. Index 0 is always
        // the automatic "match document" entry; a driver that reports nothing leaves only that.
        private void PopulatePaperSizes()
        {
            _paperSizes.Clear();
            _paperCombo.Items.Clear();
            _paperCombo.Items.Add(S("Str_Print_PaperAuto"));
            try
            {
                if (_queue != null)
                    foreach (var ms in _queue.GetPrintCapabilities().PageMediaSizeCapability)
                    {
                        if (ms is null || !ms.Width.HasValue || !ms.Height.HasValue) continue;
                        _paperSizes.Add(ms);
                        _paperCombo.Items.Add(PaperDisplayName(ms));
                    }
            }
            catch { /* driver quirk - automatic entry only */ }
            _paperCombo.SelectedIndex = 0;
            _paperOverride = null;
        }

        // Input bins from the driver; "Unknown" entries are noise and dropped.
        private void PopulatePaperSources()
        {
            _sourceBins.Clear();
            _sourceCombo.Items.Clear();
            _sourceCombo.Items.Add(S("Str_Print_SourceAuto"));
            try
            {
                if (_queue != null)
                    foreach (var bin in _queue.GetPrintCapabilities().InputBinCapability)
                    {
                        if (bin == InputBin.Unknown) continue;
                        _sourceBins.Add(bin);
                        _sourceCombo.Items.Add(CamelCaseBoundaryRegex().Replace(bin.ToString(), " "));
                    }
            }
            catch { /* driver quirk - default entry only */ }
            _sourceCombo.SelectedIndex = 0;
            _sourceOverride = null;
        }

        // "NorthAmericaLetter" -> "North America Letter (8.5 x 11 in)"; "ISOA4" -> "ISO A4
        // (210 x 297 mm)". North American papers show inches, everything else millimeters.
        private static string PaperDisplayName(PageMediaSize ms)
        {
            string raw = ms.PageMediaSizeName?.ToString() ?? "";
            string name = raw;
            if (name.StartsWith("ISO", StringComparison.Ordinal)) name = "ISO " + name[3..];
            else if (name.StartsWith("JIS", StringComparison.Ordinal)) name = "JIS " + name[3..];
            name = PaperNameBoundaryRegex().Replace(name, " ");
            string dims;
            if (raw.StartsWith("NorthAmerica", StringComparison.Ordinal))
            {
                double win = ms.Width!.Value / 96.0, hin = ms.Height!.Value / 96.0;
                dims = $"{win:0.##} x {hin:0.##} in";
            }
            else
            {
                double wmm = ms.Width!.Value / 96.0 * 25.4, hmm = ms.Height!.Value / 96.0 * 25.4;
                dims = $"{wmm:0} x {hmm:0} mm";
            }
            return name.Length > 0 ? $"{name} ({dims})" : dims;
        }

        private PageMediaSize? MediaSizeForDocument()
        {
            try
            {
                if (_queue is null || _pageDipW.Length == 0) return null;
                double pw = _pageDipW[0], ph = _pageDipH[0];
                if (pw > ph) (pw, ph) = (ph, pw);   // portrait-normalize
                var caps = _queue.GetPrintCapabilities();
                foreach (var ms in caps.PageMediaSizeCapability)
                {
                    if (ms is null || !ms.Width.HasValue || !ms.Height.HasValue) continue;
                    double w = ms.Width.Value, h = ms.Height.Value;
                    if (w > h) (w, h) = (h, w);
                    if (Math.Abs(w - pw) <= 6 && Math.Abs(h - ph) <= 6) return ms;
                }
            }
            catch { /* driver quirk - keep the printer default */ }
            return null;
        }

        private void RefreshArea()
        {
            double w = 816, h = 1056;   // Letter portrait fallback
            try
            {
                if (_queue != null)
                {
                    var pd = new PrintDialog { PrintQueue = _queue };
                    if (_driverTicket is not null) pd.PrintTicket = _driverTicket.Clone();
                    // Paper follows the document page size when the printer supports it,
                    // so the preview sheet (and the print) has no letterbox margins.
                    // A manual pick from the paper combo overrides the automatic match (#186).
                    var docMedia = _paperOverride ?? MediaSizeForDocument();
                    if (docMedia != null)
                    {
                        var t = pd.PrintTicket;
                        t.PageMediaSize = docMedia;
                        pd.PrintTicket = t;
                    }
                    if (pd.PrintableAreaWidth > 0 && pd.PrintableAreaHeight > 0)
                    {
                        w = pd.PrintableAreaWidth;
                        h = pd.PrintableAreaHeight;
                    }
                }
            }
            catch { /* keep fallback */ }

            // Normalize to the requested orientation.
            if (_landscape) { if (w < h) (w, h) = (h, w); }
            else            { if (w > h) (w, h) = (h, w); }

            _areaW = w;
            _areaH = h;
        }

        private void UpdatePreview()
        {
            _previewHost.Children.Clear();
            if (_pages.Length == 0)
            {
                _pageLabel.Text = S("Str_Print_NoPages");
                _renderLabel.Visibility = Visibility.Collapsed;
                _previousPage?.IsEnabled = false;
                _nextPage?.IsEnabled = false;
                return;
            }

            var selected = SelectedIndices();
            if (selected.Count == 0)
            {
                // Reuses the string the print-time guard already shows, so there is nothing new to
                // translate. The Pages box drives this on every keystroke, so the message appears as
                // soon as the range stops matching anything.
                _pageLabel.Text = "";
                UpdateRenderLabel();
                _previewHost.Children.Add(new TextBlock
                {
                    Text                = S("Str_Dlg_NoValidPages"),
                    Foreground          = R("MutedTextBrush"),
                    FontSize            = 12,
                    Margin              = new Thickness(24),
                    TextWrapping        = TextWrapping.Wrap,
                    TextAlignment       = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment   = VerticalAlignment.Center,
                });
                _printBtn?.IsEnabled = false;
                _previousPage?.IsEnabled = false;
                _nextPage?.IsEnabled = false;
                return;
            }
            _printBtn?.IsEnabled = !_isLoading && !_printing;
            int sheets = Math.Max(1, (selected.Count + _nUp - 1) / _nUp);
            // Spreads pair printed SHEETS, after the range, subset, reverse and pages per sheet.
            var layout = EffectiveLayout();
            var spreads = PreviewSpreads.Spreads(sheets, layout);
            int at = PreviewSpreads.SpreadOf(Math.Max(0, Math.Min(_previewIndex, sheets - 1)), sheets, layout);
            var (first, second) = spreads[at];
            _previewIndex = first;
            _previousPage?.IsEnabled = at > 0;
            _nextPage?.IsEnabled = at + 1 < spreads.Count;

            // Source pages on these sheets, taken from the SELECTED set (one for 1-up, up to _nUp for N-up).
            var allSheets = SelectedSheets();
            var shown = new List<List<int>> { allSheets[first] };
            if (second >= 0) shown.Add(allSheets[second]);
            _shownPages = [.. shown.SelectMany(s => s)];

            // Page/sheet nav label is always shown; the "Rendering X / Y" line above it appears only while
            // pages are still streaming in. 1-up shows the real page numbers (so a filtered preview reads
            // "Page 6 of 108"); N-up shows the sheet position within the selected set.
            int PageOn(List<int> s) => s.Count > 0 ? s[0] + 1 : 1;
            _pageLabel.Text = _nUp > 1
                ? (second < 0
                    ? string.Format(S("Str_Print_SheetOf"), first + 1, sheets)
                    : string.Format(S("Str_Print_SheetsOf"), first + 1, second + 1, sheets))
                : (second < 0
                    ? string.Format(S("Str_PageOf"), PageOn(shown[0]), _pages.Length)
                    : string.Format(S(PageWindowLayout.PrintPagePairLabelKey(PageOn(shown[0]), PageOn(shown[1]))),
                        PageOn(shown[0]), PageOn(shown[1]), _pages.Length));
            UpdateRenderLabel();
            _shownSheets.Clear();

            // If any page on these sheets hasn't rendered yet, show a spinner instead of composing.
            if (_shownPages.Any(i => _pages[i] is null))
            {
                _previewHost.Children.Add(BuildLoadingIndicator());
                return;
            }

            // Each sheet keeps its own drop shadow; the pair sits 12 apart, centered in the frame.
            var spread = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var idxs in shown)
            {
                var paper = ComposeSheet(idxs, _areaW, _areaH, _pages, _rasterW, _rasterH);
                var vb = new Viewbox
                {
                    Child = paper, Stretch = Stretch.Uniform,
                    Margin = new Thickness(spread.Children.Count > 0 ? PreviewSpreads.Gap : 0, 0, 0, 0),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.45 }
                };
                _shownSheets.Add(vb);
                spread.Children.Add(vb);
            }
            _previewHost.Children.Add(spread);
            FitSheets();
        }

        // Shows/hides the "Rendering X / Y" line above the page nav based on load state.
        private void UpdateRenderLabel()
        {
            if (_isLoading)
            {
                _renderLabel.Foreground = R("MutedTextBrush");
                _renderLabel.Text = string.Format(S("Str_Print_Rendering"), _loadedCount, _pages.Length);
                _renderLabel.Visibility = Visibility.Visible;
                return;
            }
            // Only incomplete pages in the current range and subset are named: those are the ones
            // that will print as shown.
            var printed = new HashSet<int>(SelectedIndices());
            List<int> incomplete = [.. _incompletePages.Where(printed.Contains)];
            if (incomplete.Count > 0)
            {
                string warning = string.Format(S("Str_Print_IncompletePages"), IncompletePageLog.Describe(incomplete));
                bool changed = _renderLabel.Text != warning || _renderLabel.Visibility != Visibility.Visible;
                _renderLabel.Foreground = R("TextBrush");
                _renderLabel.Text = warning;
                _renderLabel.Visibility = Visibility.Visible;
                if (changed)
                {
                    _announceWarning.Stop();
                    _announceWarning.Start();
                }
            }
            else
            {
                _announceWarning.Stop();
                _renderLabel.Visibility = Visibility.Collapsed;
            }
        }

        // Called (on the UI thread) by the background renderer as each page finishes.
        public void SetRenderedPage(int index, BitmapSource src, int w, int h)
        {
            if (index < 0 || index >= _pages.Length) return;
            _pages[index]   = src;
            _rasterW[index] = w;
            _rasterH[index] = h;
            _loadedCount++;

            bool onCurrentSheet = _shownPages.Contains(index);
            if (onCurrentSheet)
                UpdatePreview();                 // reveal the page (or keep spinner if sheet incomplete)
            else if (_isLoading)
                UpdateRenderLabel();
        }

        // Called once every page has rendered: enables Print and finalizes the preview. Pages whose
        // content could not all be drawn still print as shown, and the counter strip names them.
        public void FinishLoading(IReadOnlyList<int> incompletePages)
        {
            _isLoading = false;
            _incompletePages = incompletePages;
            _printBtn?.IsEnabled = true;
            UpdatePreview();
        }

        public void LoadFailed(string message)
        {
            _isLoading = false;
            _previewHost.Children.Clear();
            _previewHost.Children.Add(new TextBlock
            {
                Text                = string.Format(S("Str_Print_PreviewFailed"), message),
                Foreground          = R("MutedTextBrush"),
                TextWrapping        = TextWrapping.Wrap,
                TextAlignment       = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
                Margin              = new Thickness(24)
            });
        }

        // Spinning ring + progress text shown in the preview area while pages render.
        private StackPanel BuildLoadingIndicator()
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var ring = new System.Windows.Shapes.Ellipse
            {
                Width = 36, Height = 36, StrokeThickness = 3,
                Stroke = R("MutedTextBrush"),
                StrokeDashArray = [22, 200],
                StrokeDashCap = PenLineCap.Round,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var rot = new RotateTransform();
            ring.RenderTransform = rot;
            rot.BeginAnimation(RotateTransform.AngleProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(0.9)))
                { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            sp.Children.Add(ring);
            sp.Children.Add(new TextBlock
            {
                Text                = string.Format(S("Str_Print_Rendering"), _loadedCount, _pages.Length),
                Foreground          = R("MutedTextBrush"),
                FontSize            = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin              = new Thickness(0, 12, 0, 0)
            });
            return sp;
        }

        // Persists device-level print choices. Orientation is derived from the active page each time.
        private void SavePrintPrefs()
        {
            try
            {
                App.SetSetting("PrintGrayscale",     _grayscale    ? "1" : "0");
                App.SetSetting("PrintScaleMode",     _scaleMode.ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.SetSetting("PrintCustomPct",     _customPct.ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.SetSetting("PrintDuplexBinding", _duplexShort  ? "1" : "0");
                App.SetSetting("PrintColorManaged",  _appManagesColor ? "1" : "0");
                App.SetSetting("PrintColorProfile",  _colorProfileSha ?? "");
                App.SetSetting("PrintColorIntent",   ((int)_colorIntent).ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.SetSetting("PrintColorBpc",      _colorBpc     ? "1" : "0");
            }
            catch { /* settings are best-effort */ }
        }

        private PrintJobTicket.Settings JobSettings() => new(
            _landscape, _duplex, _grayscale, _paperOverride ?? MediaSizeForDocument(),
            _sourceOverride, _duplexShort, AppManagesColor: !_grayscale && _printerColor is not null);

        // Opens the printer driver's own preferences dialog, seeded with the current job
        // settings, then carries what was chosen there into the job and back into this window.
        private void ShowPrinterProperties()
        {
            if (_queue is null)
            {
                KillerDialog.Show(this, S("Str_Dlg_NoPrinter"), "KillerPDF",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_printing) return;

            PrintTicket? chosen;
            IntPtr window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            // This window is layered for its transparent chrome, and a driver dialog that opens
            // further dialogs of its own does not survive a layered owner. Hand the driver an
            // ordinary hidden window to own its dialog, and block this one while it is up.
            var dialogOwner = new Window
            {
                Owner = this,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight
            };
            try
            {
                var seed = _driverTicket?.Clone() ?? new PrintDialog { PrintQueue = _queue }.PrintTicket;
                if (!int.TryParse(_copiesBox.Text?.Trim(), out int copies) || copies < 1) copies = 1;
                seed = PrintJobTicket.Apply(seed, JobSettings(), copies,
                    fromDriverDialog: _driverTicket is not null, documentDuplex: _documentDuplex);
                IntPtr ownerHandle = new System.Windows.Interop.WindowInteropHelper(dialogOwner).EnsureHandle();
                EnableWindow(window, false);
                try
                {
                    chosen = PrinterDriverProperties.Show(ownerHandle, _queue, seed);
                }
                finally
                {
                    EnableWindow(window, true);
                    Activate();
                }
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, S("Str_Err_PrinterProperties") + "\n" + ex.Message,
                    "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            finally
            {
                dialogOwner.Close();
            }
            if (chosen is null) return;   // canceled: everything stays as it was

            _driverTicket = chosen;
            PrintJobTicket.DriverChoices choices = PrintJobTicket.Read(chosen);
            if (choices.Landscape is { } landscape) _orientCombo.SelectedIndex = landscape ? 1 : 0;
            if (choices.Grayscale is { } grayscale) _colorCombo.SelectedIndex = grayscale ? 1 : 0;
            if (choices.TwoSided is { } twoSided && _duplexCheck.IsEnabled) _duplexCheck.IsChecked = twoSided;
            if (choices.ShortEdge is { } shortEdge) _flipCombo.SelectedIndex = shortEdge ? 1 : 0;
            if (choices.Copies is { } chosenCopies)
                _copiesBox.Text = chosenCopies.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SelectPaper(choices.Media);
            RefreshArea();
            UpdateDriverColorConfirmation();
            UpdatePreview();
        }

        // Shows a paper size chosen in the driver dialog in the paper list, so the preview sheet
        // and the job use it instead of the automatic document match.
        private void SelectPaper(PageMediaSize? media)
        {
            if (media is null || !media.Width.HasValue || !media.Height.HasValue) return;
            PageMediaSize? automatic = MediaSizeForDocument();
            if (_paperOverride is null && automatic is not null && SamePaper(automatic, media)) return;
            int match = _paperSizes.FindIndex(size => SamePaper(size, media));
            if (match >= 0) _paperCombo.SelectedIndex = match + 1;
            else _paperOverride = media;
        }

        private static bool SamePaper(PageMediaSize a, PageMediaSize b) =>
            a.Width.HasValue && a.Height.HasValue && b.Width.HasValue && b.Height.HasValue
            && Math.Abs(a.Width.Value - b.Width.Value) <= 1
            && Math.Abs(a.Height.Value - b.Height.Value) <= 1;

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static partial bool EnableWindow(IntPtr window,
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool enable);

        private async void DoPrint()
        {
            if (_printing || Canceled || !IsLoaded) return;
            CancellationToken cancellationToken = _printCancellation.Token;
            if (_queue == null)
            {
                KillerDialog.Show(this, S("Str_Dlg_NoPrinter"), "KillerPDF",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Same list the preview and sheet count walk, so the odd/even subset (#134) reaches the
            // job as well - calling ParseRange directly here skipped it and printed every page.
            var indices = SelectedIndices();
            if (indices.Count == 0)
            {
                KillerDialog.Show(this, S("Str_Dlg_NoValidPages"), "KillerPDF",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(_copiesBox.Text?.Trim(), out int copies) || copies < 1)
                copies = 1;

            // The 300 DPI re-rasterize below (plus the compose + spool) runs long enough on real
            // documents that the window froze with no feedback - it read as a crash. Cover the card
            // with a progress scrim, push the heavy rasterization onto a background thread, and only
            // return to the PDF once the job is handed to the spooler.
            var overlay = ShowPrintOverlay(out TextBlock statusText);
            _printing = true;
            _printBtn.IsEnabled = false;

            try
            {
                // Give the dispatcher one pass to actually paint the scrim BEFORE any work below.
                // Building the PrintDialog and reading PrintableAreaWidth queries the printer driver and
                // can stall for a beat; without this yield that stall happens while the old frame is still
                // on screen, so the click-to-scrim change looks laggy. Resuming at Background priority
                // (below Render) guarantees the scrim's render pass has run first.
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                cancellationToken.ThrowIfCancellationRequested();

                SavePrintPrefs();   // remember printer / orientation / color / two-sided for next time

                var pd = new PrintDialog { PrintQueue = _queue };
                // Start from the settings chosen in the printer driver's dialog when there are any.
                var ticket = _driverTicket?.Clone() ?? pd.PrintTicket;
                // Copies are produced by replicating the page sequence in the FixedDocument below
                // (see the outer copy loop), so the ticket itself only ever requests a single copy.
                // Relying on PrintTicket.CopyCount produced an extra copy on some printers (issue #83).
                // The paper is the same pick the preview used: the manual combo choice when one is
                // set, otherwise the automatic document-size match (see MediaSizeForDocument, #186).
                ticket = PrintJobTicket.Apply(ticket, JobSettings(), copies: 1,
                    fromDriverDialog: _driverTicket is not null, documentDuplex: _documentDuplex);
                pd.PrintTicket = ticket;

                double aw = pd.PrintableAreaWidth, ah = pd.PrintableAreaHeight;
                if (_landscape) { if (aw < ah) (aw, ah) = (ah, aw); }
                else            { if (aw > ah) (aw, ah) = (ah, aw); }
                if (aw <= 0 || ah <= 0) { aw = _areaW; ah = _areaH; }

                // Re-rasterize ONLY the selected pages at a true 300 DPI from the source, so the spooled
                // output is crisp regardless of the lighter preview rasters. Held only for this print call.
                // Frozen bitmaps cross threads freely, so the whole loop runs off the UI thread and reports
                // "Preparing page X of N" back to the scrim, keeping the window painting throughout.
                var hiPages = new BitmapSource?[_pages.Length];
                var hiW = new int[_pages.Length];
                var hiH = new int[_pages.Length];
                var layout = CurrentLayout();
                int total = indices.Count;
                await Task.Run(() =>
                {
                    using var renderSession = PdfPageRenderSession.OpenEngineFirst(
                        _renderPath, _printDpi / 72.0, null, forPrinting: true);   // the plain print copy
                    int done = 0;
                    foreach (int idx in indices)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        done++;
                        if (idx < 0 || idx >= _pages.Length) continue;
                        // Each page renders at the size it prints on the sheet (#481), so a page far
                        // larger than the paper fits the render limit and prints as the preview shows.
                        PdfRenderedPage page = PrintPagePlacement.Render(renderSession, idx,
                            _pageDipW[idx], _pageDipH[idx], PlacementFor(idx, aw, ah, layout), _printDpi,
                            requireComplete: false, cancellationToken);
                        int w = page.Width, h = page.Height;
                        byte[] pixels = page.Pixels;
                        // KillerPDF-managed color (#520): the job carries the printer profile's
                        // device values, which the preview showed back as a soft proof.
                        layout.PrinterColor?.ConvertSrgbBgra32(pixels, cancellationToken);
                        var bs =BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);   // #141
                        bs.Freeze();
                        hiPages[idx] = bs; hiW[idx] = w; hiH[idx] = h;
                        int shown = done;
                        cancellationToken.ThrowIfCancellationRequested();
                        statusText.Dispatcher.Invoke(() =>
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            statusText.Text = string.Format(S("Str_Print_Preparing"), shown, total);
                        });
                    }
                }, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                statusText.Text = S("Str_Print_Sending");

                // Compose the sheets and spool them from a dedicated print thread - see
                // SpoolOnPrintThreadAsync for why this cannot stay on the UI thread. The sheet
                // sequence still carries the copy/duplex layout and `ticket` the orientation/color/
                // duplex, so the output is identical to the old path (issue #83 copy handling
                // unchanged - ticket.CopyCount stays 1).
                bool ok = await SpoolOnPrintThreadAsync(
                    indices, copies, aw, ah, hiPages, hiW, hiH, ticket, _queue.FullName,
                    layout with { ProofColor = false }, cancellationToken);

                if (cancellationToken.IsCancellationRequested || !IsLoaded) return;
                PrintedPageCount = ok ? indices.Count : 0;
                DialogResult = ok;
                Close();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (Canceled || !IsLoaded) return;
                RemoveOverlay(overlay);   // drop the scrim so the error dialog isn't stuck behind it
                _printing = false;
                // Re-derive Print rather than switching it straight back on: the Pages box could have
                // been retyped behind the scrim, and a range that now matches nothing must stay disabled.
                UpdatePreview();
                KillerDialog.Show(this, S("Str_Err_PrintFailed") + "\n" + ex.GetType().Name + ": " + ex.Message,
                    "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        [System.Text.RegularExpressions.GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
        private static partial System.Text.RegularExpressions.Regex CamelCaseBoundaryRegex();

        [System.Text.RegularExpressions.GeneratedRegex(@"(?<=[a-z])(?=[A-Z])|(?<=\d)(?=[A-Z])")]
        private static partial System.Text.RegularExpressions.Regex PaperNameBoundaryRegex();

        /// <summary>
        /// Composes the sheet sequence and spools it from a dedicated STA thread that owns its own
        /// Dispatcher, returning true once the job has reached the spooler.
        /// </summary>
        /// <remarks>
        /// XpsDocumentWriter.WriteAsync is asynchronous only in the sense that it returns straight
        /// away: the serialization itself runs as dispatcher work items on the CALLING thread, and
        /// every selected page has to be encoded into the XPS package there. Driven from the UI
        /// thread that starved input for the entire spool - measured on A4 at 300 DPI, roughly 320 ms
        /// of solid UI block per page with only ~6% of input-priority work items getting through, so
        /// the window sat dead (scrim included, since the scrim needs that same thread to paint)
        /// until the printer had the whole job.
        ///
        /// Frozen BitmapSources cross threads freely, and the immutable PrintLayout snapshot keeps
        /// sheet composition independent of any controls receiving keys behind the progress scrim.
        /// The FixedPages are built on, and stay on, this thread. Output is otherwise unaffected:
        /// same FixedDocument, same ticket, same spooler.
        /// </remarks>
        private Task<bool> SpoolOnPrintThreadAsync(
            List<int> indices, int copies, double aw, double ah,
            BitmapSource?[] hiPages, int[] hiW, int[] hiH, PrintTicket ticket, string queueName,
            PrintLayout layout, CancellationToken cancellationToken)
        {
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new System.Threading.Thread(() =>
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                // WriteAsync completes back on this dispatcher, so it has to be pumping before the
                // work starts - queue the job, then run the loop.
                dispatcher.BeginInvoke(new Action(async () =>
                {
                    try
                    {
                        done.TrySetResult(await ComposeAndSpool(
                            indices, copies, aw, ah, hiPages, hiW, hiH, ticket, queueName, layout, cancellationToken));
                    }
                    catch (Exception ex) { done.TrySetException(ex); }
                    finally { dispatcher.InvokeShutdown(); }
                }));
                System.Windows.Threading.Dispatcher.Run();
            });
            // STA: both the XPS serializer and the spooler reach apartment-bound COM underneath.
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "KillerPDF print spool";
            thread.Start();
            return done.Task;
        }

        /// <summary>
        /// Builds the sheet sequence and hands it to the spooler. Runs entirely on the print thread.
        /// </summary>
        private async Task<bool> ComposeAndSpool(
            List<int> indices, int copies, double aw, double ah,
            BitmapSource?[] hiPages, int[] hiW, int[] hiH, PrintTicket ticket, string queueName,
            PrintLayout layout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fixedDoc = new FixedDocument();
            // Group the selected pages into sheets of layout.NUp and compose each sheet (margins +
            // alignment + scale are all handled inside ComposeSheet, shared with the preview).
            // The whole sheet sequence is emitted `copies` times so the app controls the copy
            // count directly rather than trusting PrintTicket.CopyCount (issue #83).
            // Under two-sided printing an odd-sheet copy would leave the next copy starting on the
            // back of this copy's last sheet. Pad each copy (bar the last) with a blank sheet so every
            // copy begins on a fresh front side.
            int sheetsPerCopy = (indices.Count + layout.NUp - 1) / layout.NUp;
            bool padForDuplex = layout.Duplex && copies > 1 && (sheetsPerCopy % 2 == 1);
            for (int copy = 0; copy < copies; copy++)
            {
                foreach (List<int> chunk in PrintJobTicket.Sheets(indices, layout.NUp, layout.Reverse))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var fp = new FixedPage { Width = aw, Height = ah };
                    var sheet = ComposeSheet(chunk, aw, ah, hiPages, hiW, hiH, layout);
                    FixedPage.SetLeft(sheet, 0);
                    FixedPage.SetTop(sheet, 0);
                    fp.Children.Add(sheet);
                    fp.Measure(new Size(aw, ah));
                    fp.Arrange(new Rect(new Point(), new Size(aw, ah)));

                    var pc = new PageContent();
                    ((IAddChild)pc).AddChild(fp);
                    fixedDoc.Pages.Add(pc);
                }

                if (padForDuplex && copy < copies - 1)
                {
                    var blank = new FixedPage { Width = aw, Height = ah };
                    blank.Measure(new Size(aw, ah));
                    blank.Arrange(new Rect(new Point(), new Size(aw, ah)));
                    var bpc = new PageContent();
                    ((IAddChild)bpc).AddChild(blank);
                    fixedDoc.Pages.Add(bpc);
                }
            }

            // A PrintQueue holds a spooler handle opened by whichever thread created it, so this
            // thread opens its own by name rather than borrowing the one the dialog is holding.
            cancellationToken.ThrowIfCancellationRequested();
            using var server = new LocalPrintServer();
            using var queue  = ResolveQueue(server, queueName);

            var writer = PrintQueue.CreateXpsDocumentWriter(queue);
            var spooled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            writer.WritingCompleted += (_, ev) =>
            {
                if (ev.Error is not null)  spooled.TrySetException(ev.Error);
                else if (ev.Cancelled)     spooled.TrySetResult(false);
                else                       spooled.TrySetResult(true);
            };
            writer.WritingCancelled += (_, _) => spooled.TrySetResult(false);
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            bool writing = false;
            using CancellationTokenRegistration cancel = cancellationToken.Register(() =>
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (writing && !spooled.Task.IsCompleted) writer.CancelAsync();
                })));
            // Write the FixedDocument itself, NOT its DocumentPaginator: the paginator path makes the
            // XPS serializer wrap each page's Visual in a fresh FixedPage, but the Visual already IS a
            // FixedPage - "FixedPage cannot contain another FixedPage". The FixedDocument overload
            // serializes the existing FixedPages directly.
            cancellationToken.ThrowIfCancellationRequested();
            writing = true;
            try
            {
                writer.WriteAsync(fixedDoc, ticket);
                return await spooled.Task;
            }
            finally { writing = false; }
        }

        /// <summary>
        /// Reopens a print queue by name on the calling thread. The dialog enumerates local queues
        /// and connections off the local server, so its FullName resolves here too; fall back to
        /// matching that same enumeration for the names the spooler will not take directly.
        /// </summary>
        private static PrintQueue ResolveQueue(LocalPrintServer server, string fullName)
        {
            try { return server.GetPrintQueue(fullName); }
            catch
            {
                var match = server
                    .GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                    .FirstOrDefault(q => q.FullName == fullName);
                if (match != null) return match;
                throw;
            }
        }

        // Body scrim with a spinner + live status line, shown while a print job rasterizes and
        // spools. It is painted last over _rootGrid, so its background swallows clicks and the
        // controls underneath cannot be re-triggered mid-print. Returns the scrim; `status` is its
        // message line, updated as the job progresses.
        private Border ShowPrintOverlay(out TextBlock status)
        {
            var ring = new System.Windows.Shapes.Ellipse
            {
                Width = 40, Height = 40, StrokeThickness = 3,
                Stroke = R("MutedTextBrush"),
                StrokeDashArray = [24, 200],
                StrokeDashCap = PenLineCap.Round,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var rot = new RotateTransform();
            ring.RenderTransform = rot;
            rot.BeginAnimation(RotateTransform.AngleProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(0.9)))
                { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });

            status = new TextBlock
            {
                Text                = S("Str_Print_PreparingToPrint"),
                Foreground          = R("TextBrush"),
                FontSize            = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin              = new Thickness(0, 14, 0, 0)
            };

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(ring);
            stack.Children.Add(status);

            // Veil in the card's own color at high opacity, so the scrim reads on either theme.
            var veil = RColor("BackgroundBrush");
            var overlay = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(232, veil.R, veil.G, veil.B)),
                Child      = stack
            };
            Panel.SetZIndex(overlay, 99);
            _rootGrid.Children.Add(overlay);
            return overlay;
        }

        private void RemoveOverlay(Border overlay) => _rootGrid.Children.Remove(overlay);

        // Parses "1-3,5" style ranges into sorted 0-based indices. Blank = all pages; a range that
        // matches no page returns empty and the callers surface it.
        private static List<int> ParseRange(string? text, int count)
        {
            text = text?.Trim() ?? "";
            if (text.Length == 0) return [.. Enumerable.Range(0, count)];

            var set = new SortedSet<int>();
            foreach (var raw in text.Split(','))
            {
                var part = raw.Trim();
                if (part.Length == 0) continue;
                if (part.Contains('-'))
                {
                    var seg = part.Split('-');
                    if (seg.Length == 2 &&
                        int.TryParse(seg[0].Trim(), out int a) &&
                        int.TryParse(seg[1].Trim(), out int b))
                    {
                        if (a > b) (a, b) = (b, a);
                        // Clamp the ends rather than testing each i inside the loop. With the test
                        // inside, "1-2147483647" ran i++ past int.MaxValue, wrapped to int.MinValue,
                        // and i <= b was true again - the loop never ended. The Pages box drives the
                        // preview live, so that froze the app on a keystroke. Same output either way.
                        if (a < 1) a = 1;
                        if (b > count) b = count;
                        for (int i = a; i <= b; i++) set.Add(i - 1);
                    }
                }
                else if (int.TryParse(part, out int v))
                {
                    if (v >= 1 && v <= count) set.Add(v - 1);
                }
            }
            // A blank box already returned every page above, so reaching here with nothing resolved
            // means the text matched no page - a number past the end, or a typo. Return the empty
            // set and let the callers surface it. Falling back to every page here meant a slipped
            // keystroke in the Pages box silently spooled the whole document.
            return [.. set];
        }

        // Shared themed button (UiKit.Make) so the print dialog matches every other dialog.
        private static Button MakeButton(string label, bool accent) => UiKit.Make(label, accent);
    }
}
