using Avalonia.Media.Imaging;
using KillerPDF.Services;

namespace KillerPDF.Controls;

public enum MotifPart { None, Window, Chrome, Split, Popup }

/// <summary>Trash Polka's ink on this platform: the same pieces (TrashPolkaInk), pinned to the window the same way.
/// Each surface's picture is drawn once at screen size; a resize only moves the part of it that shows.</summary>
public sealed class ThemeMotif : AvaloniaObject
{
    public static readonly AttachedProperty<MotifPart> PartProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Avalonia.Controls.Control, MotifPart>("Part");
    public static readonly AttachedProperty<string> BaseBrushProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Avalonia.Controls.Control, string>("BaseBrush", "BackgroundBrush");
    public static readonly AttachedProperty<bool> ScreenProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Avalonia.Controls.Control, bool>("Screen");
    /// <summary>The page a document is written on, and the rendered view of one. Each has an ink strength of its own,
    /// which wins over the part's.</summary>
    public static readonly AttachedProperty<bool> PageProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Avalonia.Controls.Control, bool>("Page");
    public static readonly AttachedProperty<bool> PreviewProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Avalonia.Controls.Control, bool>("Preview");
    public static void SetPage(Avalonia.Controls.Control e, bool v) => e.SetValue(PageProperty, v);
    public static bool GetPage(Avalonia.Controls.Control e) => e.GetValue(PageProperty);
    public static void SetPreview(Avalonia.Controls.Control e, bool v) => e.SetValue(PreviewProperty, v);
    public static bool GetPreview(Avalonia.Controls.Control e) => e.GetValue(PreviewProperty);
    public static void SetPart(Avalonia.Controls.Control e, MotifPart v) => e.SetValue(PartProperty, v);
    public static MotifPart GetPart(Avalonia.Controls.Control e) => e.GetValue(PartProperty);
    public static void SetBaseBrush(Avalonia.Controls.Control e, string v) => e.SetValue(BaseBrushProperty, v);
    public static string GetBaseBrush(Avalonia.Controls.Control e) => e.GetValue(BaseBrushProperty);
    public static void SetScreen(Avalonia.Controls.Control e, bool v) => e.SetValue(ScreenProperty, v);
    public static bool GetScreen(Avalonia.Controls.Control e) => e.GetValue(ScreenProperty);

    private static readonly Dictionary<(int Seed, Color Accent, Color Base, double Opacity, Size Size, double Dpi), RenderTargetBitmap> Pieces = [];
    private static bool _allWindows;
    /// <summary>Gives every window the app opens, and every card and menu, the ink behind its plain surfaces, the way the
    /// Windows half does, so no dialog marks its own. A window whose outermost surface is already marked is left alone.
    /// Call once at startup.</summary>
    internal static void EnableForAllWindows()
    {
        if (_allWindows) return;
        _allWindows = true;
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<Avalonia.Controls.Control>((e, _) =>
        {
            if (e is Avalonia.Controls.Window window) MarkWindow(window);
            else if (e is Avalonia.Controls.Primitives.PopupRoot or Avalonia.Controls.Primitives.OverlayPopupHost) MarkTree(e);
            // Bars built while the window is up paint the menu brush: marked as they load.
            else if (SurfaceOf(e) is { Part: MotifPart.Popup } s) Mark(e, s);
        });
    }

    private static void MarkWindow(Avalonia.Controls.Window window)
    {
        var root = window.Content as Avalonia.Controls.Control;
        while (root is Avalonia.Controls.UserControl { Content: Avalonia.Controls.Control inside }) root = inside;
        if (root != null && GetPart(root) == MotifPart.None) MarkTree(root);
    }

    // Which part a surface painting a palette brush becomes: the same list as the Windows half's SurfaceParts.
    private static readonly (string Key, MotifPart Part)[] SurfaceParts =
    [
        ("BackgroundBrush", MotifPart.Chrome), ("TitleBarBrush", MotifPart.Chrome),
        ("BgCanvas", MotifPart.Window), ("ContentPaneBrush", MotifPart.Window),
        ("MenuBackgroundBrush", MotifPart.Popup), ("AnnotationBarBrush", MotifPart.Popup), ("ComboPopupBrush", MotifPart.Popup),
    ];

