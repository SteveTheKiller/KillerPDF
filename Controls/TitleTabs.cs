using System;
using System.Collections.Generic;

// ============================================================
// TABS IN THE TITLE BAR
//
// The sizes and the fit every app's title bar tabs share. Where the strip goes, what it must stay
// clear of and how it is drawn stay in each app.
//
// Rules:
//   - A tab is 2px shorter than the title bar, so it stands clear of the bar's top: 27px in the
//     family's 29px bar. Its foot still tucks into the page below (TabTuck).
//   - A tab is 165px at most. It shrinks to 120px as the title bar fills up, and to 100px once it
//     is crowded. A longer name fades out and scrolls under the pointer (TabTitleScroll).
//   - KillerBench's tabs are named after tools, and several can be too long for that. It passes Fit
//     the width each open name needs. Room that is left once every tab shows then goes to the names
//     that need it, up to 240px a tab and most of it to the longest. A tab never leaves the bar for
//     that: as many show as with short names, and in a full bar they are as wide.
//   - A search box or the like beside the tabs gives up its room between those two steps: first the
//     tabs go to 120px, then the box gets narrower, then the tabs go to 100px. Room tells the app
//     how much the tabs ask for. The box is the app's own, and so is how far it shrinks or folds.
//     Work its width out from the window's width and the tabs, never from the width it has now, or
//     the two keep pushing each other at a boundary.
//   - One tab hides the strip and the second brings it back. An app whose tabs are fixed views
//     passes fixedViews and always shows them.
//   - At least 120px of title bar stays empty to drag the window by.
//   - When the tabs don't all fit, the strip stays in the title bar, shows as many as do and lists
//     the rest in its overflow menu. The open tab always shows; the app's strip sees to that.
//   - It drops into a row of its own only when not even one tab fits beside its buttons, and comes
//     back up once the window is wide enough again. A strip without an overflow menu drops as soon
//     as its tabs don't all fit.
//   - Each app has a switch that keeps the tabs in their own row, "Tabs in title bar" on the window
//     card, on at first and remembered.
//   - 98SE arranges its title bar and tabs the way the app's other themes do: the same things in the
//     bar, the tabs up or in their own row by the same rules. Its gray tabs keep their own look.
//     Its caption is short, so there it grows to the tabs instead of the tabs to the bar
//     (ClassicBar), or to whatever else rides in it when that is taller, and the tabs then take that
//     height. The open tab stands 2px under the caption's top and runs on over the page's two edge
//     lines, so it joins the page without one. The closed ones stand 2px lower behind it and end
//     where the page begins (ClassicTab). The open one is 2px wider than its place on each side
//     (ClassicOverhang), which the app passes to Fit as before. With nothing but the title in it the
//     caption has the theme's own height again, and WindowChrome's CaptionHeight follows.
//   - The title bar grows with the app size as one piece, in every theme: its height, the icon, the
//     title, the tabs, a search or address box and every button in it, all by BarScale, so nothing in
//     it has another size than its neighbors or the page. TitleBarSize.Grow does all of it in one call,
//     and in 98SE it makes the buttons fill the bar too. They draw their edges and marks on whole
//     pixels themselves (RetroCaptionFace.cs). A theme change has to call it again.
//
// ---- Wiring it up -------------------------------------------------------------------------
//   1. Copy this file unchanged. The namespace is shared on purpose, like TabTuck, and nothing in
//      it belongs to WPF, so the Linux apps compile the same file.
//   2. Work out the stretch the strip may use, in the title bar's own units: from Grab past the
//      title's last control to Gap before the caption buttons, inside the page's rounded corners.
//   3. Pass it to Fit. False means the strip's own row. A strip drawn at the app size passes the
//      stretch divided by its scale and multiplies Left and Width back.
//   4. Set the strip's height from Height, not from the tabs' padding, which leaves them short.
//
// ---- What the apps still have to change ------------------------------------------------------
//   - KillerScan: its TitleTabMax is 150 and its fit is its own. Its five views are fixed, so it
//     passes fixedViews, and 0 for overflow. Its tab height is already right.
//   - KillerShot: its TitleTabMax is 150, it goes up only with room for three tabs, the strip shows
//     from its own TabsShown, and the band keeps its row's height in the title bar.
//   - KillerShell: its strips go up only in a maximized window, by lifting the panes, and each takes
//     its pane's width. Height and Shows apply. Fit does not: it lays out one right-aligned strip.
// ============================================================
namespace KillerFamily.Windowing
{
    /// <summary>A strip that fits the title bar: its left edge and width, one tab's width, and how many tabs show.</summary>
    public struct TitleTabStrip
    {
        public double Left, Width, TabWidth;
        public int Shown;
    }

    public static class TitleTabs
    {
        /// <summary>The widest a tab gets, the narrowest while anything else in the title bar can still give up room, and
        /// the narrowest of all.</summary>
        public const double Widest = 165, Narrowest = 120, Crowded = 100;
        /// <summary>The widest a tab gets for the sake of its name, in an app that passes the names' widths to Fit.</summary>
        public const double Named = 240;
        /// <summary>The empty title bar left to drag the window by.</summary>
        public const double Grab = 120;
        /// <summary>The space between the strip and the caption buttons.</summary>
        public const double Gap = 8;
        /// <summary>How far a tab stands below the top of the title bar.</summary>
        public const double Clear = 2;

