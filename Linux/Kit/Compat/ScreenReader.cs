using System.Reflection;
using Avalonia.Automation.Peers;
using Avalonia.Platform;
using Avalonia.Threading;

namespace KillerFamily.Accessibility;

/// <summary>
/// What Avalonia 12 leaves out for Orca, the Linux screen reader. Its bridge to the desktop's accessibility bus (AT-SPI, in
/// Avalonia.FreeDesktop.AtSpi) never announces a live region that changed, and only the X11 backend starts it, so under
/// Wayland a screen reader finds no app at all. <see cref="Say"/> sends the announcement over that same bridge, because a
/// screen reader has to find the window it came from there. It also tells of the focus only in controls a screen reader has
/// already walked to, which Orca doesn't do by itself, so <see cref="FollowFocus"/> readies the others. The bridge is internal to Avalonia: tests/LinuxScreenReader
/// fails when an update renames a part of it, and an app then runs on without spoken messages.
/// </summary>
internal static class ScreenReader
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Polite = 1, Assertive = 2;   // AT-SPI's own numbers

    // Every type is named again in each line, because a native build drops the members of a type it can't follow through a field.
    private static readonly ConstructorInfo? Server = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiServer, Avalonia.FreeDesktop.AtSpi")?.GetConstructor(Any, Type.EmptyTypes);
    private static readonly MethodInfo? Start = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiServer, Avalonia.FreeDesktop.AtSpi")?.GetMethod("StartAsync", Any, Type.EmptyTypes);
    private static readonly MethodInfo? Add = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiServer, Avalonia.FreeDesktop.AtSpi")?.GetMethod("AddWindow", Any, [typeof(Avalonia.Automation.Peers.AutomationPeer)]);
    private static readonly MethodInfo? Remove = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiServer, Avalonia.FreeDesktop.AtSpi")?.GetMethod("RemoveWindow", Any, [typeof(Avalonia.Automation.Peers.AutomationPeer)]);
    private static readonly MethodInfo? Find = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiServer, Avalonia.FreeDesktop.AtSpi")?.GetMethod("TryGetAttachedNode", Any, [typeof(Avalonia.Automation.Peers.AutomationPeer)]);
    private static readonly PropertyInfo? Heard = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiServer, Avalonia.FreeDesktop.AtSpi")?.GetProperty("HasEventListeners", Any);
    private static readonly MethodInfo? Children = Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiNode, Avalonia.FreeDesktop.AtSpi")?.GetMethod("EnsureChildren", Any, Type.EmptyTypes);
    private static readonly PropertyInfo? Events =Type.GetType("Avalonia.FreeDesktop.AtSpi.AtSpiNode, Avalonia.FreeDesktop.AtSpi")?.GetProperty("EventObjectHandler", Any);
    private static readonly MethodInfo? Send = Type.GetType("Avalonia.FreeDesktop.AtSpi.Handlers.AtSpiEventObjectHandler, Avalonia.FreeDesktop.AtSpi")?.GetMethod("EmitSignal", Any, [typeof(string), typeof(object[])]);
    private static readonly MethodInfo? NoProperties = Type.GetType("Avalonia.FreeDesktop.AtSpi.Handlers.AtSpiEventObjectHandler, Avalonia.FreeDesktop.AtSpi")?.GetMethod("EmptyProperties", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly ConstructorInfo? Variant = Type.GetType("Avalonia.DBus.DBusVariant, Avalonia.FreeDesktop.AtSpi")?.GetConstructor([typeof(object)]);
    private static readonly PropertyInfo? X11Server = Type.GetType("Avalonia.X11.AvaloniaX11Platform, Avalonia.X11")?.GetProperty("AtSpiServer", Any);
    private static readonly PropertyInfo? Services = Type.GetType("Avalonia.AvaloniaLocator, Avalonia.Base")?.GetProperty("Current", BindingFlags.Static | BindingFlags.Public);
    private static readonly MethodInfo? Service = Type.GetType("Avalonia.AvaloniaLocator, Avalonia.Base")?.GetMethod("GetService", Any, [typeof(Type)]);

    private static readonly List<WindowBase> Open = [];
    private static object? _wayland;   // the bridge this class started

    /// <summary>False when an Avalonia update has changed a part of its bridge that this class uses.</summary>
    internal static bool Works => Server != null && Start != null && Add != null && Remove != null && Find != null && Heard != null && Children != null && Events != null
        && Send != null && NoProperties != null && Variant != null && X11Server != null && Services != null && Service != null;

    /// <summary>Puts the app's windows on the accessibility bus. Call once on the UI thread, before the first window opens, and only under Wayland.</summary>
    internal static void StartOnWayland()
    {
        // Windows, dialogs and the popups menus open in are all WindowBase, and start out not visible.
        Visual.IsVisibleProperty.Changed.AddClassHandler<WindowBase>((window, change) =>
        {
            if (change.GetNewValue<bool>())
            {
                if (!Open.Contains(window)) Open.Add(window);
                Tell(Add, window);
            }
            else if (Open.Remove(window)) Tell(Remove, window);
        });
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = ConnectAsync(), DispatcherPriority.ContextIdle);
    }

    /// <summary>Has a screen reader hear where the focus goes, on X11 and Wayland. AccessibleControls calls it once.</summary>
    internal static void FollowFocus() => Avalonia.Input.InputElement.GettingFocusEvent.AddClassHandler<Avalonia.Controls.Control>((control, e) =>
    {
        // Before the focus moves, so Avalonia finds the control on the bus and tells of it as always.
        if (ReferenceEquals(e.Source, control)) Ready(control);
    }, handledEventsToo: true);

    /// <summary>Puts a control on the accessibility bus, with everything between it and its window. Without a screen reader it does nothing.</summary>
    private static void Ready(Avalonia.Controls.Control control)
    {
        try
        {
            if (!Works || Bridge() is not { } bridge || Heard!.GetValue(bridge) is not true) return;
            var way = new Stack<Avalonia.Automation.Peers.AutomationPeer>();
            for (Avalonia.Automation.Peers.AutomationPeer? peer = ControlAutomationPeer.CreatePeerForElement(control); peer != null; peer = peer.GetParent()) way.Push(peer);
            // Each one brings its children in, from the window down.
            while (way.TryPop(out var next) && way.Count > 0 && Find!.Invoke(bridge, [next]) is { } node) Children!.Invoke(node, null);
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine($"KillerPDF: the focus wasn't told to the accessibility bus: {(e.InnerException ?? e).Message}"); }
    }

    /// <summary>
    /// Has a screen reader speak a live region's text, as raising LiveRegionChanged does on Windows. It hands the message to the
    /// bridge's queue and returns. Without a screen reader or an accessibility bus it does nothing.
    /// </summary>
    internal static void Say(Avalonia.Controls.Control region)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { Avalonia.Threading.Dispatcher.UIThread.Post(() => Say(region)); return; }
        try
        {
            if (!Works || Bridge() is not { } bridge || WindowOf(region) is not { } window) return;
            // As on Windows, a name set for screen readers goes before the text, which Avalonia's own text blocks don't do.
            string? text = Avalonia.Automation.AutomationProperties.GetName(region);
            if (string.IsNullOrWhiteSpace(text)) text = ControlAutomationPeer.CreatePeerForElement(region).GetName();
            if (string.IsNullOrWhiteSpace(text)) return;
            // From the window and not from the region itself: Avalonia makes a region's own node only once a screen reader has
            // walked to it, and Orca skips the second of two quick messages unless they come from a window.
            if (Find!.Invoke(bridge, [ControlAutomationPeer.CreatePeerForElement(window)]) is not { } node || Events!.GetValue(node) is not { } events) return;
            int how = Avalonia.Automation.AutomationProperties.GetLiveSetting(region) == Avalonia.Automation.AutomationLiveSetting.Assertive ? Assertive : Polite;
            Send!.Invoke(events, ["Announcement", new object[] { "", how, 0, Variant!.Invoke([text]), NoProperties!.Invoke(null, null)! }]);
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine($"KillerPDF: a message wasn't announced: {(e.InnerException ?? e).Message}"); }
    }

    // X11's bridge comes and goes with the desktop's accessibility setting, so it is looked up each time.
    private static object? Bridge()
    {
        if (_wayland != null) return _wayland;
        object? platform = Service!.Invoke(Services!.GetValue(null), [typeof(IWindowingPlatform)]);
        return X11Server!.DeclaringType!.IsInstanceOfType(platform) ? X11Server.GetValue(platform) : null;
    }

    private static WindowBase? WindowOf(Avalonia.Controls.Control region)
    {
        var top = TopLevel.GetTopLevel(region);
        while (top is PopupRoot popup) top = popup.ParentTopLevel;
        return top as WindowBase;
    }

    private static async Task ConnectAsync()
    {
        try
        {
            if (Server == null || Start == null || Add == null || Remove == null)
            {
                System.Diagnostics.Trace.WriteLine("KillerPDF: no screen reader support, Avalonia's AtSpiServer has changed.");
                return;
            }
            object server = Server.Invoke(null);
            await (Task)Start.Invoke(server, null)!;
            _wayland = server;
            foreach (var window in Open.ToArray()) Tell(Add, window);
        }
        // A desktop without an accessibility bus: the app runs as before.
        catch (Exception e) { System.Diagnostics.Trace.WriteLine($"KillerPDF: no accessibility bus: {(e.InnerException ?? e).Message}"); }
    }

    private static void Tell(MethodInfo? call, WindowBase window)
    {
        if (_wayland == null || call == null) return;
        try { call.Invoke(_wayland, [ControlAutomationPeer.CreatePeerForElement(window)]); }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine($"KillerPDF: a window is missing from the accessibility bus: {(e.InnerException ?? e).Message}"); }
    }
}
