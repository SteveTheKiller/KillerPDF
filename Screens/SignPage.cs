using System.Globalization;
using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Layout;
using KillerPDF.Services.Signing;

namespace KillerPDF.Screens
{
    /// <summary>Signs the open document with a certificate: one the phone keeps, or a certificate file. The
    /// signatures already in the document are listed first, with what they are worth. A signed document is
    /// saved at once, since a signature only counts in the file.</summary>
    internal sealed partial class SignPage : Page
    {
        // A certificate file that was used is kept in the app's folder, still locked with its password. The
        // password is asked for each time and never kept.
        private const string FileSetting = "SignFile", NameSetting = "SignName";

        private readonly StackPanel _body = new();
        private readonly TextBox _reason, _location, _contact;
        private readonly Control[] _fields;
        private readonly TextBlock _wrong;
        private SigningKey? _key;
        private bool _visible, _locks;
        private SigningKind _kind;
        private readonly Tap _sign;

        internal SignPage(AppView app) : base(app)
        {
            _reason = K.Box(W["Sign_Reason"]);
            _location = K.Box(W["Sign_Location"]);
            _contact = K.Box(W["Sign_Contact"]);
            // Made once, so what was typed stays when the screen is drawn again.
            _fields = [.. new[] { _reason, _location, _contact }.Select(box =>
            {
                var field = K.Field(box);
                field.Margin = new(0, 10, 0, 0);
                return field;
            })];
            _words = K.Box(W["Sign_AppearanceText"]);
            (_words.Text, _words.AcceptsReturn, _words.TextWrapping, _words.MinHeight) = (W["Sign_AppearanceDefault"], true, Avalonia.Media.TextWrapping.Wrap, 96);
            (_words.Margin, _words.VerticalContentAlignment) = (new(0, 12), VerticalAlignment.Top);
            _wordsField = K.Field(_words);
            _wordsField.Margin = new(0, 6, 0, 0);
            foreach (var box in new[] { _words, _reason, _location }) box.TextChanged += (_, _) => Redraw();
            _page = app.Reading?.Page ?? 0;
            _looks = new SignatureLooks(Path.Combine(app.Host.DataFolder, SignatureLooks.FileName));
            if (Settings.Get(LookSetting) is { Length: > 0 } last && _looks.All().FirstOrDefault(look => look.Name == last) is { } used)
            {
                _visible = true;
                Take(used);
            }
            _wrong = Wrong();
            _sign = K.Act("tick", W["Sign_Sign"], () => Signing = Sign());
            Child = Titled(W["Sign_Name"], _body, _sign);
            Build();
        }

        /// <summary>Done when the certificate asked for last is chosen, or it turned out not to be.</summary>
        internal Task Choosing { get; private set; } = Task.CompletedTask;

        /// <summary>Done when the signature asked for last is in the file and saved, or failed.</summary>
        internal Task Signing { get; private set; } = Task.CompletedTask;

        private string Kept => KeptIn(App.Host);

        /// <summary>Where the app keeps its copy of the certificate file that was picked last.</summary>
        internal static string KeptIn(Host host) => Path.Combine(host.DataFolder, "signing.pfx");

        private void Build()
        {
            _body.Children.Clear();
            if (App.Reading is not { } reading) return;

            var signatures = KillerPDF.Screens.Signing.Read(reading.File);
            if (signatures.Count > 0)
            {
                _body.Children.Add(Heading(W["Sig_Signatures"]));
                foreach (var (signature, keys) in signatures)
                {
                    string state = string.Join(", ", keys.Select(k => W[k]));
                    if (signature.SigningTime is { } time) state += "\n" + time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
                    _body.Children.Add(Line(signature.SignerName ?? signature.FieldName, state, null));
                }
            }

            _body.Children.Add(Heading(W["Sign_Certificate"]));
            if (_key is { } key)
                _body.Children.Add(Line(key.Name, W["CertCatalog_ValidUntil"] + " " + key.Certificate.NotAfter.ToString("d", CultureInfo.CurrentCulture), K.Icon("tick", 18, "PrimaryBrush")));
            else if (Settings.Get(NameSetting) is { Length: > 0 } name && File.Exists(Kept))
                _body.Children.Add(Line(name, Settings.Get(FileSetting), K.Icon("lock", 18, "MutedTextBrush")));
            if (App.Host.KeyChain != null)
                _body.Children.Add(K.Row(W["Phone_SignFromPhone"], () => Choosing = FromPhone(), "fingerprint"));
            _body.Children.Add(K.Row(W.Name("Sign_FromFile"), () => Choosing = FromFile(), "open"));

            var choices = SigningChoices.Read(reading.File.Document);
            _sign.IsEnabled = choices.CanSign;
            if (choices.CanCertify)
            {
                // The names are too long to sit beside the title, so they get a field of their own.
                _body.Children.Add(Label("Sign_Kind"));
                var field = Choose(W["Sign_Kind"], W[NameOf(_kind)], () => Dialogs.List(App, W["Sign_Kind"],
                    Enum.GetValues<SigningKind>().Select(kind => (W[NameOf(kind)], (string?)null, kind == _kind, (Action)(() => { _kind = kind; Build(); })))), wrap: Avalonia.Media.TextWrapping.Wrap);
                field.Margin = new(0, 6, 0, 0);
                _body.Children.Add(field);
            }
            if (choices.CanSign && _kind == SigningKind.Regular)
                _body.Children.Add(Line(W["Sign_Lock"], null, K.Switch(_locks, W["Sign_Lock"], on => { _locks = on; Build(); })));
            foreach (string note in choices.Notes(_kind, _locks))
            {
                var words = K.Text(W[note], 13, "MutedTextBrush");
                words.Margin = new(0, 8, 0, 0);
                _body.Children.Add(words);
            }

            foreach (var field in _fields) _body.Children.Add(field);

            _body.Children.Add(Line(W["Sign_VisibleAppearance"], null, K.Switch(_visible, W["Sign_VisibleAppearance"], on => { _visible = on; Build(); })));
            if (_visible) BuildVisible(reading, choices);
            _body.Children.Add(_wrong);
        }

