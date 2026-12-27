using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>A right-click card somebody arranged in 2.0.1 looks the same after the update, whatever its icons are now: every tile
/// keeps its place, and what was hidden stays hidden. The layouts are written as 2.0.1 saved them, where a tile is the code of
/// the icon it had there, with "~" when that icon was mirrored.</summary>
public sealed class SavedCardLayoutTests
{
    private const string OneDot = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData("Thumbnail",
        "\uE8B1|\uE895|\uE771|\uE8C8|\uE7C3|spare.dividespreads|\uE7AD|spare.compare|spare.fixorientation|spare.paragraph/\uE7AD~|\uE710|\uE7C2|\uE790|\uEE6F|\uEB9F|\uE932|\uE8B9|\uE8AB|spare.reverse|spare.straighten",
        "Str_Ctx_ExtractPages Str_Ctx_UpsideDown Str_Card_CleanUp Str_Ctx_DuplicatePage Str_Ctx_InsertBlank Str_Pages_DivideSpreads Str_Ctx_RotateCWShort Str_TT_ComparePDFs Str_Pages_FixOrientation Str_Paragraph_Title",
        "Str_Ctx_RotateCCWShort Str_Ctx_InsertPages Str_Card_Move Str_Pages_Reverse Str_Pages_Straighten")]
    [InlineData("Page",
        "\uE7C4|\uE8E4|\uE895|\uE77F|\uE8B3|\uE74D|spare.fixorientation|spare.duplicate/\uE7AD|\uE7AD~|\uE8D2|\uEB9F|\uEE56|\uEE6F|\uE75C|\uE932|\uE8A1|\uE7C3|spare.deletepage",
        "Str_TT_ComparePDFs Str_Paragraph_Title Str_Ctx_UpsideDown Str_Ctx_Paste Str_Ctx_SelectAll Str_Ctx_DeleteSel Str_Pages_FixOrientation Str_Ctx_DuplicatePage",
        "Str_Ctx_RotateCWShort Str_Ctx_RotateCCWShort Str_Ctx_ClearPage Str_Card_PageTools Str_Ctx_DeletePage")]
    [InlineData("Sidebar",
        "\uE7C4|\uE710|\uE77F|\uE8B3|spare.dividespreads|spare.reverse/\uE7AD|\uE809|\uE932|\uE7C3|\uED62",
        "Str_TT_ComparePDFs Str_Lbl_Merge Str_Ctx_Paste Str_Ctx_SelectAll Str_Pages_DivideSpreads Str_Pages_Reverse",
        "Str_Pages_FixOrientation Str_Pages_Straighten Str_Lbl_Clear")]
    [InlineData("Picture",
        "\uE895|\uE8AB|\uE8C8|\uE8C6|\uE799|\uE7AD~/\uE7AD|\uE8CB|\uE8E5|\uE74E|\uE77F",
        "Str_Ctx_UpsideDown Str_Ctx_FlipHorizontal Str_Ctx_Copy Str_Ctx_Cut Str_Ctx_ResetSize Str_Ctx_RotateCCWShort",
        "Str_Ctx_RotateCWShort Str_Ctx_FlipVertical Str_Ctx_ReplacePicture Str_Ctx_Paste")]
    [InlineData("FormField",
        "\uE8EC/\uE894",
        "Str_Ctx_CopyFieldName",
        "Str_Ctx_ClearValue")]
    [InlineData("FormField",
        "\uE8EC|\uE894/",
        "Str_Ctx_CopyFieldName Str_Ctx_ClearValue",
        "")]
    public void ACardArrangedIn201KeepsItsPlacesAndItsHiddenTiles(string card, string saved, string shown, string hidden) => Run(() =>
    {
        string[] halves = saved.Split('/');
        Check(saved, shown, hidden);
        // The other way around: every tile that was hidden comes back in its place.
        Check(halves[1] + "/" + halves[0], hidden, "");

        void Check(string layout, string there, string away)
        {
            ContextMenu menu = OpenCard(card, "v2:" + layout, out var window);
            try
            {
                static string Name(string key) => ((Application.Current!.TryFindResource(key, out var text) ? text as string : null) ?? key).TrimEnd('.', '…').TrimEnd();
                var names = menu.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => AutomationProperties.GetName(b) ?? "").ToList();
                var wanted = there.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Name).ToList();
                Assert.Equal(wanted, names.Where(wanted.Contains));
                Assert.All(away.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Name), gone => Assert.DoesNotContain(gone, names));
            }
            finally { menu.Close(); App.SetSetting($"Card.{card}.Hidden", ""); window.Close(); }
        }
    });

    private static ContextMenu OpenCard(string card, string saved, out Shell.MainWindow window)
    {
        string pdf = Path.Combine(Folder, "saved card.pdf");
        if (!File.Exists(pdf)) File.WriteAllBytes(pdf, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        App.SetSetting($"Card.{card}.Hidden", saved);
        window = new Shell.MainWindow([pdf]) { Width = 1100, Height = 900 };
        window.Show();
        Wait(1500);
        ContextMenu? opened = null;
        using var _ = MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu, _) => opened = menu);
        var shell = window;
        object? Call(string method, params object?[] with) => Assert.IsAssignableFrom<MethodInfo>(typeof(Shell.MainWindow).GetMethod(method, Own)).Invoke(shell, with);
        switch (card)
        {
            case "FormField":
                var viewer = window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer");
                var show = Assert.IsAssignableFrom<MethodInfo>(typeof(PdfViewer).GetMethod("ShowFormFieldCard", Own));
                show.Invoke(viewer, [CheckBoxField(show.GetParameters()[0].ParameterType), 0, viewer]);
                break;
            case "Thumbnail":
                Open(Assert.IsAssignableFrom<ContextMenu>(Call("BuildPageCard", 0)));
                break;
            case "Sidebar":
                var menu = Assert.IsAssignableFrom<ContextMenu>(Call("MakeThemedMenu"));
                Call("FillPageAgnosticMenu", menu);
                Open(menu);
                break;
            default:
                var page = Assert.IsAssignableFrom<ContextMenu>(typeof(Shell.MainWindow).GetField("_ctxMenu", Own)?.GetValue(window));
                page.Items.Clear();
                if (card == "Page") Call("AddPageMenuItems", new Point(100, 100), 0);
                else Call("AddPictureCard", new ImageAnnotation { PageIndex = 0, ImageData = OneDot }, true);
                page.Open(shell.GetVisualDescendants().OfType<Control>().Prepend(shell).First(c => c.ContextMenu == page));
                break;
        }
        Wait(500);
        return Assert.IsAssignableFrom<ContextMenu>(opened);

        void Open(ContextMenu menu) { shell.ContextMenu = menu; menu.Open(shell); }
    }

    private static object CheckBoxField(Type type)
    {
        object field = Activator.CreateInstance(type)!;
        foreach (var (name, value) in new (string, object)[]
        {
            ("FieldType", "/Btn"), ("IsCheckBox", true), ("FieldName", "agree"), ("CurrentValue", ""), ("CurrentValues", Array.Empty<string>()),
            ("OnValue", "/Yes"), ("Description", ""), ("AppearanceFont", ""),
        })
            type.GetProperty(name)!.SetValue(field, value);
        return field;
    }
}
