using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerPDF.Controls;
using KillerPDF.Services.Signing;
using KillerPDF.Services;
using Layout = KillerPDF.Controls.PageWindowLayout;
using SignLayout = KillerPDF.Controls.SignDialogLayout;
using Kit = KillerPDF.UiKit;

namespace KillerPDF
{
    /// <summary>
    /// Themed modal dialog that cryptographically signs the open PDF with a certificate (a .pfx/.p12
    /// file, or one from the Windows store) and writes a NEW signed copy. This is the real digital
    /// signature - distinct from the drawn "Signature" stamp tool, which only places a picture.
    /// Laid out like the other page windows (Transform, Stamp): the page with the visible signature on it on
    /// the left, where it is dragged to its place, and on the right the certificate, signer details and
    /// timestamp, the visible signature's settings and the signed copy's path, over Cancel and Sign.
    /// </summary>
    internal sealed class SignDocumentDialog : Window
    {
        private readonly string _sourcePdf;
        private readonly string _suggestedSource;
        private readonly string? _suggestedName;

        private RadioButton _fileRadio = null!;
        private RadioButton _storeRadio = null!;
        private TextBox _pfxBox = null!;
        private PasswordBox _pwBox = null!;
        private Button _browsePfx = null!;
        private ComboBox _storeCombo = null!;
        private readonly SigningChoices _choices;
        private ComboBox _kindCombo = null!;
        private CheckBox _lock = null!;
        private TextBlock _kindNote = null!;
        private TextBox _reasonBox = null!;
        private TextBox _locationBox = null!;
        private TextBox _contactBox = null!;
        private CheckBox _timestamp = null!;
        private TextBox _timestampServer = null!;
        private CheckBox _visibleAppearance = null!;
        private TextBox _appearanceText = null!;
        private TextBox _pageBox = null!;
        private ComboBox _positionCombo = null!;
        private TextBox _appearanceWidth = null!;
        private TextBox _appearanceHeight = null!;
        private TextBox _appearanceFontSize = null!;
        private ComboBox _handCombo = null!;
        private ComboBox _lookCombo = null!;
        private Button _deleteLook = null!;
        private FrameworkElement _options = null!;
        private SignaturePlacer _placer = null!;
        private readonly SignatureLooks _looks = new(Path.Combine(AppDataPaths.UserRoot, SignatureLooks.FileName));
        private readonly IReadOnlyList<SavedSignature> _hands;
        // A certified document takes the signature in its own field; null when the signer may choose the place.
        private readonly SigningField? _field;
        // The name on the chosen certificate once it is known, which the page shows in the signature.
        private string _signerName = "";
        // Set while the page and the settings beside it bring each other up to date.
        private bool _syncing;
        private TextBox _outputBox = null!;
        private readonly List<X509Certificate2> _storeCerts = [];
        private const string DefaultTimestampServer = "http://timestamp.digicert.com";

        // The sub-options of a certificate source sit indented under its radio button.
        private const double SourceIndent = 20;

        // Brush, never a SolidColorBrush cast: any theme (98SE among them) may state a surface as
        // a gradient, and a missing key becomes transparent instead of throwing.
        private static Brush R(string key) => Layout.ThemeBrush(Application.Current?.TryFindResource(key));

        // Localized string from the active locale dictionary (falls back to the key if missing).
        private static string L(string key) => Application.Current.TryFindResource(key) as string ?? key;

        // Pictures the signed copy left out because they could not be read, said in the result message.
        private readonly int _skippedPictures;

        public SignDocumentDialog(Window? owner, string sourcePdf, string? suggestedSource = null,
            string? suggestedName = null, int skippedPictures = 0)
        {
            _skippedPictures = skippedPictures;
            _sourcePdf = sourcePdf;
            _suggestedSource = suggestedSource ?? sourcePdf;
            _suggestedName = suggestedName;
            _choices = SigningChoices.Read(KillerPdf.Engine.Documents.PdfDocument.Open(PdfEngineIntegration.MendedSource(File.ReadAllBytes(sourcePdf))));
            _field = _choices.Field;
            var signatures = new SignatureStore();
            signatures.Load();
            _hands = signatures.Signatures;
            Title = "KillerPDF - " + L("Str_Sign_Name");
            MaxWidth = SystemParameters.WorkArea.Width;
            MaxHeight = SystemParameters.WorkArea.Height;
            UseLayoutRounding = true;
            DialogFrame.Configure(this, owner, resizable: true);
            // Reuse the main window's themed scrollbar for the small-screen scroller, as Print does.
            if (owner?.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) is Style scrollBarStyle)
                Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = scrollBarStyle;
            BuildUi();
        }