        private static string NameOf(SigningKind kind) => kind switch
        {
            SigningKind.CertifyNoChanges => "Sign_CertifyNone",
            SigningKind.CertifyForms => "Sign_CertifyForms",
            SigningKind.CertifyComments => "Sign_CertifyComments",
            _ => "Sign_Regular",
        };

        private async Task FromPhone()
        {
            if (App.Host.KeyChain is not { } pick) return;
            try
            {
                if (await pick() is { } key) _key = key;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Sign_CertLoadFailed"] + " " + ex.Message);
            }
            Build();
        }

        private async Task FromFile()
        {
            Picked? picked = null;
            try
            {
                picked = await App.PickCertificate();
                if (picked == null) return;
                byte[] bytes;
                await using (var from = await picked.Read())
                {
                    using var copy = new MemoryStream();
                    await from.CopyToAsync(copy);
                    bytes = copy.ToArray();
                }
                if (await Unlock(bytes, picked.Name) is not { } key) return;
                Directory.CreateDirectory(App.Host.DataFolder);
                await File.WriteAllBytesAsync(Kept, bytes);
                Settings.Set(FileSetting, picked.Name);
                Settings.Set(NameSetting, key.Name);
                _key = key;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Sign_CertLoadFailed"] + " " + ex.Message);
            }
            finally { Build(); }
        }

        // Asks for the file's password until it opens or the person gives up.
        private async Task<SigningKey?> Unlock(byte[] pfx, string name)
        {
            bool wrong = false;
            while (true)
            {
                if (await Dialogs.Password(App, name, wrong) is not { } password) return null;
                try { return await Task.Run(() => SigningKey.FromFile(pfx, password)); }
                catch (CryptographicException) { wrong = true; }
            }
        }

        private async Task Sign()
        {
            if (App.Viewer is not { } viewer || App.Reading is not { } reading) return;
            // Said before a password is asked for a signature that can't be made.
            if (SigningChoices.Read(reading.File.Document) is { CanSign: false, Limit: { } limit })
            {
                _wrong.Say(W[limit]);
                return;
            }
            if (_key == null && Settings.Get(NameSetting) is { Length: > 0 } && File.Exists(Kept))
                _key = await Unlock(await File.ReadAllBytesAsync(Kept), Settings.Get(FileSetting) ?? "");
            if (_key is not { } key)
            {
                Build();
                _wrong.Say(W["Sign_ChooseCert"]);
                return;
            }
            var when = DateTimeOffset.Now;
            // A field too thin to see takes the signature without a drawing.
            var place = _visible && _part is { Width: >= 1, Height: >= 1 } ? new SignPlace(_page, _part, Look(key.Name, when)) : null;
            var details = new SignDetails(_reason.Text, _location.Text, _contact.Text, place, _kind, _locks);
            var file = reading.File;
            byte[] signed;
            try
            {
                // Drawn here, since the system writes some scripts and only on this thread.
                var drawn = KillerPDF.Screens.Signing.Appearance(file, place);
                signed = await Task.Run(() => KillerPDF.Screens.Signing.Sign(file, key, details, when, drawn));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                Build();
                _wrong.Say(W["Sign_Failed"] + " " + ex.Message);
                return;
            }
            Settings.Set(LookSetting, _visible ? _look ?? "" : "");
            await viewer.Change(_ => signed);
            App.Close(this);
            await App.Save();
        }
    }
}
