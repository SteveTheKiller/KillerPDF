using Avalonia.Media.Imaging;
using KillerPDF.Services;

namespace KillerPDF.Controls;

public enum MotifPart { None, Window, Chrome, Split, Popup }

/// <summary>Trash Polka's ink on this platform: the same pieces (TrashPolkaInk), pinned to the window the same way.
/// Each surface's picture is drawn once at screen size; a resize only moves the part of it that shows.</summary>
public sealed class ThemeMotif : AvaloniaObject
{
    public static readonly AttachedProperty<MotifPart> PartProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Decorator, MotifPart>("Part");
    public static readonly AttachedProperty<string> BaseBrushProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Decorator, string>("BaseBrush", "BackgroundBrush");
    public static readonly AttachedProperty<bool> ScreenProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Decorator, bool>("Screen");
    /// <summary>The page a document is written on, and the rendered view of one. Each has an ink strength of its own,
    /// which wins over the part's.</summary>
    public static readonly AttachedProperty<bool> PageProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Decorator, bool>("Page");
    public static readonly AttachedProperty<bool> PreviewProperty = AvaloniaProperty.RegisterAttached<ThemeMotif, Decorator, bool>("Preview");
    public static void SetPage(Decorator e, bool v) => e.SetValue(PageProperty, v);
    public static bool GetPage(Decorator e) => e.GetValue(PageProperty);
    public static void SetPreview(Decorator e, bool v) => e.SetValue(PreviewProperty, v);
    public static bool GetPreview(Decorator e) => e.GetValue(PreviewProperty);
    public static void SetPart(Decorator e, MotifPart v) => e.SetValue(PartProperty, v);
    public static MotifPart GetPart(Decorator e) => e.GetValue(PartProperty);
    public static void SetBaseBrush(Decorator e, string v) => e.SetValue(BaseBrushProperty, v);
    public static string GetBaseBrush(Decorator e) => e.GetValue(BaseBrushProperty);
    public static void SetScreen(Decorator e, bool v) => e.SetValue(ScreenProperty, v);
    public static bool GetScreen(Decorator e) => e.GetValue(ScreenProperty);

    private static readonly Dictionary<(int Seed, Color Accent, Color Base, double Opacity, Size Size, double Dpi), RenderTargetBitmap> Pieces = [];
    internal static void EnableForAllWindows() { }
    internal static void FinishComposes() { }
    private static event Action? Retuned;
    internal static void Retune() => Retuned?.Invoke();

    /// <summary>What a border was last painted with. Each border gets one, however often its part changes.</summary>
    private sealed class State { public Rect Last; public bool Painted, HadBackground, Waiting; public IBrush? Ink; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Decorator, State> States = [];

    static ThemeMotif()
    {
        PartProperty.Changed.AddClassHandler<Decorator>((e, _) =>
        {
            if (!States.TryGetValue(e, out var state)) Watch(e, state = States.GetOrCreateValue(e));
            Repaint(e, state);
        });
        // A tab changes its base and strength along with its part.
        BaseBrushProperty.Changed.AddClassHandler<Decorator>((e, _) => { if (States.TryGetValue(e, out var state)) Repaint(e, state); });
        foreach (var strength in new[] { ScreenProperty, PageProperty, PreviewProperty })
            strength.Changed.AddClassHandler<Decorator>((e, _) => { if (States.TryGetValue(e, out var state)) Repaint(e, state); });
    }

    private static void Watch(Decorator e, State state)
    {
        void Again() => Repaint(e, state);
        void Follow() { ThemeManager.ThemeChanged -= Again; Retuned -= Again; ThemeManager.ThemeChanged += Again; Retuned += Again; }
        e.Loaded += (_, _) => { Follow(); Again(); };
        e.Unloaded += (_, _) => { ThemeManager.ThemeChanged -= Again; Retuned -= Again; };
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

    private static void Repaint(Decorator e, State state) { state.Last = default; Paint(e, state); }

    /// <summary>Gives back the background the ink covered. A border the ink never touched keeps its own.</summary>
    private static void Restore(Decorator e, State state)
    {
        if (!state.Painted) return;
        state.Painted = false;
        if (state.HadBackground) e.SetResourceReference(Border.BackgroundProperty, GetBaseBrush(e));
        else e.ClearValue(Border.BackgroundProperty);
    }

    private static void Paint(Decorator e, State state)
    {
        if (GetPart(e) == MotifPart.None) { Restore(e, state); return; }
        if (!e.IsLoaded || TopLevel.GetTopLevel(e) is not { } top || e.Bounds.Width <= 0) return;
        if (Avalonia.VisualExtensions.TransformToVisual(e, top) is not { } map) return;
        var place = new Rect(e.Bounds.Size).TransformToAABB(map);
        if (place == state.Last) return;
        state.Last = place;
        string key = GetBaseBrush(e);
        if (e.TryFindResource("ThemeMotif") is not true || e.TryFindResource(key) is not SolidColorBrush face || e.TryFindResource("PrimaryBrush") is not SolidColorBrush accent)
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
            Stretch = Stretch.Fill,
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