    private static (string Key, MotifPart Part)? SurfaceOf(Avalonia.Controls.Control e)
    {
        if (e is not (Border or KillerFamily.Compat.DrawnBorder or Avalonia.Controls.Panel or Avalonia.Controls.Primitives.TemplatedControl)
            || !e.IsHitTestVisible || GetPart(e) != MotifPart.None
            || e.GetValue(Border.BackgroundProperty) is not SolidColorBrush { Color.A: 255 } brush) return null;
        foreach (var s in SurfaceParts)
            if (ReferenceEquals(e.TryFindResource(s.Key), brush)) return s;
        return null;
    }

    private static void Mark(Avalonia.Controls.Control e, (string Key, MotifPart Part) s) { SetBaseBrush(e, s.Key); SetPart(e, s.Part); }

    /// <summary>Every plain surface in a tree. Stacked ones all paint the same pinned picture, and the top one hides the rest.</summary>
    private static void MarkTree(Avalonia.Controls.Control root)
    {
        foreach (var e in Avalonia.VisualTree.VisualExtensions.GetSelfAndVisualDescendants(root).OfType<Avalonia.Controls.Control>().Take(6000).ToList())
            if (SurfaceOf(e) is { } s) Mark(e, s);
    }

    internal static void FinishComposes() { }
    private static event Action? Retuned;
    internal static void Retune() => Retuned?.Invoke();

    /// <summary>What a border was last painted with. Each border gets one, however often its part changes.</summary>
    private sealed class State { public Rect Last; public bool Painted, HadBackground, Waiting; public IBrush? Ink; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Control, State> States = [];

    static ThemeMotif()
    {
        PartProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((e, _) =>
        {
            if (!States.TryGetValue(e, out var state)) Watch(e, state = States.GetOrCreateValue(e));
            Repaint(e, state);
        });
        // A tab changes its base and strength along with its part.
        BaseBrushProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((e, _) => { if (States.TryGetValue(e, out var state)) Repaint(e, state); });
        foreach (var strength in new[] { ScreenProperty, PageProperty, PreviewProperty })
            strength.Changed.AddClassHandler<Avalonia.Controls.Control>((e, _) => { if (States.TryGetValue(e, out var state)) Repaint(e, state); });
    }

    private static void Watch(Avalonia.Controls.Control e, State state)
    {
        void Again() => Repaint(e, state);
        void Leave() { ThemeManager.ThemeChanged -= Again; Retuned -= Again; KillerFamily.Accessibility.DesktopContrast.Changed -= Again; }
        void Follow() { Leave(); ThemeManager.ThemeChanged += Again; Retuned += Again; KillerFamily.Accessibility.DesktopContrast.Changed += Again; }
        e.Loaded += (_, _) => { Follow(); Again(); };
        e.Unloaded += (_, _) => Leave();
        e.LayoutUpdated += (_, _) => Paint(e, state);
        // The app can put its plain brush back over the ink while the border stays where it is, as a document pane does
        // when its tab strip comes or goes. The ink goes on again before the next frame.
        e.PropertyChanged += (_, change) =>
        {
            if (change.Property != Border.BackgroundProperty || !state.Painted || state.Waiting || ReferenceEquals(change.NewValue, state.Ink)) return;
            state.Waiting = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { state.Waiting = false; Again(); }, Avalonia.Threading.DispatcherPriority.Render);
        };
        if (e.IsLoaded) Follow();
    }

    private static void Repaint(Avalonia.Controls.Control e, State state) { state.Last = default; Paint(e, state); }

    /// <summary>Gives back the background the ink covered. A border the ink never touched keeps its own.</summary>
    private static void Restore(Avalonia.Controls.Control e, State state)
    {
        if (!state.Painted) return;
        state.Painted = false;
        if (state.HadBackground) e.SetResourceReference(Border.BackgroundProperty, GetBaseBrush(e));
        else e.ClearValue(Border.BackgroundProperty);
    }