        private void BuildUi()
        {
            // Controls are created in visual order, so Tab follows what the eye reads.
            var options = new StackPanel();
            options.Children.Add(Layout.Section(L("Str_Sign_Certificate"), BuildCertificate(), out _));
            var appearance = BuildAppearance();
            options.Children.Add(Layout.HeaderRow(_visibleAppearance, appearance, L("Str_Sign_VisibleAppearance")));
            options.Children.Add(appearance);
            options.Children.Add(Layout.Section(L("Str_Sign_SaveAs"), BuildOutput(), out _));
            _options = options;
            BuildPage();

            _visibleAppearance.Checked += (_, _) => SyncAppearance();
            _visibleAppearance.Unchecked += (_, _) => SyncAppearance();
            foreach (var box in new[] { _appearanceText, _reasonBox, _locationBox, _appearanceFontSize }) box.TextChanged += (_, _) => _placer.Redraw();
            _handCombo.SelectionChanged += (_, _) => _placer.Redraw();
            _pageBox.TextChanged += (_, _) => PlaceFromFields();
            _appearanceWidth.TextChanged += (_, _) => PlaceFromFields();
            _appearanceHeight.TextChanged += (_, _) => PlaceFromFields();
            _positionCombo.SelectionChanged += (_, _) => PlaceFromFields();
            _placer.Placed += FieldsFromPage;
            _placer.PageChanged += PageTurned;
            _pfxBox.LostKeyboardFocus += (_, _) => ReadSignerName();
            _pwBox.LostKeyboardFocus += (_, _) => ReadSignerName();
            _storeCombo.SelectionChanged += (_, _) => ReadSignerName();

            // --- Buttons: Cancel then Sign, the family order, Sign as the accent on the right ----
            var cancel = MakeButton(L("Str_Sign_Cancel"), false);
            cancel.Click += (_, _) => { DialogResult = false; Close(); };
            cancel.IsCancel = true;   // Esc
            var sign = MakeButton(L("Str_Sign_Sign"), true);
            sign.Click += (_, _) => DoSign();
            sign.IsDefault = true;    // Enter
            sign.IsEnabled = _choices.CanSign;
            var footer = Layout.Footer(null, cancel, sign);

            SyncSource();
            SyncTimestamp();
            if (App.GetSetting("SignLook") is { Length: > 0 } last) ChooseLook(last);
            SyncAppearance();
            PlaceFromFields();

            // The size is kept as the window closes, and nobody chose the height a note gave it.
            Closing += (_, _) => { if (WindowState == WindowState.Normal) Height = OwnHeight; };
            // A work area narrower than the minimum window falls back to one narrow column, as Transform does.
            int columns = SystemParameters.WorkArea.Width < Layout.OptionsWidth + 24 + 282 ? 1 : 2;
            Content = DialogFrame.Frame(this, Owner, "KillerPDF - " + L("Str_Sign_TitleSuffix"),
                () => { DialogResult = false; Close(); }, Layout.Body(options, footer, _placer, out _, columns));
            DialogFrame.EnablePageSizing(this, "SignPage", _placer, fittedExtraWidth: _placer.FittedExtraWidth);
            KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.PageUp or Key.PageDown) || e.OriginalSource is TextBox { AcceptsReturn: true }) return;
                _placer.Show(_placer.PageIndex + (e.Key == Key.PageUp ? -1 : 1));
                e.Handled = true;
            };
        }

        // The page being signed on the left, from the very copy that gets signed.
        private void BuildPage()
        {
            _placer = new SignaturePlacer(PdfEngineIntegration.ReadPageInformation(_sourcePdf, null), RenderPage,
                (Owner as KillerPDF.Shell.MainWindow)?.GrainTextureSource, L("Str_Sign_VisibleAppearance"), L("Str_Sign_PlaceHelp"))
            {
                FieldPage = _field?.PageIndex,
                Face = (width, height, pixels) =>
                {
                    if (!TryNumber(_appearanceFontSize, out double size) || size is < SignatureFace.MinFontSize or > SignatureFace.MaxFontSize) size = 10;
                    var picture = SignatureFace.Picture(width, height, Look(size, _signerName.Length > 0 ? _signerName : L("Str_Sign_PreviewSigner")), pixels);
                    return Bitmap(picture.Width, picture.Height, picture.Pixels.ToArray());
                }
            };
            if (_field is not { } field) return;
            _placer.Show(field.PageIndex);
            _placer.Part = SignatureFace.PartOf(_placer.Page, field.Left, field.Bottom, field.Width, field.Height);
            _pageBox.Text = (field.PageIndex + 1).ToString(CultureInfo.CurrentCulture);
            _appearanceWidth.Text = Math.Round(_placer.Part.Width).ToString(CultureInfo.CurrentCulture);
            _appearanceHeight.Text = Math.Round(_placer.Part.Height).ToString(CultureInfo.CurrentCulture);
            _positionCombo.SelectedIndex = ByHand;
        }

        private System.Windows.Media.Imaging.BitmapSource? RenderPage(int index)
        {
            try
            {
                using var session = PdfPageRenderSession.OpenEngineFirst(_sourcePdf, 1100, 1100, null);
                var page = session.RenderPage(index);
                return page.Width > 0 && page.Height > 0 ? Bitmap(page.Width, page.Height, page.Pixels) : null;
            }
            // A page that can't be drawn can still be signed; the signature is placed on an empty sheet.
            catch (Exception error) when (error is not OutOfMemoryException) { return null; }
        }

        private static System.Windows.Media.Imaging.BitmapSource Bitmap(int width, int height, byte[] bgra)
        {
            var picture = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
            picture.Freeze();
            return picture;
        }

        // Where the certificate comes from, what the signature allows, the optional signer details, the timestamp.
        private StackPanel BuildCertificate()
        {
            var column = new StackPanel();

            // --- Certificate source --------------------------------------------------------------
            _fileRadio = Radio(L("Str_Sign_FromFile"), true);
            _storeRadio = Radio(L("Str_Sign_FromStore"), false);
            _fileRadio.Checked += (_, _) => SyncSource();
            _storeRadio.Checked += (_, _) => SyncSource();
            column.Children.Add(_fileRadio);

            var fileRow = new Grid { Margin = new Thickness(SourceIndent, 2, 0, 6) };
            fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _pfxBox = Field("", L("Str_Sign_FromFile"));
            _pfxBox.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(_pfxBox, 0);
            _browsePfx = CompactButton(L("Str_Sign_Browse"));
            _browsePfx.Click += (_, _) => BrowsePfx();
            Grid.SetColumn(_browsePfx, 1);
            fileRow.Children.Add(_pfxBox);
            fileRow.Children.Add(_browsePfx);
            column.Children.Add(fileRow);

            _pwBox = Kit.PasswordField();
            Layout.OneLine(_pwBox);
            AutomationProperties.SetName(_pwBox, L("Str_Sign_Password"));
            DimWhenDisabled(_pwBox);
            var password = Layout.Labeled(L("Str_Sign_Password"), _pwBox);
            password.Margin = new Thickness(SourceIndent, 0, 0, 6);
            column.Children.Add(password);

            column.Children.Add(_storeRadio);
            _storeCombo = Combo(L("Str_Sign_FromStore"));
            _storeCombo.Margin = new Thickness(SourceIndent, 2, 0, 0);
            try
            {
                foreach (var c in WindowsCertificateStore.ListSigningCertificates())
                {
                    _storeCerts.Add(c);
                    _storeCombo.Items.Add(new StoreCertificateProvider(c).DisplayName);
                }
            }
            catch { /* store unavailable - leave empty */ }
            if (_storeCombo.Items.Count > 0) _storeCombo.SelectedIndex = 0;
            column.Children.Add(_storeCombo);

            // --- What the signature lets others do afterward ---------------------------------------
            column.Children.Add(Layout.Divider());
            BuildKind(column);

            // --- Metadata: the optional fields in one row ---------------------------------------
            column.Children.Add(Layout.Divider());
            var details = new Grid();
            for (int i = 0; i < 5; i++)
                details.ColumnDefinitions.Add(new ColumnDefinition
                    { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
            details.Children.Add(DimensionField(L("Str_Sign_Reason"), "", 0, out _reasonBox));
            details.Children.Add(DimensionField(L("Str_Sign_Location"), "", 2, out _locationBox));
            details.Children.Add(DimensionField(L("Str_Sign_Contact"), "", 4, out _contactBox));
            column.Children.Add(details);

            // --- Trusted timestamp: the explanation rides in the tooltip ----------------------------
            column.Children.Add(Layout.Divider());
            _timestamp = SectionToggle(L("Str_Sign_Timestamp"), App.GetSetting("SignTimestamp") == "1");
            _timestamp.ToolTip = L("Str_Sign_TimestampHint");
            AutomationProperties.SetHelpText(_timestamp, L("Str_Sign_TimestampHint"));
            column.Children.Add(HeaderRow(_timestamp));
            _timestampServer = Field(App.GetSetting("SignTimestampServer") is { Length: > 0 } savedServer
                ? savedServer : DefaultTimestampServer, L("Str_Sign_TimestampServer"));
            _timestampServer.ToolTip = L("Str_Sign_TimestampHint");
            ToolTipService.SetShowOnDisabled(_timestampServer, true);
            AutomationProperties.SetHelpText(_timestampServer, L("Str_Sign_TimestampHint"));
            var server = Layout.Labeled(L("Str_Sign_TimestampServer"), _timestampServer);
            server.Margin = new Thickness(0);
            column.Children.Add(server);
            _timestamp.Checked += (_, _) => SyncTimestamp();
            _timestamp.Unchecked += (_, _) => SyncTimestamp();

            return column;
        }

        // Regular or certifying, the lock, and under them what the choice means. A kind this document can't take
        // stays in the list, dimmed, and the note says why.
        private void BuildKind(StackPanel column)
        {
            _kindCombo = Combo(L("Str_Sign_Kind"));
            foreach (string key in new[] { "Str_Sign_Regular", "Str_Sign_CertifyNone", "Str_Sign_CertifyForms", "Str_Sign_CertifyComments" })
            {
                var item = new ComboBoxItem { Content = L(key), IsEnabled = _kindCombo.Items.Count == 0 || _choices.CanCertify };
                if (!item.IsEnabled) item.Opacity = 0.4;
                _kindCombo.Items.Add(item);
            }
            _kindCombo.SelectedIndex = 0;
            _kindCombo.IsEnabled = _choices.CanSign;
            column.Children.Add(Layout.Labeled(L("Str_Sign_Kind"), _kindCombo));

            _lock = Kit.CheckBox(L("Str_Sign_Lock"));
            AutomationProperties.SetName(_lock, L("Str_Sign_Lock"));
            column.Children.Add(_lock);

            _kindNote = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            _kindNote.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            AutomationProperties.SetLiveSetting(_kindNote, AutomationLiveSetting.Polite);
            column.Children.Add(_kindNote);
            _kindCombo.SelectionChanged += (_, _) => SyncKind();
            _lock.Checked += (_, _) => SyncKind();
            _lock.Unchecked += (_, _) => SyncKind();
            SyncKind();
        }

        private SigningKind Kind => (SigningKind)Math.Max(0, _kindCombo.SelectedIndex);

        // A certification says itself what may change, so the lock belongs to a regular signature.
        private void SyncKind()
        {
            if (Kind != SigningKind.Regular) _lock.IsChecked = false;
            _lock.IsEnabled = _choices.CanSign && Kind == SigningKind.Regular;
            _lock.Opacity = _lock.IsEnabled ? 1 : 0.4;
            bool fitted = IsLoaded && NeededHeight() <= Height + 0.5;
            _kindNote.Text = string.Join("\n", _choices.Notes(Kind, _lock.IsChecked == true).Select(key => L("Str_" + key)));
            _kindNote.Visibility = _kindNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (fitted) GrowToContent(OwnHeight);
        }

        // The height the window had before a note made it taller, and the one the note gave it.
        private double _own, _grown;
        private double OwnHeight => _grown > 0 && Math.Abs(Height - _grown) < 0.5 ? _own : Height;

        // How tall the window has to be to show every option.
        private double NeededHeight() => _options.Parent is ScrollViewer scroller
            ? Math.Ceiling(ActualHeight - scroller.ActualHeight + _options.DesiredSize.Height) : ActualHeight;

        // A longer note makes the window taller instead of putting its end behind a scrollbar, and a shorter one gives
        // the height back.
        private void GrowToContent(double own)
        {
            UpdateLayout();   // the new words count only once they are laid out
            Height = Math.Min(Math.Max(own, NeededHeight()), SystemParameters.WorkArea.Height);
            KillerFamily.Windowing.WorkAreaFit.Fit(this, keepMargin: false);
            (_own, _grown) = (own, Height);
        }

        // The visible signature: its words, a handwritten signature, its place and size, and the saved looks.
        private TwoColumnPanel BuildAppearance()
        {
            var panel = new TwoColumnPanel();
            _visibleAppearance = SectionToggle(L("Str_Sign_VisibleAppearance"), true);

            _appearanceText = Field(L("Str_Sign_AppearanceDefault"), L("Str_Sign_AppearanceText"));
            _appearanceText.AcceptsReturn = true;
            _appearanceText.TextWrapping = TextWrapping.Wrap;
            _appearanceText.Height = double.NaN;
            (_appearanceText.MinHeight, _appearanceText.MaxHeight) = (76, 140);
            _appearanceText.Padding = new Thickness(6, 4, 6, 4);
            _appearanceText.VerticalContentAlignment = VerticalAlignment.Top;
            _appearanceText.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            panel.Children.Add(Layout.Labeled(L("Str_Sign_AppearanceText"), _appearanceText));

            var beside = new StackPanel();
            _handCombo = Combo(L("Str_Sign_Hand"));
            _handCombo.Items.Add(L("Str_FieldBorder_None"));
            foreach (var hand in _hands) _handCombo.Items.Add(hand.Name);
            _handCombo.SelectedIndex = 0;
            _handCombo.ToolTip = L("Str_Sign_HandHint");
            ToolTipService.SetShowOnDisabled(_handCombo, true);
            AutomationProperties.SetHelpText(_handCombo, L("Str_Sign_HandHint"));
            beside.Children.Add(Layout.Labeled(L("Str_Sign_Hand"), _handCombo));
            _positionCombo = Combo(L("Str_Sign_Position"));
            foreach (string key in new[] { "Str_Sign_BottomLeft", "Str_Sign_BottomRight", "Str_Sign_TopLeft", "Str_Sign_TopRight", "Str_Sign_ByHand" })
                _positionCombo.Items.Add(L(key));
            _positionCombo.SelectedIndex = 0;
            beside.Children.Add(Layout.Labeled(L("Str_Sign_Position"), _positionCombo));
            panel.Children.Add(beside);

            // Page, Width, Height and Text size share one row in four equal cells.
            var dimensions = new Grid();
            for (int i = 0; i < 7; i++)
                dimensions.ColumnDefinitions.Add(new ColumnDefinition
                    { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
            dimensions.Children.Add(DimensionField(L("Str_Sign_Page"), "1", 0, out _pageBox));
            dimensions.Children.Add(DimensionField(L("Str_Sign_Width"), "240", 2, out _appearanceWidth));
            dimensions.Children.Add(DimensionField(L("Str_Sign_Height"), "84", 4, out _appearanceHeight));
            dimensions.Children.Add(DimensionField(L("Str_Sign_FontSize"), "10", 6, out _appearanceFontSize));
            TwoColumnPanel.SetSpan(dimensions, true);
            panel.Children.Add(dimensions);

            // A saved look brings back the words, the sizes and the handwritten signature.
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _lookCombo = Combo(L("Str_Sign_Look"));
            var save = CompactButton(L("Str_Sign_LookSave"));
            save.ToolTip = L("Str_Sign_LookHint");
            AutomationProperties.SetHelpText(save, L("Str_Sign_LookHint"));
            _deleteLook = CompactButton(L("Str_Ctx_BmDelete"));
            save.Margin = _deleteLook.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(save, 1);
            Grid.SetColumn(_deleteLook, 2);
            row.Children.Add(_lookCombo);
            row.Children.Add(save);
            row.Children.Add(_deleteLook);
            ListLooks(null);
            _lookCombo.SelectionChanged += (_, _) => { if (!_syncing && _lookCombo.SelectedItem is string name) ChooseLook(name); };
            save.Click += (_, _) =>
            {
                var ask = new SignatureLookNameDialog(this, _lookCombo.SelectedItem as string ?? "");
                if (ask.ShowDialog() == true) SaveLook(ask.LookName);
            };
            _deleteLook.Click += (_, _) => DeleteLook();
            var looks = Layout.Labeled(L("Str_Sign_Look"), row);
            TwoColumnPanel.SetSpan(looks, true);
            panel.Children.Add(looks);

            return panel;
        }

        // Where the signed copy goes.
        private StackPanel BuildOutput()
        {
            var column = new StackPanel();
            var outRow = new Grid();
            outRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            outRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _outputBox = Field(DefaultOutputPath(), L("Str_Sign_SaveAs"));
            _outputBox.Margin = new Thickness(0, 0, 6, 0);
            var browseOut = CompactButton(L("Str_Sign_Browse"));
            browseOut.Click += (_, _) => BrowseOutput();
            Grid.SetColumn(browseOut, 1);
            outRow.Children.Add(_outputBox);
            outRow.Children.Add(browseOut);
            column.Children.Add(outRow);
            var description = Layout.Hint(string.Format(L("Str_Sign_Desc"), Path.GetFileName(_suggestedSource)));
            description.Margin = new Thickness(0, 6, 0, 0);
            column.Children.Add(description);
            return column;
        }

        private string DefaultOutputPath()
        {
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!Directory.Exists(downloads)) downloads = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!Directory.Exists(downloads)) downloads = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return SigningOutputPath.Create(_suggestedSource, App.IsCleanupOwnedPath(_suggestedSource), downloads, _suggestedName);
        }

        private void SyncTimestamp() => _timestampServer.IsEnabled = _timestamp.IsChecked == true;

        // Enable only the inputs for the selected certificate source.
        private void SyncSource()
        {
            bool file = _fileRadio.IsChecked == true;
            _pfxBox.IsEnabled = _browsePfx.IsEnabled = _pwBox.IsEnabled = file;
            _storeCombo.IsEnabled = !file;
            if (_placer is not null) ReadSignerName();
        }

        private void BrowsePfx()
        {
            var dlg = new KillerPDF.Controls.FileDialog(KillerPDF.Controls.FileDialogMode.Open)
                          { Filter = L("Str_Filter_Cert") + "|*.pfx;*.p12|" + L("Str_Filter_AllFiles") + "|*.*", Title = L("Str_Sign_ChooseCert") };
            if (dlg.ShowDialog(this) != true) return;
            _pfxBox.Text = dlg.FileName;
            ReadSignerName();
        }

        private void BrowseOutput()
        {
            var dlg = new KillerPDF.Controls.FileDialog(KillerPDF.Controls.FileDialogMode.Save)
                          { Filter = L("Str_Filter_Pdf") + "|*.pdf", Title = L("Str_Sign_SaveAs"), FileName = Path.GetFileName(_outputBox.Text) };
            string? directory = Path.GetDirectoryName(_outputBox.Text);
            if (Directory.Exists(directory)) dlg.InitialDirectory = directory;
            if (dlg.ShowDialog(this) == true) _outputBox.Text = dlg.FileName;
        }

        private void DoSign()
        {
            ICertificateProvider provider;
            if (_fileRadio.IsChecked == true)
            {
                string pfx = _pfxBox.Text?.Trim() ?? "";
                if (!File.Exists(pfx)) { Warn(L("Str_Sign_NeedCertFile")); return; }
                provider = new PfxFileCertificateProvider(pfx, _pwBox.Password);
            }
            else
            {
                int i = _storeCombo.SelectedIndex;
                if (i < 0 || i >= _storeCerts.Count) { Warn(L("Str_Sign_NoStoreCert")); return; }
                provider = new StoreCertificateProvider(_storeCerts[i]);
            }

            string output = _outputBox.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(output)) { Warn(L("Str_Sign_NeedOutput")); return; }
            if (App.IsCleanupOwnedPath(output))
            {
                _outputBox.Text = DefaultOutputPath();
                BrowseOutput();
                return;
            }
            // The default -signed.pdf name repeats, and a typed path skips Browse's prompt, so the
            // final command asks before it replaces anything (BF-A006).
            if (!Services.OutputOverwrite.Confirm(this, output, out Services.FileRevision? approved)) return;

            X509Certificate2 cert;
            try { cert = provider.GetCertificate(); }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // The raw Win32 text ("The specified network password is not correct.") is misleading -
                // nothing networked is involved. Almost always a wrong password or a non-.pfx file.
                Warn(L("Str_Sign_BadCert"));
                return;
            }
            catch (Exception ex) { Warn(L("Str_Sign_CertLoadFailed") + "\n\n" + ex.Message); return; }

            using X509Certificate2? importedCertificate = provider is PfxFileCertificateProvider ? cert : null;

            string? timestampServer = null;
            if (_timestamp.IsChecked == true)
            {
                string server = _timestampServer.Text?.Trim() ?? "";
                if (!Uri.TryCreate(server, UriKind.Absolute, out Uri? serverUri)
                    || (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
                { Warn(L("Str_Sign_BadTimestampServer")); return; }
                timestampServer = server;
            }
            App.SetSetting("SignTimestamp", _timestamp.IsChecked == true ? "1" : "0");
            if (timestampServer is not null) App.SetSetting("SignTimestampServer", timestampServer);
            App.SetSetting("SignLook", _lookCombo.SelectedItem as string ?? "");

            PdfSigner.VisibleSignatureInfo? appearance;
            try
            {
                if (!TryBuildVisibleAppearance(cert, out appearance)) return;
            }
            catch (Exception ex)
            {
                Warn(L("Str_Sign_BadAppearance") + "\n\n" + ex.Message);
                return;
            }
            // A timestamp waits on the server for up to 30 seconds, so show that work is underway.
            if (!Services.OutputOverwrite.StillAsApproved(this, output, approved)) return;
            // A damaged file is signed as its repaired copy; the signer agrees to that before attesting to it.
            if (Services.PdfEngineIntegration.SigningMends(_sourcePdf)
                && KillerDialog.Show(this, L("Str_Sign_MendedAsk"), L("Str_Sign_Name"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                new PdfSigner().Sign(_sourcePdf, output, cert,
                    new PdfSigner.SignInfo(_reasonBox.Text ?? "", _locationBox.Text ?? "",
                        _contactBox.Text ?? "", appearance, timestampServer, Kind, _lock.IsChecked == true));
            }
            catch (Exception ex)
            {
                Mouse.OverrideCursor = null;
                Warn(L(timestampServer is not null && IsTimestampFailure(ex) ? "Str_Sign_TimestampFailed" : "Str_Sign_Failed")
                    + "\n\n" + ex.GetType().Name + ": " + ex.Message);
                return;
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }

            KillerDialog.Show(this, KillerPDF.Services.PicturesSkippedNote.Append(L("Str_Dlg_SignedSavedTo") + "\n" + output,
                _skippedPictures, L("Str_Save_PicturesSkipped")), L("Str_Sign_Name"), MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }

        // The engine reports every network, reply and verification failure of the timestamp step
        // with its own exception, so it is not mistaken for a certificate problem.
        private static bool IsTimestampFailure(Exception ex) =>
            ex is KillerPdf.Engine.Signing.PdfTimestampException;

        private void Warn(string msg) => KillerDialog.Show(this, msg, L("Str_Sign_Name"), MessageBoxButton.OK, MessageBoxImage.Warning);

        // A label over a field in one of a row's cells.
        private static StackPanel DimensionField(string label, string value, int gridColumn, out TextBox box)
        {
            box = Field(value, label);
            var cell = Layout.Labeled(label, box);
            // A long label takes a second line, and the row's fields stay level.
            foreach (var words in ((DockPanel)cell.Children[0]).Children.OfType<TextBlock>()) (words.TextWrapping, words.TextTrimming) = (TextWrapping.Wrap, TextTrimming.None);
            cell.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(cell, gridColumn);
            return cell;
        }

        // ---- The visible signature --------------------------------------------------------------

        private void SyncAppearance()
        {
            bool enabled = _visibleAppearance.IsChecked == true;
            _appearanceText.IsEnabled = _appearanceFontSize.IsEnabled = _lookCombo.IsEnabled = enabled;
            _handCombo.IsEnabled = enabled && _hands.Count > 0;
            // In a certified document the signature is where its field is.
            _pageBox.IsEnabled = _positionCombo.IsEnabled = _appearanceWidth.IsEnabled = _appearanceHeight.IsEnabled = enabled && _field is null;
            _placer.ShowsSignature = enabled;
            _placer.Redraw();
        }

        private const int ByHand = 4;

        // The page follows the settings: a corner keeps its corner at any size, and a signature put somewhere by
        // hand stays there as far as the page lets it.
        private void PlaceFromFields()
        {
            if (_syncing || _placer is null || _field is not null) return;
            _syncing = true;
            if (int.TryParse(_pageBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int page)) _placer.Show(page - 1);
            _syncing = false;
            Place();
        }

        private void Place()
        {
            if (_field is not null) return;
            double width = TryNumber(_appearanceWidth, out double w) && w >= SignatureFace.MinWidth ? w : _placer.Part.Width;
            double height = TryNumber(_appearanceHeight, out double h) && h >= SignatureFace.MinHeight ? h : _placer.Part.Height;
            _placer.Part = _positionCombo.SelectedIndex is >= 0 and < ByHand and var corner
                ? SignatureFace.Corner(_placer.Page, corner is 1 or 3, corner is 2 or 3, width, height)
                : SignatureFace.Keep(_placer.Page, _placer.Part with { Width = width, Height = height });
        }

        private void PageTurned()
        {
            if (_syncing || _field is not null) return;
            _syncing = true;
            _pageBox.Text = (_placer.PageIndex + 1).ToString(CultureInfo.CurrentCulture);
            _syncing = false;
            Place();
        }

        // The settings follow the page: the signature was dragged or sized there.
        private void FieldsFromPage()
        {
            _syncing = true;
            _positionCombo.SelectedIndex = ByHand;
            _appearanceWidth.Text = Math.Round(_placer.Part.Width).ToString(CultureInfo.CurrentCulture);
            _appearanceHeight.Text = Math.Round(_placer.Part.Height).ToString(CultureInfo.CurrentCulture);
            _syncing = false;
        }

        private VisibleLook Look(double fontSize, string signer) => new(ExpandAppearanceText(_appearanceText.Text, signer), fontSize,
            PdfEngineBurn.FontFor, _handCombo.SelectedIndex > 0 ? PdfEngineBurn.Hand(_hands[_handCombo.SelectedIndex - 1]) : null, SignatureText.Shape);

        // The name on the certificate, when it can be read without asking anything.
        private void ReadSignerName()
        {
            string name = "";
            try
            {
                if (_fileRadio.IsChecked != true)
                {
                    if (_storeCombo.SelectedIndex is >= 0 and var i && i < _storeCerts.Count) name = SignerName(_storeCerts[i]);
                }
                else if (File.Exists(_pfxBox.Text?.Trim()))
                {
                    using var certificate = new PfxFileCertificateProvider(_pfxBox.Text.Trim(), _pwBox.Password).GetCertificate();
                    name = SignerName(certificate);
                }
            }
            // The password isn't in yet or is wrong, which Sign says.
            catch (Exception error) when (error is not OutOfMemoryException) { }
            if (name == _signerName) return;
            _signerName = name;
            _placer.Redraw();
        }

        private static string SignerName(X509Certificate2 certificate) =>
            certificate.GetNameInfo(X509NameType.SimpleName, false) is { Length: > 0 } name ? name : certificate.Subject;

        private string ExpandAppearanceText(string template, string signerName) => template
            .Replace("{name}", signerName, StringComparison.OrdinalIgnoreCase)
            .Replace("{date}", DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{reason}", _reasonBox.Text ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{location}", _locationBox.Text ?? "", StringComparison.OrdinalIgnoreCase);

        private static bool TryNumber(TextBox box, out double value) =>
            double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && double.IsFinite(value);

        internal bool TryBuildVisibleAppearance(X509Certificate2 certificate,
            out PdfSigner.VisibleSignatureInfo? appearance)
        {
            appearance = null;
            if (_visibleAppearance.IsChecked != true) return true;
            bool placed = _field is not null
                || (int.TryParse(_pageBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int pageNumber) && pageNumber == _placer.PageIndex + 1
                    && TryNumber(_appearanceWidth, out double width) && width >= SignatureFace.MinWidth
                    && TryNumber(_appearanceHeight, out double height) && height >= SignatureFace.MinHeight);
            if (!placed || !TryNumber(_appearanceFontSize, out double fontSize) || fontSize is < SignatureFace.MinFontSize or > SignatureFace.MaxFontSize)
            { Warn(L("Str_Sign_BadAppearance")); return false; }
            // A field too thin to see takes the signature without a drawing.
            if (_field is { } thin && (thin.Width < 1 || thin.Height < 1)) return true;

            if (_field is not null) _placer.Show(_field.PageIndex);
            var look = Look(fontSize, SignerName(certificate));
            var (left, bottom, across, up) = SignatureFace.OnPage(_placer.Page, _placer.Part);
            appearance = new PdfSigner.VisibleSignatureInfo(_placer.PageIndex, left, bottom, across, up,
                fontSize, look.Text, SignatureFace.Form(_placer.Page, _placer.Part, look));
            return true;
        }

        // ---- Saved looks ------------------------------------------------------------------------

        private void ListLooks(string? chosen)
        {
            _syncing = true;
            _lookCombo.Items.Clear();
            foreach (var look in _looks.All()) _lookCombo.Items.Add(look.Name);
            _lookCombo.SelectedIndex = chosen is null ? -1 : _lookCombo.Items.IndexOf(chosen);
            _deleteLook.IsEnabled = _lookCombo.SelectedIndex >= 0;
            _syncing = false;
        }

        internal void ChooseLook(string name)
        {
            if (_looks.All().FirstOrDefault(look => look.Name == name) is not { } look) return;
            _syncing = true;
            _lookCombo.SelectedIndex = _lookCombo.Items.IndexOf(name);
            _deleteLook.IsEnabled = _lookCombo.SelectedIndex >= 0;
            _visibleAppearance.IsChecked = true;
            _appearanceText.Text = look.Text;
            _appearanceFontSize.Text = look.FontSize.ToString("0.##", CultureInfo.CurrentCulture);
            // A handwritten signature that was deleted since is left out.
            int hand = -1;
            for (int i = 0; i < _hands.Count; i++) if (_hands[i].Id == look.SignatureId) hand = i;
            _handCombo.SelectedIndex = hand + 1;
            if (_field is null)
            {
                _appearanceWidth.Text = Math.Round(look.Width).ToString(CultureInfo.CurrentCulture);
                _appearanceHeight.Text = Math.Round(look.Height).ToString(CultureInfo.CurrentCulture);
            }
            _syncing = false;
            Place();
            _placer.Redraw();
        }

        internal void SaveLook(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            if (!TryNumber(_appearanceFontSize, out double size) || !TryNumber(_appearanceWidth, out double width) || !TryNumber(_appearanceHeight, out double height))
            { Warn(L("Str_Sign_BadAppearance")); return; }
            // A document's own field can be smaller than a signature somebody places.
            if (_field is not null) (width, height) = (Math.Max(width, SignatureFace.MinWidth), Math.Max(height, SignatureFace.MinHeight));
            var look = new SavedLook
            {
                Name = name.Trim(), Text = _appearanceText.Text ?? "", FontSize = size, Width = width, Height = height,
                SignatureId = _handCombo.SelectedIndex > 0 ? _hands[_handCombo.SelectedIndex - 1].Id : null
            };
            if (!look.IsUsable) { Warn(L("Str_Sign_BadAppearance")); return; }
            ChangeLooks(() => _looks.Save(look), look.Name);
        }

        private void DeleteLook()
        {
            if (_lookCombo.SelectedItem is string name) ChangeLooks(() => _looks.Delete(name), null);
        }

        private void ChangeLooks(Action change, string? chosen)
        {
            try { change(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Warn(error.Message); return; }
            ListLooks(chosen);
        }

        // ---- themed control helpers (the page windows' parts) ---------------------------------
        private Style? FindOwnerStyle(string key) => Owner?.TryFindResource(key) as Style;

        // An option that turns a whole section on, as Stamp's Page numbers and Watermark toggles.
        private static CheckBox SectionToggle(string text, bool on)
        {
            var check = Kit.CheckBox(text);
            check.IsChecked = on;
            check.FontSize = 12;
            check.FontWeight = FontWeights.SemiBold;
            check.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(check, text);
            return check;
        }

        // A section toggle in a 28 high header row.
        private static Border HeaderRow(CheckBox toggle) => new()
        {
            Height = Layout.HeaderHeight, Margin = new Thickness(0, 0, 0, 4), Child = toggle
        };

        private RadioButton Radio(string text, bool isChecked)
        {
            var r = new RadioButton { Content = text, IsChecked = isChecked, GroupName = "CertSource", FontSize = 12, Margin = new Thickness(0, 4, 0, 2) };
            if (FindOwnerStyle("ThemeRadio") is Style s) r.Style = s; else r.Foreground = R("TextBrush");
            return r;
        }

        private ComboBox Combo(string accessibleName)
        {
            var combo = new ComboBox();
            ApplyComboStyle(combo);
            AutomationProperties.SetName(combo, accessibleName);
            DimWhenDisabled(combo);
            return combo;
        }

        // A button beside a field, as tall as the field.
        private static Button CompactButton(string label)
        {
            var button = MakeButton(label, false);
            button.Height = Layout.ControlHeight;
            button.Padding = SignLayout.CompactButtonPadding;
            return button;
        }

        // Print's combo treatment: 26 high, the owner's themed style, the field brush only as a fallback.
        private void ApplyComboStyle(ComboBox combo)
        {
            combo.Height = Layout.ControlHeight;
            if (FindOwnerStyle("DarkComboBox") is Style s)
            {
                combo.Style = s;
            }
            else
            {
                combo.Foreground = R("TextBrush");
                combo.BorderBrush = R("CardBorderBrush");
                combo.Background = R("ComboFieldBrush");
            }
        }

        // The shared themed field (98SE's sunken bevel included), 26 high, named for screen readers.
        private static TextBox Field(string text, string accessibleName)
        {
            var tb = Kit.Field();
            tb.Text = text;
            Layout.OneLine(tb);
            AutomationProperties.SetName(tb, accessibleName);
            DimWhenDisabled(tb);
            return tb;
        }

        // The fields read as unavailable while their option is off, as they always have.
        private static void DimWhenDisabled(Control control)
            => control.IsEnabledChanged += (_, e) => control.Opacity = (bool)e.NewValue! ? 1 : 0.4;

        private static Button MakeButton(string label, bool accent) => Kit.Make(label, accent);
    }

    /// <summary>Asks what a saved look is called.</summary>
    internal sealed class SignatureLookNameDialog : Window
    {
        private readonly TextBox _name = Kit.Field();
        internal string LookName => _name.Text.Trim();

        internal SignatureLookNameDialog(Window owner, string name)
        {
            static string L(string key) => Application.Current.TryFindResource(key) as string ?? key;
            Title = "KillerPDF - " + L("Str_Sign_LookSave");
            Width = 360;
            SizeToContent = SizeToContent.Height;
            DialogFrame.Configure(this, owner, resizable: false);
            _name.Text = name;
            Layout.OneLine(_name);
            AutomationProperties.SetName(_name, L("Str_TStamp_Name"));
            var hint = Layout.Hint(L("Str_Sign_LookHint"));
            var cancel = Kit.Make(L("Str_Btn_Cancel"), false);
            cancel.IsCancel = true;
            cancel.Click += (_, _) => { DialogResult = false; Close(); };
            var save = Kit.Make(L("Str_Btn_Save"), true);
            save.IsDefault = true;
            save.IsEnabled = LookName.Length > 0;
            save.Click += (_, _) => { DialogResult = true; Close(); };
            _name.TextChanged += (_, _) => save.IsEnabled = LookName.Length > 0;
            var fields = new StackPanel { Margin = new Thickness(Layout.OptionsInset, 4, Layout.OptionsInset, 0) };
            fields.Children.Add(hint);
            fields.Children.Add(Layout.Labeled(L("Str_TStamp_Name"), _name));
            var body = new StackPanel();
            body.Children.Add(fields);
            body.Children.Add(Layout.Footer(null, cancel, save));
            Content = DialogFrame.Frame(this, owner, Title, () => { DialogResult = false; Close(); }, body);
            Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
        }
    }
}
