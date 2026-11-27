using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerPdf.Engine.Authoring;

internal static partial class Program
{
    // #495: the session temp folder holds only what is open. Closing a tab gives its copies back at once,
    // and saving the same tab again and again does not add a copy per save.
    private static void TempRelease()
    {
        string tempRoot = Path.Combine(Folder, "data", "Temp");
        int Copies() => Directory.Exists(tempRoot)
            ? Directory.GetFiles(tempRoot, "killerpdf_*.pdf", SearchOption.AllDirectories).Length : 0;
        string Listing() => Directory.Exists(tempRoot)
            ? string.Join(", ", Directory.GetFiles(tempRoot, "killerpdf_*.pdf", SearchOption.AllDirectories).Select(Path.GetFileName)) : "";
        string first = Path.Combine(Folder, "first.pdf");
        string second = Path.Combine(Folder, "second.pdf");
        File.WriteAllBytes(first, new PdfDocumentBuilder().AddBlankPage(300, 500)
            .AddTextField(0, "value", 20, 200, 150, 25, "FIRST").Build());
        File.WriteAllBytes(second, new PdfDocumentBuilder().AddBlankPage(300, 500)
            .AddTextField(0, "value", 20, 200, 150, 25, "SECOND").Build());
        var viewer = (FrameworkElement)Owner.FindName("Viewer");
        var label = (TextBlock)Owner.FindName("FileNameLabel");

        Open(first);
        int oneTab = Copies();
        Console.WriteLine($"One tab open: {oneTab} copies ({Listing()})");
        if (oneTab == 0) throw new InvalidOperationException("Opening a PDF made no working copy, so the check measures nothing.");

        Open(second);
        if (label.Text != "second.pdf") throw new InvalidOperationException("The second PDF did not open in its own tab: " + label.Text);
        int twoTabs = Copies();
        Console.WriteLine($"Two tabs open: {twoTabs} copies ({Listing()})");
        Click((Button)Owner.FindName("CloseFileBtn"));
        Pump(400);
        if (label.Text != "first.pdf") throw new InvalidOperationException("Closing the second tab did not return to the first: " + label.Text);
        int afterClose = Copies();
        Console.WriteLine($"Second tab closed: {afterClose} copies ({Listing()})");
        if (afterClose != oneTab)
            throw new InvalidOperationException($"Closing a tab kept its copies: {afterClose} left, {oneTab} expected. {Listing()}");

        var confirm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        confirm.Tick += (_, _) =>
        {
            Window? dialog = App.Windows.Cast<Window>().LastOrDefault(window => !ReferenceEquals(window, Owner) && window.IsVisible);
            if (dialog is null) return;
            Button? yes = Descendants<Button>(dialog).FirstOrDefault(button => Text(button).Trim() == "Yes");
            if (yes is not null) QueueClick(yes);
        };
        confirm.Start();
        var counts = new List<int>();
        var written = new HashSet<string>();
        for (int save = 1; save <= 4; save++)
        {
            TextBox field = Descendants<TextBox>(viewer).Single(input => input.Text.StartsWith("FIRST", StringComparison.Ordinal));
            field.Text = "FIRST-" + save;
            Owner.Focus();
            Click((Button)Owner.FindName("SaveAsBtn"));
            Pump(500);
            counts.Add(Copies());
            // Each save must really rewrite the file, or the counts measure nothing.
            if (!written.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(first)))))
                throw new InvalidOperationException($"Save {save} did not change the file.");
            Console.WriteLine($"Save {save}: {counts[^1]} copies ({Listing()})");
        }
        confirm.Stop();
        if (counts[^1] > counts[1])
            throw new InvalidOperationException("Each save added copies: " + string.Join(", ", counts) + ". " + Listing());

        Click((Button)Owner.FindName("CloseFileBtn"));
        Pump(400);
        int empty = Copies();
        Console.WriteLine($"Last tab closed: {empty} copies ({Listing()})");
        if (empty != 0) throw new InvalidOperationException($"Closing the last tab kept {empty} copies: {Listing()}");
    }
}