    private static void Paint(Avalonia.Controls.Control e, State state)
    {
        if (GetPart(e) == MotifPart.None) { Restore(e, state); return; }
        if (!e.IsLoaded || TopLevel.GetTopLevel(e) is not { } top || e.Bounds.Width <= 0) return;
        if (Avalonia.VisualExtensions.TransformToVisual(e, top) is not { } map) return;
        var place = new Rect(e.Bounds.Size).TransformToAABB(map);
        if (place == state.Last) return;
        state.Last = place;
        string key = GetBaseBrush(e);
        if (e.TryFindResource("ThemeMotif") is not true || System.Windows.SystemParameters.HighContrast ||e.TryFindResource(key) is not SolidColorBrush face || e.TryFindResource("PrimaryBrush") is not SolidColorBrush accent)
        {
            Restore(e, state);
            return;
        }
        var part = GetPart(e);
        if (part == MotifPart.Popup) place = new Rect(place.Size);   // menus and cards draw from their own corner
        double opacity = GetPreview(e) ? TrashPolkaInk.PreviewOpacity : GetPage(e) ? TrashPolkaInk.PageOpacity : part == MotifPart.Chrome ? TrashPolkaInk.BackgroundOpacity : part == MotifPart.Popup ? TrashPolkaInk.PopupOpacity : GetScreen(e) ? TrashPolkaInk.ScreenOpacity : TrashPolkaInk.PaneOpacity;
        var bounds = top.Screens?.Primary?.Bounds.Size ?? new PixelSize(1920, 1080);
        double dpi = top.RenderScaling;
        var screen = new Size(Math.Max(bounds.Width / dpi, top.Bounds.Width), Math.Max(bounds.Height / dpi, top.Bounds.Height));
        var id = (part is MotifPart.Chrome or MotifPart.Popup ? TrashPolkaInk.BackgroundSeed : TrashPolkaInk.WindowSeed, accent.Color, face.Color, opacity, screen, dpi);
        if (!Pieces.TryGetValue(id, out var picture)) Pieces[id] = picture = Draw(id.Item1, accent.Color, face.Color, opacity, screen, dpi);
        if (!state.Painted) { state.HadBackground = e.IsSet(Border.BackgroundProperty); state.Painted = true; }
        // Set through the property, because a Border and the compat layer's DrawnBorder share it but not a base class with it.
        state.Ink = new ImageBrush(picture)
        {
            // The place is measured in the window, the border in its own units. The two differ when the app is scaled.
            // Tiled, because an untiled picture is cut to the size of the shape it fills: a tab's face starts a pixel inside
            // the tab, so its last row and columns stayed empty and the pane's line showed through under the open tab.
            Stretch = Stretch.Fill, TileMode = TileMode.FlipXY,
            SourceRect = new RelativeRect(place, RelativeUnit.Absolute), DestinationRect = new RelativeRect(new Rect(e.Bounds.Size), RelativeUnit.Absolute),
            // A right-to-left window draws everything in it mirrored; the ink is turned back so it stays the same picture.
            Transform = map.M11 < 0 ? new ScaleTransform(-1, 1) : null, TransformOrigin = RelativePoint.Center,
        };
        e.SetValue(Border.BackgroundProperty, state.Ink);
    }

    private static RenderTargetBitmap Draw(int seed, Color accent, Color face, double opacity, Size screen, double dpi)
    {
        var size = new Size(Math.Ceiling(screen.Width / TrashPolkaInk.Scale), Math.Ceiling(screen.Height / TrashPolkaInk.Scale));
        var piece = TrashPolkaInk.DrawFrozen(accent, size, seed);
        var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(screen.Width * dpi), (int)Math.Ceiling(screen.Height * dpi)), new Avalonia.Vector(96 * dpi, 96 * dpi));
        using var dc = bitmap.CreateDrawingContext();
        dc.FillRectangle(new SolidColorBrush(face), new Rect(screen));
        using (KillerFamily.Compat.DrawingContext.PushLayer(dc, opacity)) using (dc.PushTransform(Matrix.CreateScale(TrashPolkaInk.Scale, TrashPolkaInk.Scale))) piece.Draw(dc);
        return bitmap;
    }
}
