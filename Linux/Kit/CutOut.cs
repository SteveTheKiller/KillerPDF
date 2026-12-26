using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace KillerFamily.Windowing;

/// <summary>On X11 without a compositor nothing is see-through, and the room for a card's shadow was a white box around every menu and
/// dialog. Here the window itself is cut down to what is solid in it, round corners included. It keeps its size, so nothing else moves.
/// Avalonia also thinks there is no compositor when one starts later without saying so. Then this is what is seen, too.</summary>
internal static class CutOut
{
    private const byte Solid = 200;   // a card, and not its shadow, which is at most 60% black
    private static readonly ConditionalWeakTable<TopLevel, object> Waiting = new(), Cut = new();
    private static bool _watching;

    /// <summary>For every menu, list, tooltip and see-through window of the app. Calling it again does nothing.</summary>
    internal static void Watch()
    {
        if (_watching || !OperatingSystem.IsLinux()) return;
        _watching = true;
        // Avalonia draws this color where it can't be see-through, and reads it once, as it builds the window. White would be as solid as a card.
        TopLevel.TransparencyBackgroundFallbackProperty.OverrideDefaultValue<PopupRoot>(Avalonia.Media.Brushes.Transparent);
        TopLevel.TransparencyLevelHintProperty.Changed.AddClassHandler<Window>((window, _) =>
        {
            if (SeeThrough(window)) window.TransparencyBackgroundFallback = Avalonia.Media.Brushes.Transparent;   // set here, or the theme's style wins
        });
        TopLevel.ClientSizeProperty.Changed.AddClassHandler<TopLevel>((top, _) => Soon(top));
        TopLevel.ActualTransparencyLevelProperty.Changed.AddClassHandler<TopLevel>((top, _) => Soon(top));
        // Something in it can show up, move or grow while the window keeps its size, and a theme can have other corners.
        Control.LoadedEvent.AddClassHandler<TopLevel>((top, _) =>
        {
            if (!SeeThrough(top)) return;
            top.LayoutUpdated -= Moved; top.LayoutUpdated += Moved;
            top.ResourcesChanged -= Again; top.ResourcesChanged += Again;
            Soon(top);
        });
    }

    private static void Moved(object? sender, EventArgs e) { if (sender is TopLevel top) Soon(top); }
    private static void Again(object? sender, ResourcesChangedEventArgs e) { if (sender is TopLevel top) Soon(top); }
    private static bool SeeThrough(TopLevel top) => top is PopupRoot || top.TransparencyLevelHint.Contains(WindowTransparencyLevel.Transparent);

    private static void Soon(TopLevel top)
    {
        if (!SeeThrough(top) || top.ActualTransparencyLevel != WindowTransparencyLevel.None && !Cut.TryGetValue(top, out _) || !Waiting.TryAdd(top, top)) return;
        Dispatcher.UIThread.Post(() => Shape(top), DispatcherPriority.Loaded);
        // And once more when a card that fades or slides in has arrived.
        DispatcherTimer.RunOnce(() => { Waiting.Remove(top); Shape(top); }, TimeSpan.FromMilliseconds(400));
    }

    private static void Shape(TopLevel top)
    {
        if (!top.IsVisible || top.TryGetPlatformHandle() is not { HandleDescriptor: "XID", Handle: var window }) return;
        try
        {
            if (top.ActualTransparencyLevel != WindowTransparencyLevel.None) { Cut.Remove(top); Set(window, null); }
            else if (Runs(top) is { Length: > 0 } runs) { Set(window, runs); Cut.AddOrUpdate(top, top); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }   // then the window stays whole
    }

    /// <summary>The solid pixels of each row, with equal rows that follow each other in one.</summary>
    private static Box[] Runs(TopLevel top)
    {
        double scale = top.RenderScaling; var size = PixelSize.FromSize(top.ClientSize, scale);
        if (size.Width < 1 || size.Height < 1 || size.Width > short.MaxValue || size.Height > short.MaxValue) return [];
        using var picture = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale)); picture.Render(top);
        int stride = size.Width * 4; var pixels = new byte[stride * size.Height]; var held = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { picture.CopyPixels(new PixelRect(size), held.AddrOfPinnedObject(), pixels.Length, stride); } finally { held.Free(); }

        var all = new List<Box>(); var row = new List<Box>(); int before = 0;   // where the row above begins in the list
        for (int y = 0; y < size.Height; y++)
        {
            row.Clear();
            for (int x = 0; x < size.Width; x++)
            {
                int from = x; while (x < size.Width && pixels[y * stride + x * 4 + 3] >= Solid) x++;
                if (x > from) row.Add(new((short)from, (short)y, (ushort)(x - from), 1));
            }
            bool same = row.Count > 0 && all.Count - before == row.Count && all[before].Y + all[before].Height == y;
            for (int i = 0; same && i < row.Count; i++) same = all[before + i].X == row[i].X && all[before + i].Width == row[i].Width;
            if (same) for (int i = before; i < all.Count; i++) all[i] = all[i] with { Height = (ushort)(all[i].Height + 1) };
            else if (row.Count > 0) { before = all.Count; all.AddRange(row); }
        }
        return [.. all];
    }

    /// <summary>X11's XRectangle.</summary>
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Box(short X, short Y, ushort Width, ushort Height);
    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] private static extern int XFlush(IntPtr display);
    [DllImport("libXext.so.6")] private static extern bool XShapeQueryExtension(IntPtr display, out int events, out int errors);
    [DllImport("libXext.so.6")] private static extern void XShapeCombineRectangles(IntPtr display, IntPtr window, int kind, int x, int y, Box[] boxes, int count, int how, int order);
    [DllImport("libXext.so.6")] private static extern void XShapeCombineMask(IntPtr display, IntPtr window, int kind, int x, int y, IntPtr mask, int how);
    private static IntPtr _display;

    /// <summary>Null means the whole window.</summary>
    private static void Set(IntPtr window, Box[]? boxes)
    {
        if (_display == IntPtr.Zero) _display = XOpenDisplay(IntPtr.Zero);
        if (_display == IntPtr.Zero || !XShapeQueryExtension(_display, out _, out _)) return;
        const int bounding = 0, set = 0, byRow = 3;
        if (boxes == null) XShapeCombineMask(_display, window, bounding, 0, 0, IntPtr.Zero, set);
        else XShapeCombineRectangles(_display, window, bounding, 0, 0, boxes, boxes.Length, set, byRow);
        XFlush(_display);
    }
}
