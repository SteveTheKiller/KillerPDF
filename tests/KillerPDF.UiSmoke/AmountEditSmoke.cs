using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerPdf.Engine.Authoring;
using static DocumentStateSmoke;

// An amount opened for editing in a right-aligned column stays where it was. A 1 has room after its ink, which the
// box has to count, so the amounts here end in both kinds of digit.
internal static class AmountEditSmoke
{
    private static readonly string[] Amounts = ["1,020.00", "153.01", "80.11", "12,000.00"];

    internal static int Run(Window owner, string folder)
    {
        owner.WindowState = WindowState.Normal;
        var moved = new List<string>();
        foreach (bool turned in new[] { false, true })
        {
            var content = new PdfContentStreamBuilder();
            for (int row = 0; row < Amounts.Length; row++)
            {
                (double x, double y) = Place(turned, row, 400 - Width(Amounts[row]));
                content.BeginText().SetFont(PdfStandardFont.Helvetica, 12);
                if (turned) content.SetTextMatrix(0, 1, -1, 0, x, y); else content.MoveText(x, y);
                content.ShowLatin1Text(Amounts[row]).EndText();
            }
            string path = Path.Combine(folder, turned ? "turned-amounts.pdf" : "level-amounts.pdf");
            // The second file has a page more, which tells when it has taken the first one's place.
            PdfDocumentBuilder document = new PdfDocumentBuilder().AddPage(612, 792, content);
            File.WriteAllBytes(path, (turned ? document.AddBlankPage(612, 792) : document).Build());
            owner.GetType().GetMethod("OpenFromExternal", BindingFlags.Public | BindingFlags.Instance)!.Invoke(owner, [path]);
            var viewer = (FrameworkElement)owner.FindName("Viewer");
            Wait(() => Page(viewer) is not null && ((ListBox)owner.FindName("PageList")).Items.Count == (turned ? 2 : 1), "page of " + path);
            Pump();
            for (int row = 0; row < Amounts.Length; row++)
            {
                Canvas page = Page(viewer)!;
                double scale = page.Width / 612;
                Point OnCanvas((double X, double Y) point) => new(point.X * scale, page.Height - point.Y * scale);
                Point middle = OnCanvas(Place(turned, row, 400 - Width(Amounts[row]) / 2));
                middle.Offset(turned ? -4 * scale : 0, turned ? 0 : -4 * scale);
                viewer.GetType().GetMethod("BeginTextEditAtPosition", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(viewer, [middle, 0]);
                Pump();
                TextBox editor = Descendants<TextBox>(viewer).Single(box => box.AcceptsReturn && Equals(box.Tag, 0));
                if (editor.Text != Amounts[row]) throw new InvalidOperationException("The editor holds " + editor.Text + ", not " + Amounts[row] + ".");
                editor.UpdateLayout();
                Rect last = editor.GetRectFromCharacterIndex(editor.Text.Length - 1, trailingEdge: true);
                Point shown = editor.TransformToVisual(page).Transform(new Point(last.X, last.Y + last.Height / 2));
                Point end = OnCanvas(Place(turned, row, 400));
                double off = (turned ? end.Y - shown.Y : shown.X - end.X) / scale;
                Console.WriteLine($"{(turned ? "turned" : "level")} {Amounts[row]}: the text ends {off:0.00} points from where it did"
                    + $" ({editor.ActualWidth - last.X:0.00} units of room after it, {scale:0.000} units a point).");
                if (row == 1) AccessibilityReviewSmoke.Capture(owner, Path.Combine(folder, turned ? "turned.png" : "level.png"));
                // The box lands on whole units, so less than one is as close as it gets.
                if (Math.Abs(off) * scale >= 1) moved.Add($"{(turned ? "turned" : "level")} {Amounts[row]} by {off:0.00}");
                editor.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(editor)!, 0, System.Windows.Input.Key.Escape)
                    { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                Wait(() => !Descendants<TextBox>(viewer).Any(box => box.AcceptsReturn && Equals(box.Tag, 0)), "closed editor");
            }
        }
        if (moved.Count > 0) throw new InvalidOperationException("Amounts moved when their box opened, in points: " + string.Join(", ", moved));
        Console.WriteLine("PASS amount edit: amounts in level and turned right-aligned columns stay in place when their box opens.");
        return 0;
    }

    // Helvetica at 12 points: a digit is 6.672 wide, a comma or a period 3.336.
    private static double Width(string amount) => amount.Sum(letter => char.IsDigit(letter) ? 6.672 : 3.336);

    private static (double X, double Y) Place(bool turned, int row, double along) =>
        turned ? (250 + row * 30, along) : (along, 600 - row * 30);

    private static Canvas? Page(FrameworkElement viewer) =>
        Descendants<Canvas>(viewer).FirstOrDefault(canvas => Equals(canvas.Tag, 0) && canvas.Width > 0);
}
