using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerFamily.Controls;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPDF.Services.Signing;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>An icon the app draws itself has the color of the icons beside it, in a list and on a dialog's button.</summary>
public sealed class DrawnIconColorTests
{
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void UpsideDownInCustomizeToolbarHasTheColorOfItsName() => Run(() =>
    {
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        ThemeManager.Apply(Theme.Dark);
        var window = new Shell.MainWindow(Array.Empty<string>()) { Width = 1100, Height = 800 };
        try
        {
            window.Show();
            Wait(1000);
            Color? icon = null, words = null;
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) =>
            {
                if (window.OwnedWindows.FirstOrDefault(w => w.IsVisible) is not { } dialog) return;
                string name = (Application.Current!.TryFindResource("Str_Ctx_UpsideDown", out var text) ? text as string : null)!;
                foreach (var list in dialog.GetVisualDescendants().OfType<ListBox>())
                    for (int i = 0; i < list.ItemCount; i++)
                        list.ScrollIntoView(i);
                var label = dialog.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == name);
                var row = label?.FindAncestorOfType<ListBoxItem>();
                if (row?.GetVisualDescendants().OfType<DrawnIcon>().FirstOrDefault() is { } drawn)
                    (icon, words) = ((drawn.BorderBrush as ISolidColorBrush)?.Color, (label!.Foreground as ISolidColorBrush)?.Color);
                dialog.Close();
            });
            timer.Start();
            typeof(Shell.MainWindow).GetMethod("OpenCustomizeToolbar", Own)!.Invoke(window, null);
            timer.Stop();
            Assert.NotNull(icon);
            Assert.Equal(words, icon);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void RemoveTrustHasTheColorOfRefreshBesideIt() => Run(() =>
    {
        ThemeManager.Apply(Theme.Dark);
        string folder = Directory.CreateDirectory(Path.Combine(Folder, "drawn icon certificates")).FullName, file = Path.Combine(folder, "test.cer");
        using (var key = RSA.Create(2048))
        {
            var request = new CertificateRequest("CN=Test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var made = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(30));
            File.WriteAllBytes(file, made.Export(X509ContentType.Cert));
        }
        var catalog = new CertificateCatalog(folder);
        catalog.Import(file);
        catalog.SetTrusted(catalog.Read(false).Single().Fingerprint, true);
        var owner = new KillerFamily.Compat.Window { Width = 500, Height = 400 };
        owner.Show();
        var dialog = new CertificateCatalogDialog(owner, catalog);
        try
        {
            dialog.Show();
            Wait(1500);
            var list = dialog.GetVisualDescendants().OfType<ListBox>().First();
            for (int i = 0; i < list.ItemCount && !Untrust().IsEffectivelyVisible; i++) { list.SelectedIndex = i; Wait(200); }
            var drawn = Untrust().GetVisualDescendants().OfType<DrawnIcon>().Single();
            var beside = Action("CertificateCatalogRefresh").GetVisualDescendants().OfType<TextBlock>().First();
            Assert.True(Untrust().IsEffectivelyVisible);
            Assert.Equal((beside.Foreground as ISolidColorBrush)?.Color, (drawn.BorderBrush as ISolidColorBrush)?.Color);
        }
        finally { dialog.Close(); owner.Close(); }

        Button Untrust() => Action("CertificateCatalogUntrust");
        Button Action(string id) => dialog.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == id);
    });
}