        /// <summary>How tall a tab is in a title bar of this height.</summary>
        public static double Height(double titleBar) => Math.Max(0, titleBar - Clear);

        /// <summary>The size of the title bar and everything in it at this app size: the icon, the name, the tabs and the
        /// buttons.</summary>
        /// <param name="classic">98SE. It has the same answer at the moment, and every bar says which one it is.</param>
        public static double BarScale(double appSize, bool classic) => appSize > 0 ? appSize : 1;

        /// <summary>98SE: how far the open tab runs over the page, how much lower a closed one stands, and how much wider
        /// than its place the open one is on each side.</summary>
        public const double ClassicFoot = 2, ClassicStep = 2, ClassicOverhang = 2;

        /// <summary>98SE: how tall the caption is around tabs this tall, their feet included.</summary>
        public static double ClassicBar(double tab) => Clear + Math.Max(0, tab - ClassicFoot);

        /// <summary>98SE: where a tab this tall starts and ends, down from the top of its caption.</summary>
        public static (double Top, double Bottom) ClassicTab(double tab, bool open) =>
            open ? (Clear, ClassicBar(tab) + ClassicFoot) : (Clear + ClassicStep, ClassicBar(tab));

        /// <summary>98SE: the size of the window's buttons, and of the others beside them, in a caption this tall. They fill it,
        /// with Clear over and under them, and are 2 wider than tall: 20 by 18 in a caption of 22, as the theme has them.
        /// Everything comes out in whole pixels, with as many over a button as under it.</summary>
        /// <param name="pixels">Pixels for one unit of the bar, the display's scale and the app size together.</param>
        public static (double Width, double Height) ClassicButton(double bar, double pixels)
        {
            double edge = Math.Floor(Clear * pixels + 0.5), tall = Math.Max(edge, Math.Floor(bar * pixels + 0.5) - 2 * edge);
            return ((tall + edge) / pixels, tall / pixels);
        }

        /// <summary>Whether the strip shows at all with this many tabs.</summary>
        public static bool Shows(int tabs, bool fixedViews = false) => tabs > (fixedViews ? 0 : 1);

        /// <summary>The stretch that holds every tab at Narrowest, before they get crowded. See Fit for the rest.</summary>
        public static double Room(int tabs, double before, double button) =>
            Math.Max(1, tabs) * Narrowest + Math.Max(0, before) + Math.Max(0, button);

        /// <summary>
        /// Fits the strip between two points of the title bar, right-aligned on the second. False when it has to go in
        /// its own row.
        /// </summary>
        /// <param name="before">Room the strip needs at the ends of its tabs: a foot curve left of the first one and
        /// another right of the last, or the open tab loses a foot there.</param>
        /// <param name="button">Width of the new tab button, 0 without one.</param>
        /// <param name="overflow">Width of the overflow button, which takes its room only when not every tab fits. 0 for
        /// a strip without an overflow menu, where either all tabs fit or the strip goes in its own row.</param>
        public static bool Fit(double from, double to, int tabs, double before, double button, double overflow, out TitleTabStrip strip)
        {
            strip = default;
            int open = Math.Max(1, tabs);
            double forAll = to - from - Math.Max(0, before) - Math.Max(0, button), forSome = forAll - overflow;
            bool all = open * Crowded <= forAll;
            if (!all && !(overflow > 0 && Crowded <= forSome)) return false;

            double room = all ? forAll : forSome;
            strip.Shown = all ? open : (int)(room / Crowded);
            strip.TabWidth = Math.Min(Widest, room / strip.Shown);
            strip.Width = strip.TabWidth * strip.Shown + to - from - room;
            strip.Left = to - strip.Width;
            return true;
        }

        /// <summary>
        /// The same fit for an app whose names have to stay readable. When every tab shows, the room left in the stretch goes
        /// to the tabs whose names need more than they have, in proportion to what each lacks. The strip's Width and Left
        /// include it.
        /// </summary>
        /// <param name="names">The width each open tab needs to show its whole name.</param>
        /// <param name="widths">Each tab's own width, in the same order.</param>
        public static bool Fit(double from, double to, IReadOnlyList<double> names, double before, double button, double overflow, out TitleTabStrip strip, out double[] widths)
        {
            widths = new double[names.Count];
            if (!Fit(from, to, names.Count, before, button, overflow, out strip)) return false;
            double lacking = 0;
            foreach (double name in names) lacking += Lacks(name, strip.TabWidth);
            double left = strip.Shown < names.Count ? 0 : Math.Min(lacking, Math.Max(0, to - from - strip.Width));
            for (int tab = 0; tab < widths.Length; tab++) widths[tab] = strip.TabWidth + (lacking > 0 ? left * Lacks(names[tab], strip.TabWidth) / lacking : 0);
            strip.Width += left;
            strip.Left -= left;
            return true;

            static double Lacks(double name, double has) => Math.Max(0, Math.Min(Named, name) - has);
        }
    }
}
