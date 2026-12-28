using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

// The family theme engine. Identical in every app: an app sets its defaults and its own tokens
// through SetDefaults, AppTokens and AppDerivedTokens at startup, and never edits this file.
// Promoted from KillerShell, the family reference for theme colors, grain and geometry.
namespace KillerPDF.Services
{
    // Fourteen palettes. SE98 cannot be written "98SE" because an enum member
    // may not start with a digit; ThemeFileName below maps it back to the real file and accent
    // folder name. Order matches KillerNotes, which is the reference for the theme set.
    public enum Theme
    {
        Dark, Light, Black, SE98, Blood, Greed, Cyanotic, Ectoplasm, Decay,
        Mourning, Sepulchre, Delirium, Malaise, TrashPolka
    }
    public enum Accent { Green, Red, Blue, Purple, Orange, Teal, Yellow, Magenta }

    /// <summary>
    /// Swaps the app-owned palette dictionary (MergedDictionaries[0]) in
    /// place at runtime; control styles bind brushes via DynamicResource so an in-place per-key
    /// update repaints everything. Persistence is pluggable (wire GetSetting/SetSetting at startup).
    /// Requires a complete Themes/{Theme}.xaml dictionary at [0].
    /// </summary>
    public static class ThemeManager
    {
        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>Killer Sans UI (Killer Sans scaled to Segoe UI proportions) with the Segoe fallback stack.</summary>
        private static readonly string AssemblyName = typeof(ThemeManager).Assembly.GetName().Name!;
        /// <summary>The interface language the font stacks are built for, a culture name such as "zh-CN".</summary>
        internal static string UiLanguage { get; private set; } = "en-US";
        internal static FontFamily KillerSansUiStack { get; private set; } = UiStack(UiLanguage);
        internal static readonly FontFamily KillerSansFont = UiFontStack.Family(new Uri("pack://application:,,,/"), "./Fonts/#Killer Sans");
        internal static FontFamily LacquerHeadingStack { get; private set; } = HeadingStack(UiLanguage);
        // The title bar's file name: Killer Sans over the language's fallbacks, so a CJK name is not left to the
        // system default face.
        internal static FontFamily KillerSansTitleStack { get; private set; } = TitleStack(UiLanguage);

        // The title and heading stacks draw CJK characters at UiFontStack.CjkScale against their Latin text (#490).
        // The UI stack keeps CJK at full size: menus, dialogs and buttons draw at 10 to 13, where 90% clogs the strokes.
        private static FontFamily UiStack(string language) =>
            UiFontStack.Family(new Uri($"pack://application:,,,/{AssemblyName};component/"), UiFontStack.For(language));
        private static FontFamily TitleStack(string language) =>
            UiFontStack.Family(new Uri("pack://application:,,,/"), UiFontStack.ScaledTitle(language));
        private static FontFamily HeadingStack(string language) =>
            UiFontStack.Family(new Uri("pack://application:,,,/"), UiFontStack.ScaledHeading(language));

        /// <summary>
        /// Builds the font stacks for an interface language and republishes the theme when they
        /// change, so every font resource bound with DynamicResource follows. A language that keeps
        /// the same stack republishes nothing.
        /// </summary>
        internal static void SetUiLanguage(string language)
        {
            // Traditional Chinese shares the Latin stack but not its caption gap.
            bool changed = UiFontStack.ScaledFor(language) != UiFontStack.ScaledFor(UiLanguage) ||
                           UiFontStack.ToolbarCaptionUnderGap(language) != UiFontStack.ToolbarCaptionUnderGap(UiLanguage);
            UiLanguage = language;
            if (!changed) return;
            KillerSansUiStack = UiStack(language);
            LacquerHeadingStack = HeadingStack(language);
            KillerSansTitleStack = TitleStack(language);
            LoadDict(Current);
        }
        /// <summary>
        /// Read a corner radius out of the live theme. For code-built controls, which cannot use a
        /// DynamicResource and so had their radii as C# literals - the exact bug that kept the
        /// panes, tabs and status bar rounded on 98SE however many times the markup was zeroed.
        /// Accepts either a CornerRadius token or a bare Double, and falls back to the literal the
        /// caller used to carry so no theme moves if a key is missing.
        /// </summary>
        public static double Radius(string key, double fallback)
        {
            var v = System.Windows.Application.Current?.TryFindResource(key);
            if (v is System.Windows.CornerRadius cr) return cr.TopLeft;
            if (v is double d) return d;
            return fallback;
        }

        internal static Color LightTitleBarColor(Brush? titleBar, Color fallback)
        {
            if (titleBar is not LinearGradientBrush gradient || gradient.GradientStops.Count == 0)
                return fallback;

            GradientStop light = gradient.GradientStops[0];
            foreach (GradientStop stop in gradient.GradientStops)
                if (stop.Offset > light.Offset) light = stop;
            return light.Color;
        }

        public static Func<string, string?> GetSetting { get; set; } = _ => null;
        public static Action<string, string> SetSetting { get; set; } = (_, _) => { };

        /// <summary>
        /// The app's own tokens, for keys only that app's views use. Called with the palette and
        /// accent merged and BEFORE the family contract below, so an app value wins over a family
        /// default; a theme file's own value has already been read and should be left alone
        /// (use <see cref="SetIfAbsent"/>).
        /// </summary>
        public static Action<ResourceDictionary, Theme, Accent>? AppTokens { get; set; }

        /// <summary>The app's tokens that are DERIVED from family tokens (a terminal surface that
        /// follows ListPaneBrush). Called after the family contract, before publishing.</summary>
        public static Action<ResourceDictionary, Theme, Accent>? AppDerivedTokens { get; set; }

        /// <summary>Sets a key only when neither the theme nor anything earlier stated it.</summary>
        public static void SetIfAbsent(ResourceDictionary dictionary, string key, object? value)
        {
            if (!dictionary.Contains(key)) dictionary[key] = value;
        }

        /// <summary>Points a key at another key's value when the theme did not state it.</summary>
        public static void Mirror(ResourceDictionary dictionary, string key, string source)
        {
            if (!dictionary.Contains(key) && dictionary.Contains(source)) dictionary[key] = dictionary[source];
        }

        // The theme and accents an app opens on before anything is saved. Each app picks the
        // pair that matches its own branding through SetDefaults; each neutral family defines its
        // own shade of an accent, so a borrowed default can open in a color the app never uses.
        private static Theme _current = Theme.Dark;
        private static Accent _darkAccent  = Accent.Blue;
        private static Accent _lightAccent = Accent.Green;
        private static Accent _blackAccent = Accent.Orange;
        private static Accent _se98Accent  = Accent.Green;
        // Trash Polka opens on Blood (Red), the accent its base palette bakes in.
        private static Accent _trashPolkaAccent = Accent.Red;

        /// <summary>Call before <see cref="Initialize"/> to set the app's first-run theme and accents.</summary>
        public static void SetDefaults(Theme theme, Accent dark, Accent light, Accent black, Accent se98)
        {
            _current = theme; _darkAccent = dark; _lightAccent = light; _blackAccent = black; _se98Accent = se98;
        }

        // A theme shown in place of the saved one and never saved: Black while a Linux desktop asks for high contrast.
        private static Theme? _standIn;

        /// <summary>The theme on screen: the stand-in while there is one, otherwise the saved theme.</summary>
        public static Theme Current => _standIn ?? _current;
        /// <summary>The theme the user picked, which a stand-in shows over. Pickers mark this one.</summary>
        public static Theme Saved => _current;
        public static Accent AccentChoiceFor(Theme t) => AccentFor(t);

        /// <summary>Shows <paramref name="theme"/> in place of the saved theme without saving it. Null brings the saved
        /// theme back. Picking a theme ends the stand-in.</summary>
        public static void StandIn(Theme? theme)
        {
            if (_standIn == theme) return;
            _standIn = theme;
            Reload();
        }

        /// <summary>Publishes the theme on screen again, after something its dictionary reads has changed.</summary>
        public static void Reload()
        {
            LoadDict(Current);
            ThemeChanged?.Invoke();
        }

        private static Accent AccentFor(Theme t) =>
            t == Theme.Light ? _lightAccent
            : t == Theme.Black ? _blackAccent
            : t == Theme.SE98 ? _se98Accent
            : t == Theme.TrashPolka ? _trashPolkaAccent
            : _darkAccent;

        private static bool HasAccents(Theme t) => ThemeAccentRules.TakesAccents(ThemeFileName(t));

        /// <summary>True for the themes that carry an Accents/ folder, so a picker can show or hide
        /// its accent dots without repeating the list.</summary>
        public static bool SupportsAccents(Theme t) => HasAccents(t);

        /// <summary>
        /// A foreground that is actually legible on <paramref name="fill"/>. Keeps the theme's
        /// own <paramref name="preferred"/> when that already clears WCAG AA (4.5:1), and
        /// otherwise falls back to whichever pole - near-black or white - scores higher.
        /// </summary>
        private static SolidColorBrush ReadableOn(SolidColorBrush? fill, SolidColorBrush? preferred)
        {
            var white = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            if (fill == null) return preferred ?? white;
            if (preferred != null && Contrast(fill.Color, preferred.Color) >= 4.5) return preferred;

            var ink = new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10));
            var pick = Contrast(fill.Color, ink.Color) >= Contrast(fill.Color, white.Color) ? ink : white;
            pick.Freeze();
            return pick;
        }

        /// <summary>WCAG 2.1 contrast ratio between two opaque colors, 1.0 to 21.0.</summary>
        private static double Contrast(Color a, Color b)
        {
            double la = Relative(a), lb = Relative(b);
            double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
            return (hi + 0.05) / (lo + 0.05);
        }

        private static double Relative(Color c)
        {
            static double Ch(byte v)
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }

        /// <summary>File stem for a theme, and the name of its accent folder. Only SE98 differs,
        /// because an enum member cannot start with a digit but both the palette file and the
        /// accent folder are named "98SE".</summary>
        private static string ThemeFileName(Theme theme) =>
            theme == Theme.SE98 ? "98SE" : theme.ToString();

        public static event Action? ThemeChanged;

        /// <summary>Set by App before <see cref="Initialize"/> when the process is running elevated.</summary>
        /// <remarks>
        /// An admin window gets Blood, and keeps its own theme under its own key. Two reasons
        /// for a separate key rather than just forcing the palette: switching theme inside an
        /// admin window must not rewrite the theme every ordinary window uses, and an elevated
        /// process shares the same HKCU as the unelevated one, so a single key would have them
        /// fighting over it. Blood is the default rather than a lock - the point is that an
        /// admin window never comes up looking like a user-level one.
        /// </remarks>
        public static bool Elevated { get; set; }

        private static string ThemeKey => Elevated ? "ThemeAdmin" : "Theme";

        public static void Initialize()
        {
            // "98SE" is what the setting has always been written as by the other apps in the
            // family, and it is what the file is called - but it does not parse as the enum
            // member, so it is mapped by hand before TryParse gets a look at it.
            string? saved = GetSetting(ThemeKey);
            _current = saved == "98SE" ? Theme.SE98
                     : Enum.TryParse<Theme>(saved, out var t) && Enum.IsDefined(typeof(Theme), t) ? t
                     : (Elevated ? Theme.Blood : _current);

            // TryParse also accepts any number ("99"), which names no theme file; IsDefined keeps
            // a damaged setting from failing startup.
            _darkAccent  = Enum.TryParse<Accent>(GetSetting("DarkAccent"),  out var da) && Enum.IsDefined(typeof(Accent), da) ? da : _darkAccent;
            _lightAccent = Enum.TryParse<Accent>(GetSetting("LightAccent"), out var la) && Enum.IsDefined(typeof(Accent), la) ? la : _lightAccent;
            _blackAccent = Enum.TryParse<Accent>(GetSetting("BlackAccent"), out var ba) && Enum.IsDefined(typeof(Accent), ba) ? ba : _blackAccent;
            // SE98Accent is the spelling some apps once wrote.
            _se98Accent  = Enum.TryParse<Accent>(GetSetting("98SEAccent") ?? GetSetting("SE98Accent"), out var wa) && Enum.IsDefined(typeof(Accent), wa) ? wa : _se98Accent;
            _trashPolkaAccent = Enum.TryParse<Accent>(GetSetting(ThemeAccentRules.SettingKey("TrashPolka")), out var ta) && Enum.IsDefined(typeof(Accent), ta) ? ta : _trashPolkaAccent;
            LoadDict(Current);
        }

        public static void Apply(Theme theme)
        {
            _standIn = null;
            _current = theme;
            // Persist the FILE name, not the enum name, so the stored value reads "98SE" the
            // same way every other app in the family writes it.
            SetSetting(ThemeKey, ThemeFileName(theme));
            LoadDict(theme);
            ThemeChanged?.Invoke();
        }

        public static void ApplyAccent(Theme family, Accent accent)
        {
            if      (family == Theme.Light) { _lightAccent = accent; SetSetting("LightAccent", accent.ToString()); }
            else if (family == Theme.Black) { _blackAccent = accent; SetSetting("BlackAccent", accent.ToString()); }
            else if (family == Theme.SE98)  { _se98Accent  = accent; SetSetting("98SEAccent",  accent.ToString()); }
            else if (family == Theme.TrashPolka) { _trashPolkaAccent = accent; SetSetting(ThemeAccentRules.SettingKey("TrashPolka"), accent.ToString()); }
            else                            { _darkAccent  = accent; SetSetting("DarkAccent",  accent.ToString()); }

            if (Current == family) Reload();
        }

        /// <summary>Publishes a theme as MergedDictionaries[0]. The accent defaults to the one saved
        /// for that family; a check or a standalone window can pass its own.</summary>
        internal static void LoadDict(Theme theme, Accent? accentOverride = null)
        {
            var app = Application.Current;
            if (app == null) return;
            var combined = CreateDictionary(theme, accentOverride ?? AccentFor(theme));
            var merged = app.Resources.MergedDictionaries;
            if (merged.Count > 0) merged[0] = combined;
            else merged.Add(combined);
        }

        /// <summary>The app's first-run theme, for a standalone installer window that saves nothing.</summary>
        internal static ResourceDictionary CreateInstallerTheme() => CreateDictionary(_current, AccentFor(_current));

        /// <summary>Publishes the first-run theme for a standalone installer window, without reading
        /// or writing any saved preference. Call <see cref="SetDefaults"/> first.</summary>
        internal static void InitializeInstaller() => LoadDict(_current);

        private static ResourceDictionary CreateDictionary(Theme theme, Accent accent)
        {
            // Build the combined dictionary (base theme + accent overlay) OFF the live tree
            // first, then publish it in ONE assignment. Setting merged[0] to a brand-new
            // ResourceDictionary fires exactly one resource-invalidation pass across the whole
            // app; the old code instead did existing[key] = newDict[key] in a loop, which fires
            // a SEPARATE invalidation pass per key. With ~150+ keys in a theme dictionary (this
            // app has ANSI terminal colors, editor syntax colors, registry/event-viewer colors
            // on top of the usual chrome brushes - a lot more than a page-viewer app's palette),
            // that was 150+ passes over the whole visual tree on every single theme click - a
            // huge lag on theme switch, nowhere near KillerPDF's instant swap. Confirmed as
            // reproducing even with zero terminal/editor tabs open, which ruled out
            // RefreshTerminalThemes/RefreshEditorThemes and pointed straight at this loop.
            // ThemeFileName, never theme.ToString(): the 98SE palette and accent folder are both
            // named for the digits, which the enum member cannot be.
            string name = ThemeFileName(theme);

            var combined = new ResourceDictionary();
            var newDict = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{name}.xaml") };
            foreach (object key in newDict.Keys)
                combined[key] = newDict[key];

            bool accentOwnsMenuHover = false;
            // Each accent family bakes one accent into its base palette (Green, or Red for Trash Polka); every other
            // accent comes from that family's overlay folder, which is named like the palette file.
            if (HasAccents(theme) && accent.ToString() != ThemeAccentRules.BakedAccent(name))
            {
                string family = name;
                try
                {
                    var accentDict = new ResourceDictionary
                    {
                        Source = new Uri($"pack://application:,,,/Themes/Accents/{family}/{accent}.xaml")
                    };
                    accentOwnsMenuHover = accentDict.Contains("MenuHoverBrush");
                    foreach (object key in accentDict.Keys)
                        combined[key] = accentDict[key];
                }
                catch { /* overlay not present - base theme stands */ }
            }


            // Trash Polka draws its motif behind the window and its chrome panes (Controls/ThemeMotif.cs); every other
            // theme keeps plain backgrounds. Set before the app's tokens so an app can turn it off.
            combined["ThemeMotif"] = theme == Theme.TrashPolka;

            // The app's own values go in before the family contract, so they win over its defaults.
            AppTokens?.Invoke(combined, theme, accent);

            // ── 98SE chrome contract ────────────────────────────────────────────────────
            //
            // 98SE is the only FLAT theme: a hard 2px frame, raised bevels, a short Win98
            // caption. It carries 126 keys no other palette declares, and controls that bind
            // them have to resolve on all fourteen themes - so every one gets a neutral default
            // here and 98SE's own value simply wins, with no branch on the theme name anywhere.
            //
            // SetIfAbsent, never a plain assignment: the palette is read FIRST and must not be
            // overwritten. Mirror() points a token at an existing brush so a default tracks the
            // theme instead of being a dead literal.
            {
                var Transparent = new SolidColorBrush(Colors.Transparent);
                Transparent.Freeze();

                void SetIfAbsent(string key, object? value)
                {
                    if (!combined.Contains(key)) combined[key] = value;
                }
                void Mirror(string key, string source)
                {
                    if (!combined.Contains(key) && combined.Contains(source))
                        combined[key] = combined[source];
                    else if (!combined.Contains(key)) combined[key] = Transparent;
                }

            Mirror("FooterBackgroundBrush", "BackgroundBrush");
            // The wordmark's bold run. Mirrors the accent, so a theme only states it when its
            // text accent cannot carry the brand color (Light/Yellow: yellow text is unreadable).
            Mirror("AccentLogo", "PrimaryBrush");
            SetIfAbsent("WordmarkAccentShadowOpacity", 0.0);   // halo behind the accent run; Light/Yellow turns it on
            Mirror("MenuSeparatorBrush", "MenuBorderBrush");

            // The keyboard map's key caps. 98SE names its own, white rather than button-face gray.
            Mirror("KeyCapBrush", "PaneBrush");

            SetIfAbsent("AboutCaptionMargin", new Thickness(0));
            // TRANSPARENT with zero thickness: no ordinary theme draws a lifted edge on its bars.
            // Mirroring PaneBorderBrush would have been harmless only because the thickness is 0,
            // which is the kind of accident that breaks the moment someone changes the thickness.
            SetIfAbsent("BarEdgeBrush", Transparent);
            SetIfAbsent("BarEdgeThickness", new Thickness(0));
            SetIfAbsent("LocationBarEdgeThickness", new Thickness(0));
            // The bar's DARK half, so a raised toolbar has both edges. Transparent/0 by default,
            // exactly like BarEdge* above, so no other theme grows one.
            SetIfAbsent("BarEdgeDarkBrush", Transparent);
            SetIfAbsent("BarEdgeDarkThickness", new Thickness(0));
            SetIfAbsent("BarPadding", new Thickness(0));
            Mirror("BarSepBrush", "PaneBorderBrush");
            SetIfAbsent("BarSepWidth", 0.0);
            SetIfAbsent("BarShadowOpacity", 0.38);
            SetIfAbsent("BevelDarkBrush", Transparent);
            SetIfAbsent("BevelDarkThickness", new Thickness(0));
            SetIfAbsent("BevelLightBrush", Transparent);
            SetIfAbsent("BevelLightThickness", new Thickness(0));
            // The second ring of the raised edge (Controls.xaml): the inner light and outer dark
            // lines that make a Win98 button's four-color bevel. Zero and transparent here, so the
            // twelve rounded themes draw exactly what they did; 98SE states #dfdfdf and black.
            SetIfAbsent("BevelInnerMargin", new Thickness(0));
            SetIfAbsent("BevelInnerLightBrush", Transparent);
            SetIfAbsent("BevelInnerLightThickness", new Thickness(0));
            SetIfAbsent("BevelOuterDarkBrush", Transparent);
            SetIfAbsent("BevelOuterDarkThickness", new Thickness(0));
            // Toolbar buttons (ViewToggleBtn, PickerViewBtn): the edge at rest and on hover, and
            // the hovered face. 0 and the ordinary hover wash here, so the twelve rounded themes
            // are unchanged; 98SE is flat at rest with a 1px raised edge on hover, as Explorer was.
            SetIfAbsent("ToolBevelLightThickness", new Thickness(0));
            SetIfAbsent("ToolBevelDarkThickness", new Thickness(0));
            SetIfAbsent("ToolHoverBevelLightThickness", new Thickness(0));
            SetIfAbsent("ToolHoverBevelDarkThickness", new Thickness(0));
            // The pane's outer radius and the nested-bar radius, as SCALARS. Tabs.cs builds its
            // corners one at a time from first/last-tab state, so it needs the number rather than
            // a ready-made CornerRadius - and it had the numbers as literals, which is why the
            // panes kept three rounded corners on 98SE no matter what the markup said.
            SetIfAbsent("PaneCornerRadiusValue", 6.0);
            SetIfAbsent("BarCornerRadiusValue", 5.0);
            // The pane card and tab-strip insets: 4 from the window edge, the family gutter (was 8).
            SetIfAbsent("PaneOuterMargin", new Thickness(0, -1, 4, 0));
            SetIfAbsent("TabBarMargin", new Thickness(0, 0, 4, 0));
            // Keep the pane's top and side rails. Only the BOTTOM rule follows scroll position:
            // a fixed bottom line reads as the end of content while a tab is still scrolling,
            // whereas the top rail is the pane's real frame and must remain present.
            SetIfAbsent("PaneEdgeSideThickness", new Thickness(1, 1, 1, 0));
            SetIfAbsent("PaneEdgeBottomThickness", new Thickness(0, 0, 0, 1));
            // Tabs and the pane's bars are the darker menu tier; the content below them is the
            // lighter PaneBrush (ListPaneBrush). The family reads content as the main surface.
            Mirror("FocusedPaneBrush", "MenuBackgroundBrush");
            Mirror("TabActiveBrush", "MenuBackgroundBrush");
            Mirror("TabInactiveBrush", "BackgroundBrush");
            Mirror("DocumentPaneBevelTopLeftBrush", "PaneBevelDarkBrush");
            Mirror("DocumentPaneBevelBottomRightBrush", "PaneBevelLightBrush");
            Mirror("DocumentPaneBevelInnerTopLeftBrush", "PaneBevelDark2Brush");
            Mirror("DocumentPaneBevelInnerBottomRightBrush", "PaneBevelLight2Brush");
            // The ACTIVE tab's dark bevel: BevelDarkThickness with the BOTTOM dropped, so the tab
            // opens into the content below it instead of ruling a line across the join. 0 here
            // rather than a computed "BevelDarkThickness minus its bottom" - on the twelve
            // non-flat themes the bevel is zero already, so the two are the same value, and a
            // literal cannot go wrong if a theme later states an asymmetric bevel.
            SetIfAbsent("TabActiveBevelDarkThickness", new Thickness(0));
            SetIfAbsent("TabBevelLightThickness", new Thickness(0));
            // The INACTIVE tab's dark bevel. Mirrors BevelDarkThickness's default of 0, so the
            // twelve rounded themes are unaffected; a flat theme states a 1px foot instead of the
            // shared 2px, because a doubled rule under the tab strip reads as a sunken menu bar.
            SetIfAbsent("TabInactiveBevelDarkThickness", new Thickness(0));
            // The tab band's ring line when the pane is NOT the lit half of a dual pane - which in
            // a single-pane window is always. UpdatePaneFocusRing (DualPane.cs) used to hardcode
            // PaneBorderBrush here, overriding the transparent PaneEdgeBrush the markup asks for,
            // so on 98SE the ring drew a gray rule at the foot of the tab strip AND two 1px
            // verticals hanging 6px into the top of the pane - the line under the active tab and
            // the little gray line at the left of the menu bar were this one
            // element. Mirrors PaneBorderBrush by default, so the twelve rounded themes keep
            // exactly the brush they had; 98SE states it transparent.
            Mirror("TabRingIdleBrush", "PaneBorderBrush");
            // The 1px rule along the bottom of the shell/document bar (FilePane.xaml), which was a
            // hardcoded literal in the markup. Default is that literal, so nothing else moves.
            SetIfAbsent("BarUnderlineThickness", new Thickness(0, 0, 0, 1));
            // The footer row's height, applied by Chrome.cs. 24 is what MainWindow.xaml hardcoded,
            // so the twelve rounded themes are unchanged; a beveled theme states a taller one
            // because its sunken cells paint over the content instead of reserving space.
            SetIfAbsent("FooterHeight", 24.0);
            // The tab bevel's negative margin, which undoes the tab's padding so the bevel sits on
            // the tab's real edges. Default is the literal FilePane.xaml carried; a flat theme
            // trims the BOTTOM so the right-hand dark edge stops at the tab's foot instead of
            // hanging a pixel into the pane below it.
            SetIfAbsent("TabBevelMargin", new Thickness(-12, -4, -5, -5));
            // The dark right edge's own copy, so a bottom strip can shorten it alone (TabPlacement.cs).
            SetIfAbsent("TabBevelDarkMargin", combined["TabBevelMargin"]);
            // Set true per strip by TabPlacement.cs for 98SE tabs below the page.
            SetIfAbsent("TabRetroBottomEdges", false);
            SetIfAbsent("TabGrainMargin", new Thickness(-12, -4, -5, -5));
            // The folder tree's inset inside its well (MainWindow.xaml TreeFadeHost). Default is
            // the literal it replaced; a flat theme zeroes the top so the well's own fill does not
            // show above the first row as a white strip, and the scrollbar starts at the frame.
            SetIfAbsent("TreePanePadding", new Thickness(4, 6, 2, 6));
            Mirror("BgFlyout", "MenuBackgroundBrush");
            Mirror("ButtonEdgeBrush", "CardBorderBrush");
            SetIfAbsent("CaptionButtonBrush", Transparent);
            // The caption buttons fill the main title bar, so they follow its height.
            SetIfAbsent("CaptionButtonHeight", combined["TitleBarHeight"] is double captionBar ? captionBar : 29.0);
            SetIfAbsent("CaptionButtonMargin", new Thickness(0));
            SetIfAbsent("CaptionButtonWidth", 44.0);
            SetIfAbsent("CaptionButtonsMargin", new Thickness(0));
            Mirror("CaptionCloseBrush", "ChromeTextBrush");
            SetIfAbsent("CaptionCloseGap", new Thickness(0));
            // The close button's EXISTING hover: a red fill with white on it. Defaulting these to
            // transparent would have removed the red hover from all twelve non-flat themes the
            // moment ChromeCloseButton started binding them. 98SE states its own - a transparent
            // hover and a black glyph, because a Win98 close button reacted only to being pressed.
            // #e04444 in every theme, and not the theme's DangerRed: that one is a color for words, and
            // white doesn't read on its lighter reds.
            if (!combined.Contains("CaptionCloseHoverBrush"))
            {
                var red = new SolidColorBrush(Color.FromRgb(0xE0, 0x44, 0x44)); red.Freeze();
                combined["CaptionCloseHoverBrush"] = red;
            }
            // The red of a delete button, an error and a card's X under the pointer, for a theme that states none. It's
            // here and not in Controls.xaml, because the app loads that after the theme and it would hide the theme's red.
            if (!combined.Contains("DangerRed"))
            {
                var danger = new SolidColorBrush(Color.FromRgb(0xE0, 0x44, 0x44)); danger.Freeze();
                combined["DangerRed"] = danger;
            }
            // The system menu's Close glyph: #e04444 on the dark menus, and a theme with a light gray menu
            // (Light, 98SE) states a darker red so the glyph keeps 3:1 on it.
            if (!combined.Contains("MenuDangerBrush"))
            {
                var menuRed = new SolidColorBrush(Color.FromRgb(0xE0, 0x44, 0x44)); menuRed.Freeze();
                combined["MenuDangerBrush"] = menuRed;
            }
            if (!combined.Contains("CaptionCloseHoverFgBrush"))
            {
                var white = new SolidColorBrush(Colors.White); white.Freeze();
                combined["CaptionCloseHoverFgBrush"] = white;
            }
            // The theme picker's ring, dot and label while HOVERED. Defaults to the accent so
            // nothing changes; a theme whose accent equals its hover fill (Sepulchre) overrides
            // it, or the radio vanishes into its own highlight. KillerPDF's key.
            if (!combined.Contains("RadioHoverFgBrush") && combined.Contains("PrimaryBrush"))
                combined["RadioHoverFgBrush"] = combined["PrimaryBrush"];
            // TextBrush, not ChromeTextBrush: ChromeButton drew its glyphs in TextBrush before the
            // caption tokens existed, and ChromeTextBrush is a good deal dimmer (#b6b6b6 against
            // #e0e0e0 on Dark) - mirroring that would have quietly faded the window buttons on all
            // twelve non-flat themes. 98SE states its own, so it is unaffected either way.
            Mirror("CaptionGlyphBrush", "TextBrush");
            // The elevated caption follows the accent; 98SE supplies white for its accent bar.
            // Light keeps the accent hue while ensuring it reads on the gray title bar.
            Mirror("ElevatedTagBrush", "PrimaryBrush");
            if (theme == Theme.Light
                && combined["ElevatedTagBrush"] is SolidColorBrush elevatedText
                && combined["TitleBarBrush"] is SolidColorBrush elevatedBackground)
                combined["ElevatedTagBrush"] = Frozen(ColorContrast.ReadableOn(
                    elevatedText.Color, elevatedBackground.Color, 4.5));
            // PaneBorderBrush, matching what SurfaceButton actually drew. CardBorderBrush is a
            // different tier and is #787878 on Black, which would have put a bright gray box
            // round every secondary button.
            Mirror("ChipEdgeBrush", "PaneBorderBrush");
            // A gray button is lighter than anything it can stand on, so it shows on a pane, a card, a
            // dialog or a flyout alike.
            if (!combined.Contains("ChipFaceBrush")) combined["ChipFaceBrush"] = ColorContrast.ButtonFace(combined);
            // One hover for it, whether it is built in code or in XAML (ChipHoverFaceBrush below).
            if (!combined.Contains("ChipHoverBrush"))
                combined["ChipHoverBrush"] = ColorContrast.ButtonHover(combined, combined.Contains("SurfaceHoverBrush") ? "SurfaceHoverBrush" : "RowHoverBrush");
            // #490: a theme that names one face (98SE's Microsoft Sans Serif) has no CJK glyphs,
            // so Chinese and Japanese file names fell to the system default face. The face keeps
            // its look for Latin text and hands CJK to the language's own face at full size, like the
            // UI stack.
            foreach (string fontKey in new[] { "ChromeFontFamily", "UiFont", "MonoFont", "MenuFontFamily" })
                if (combined.Contains(fontKey) && combined[fontKey] is FontFamily stated
                    && stated.Source != null && stated.Source.IndexOf('#') < 0)
                    combined[fontKey] = new FontFamily(UiFontStack.WithFallbacks(stated.Source, UiLanguage));
            SetIfAbsent("ChromeFontFamily", KillerSansUiStack);
            SetIfAbsent("DialogWordmarkVisibility", Visibility.Visible);
            SetIfAbsent("DialogPlainTitleVisibility", Visibility.Collapsed);
            SetIfAbsent("ContentPaneMargin", new Thickness(0));
            // The search card's accent outline and the search chips' outline and rounding;
            // 98SE replaces both with raised Win98 bevels.
            SetIfAbsent("SearchCardBorderThickness", new Thickness(1));
            SetIfAbsent("ModeButtonBorderThickness", new Thickness(1));
            SetIfAbsent("ModeButtonCornerRadius", new CornerRadius(4));
            // The title-bar search glyph; 98SE's 16px caption buttons need it at caption size.
            SetIfAbsent("CaptionSearchGlyphSize", 13.0);
            SetIfAbsent("CaptionSearchMargin", new Thickness(0));
            // The file and folder pickers' button row, field rows and list rows. 98SE states its
            // own tight Win98 insets; these defaults are the 16px inset the pickers always had.
            SetIfAbsent("DialogButtonsMargin", new Thickness(16, 12, 16, 16));
            // Flyout row spacing: the theme and language flyouts' radio rows, the command rows
            // under them and the accent strip. 98SE states tight Win98 menu rows; these are the
            // card themes' roomy rows.
            SetIfAbsent("ThemeRadioMargin", new Thickness(0, 0, 0, 8));
            SetIfAbsent("ThemeRadioPadding", new Thickness(4, 4, 10, 4));
            SetIfAbsent("ThemeCommandRowPadding", new Thickness(14, 5, 6, 5));
            SetIfAbsent("ThemeFlyoutInnerMargin", new Thickness(15, 7, 5, 7));
            SetIfAbsent("AccentStripDotMargin", new Thickness(0, 0, 0, 8));
            // The two-column language lists (the locale picker and OCR's languages) share one row
            // spacing: the gap under a row and the top and bottom padding inside it. On the card
            // themes it is the flyout rows' spacing; 98SE sets its own, between its 18px menu rows and
            // the card themes' (2026-11-26).
            SetIfAbsent("LanguageRowMargin", new Thickness(0, 0, 0, 8));
            SetIfAbsent("LanguageRowPadding", new Thickness(0, 4, 0, 4));
            // The icon rail column. 98SE narrows it to hug the 20px rail buttons.
            SetIfAbsent("RailColumnWidth", new GridLength(24));
            // The confirm dialog's body inset, checkbox gaps and button row. 98SE packs them
            // the way a Win98 message box does.
            // 16 all round (24 and 18 until KillerPDF 1.9.7; 8 crowded the text and buttons against the edge).
            SetIfAbsent("ConfirmBodyMargin", new Thickness(16));
            SetIfAbsent("ConfirmCheckMargin", new Thickness(0, 8, 0, 0));
            SetIfAbsent("ConfirmButtonsMargin", new Thickness(16, 0, 16, 16));
            SetIfAbsent("ConfirmButtonGap", new Thickness(0, 0, 8, 0));
            SetIfAbsent("DialogButtonHeight", 26.0);
            SetIfAbsent("DialogContentMargin", new Thickness(0));
            // A dialog body's inset inside the card: the family 8, and 1 on 98SE (98SE.xaml).
            SetIfAbsent("DialogBodyMargin", new Thickness(8));
            SetIfAbsent("DialogOuterBorderThickness", new Thickness(1));
            // Right 2: the card themes' close X has no visible face, so it reads against the card's
            // corner and sits as far in from the right edge as down from the top (16 px).
            // Left 2: the caption icon sits as far in from the card's left edge as down from its top
            // (the 27px icon centered in the 32px band), so it reads centered in the corner, as
            // FileDialog's PickerTitleRow and KillerPDF 1.9.7's DialogFrame place it.
            SetIfAbsent("DialogTitleBarPadding", new Thickness(2, 0, 2, 0));
            SetIfAbsent("DialogFieldMargin", new Thickness(16, 12, 16, 0));
            // 10, the halo every dialog already reserved for its drop shadow. 98SE sets 0: it
            // casts no shadow, and an invisible 10px gutter would put the resize grab outside
            // the visible window.
            SetIfAbsent("DialogHaloMargin", new Thickness(10));
            // The selection shown beside the picker buttons. 98SE moves it into the status bar.
            SetIfAbsent("DialogInlineSelVisibility", Visibility.Visible);
            SetIfAbsent("DialogRowMargin", new Thickness(16, 0, 16, 0));
            SetIfAbsent("DialogStatusBarHeight", 0.0);
            SetIfAbsent("DialogStatusBarVisibility", Visibility.Collapsed);
            // 36, the caption row height every dialog already used. 98SE states its own short
            // band. Defaulting to KillerNotes' 28 would have shortened every dialog's title bar.
            //
            // This stays a DOUBLE: 98SE declares it as <sys:Double> and AboutCaptionHeight below
            // derives from it numerically, and both are assigned to FrameworkElement.Height, which
            // is a double.
            SetIfAbsent("DialogTitleBarHeight", 32.0);

            // The SAME height as a GridLength, for the one consumer that is a RowDefinition.
            //
            // A DynamicResource is assigned to its target property with NO type conversion - unlike
            // a literal XAML attribute, nothing runs a TypeConverter on the way in. So a double
            // reaching RowDefinition.Height, which is a GridLength, throws InvalidOperationException
            // out of DependencyObject.EvaluateExpression and takes the process down as an unhandled
            // XamlParseException the moment the dialog is constructed.
            //
            // That is exactly what happened: ConfirmDialog.xaml bound its caption row to
            // DialogTitleBarHeight, so clicking Install (or any other confirm) killed the app on
            // every theme, which looked like the installer closing it (2026-08-10).
            // Derived here rather than declared per theme so 98SE's own 20 is picked up too, and
            // so no palette file has to carry the same number twice in two types.
            combined["DialogTitleBarRowHeight"] = new GridLength(
                combined["DialogTitleBarHeight"] is double dialogCaptionH ? dialogCaptionH : 32.0);
            // The picker and details dialogs' caption rows: 40 or 36 on the card themes, as
            // they always were, and the theme's own caption band where it draws one (98SE's 20).
            bool dialogCaptionBand = combined["UseDialogCaption"] is true;
            // On a band theme the caption sits under the frame (top and sides inset by the dialog
            // content margin) and keeps its full band height, so the row is band plus that top inset.
            double bandH = combined["DialogTitleBarHeight"] is double bh ? bh : 32.0;
            var frameInset = combined["DialogContentMargin"] is Thickness cm ? cm : new Thickness(0);
            combined["DialogCaptionInset"] = dialogCaptionBand ? new Thickness(frameInset.Left, frameInset.Top, frameInset.Right, 0) : new Thickness(0);
            var bandRow = new GridLength(bandH + frameInset.Top);
            combined["DialogCaptionRow40"] = dialogCaptionBand ? bandRow : new GridLength(40);
            combined["DialogCaptionRow36"] = dialogCaptionBand ? bandRow : new GridLength(36);
            // Their caption padding: 16 or 14 a side on the card themes, and the confirm dialog's
            // own caption padding on a band theme so the X sits in the same place in every dialog.
            var bandPadding = combined["DialogTitleBarPadding"] is Thickness tp ? tp : new Thickness(2, 0, 2, 0);
            combined["DialogCaptionPadding16"] = dialogCaptionBand ? bandPadding : new Thickness(16, 0, 16, 0);
            combined["DialogCaptionPadding14"] = dialogCaptionBand ? bandPadding : new Thickness(14, 0, 14, 0);
            SetIfAbsent("EdgeFadeOpacity", 1.0);
            // The scroll shadow over that fade. A theme with no fade has no shadow either.
            SetIfAbsent("EdgeShadowOpacity", combined["EdgeFadeOpacity"]);
            // The EDITOR's selection strength (Editing/EditorControl.cs), distinct from
            // TextSelectionOpacity which is the plain TextBox one. 98SE states 0.75 with
            // EditorSelectionOverlay true - a solid Win98 navy block with white text - where
            // every other theme keeps the translucent accent wash at 1.0.
            SetIfAbsent("EditorSelectionOpacity", 1.0);
            SetIfAbsent("EditorSelectionOverlay", false);
            // 1.0, because this scales the shadow BORDER's opacity and the effect already carries
            // its own 0.5 - the twelve non-flat themes must keep exactly the shadow they had.
            // 98SE states 0, which removes it entirely; a flat theme casts nothing.
            SetIfAbsent("FlyoutShadowOpacity", 1.0);
            Mirror("FooterBevelDarkBrush", "PaneBorderBrush");
            Mirror("FooterBevelLightBrush", "PaneBorderBrush");
            SetIfAbsent("FooterCellDarkThickness", new Thickness(0));
            SetIfAbsent("FooterCellLightThickness", new Thickness(0));
            SetIfAbsent("FooterCellMargin", new Thickness(0));
            SetIfAbsent("FooterCellPadding", new Thickness(0));
            SetIfAbsent("FooterCornerPadding", new Thickness(0));   // 98SE: 4,0,-2,0 keeps the copyright 8px from the grip
            SetIfAbsent("FooterPadding", new Thickness(0));
            // Room above and below the zoom box for its keyboard outline. Where the footer's cells are sunken (98SE), the box
            // fills its cell, whose own lines are the box's top and foot, and draws only its two sides.
            bool sunken = combined["FooterCellLightThickness"] is Thickness { Top: > 0 };
            SetIfAbsent("FooterZoomHeight", sunken ? double.NaN : 20.0);
            SetIfAbsent("FooterZoomTextHeight", sunken ? 14.0 : 18.0);
            SetIfAbsent("FooterZoomLineHeight", sunken ? 12.4 : 0.0);   // 98SE's font: its own line cut the foot off a "g" at some app sizes. Rounded to 12 at 100%.
            SetIfAbsent("FooterZoomMargin", sunken ? new Thickness(1, 0, 1, 0) : new Thickness(1, 2, 1, 2));
            SetIfAbsent("FooterZoomEdge", sunken ? new Thickness(1, 0, 1, 0) : new Thickness(1));            SetIfAbsent("FrameInnerDarkBrush", Transparent);
            SetIfAbsent("FrameInnerDarkThickness", new Thickness(0));
            SetIfAbsent("FrameInnerLightBrush", Transparent);
            SetIfAbsent("FrameInnerLightThickness", new Thickness(0));
            SetIfAbsent("FrameInnerMargin", new Thickness(0));
            SetIfAbsent("FrameOuterDarkBrush", Transparent);
            SetIfAbsent("FrameOuterDarkThickness", new Thickness(0));
            SetIfAbsent("FrameOuterLightBrush", Transparent);
            SetIfAbsent("FrameOuterLightThickness", new Thickness(0));
            SetIfAbsent("GrainOpacity", 0.24);
            SetIfAbsent("IconShadowOpacity", 0.9);
            Mirror("InputEdgeBrush", "InputBorderBrush");
            // The surface a LIST sits on - the file listing and the terminal screen. It is the
            // pane color, the family's content surface, while the tab and the pane's bars above
            // it take the darker menu tier. The menu tier it used to take sat within a few steps
            // of the window on most themes (Dark #1e1e1e on #1c1c1c) and made every tab look like
            // bare background. 98SE states #ffffff, a Win98 sunken WHITE well; Malaise states its
            // #303638.
            Mirror("ListPaneBrush", "PaneBrush");

            // Two KillerShell-only surfaces a RETRO theme wants BLACK even when the rest of its
            // palette is light gray: the terminal screen and the Performance tab's metric tiles.
            // Both default to the surface they already used, so the other twelve are untouched;
            // 98SE states #000000 for each in its app layer (Themes/98SE.xaml).
            Mirror("TerminalBackgroundBrush", "ListPaneBrush");
            // A document surface is usually the palette's SurfaceBrush, but it is its own
            // semantic token so flat desktop themes can use a white edit well without turning
            // every gray window/control surface white too. 98SE supplies that override.
            Mirror("EditorBackgroundBrush", "SurfaceBrush");
            // Text ON a MonitorCellBrush surface (the Performance tab's tiles, info panel and
            // detail card). Plain text brushes everywhere - except a theme whose cells are a
            // different world from its page, like 98SE's black CRT readouts on a light gray app,
            // which states retro phosphor greens.
            Mirror("MonitorTextBrush", "TextBrush");
            Mirror("MonitorMutedBrush", "MutedTextBrush");
            // The accent ON a MonitorCellBrush surface: the CPU trace and headline, the
            // per-processor squares, the read and dedicated-memory series. PrimaryBrush
            // everywhere, for the same reason the two above mirror the text brushes - and 98SE
            // states its own for the same reason too: its accent is picked against light gray
            // and all but disappears on the black cells.
            Mirror("MonitorAccentBrush", "PrimaryBrush");
            // The DataGrids' alternate-row stripe (Events, Processes, Registry). RowAltBrush
            // everywhere, exactly as the style hardcoded; 98SE states a real Win98-adjacent
            // stripe - white rows with a gray that is NOT the window face gray.
            Mirror("GridRowAltBrush", "RowAltBrush");
            // The Performance tab's hover fill: RowHoverBrush everywhere - but on 98SE that is
            // the window face gray, which made a hovered black tile vanish into the window.
            Mirror("MonitorHoverBrush", "RowHoverBrush");
            // The tool tabs' content-well face (Events/Processes grid area, Registry values):
            // Transparent everywhere, so nothing changes on the ordinary themes; 98SE states
            // WHITE - a sunken client area.
            SetIfAbsent("ToolContentBrush", Transparent);
            // The Registry tree's fill. Transparent, so the tree shows the control's own
            // PaneBrush root (and its grain) and matches the value grid beside it, whose
            // ToolContentBrush face is Transparent the same way. 98SE states WHITE for both in
            // its own layer and is untouched.
            // This mirrored BackgroundBrush, which is a full-window LinearGradientBrush on five
            // themes - and a gradient painted into a narrow column re-ramps its ENTIRE sweep
            // inside that column, so the tree rendered the ramp's near end instead of the color
            // actually behind it: pink against Delirium's purple. Same recurring bug as the
            // picker side columns, the text fields and the tree chevron (BACKLOG.md).
            SetIfAbsent("ToolTreeBrush", Transparent);
            // The details pane's big filename: the family heading face everywhere, Courier New
            // on 98SE. NOT Mirror(): BrandSansFont lives in App.xaml, not in the theme
            // dictionaries, so Mirror's missing-source fallback handed every ordinary theme a
            // TRANSPARENT BRUSH as a font - "'#00FFFFFF' is not a valid value for property
            // 'FontFamily'", the Mourning theme-switch crash.
            if (!combined.Contains("DetailsNameFont"))
                combined["DetailsNameFont"] =
                    Application.Current?.TryFindResource("BrandSansFont") as System.Windows.Media.FontFamily
                    ?? new System.Windows.Media.FontFamily("Consolas");
            // The About card's content inset - 0 like the old AboutCaptionMargin the wrapper
            // borrowed; 98SE adds top room under the caption band.
            SetIfAbsent("AboutContentMargin", new Thickness(0));
            // The Performance tab's outer margins and per-tile margin - the literals they
            // replaced. 98SE collapses them to thin 2px seams so the black cells sit together
            // instead of floating in gray gutters.
            SetIfAbsent("MonitorDetailMargin",   new Thickness(4, 0, 8, 8));
            SetIfAbsent("MonitorInfoMargin",     new Thickness(8, 8, 8, 8));
            // The Storage Analyzer address row (StorageAnalyzerControl.cs). Mirrors the info
            // panel margin it used to share, so nothing moves on any ordinary theme; 98SE states
            // its own inset because there the info margin is flush.
            Mirror("StorageBarMargin", "MonitorInfoMargin");
            // The toolbar overflow popup's corner and shadow (FilePane.xaml). Defaults are the
            // literals the markup carried, so the ordinary themes are unchanged; 98SE squares it.
            SetIfAbsent("OverflowCornerRadius", new CornerRadius(4));
            SetIfAbsent("OverflowShadowOpacity", 0.5);
            SetIfAbsent("MonitorTileListMargin", new Thickness(8, 0, 4, 8));
            // The Performance cards' standard 8px: 4 around each card, so 8 between any two, and
            // 4 more inside the pane's edges (MonitorStripMargin above the panels, MonitorPanelsPadding
            // around them), so 8 there too. 98SE states its own tile margin and a 0 grid, and both
            // performance insets follow its grid so its cells still run to the pane edge.
            bool gridStated = combined.Contains("MonitorGridMargin");
            SetIfAbsent("MonitorTileMargin",     new Thickness(4));
            // The Storage Analyzer map's outer margin.
            SetIfAbsent("MonitorGridMargin", new Thickness(2, 0, 2, 5));
            SetIfAbsent("MonitorStripMargin",   gridStated ? combined["MonitorGridMargin"] : new Thickness(4, 4, 4, 0));
            SetIfAbsent("MonitorPanelsPadding", gridStated ? combined["MonitorGridMargin"] : new Thickness(4, 0, 4, 4));
            SetIfAbsent("PerformanceTabFootThickness", new Thickness(0));
            // Space reserved INSIDE the Performance tab host for its classic page bevel. The
            // ordinary themes have no bevel and no inset; 98SE reserves two physical pixels.
            SetIfAbsent("PerformanceContentInset", new Thickness(0));
            SetIfAbsent("PerformancePageFrameBrush", Transparent);
            SetIfAbsent("PerformancePageFrameDarkBrush", Transparent);
            SetIfAbsent("PerformancePageFrameLightBrush", Transparent);
            SetIfAbsent("PerformancePageFrameDarkThickness", new Thickness(0));
            SetIfAbsent("PerformancePageFrameLightThickness", new Thickness(0));
            SetIfAbsent("OverlayCardBorderThickness", new Thickness(1));
            SetIfAbsent("CheckBoxCheckedBackgroundBrush", combined["PrimaryBrush"]);
            SetIfAbsent("CheckBoxBorderBrush", combined["InputBorderBrush"]);
            SetIfAbsent("CheckBoxCheckedBorderBrush", combined["PrimaryBrush"]);
            SetIfAbsent("CheckBoxCheckBrush", combined["OnPrimaryBrush"]);
            SetIfAbsent("CheckBoxGlyphSize", 10.0);
            SetIfAbsent("CheckBoxSunkenDarkThickness", new Thickness(0));
            SetIfAbsent("CheckBoxSunkenLightThickness", new Thickness(0));
            // Tool grids retain their side insets, but no bottom gutter: when a horizontal
            // scrollbar appears it should sit against the content edge, not float 8px above it.
            // Processes already runs flush on the right. 98SE overrides both to zero throughout.
            SetIfAbsent("ToolGridMargin", new Thickness(8, 0, 8, 0));
            SetIfAbsent("ProcessGridMargin", new Thickness(8, 0, 0, 0));
            SetIfAbsent("RegSplitMargin", new Thickness(8, 0, 8, 6));
            SetIfAbsent("RegGridMargin",  new Thickness(6, 0, 0, 0));
            SetIfAbsent("RegSplitterWidth", 5.0);
            // The dual-pane FOCUSED tab's border/padding sets - exactly the literals the four
            // PaneFocused triggers in FilePane.xaml hardcoded. 98SE zeroes the thicknesses and
            // keeps the active padding: its ring brush is transparent, and even a transparent
            // 1px border kept the tab's fill out of its own edge column, which let the menu
            // bar's white top line show through as a stray white pixel.
            SetIfAbsent("TabFocusThickness",      new Thickness(1, 1, 1, 0));
            SetIfAbsent("TabFocusFirstThickness", new Thickness(0, 1, 1, 0));
            SetIfAbsent("TabFocusLastThickness",  new Thickness(1, 1, 0, 0));
            SetIfAbsent("TabFocusOnlyThickness",  new Thickness(0, 1, 0, 0));
            // Every tab padding below carries 2px more on top and 2px less below than the band
            // needs, so the icon and title sit level in the tab: the art and Killer Sans both
            // ride high in their boxes. Same total height, and the same top in every state, so
            // nothing jumps when a tab becomes active.
            SetIfAbsent("TabFocusPadding",      new Thickness(1, 2, 4, 3));
            SetIfAbsent("TabFocusFirstPadding", new Thickness(2, 2, 4, 3));
            SetIfAbsent("TabFocusLastPadding",  new Thickness(1, 2, 5, 3));
            SetIfAbsent("TabFocusOnlyPadding",  new Thickness(2, 2, 5, 3));
            Mirror("MonitorCellBrush", "MenuBackgroundBrush");

            // A terminal that overrides its BACKGROUND has to override its foreground and accent
            // too, or the text is picked for the wrong surface. 98SE is the case that proves it:
            // its TextBrush is #000000 and its PrimaryBrush #004f00, both chosen against a light
            // gray app - on the black console they are invisible and nearly invisible.
            // These default to the app's own, so the other twelve are unchanged.
            Mirror("TerminalForegroundBrush", "TextBrush");
            Mirror("TerminalAccentBrush", "PrimaryBrush");
            SetIfAbsent("MenuBevel2DarkBrush", Transparent);
            SetIfAbsent("MenuBevel2DarkThickness", new Thickness(0));
            SetIfAbsent("MenuBevel2LightBrush", Transparent);
            SetIfAbsent("MenuBevel2LightThickness", new Thickness(0));
            SetIfAbsent("MenuBevelDarkBrush", Transparent);
            SetIfAbsent("MenuBevelDarkThickness", new Thickness(0));
            SetIfAbsent("MenuBevelInnerMargin", new Thickness(0));
            SetIfAbsent("MenuBevelLightBrush", Transparent);
            SetIfAbsent("MenuBevelLightThickness", new Thickness(0));
            SetIfAbsent("MenuTextBrush", Transparent);
            // The outline button, split into the six parts a Win98 button needs. Defaults keep
            // exactly what OutlineButton already did: transparent at rest with an accent edge and
            // accent text, filling with the accent on hover under the AA-derived label color.
            // 98SE turns it into a real raised gray button - a #c0c0c0 face at rest, lighter on
            // hover, darker when pressed, black text throughout and NO accent anywhere.
            // The accent outline at rest is the family's confirm button (dialogs). Title-bar and
            // toolbar buttons that should be bare until hover use BareButton (Controls.xaml).
            SetIfAbsent("OutlineFaceBrush", Transparent);          // rest FILL
            Mirror("OutlineRestBrush", "OutlineBtnBrush");         // rest EDGE
            Mirror("OutlineTextBrush", "OutlineBtnBrush");         // rest TEXT
            Mirror("OutlineHoverBrush", "OutlineBtnBrush");        // hover FILL
            // OutlineHoverTextBrush is set AFTER the accent overlay, next to OnOutlineBtnBrush -
            // it defaults to that value and it does not exist yet at this point in the method.
            Mirror("OutlinePressedBrush", "RowSelectedBrush");     // pressed FILL

            // Filled buttons and the outline button's hover fill carry the family's soft vertical
            // gradient (the KillerNotes treatment): the outline color itself at the top, 16% darker
            // at the bottom. 98SE and any palette that already states a gradient stay as they are.
            object? ButtonFill(object? brush)
            {
                if (theme == Theme.SE98 || brush is not SolidColorBrush solid) return brush;
                var c = solid.Color;
                var top = c;
                var bottom = Color.FromArgb(c.A, (byte)(c.R * 0.84), (byte)(c.G * 0.84), (byte)(c.B * 0.84));
                var gradient = new LinearGradientBrush(top, bottom, 90);
                gradient.Freeze();
                return gradient;
            }
            // A palette can fill buttons with a deeper shade than its accent text (PrimaryFillBaseBrush).
            combined["PrimaryFillBrush"] = ButtonFill(combined.Contains("PrimaryFillBaseBrush") ? combined["PrimaryFillBaseBrush"] : combined["PrimaryBrush"]);
            object? outlineBase = combined.Contains("OutlineHoverFillBaseBrush") ? combined["OutlineHoverFillBaseBrush"] : combined["OutlineHoverBrush"];
            combined["OutlineHoverBrush"] = ButtonFill(outlineBase);
            // Pressed is the same accent pushed in: a flat, deeper shade of the hover fill. The old
            // OutlinePressedBrush wash read as gray against every accent.
            if (outlineBase is SolidColorBrush pressBase)
            {
                var p = pressBase.Color;
                var pressed = new SolidColorBrush(Color.FromArgb(p.A, (byte)(p.R * 0.72), (byte)(p.G * 0.72), (byte)(p.B * 0.72)));
                pressed.Freeze();
                combined["OutlinePressedFillBrush"] = pressed;
            }
            else combined["OutlinePressedFillBrush"] = combined["OutlineHoverBrush"];
            SetIfAbsent("PaneBevel2DarkThickness", new Thickness(0));
            SetIfAbsent("PaneBevel2LightThickness", new Thickness(0));
            SetIfAbsent("PaneBevelDark2Brush", Transparent);
            SetIfAbsent("PaneBevelDarkBrush", Transparent);
            SetIfAbsent("PaneBevelDarkThickness", new Thickness(0));
            SetIfAbsent("PaneBevelInnerMargin", new Thickness(0));
            SetIfAbsent("PaneBevelLight2Brush", Transparent);
            SetIfAbsent("PaneBevelLightBrush", Transparent);
            SetIfAbsent("PaneBevelLightThickness", new Thickness(0));
            // The text field's sunken bevel (Controls.xaml TextBox) follows the theme's pane bevel but
            // has its own keys, so a host that zeroes PaneBevel* to stand its wells down keeps its fields sunken.
            SetIfAbsent("InputBevelLightThickness", combined["PaneBevelLightThickness"]);
            SetIfAbsent("InputBevelDarkThickness", combined["PaneBevelDarkThickness"]);
            SetIfAbsent("InputBevel2LightThickness", combined["PaneBevel2LightThickness"]);
            SetIfAbsent("InputBevel2DarkThickness", combined["PaneBevel2DarkThickness"]);
            Mirror("PaneEdgeBrush", "PaneBorderBrush");
            SetIfAbsent("PaneShadowOpacity", 0.6);
            // The well inside a checkbox's box and a radio's ring: a dark see-through fill over whatever
            // the box sits on, so an empty box reads as a box on every theme. A light theme gets a lighter
            // shade of the same dark. Only the box and ring take it, never the row (a row fill would put a
            // tile behind every option in the theme and language flyouts). 98SE keeps its white Win98
            // well and Trash Polka its black one, both stated in their own palettes.
            if (!combined.Contains("RadioWellBrush"))
            {
                Color under = combined["BackgroundBrush"] switch
                {
                    SolidColorBrush s => s.Color,
                    GradientBrush g when g.GradientStops.Count > 0 => g.GradientStops[0].Color,
                    _ => Colors.Black,
                };
                bool lightUnder = under.R * 0.299 + under.G * 0.587 + under.B * 0.114 > 140;
                var well = new SolidColorBrush(Color.FromArgb(lightUnder ? (byte)0x1f : (byte)0x73, 0, 0, 0));
                well.Freeze();
                combined["RadioWellBrush"] = well;
            }
            // The plain checkbox's box takes the same well, not the raised SurfaceBrush tile.
            SetIfAbsent("CheckBoxBackgroundBrush", combined["RadioWellBrush"]);
            SetIfAbsent("RowSelectedBrush", Transparent);
            SetIfAbsent("ScrollArrowSize", 0.0);
            // 12, the width the ScrollBar style already used. 98SE asks for 16, a real Win98 bar.
            SetIfAbsent("ScrollBarThickness", 12.0);
            // 2: a scroll viewport runs on under its horizontal bar, which floats over the
            // content as the vertical one does. 98SE states 1, a reserved Win98 bar row.
            SetIfAbsent("ScrollViewportRowSpan", 2);
            SetIfAbsent("ScrollThumbBrush", Transparent);
            SetIfAbsent("ScrollThumbHoverBrush", Transparent);
            // 4,0 - the inset the thumb already had, which is what makes it read as a slim
            // overlay rather than filling the gutter. 98SE states 0: a Win98 thumb fills its
            // track edge to edge. The horizontal orientation trigger flips this to 0,4 and the
            // hover trigger to 2,2, both of which still override this as they always did.
            SetIfAbsent("ScrollThumbMargin", new Thickness(4, 0, 4, 0));
            // The HORIZONTAL thumb's inset - the 0,4 the template hardcoded in its orientation
            // trigger, which kept the slim-overlay squeeze on 98SE's 16px bar (the "too skinny"
            // tree scrollbar). 98SE states 0: a Win98 thumb fills its track.
            SetIfAbsent("ScrollThumbMarginH", new Thickness(0, 4, 0, 4));
            // 3, the radius the thumb already had. 98SE states 0 - a Win98 thumb is square.
            SetIfAbsent("ScrollThumbRadius", new CornerRadius(3));
            SetIfAbsent("ChartCornerRadius", new CornerRadius(4));
            // The 45-degree cut across a tab's top corners. 0 = no chamfer, and
            // TabChamferConverter returns a null Clip for 0, so the twelve rounded themes are not
            // clipped at all. Only a flat theme states a value.
            SetIfAbsent("TabChamfer", 0.0);
            // The tab's own padding: 2px from the tab's left edge to its icon. A flat theme
            // supplies its compact horizontal inset and state-aligned vertical padding.
            // Pulls the X into the tab's right padding, leaving 8px from the glyph to the edge.
            SetIfAbsent("TabCloseMargin", new Thickness(4, -4, -4, 0));
            SetIfAbsent("TabPadding", new Thickness(2, 3, 5, 3));   // 2px lower: see TabFocusPadding
            // No PageBevel* keys: the tab page reuses the PaneBevel* set the sidebar well already
            // uses, so the two recesses are the same four Borders and cannot drift apart. A
            // single-ring PageBevel* pair was tried on 2026-08-09 and rejected - a Win98 recess is
            // a DOUBLE bevel (outer #808080/#ffffff, inner #000000/#c0c0c0 at a 1px margin).
            // The details strip's own edge and its internal fields|preview divider. Defaults are
            // the literals FilePane.xaml carried (a top rule and a 1px rule); a flat theme drops
            // both so the strip is completely flat.
            SetIfAbsent("DetailsPaneBorderThickness", new Thickness(0, 1, 0, 0));
            SetIfAbsent("DetailsDividerWidth", 1.0);
            // The tab's outer margin. Default is the literal it replaced; a flat theme opens a 2px
            // gap on the right so both chamfered corners are visible against the band.
            SetIfAbsent("TabMargin", new Thickness(0, 3, 0, 1));
            SetIfAbsent("TabActiveMargin", new Thickness(0, 3, 0, 0));
            SetIfAbsent("TabInactiveFirstMargin", new Thickness(0, 3, 0, 1));
            SetIfAbsent("TabInactiveLastMargin", new Thickness(0, 3, 0, 1));
            SetIfAbsent("TabActiveFirstMargin", new Thickness(0, 3, 0, 0));
            SetIfAbsent("TabActiveLastMargin", new Thickness(0, 3, 0, 0));
            SetIfAbsent("TabActiveOnlyMargin", new Thickness(0, 3, 0, 0));
            SetIfAbsent("TabActiveOuterOutlineMargin", new Thickness(0));
            SetIfAbsent("TabInactiveOuterOutlineMargin", new Thickness(0));
            // The retro outer outline's brush and thickness (FilePane.xaml, MainWindow.xaml drag
            // ghost). Defaults are the PaneBorderBrush 1,1,1,0 cap the markup used to hardcode,
            // and the outline is collapsed on every theme but 98SE anyway, so the twelve rounded
            // themes are unchanged. 98SE states a black right-only line.
            Mirror("TabOuterOutlineBrush", "PaneBorderBrush");
            SetIfAbsent("TabOuterOutlineThickness", new Thickness(1, 1, 1, 0));
            // The dark rule at the foot of the tab band (RetroTabJoinLine). Mirrors the
            // PaneBorderBrush it used to hardcode; collapsed on every theme but 98SE.
            Mirror("RetroTabJoinLineBrush", "PaneBorderBrush");
            SetIfAbsent("TabActiveInnerBevelBrush", Transparent);
            SetIfAbsent("TabActiveInnerBevelThickness", new Thickness(0));
            SetIfAbsent("TabActiveInnerBevelMargin", new Thickness(0));
            SetIfAbsent("TabActiveBevelLightMargin", new Thickness(-12, -4, -5, -5));
            SetIfAbsent("RetroTabJoinVisibility", Visibility.Collapsed);
            SetIfAbsent("RetroActiveTabOutlineVisibility", Visibility.Collapsed);
            SetIfAbsent("TabBandHeight", double.NaN);
            // The ACTIVE tab's dark-bevel margin. Defaults to the same family literal the shared
            // TabBevelMargin uses (harmless - only a flat theme draws tab bevels at all); 98SE
            // pulls its bottom in so the dark right edge stops at the menu bar's white top line.
            SetIfAbsent("TabActiveBevelDarkMargin", new Thickness(-12, -4, -5, -5));
            SetIfAbsent("TabSeamPatchBrush", Transparent);
            // ComboBox chrome - all defaults are exactly what the template hardcoded, so the
            // ordinary themes render untouched; 98SE turns the field white, the drop arrow into
            // a raised gray Marlett-triangle button, and the list into a white well.
            // ComboFieldBrush is NOT set here - it mirrors TextFieldBrush, which is computed
            // further down, and a mirror reads its source at the line it runs on. See there.
            Mirror("ComboPopupBrush", "MenuBackgroundBrush");
            SetIfAbsent("ComboButtonBrush", Transparent);
            SetIfAbsent("ComboButtonMinWidth", 0.0);
            SetIfAbsent("ComboChevMargin", new Thickness(5, 0, 0, 0));
            SetIfAbsent("ComboChevGlyphMargin", new Thickness(0, 1, 0, 0));
            SetIfAbsent("ComboChevGlyph", "\uE70D");
            SetIfAbsent("ComboChevFont", new System.Windows.Media.FontFamily("Segoe MDL2 Assets"));
            // The footer STATUS cell's inner inset. Deliberately its own key rather than reusing
            // FooterCellPadding, which belongs to the version cell and carries a different number.
            // Default is the literal MainWindow.xaml had, so the twelve rounded themes do not move.
            SetIfAbsent("FooterStatusPadding", new Thickness(10.5, 0, 12, 0));
            SetIfAbsent("ScrollTrackBevelDark", Transparent);
            SetIfAbsent("ScrollTrackBevelLight", Transparent);
            // TRANSPARENT: the scrollbar is an overlay on every ordinary theme and has never had
            // a visible track. Mirroring BackgroundBrush would have painted a gradient strip down
            // the side of every list on the five gradient themes. 98SE states a real track.
            SetIfAbsent("ScrollTrackBrush", Transparent);
            // A text FIELD is a small recessed surface and must never carry the WINDOW's own
            // gradient: BackgroundBrush is a full-window LinearGradientBrush on five themes,
            // and a brush like that re-ramps its whole sweep inside every input box - which is
            // exactly what put a gradient in the Storage tab's target box (2026-08-09). Solid
            // themes keep exactly the color they always had (the gradient check simply fails
            // and the old mirror runs); gradient themes get a SOLID field in the gradient's
            // own starting color, so the fill still belongs to the palette. Computed HERE,
            // before SearchFieldBrush, which now mirrors it - the two always shared one value
            // and the address box had the same gradient. Derived-token order matters: a
            // mirror reads its source at this line, not later (the FlyoutCardEffect lesson).
            if (!combined.Contains("TextFieldBrush")
                && combined["BackgroundBrush"] is LinearGradientBrush bgGrad
                && bgGrad.GradientStops.Count > 0)
            {
                var solidField = new SolidColorBrush(bgGrad.GradientStops[0].Color);
                solidField.Freeze();
                combined["TextFieldBrush"] = solidField;
            }
            else Mirror("TextFieldBrush", "BackgroundBrush");
            Mirror("SearchFieldBrush", "TextFieldBrush");
            // A ComboBox closed face is a FIELD, so it takes the field brush - not
            // BackgroundBrush, which it mirrored until 2026-08-09. That put the full-window
            // gradient inside a 130px dropdown, where it re-ramped its entire sweep and painted
            // the box a color from the middle of the ramp: the Event Viewer's two pickers came
            // up as purple-to-magenta bars against the tab. Same bug as the text fields
            // directly above, and it has to be mirrored HERE, after TextFieldBrush exists.
            // Solid themes are unaffected - TextFieldBrush is BackgroundBrush there, the exact
            // value this key already had. 98SE states its own #ffffff and is untouched.
            Mirror("ComboFieldBrush", "TextFieldBrush");
            // DarkComboBox, the other drop-down, is a pane-colored one. Light states its field color for it.
            Mirror("DropDownFieldBrush", "PaneBrush");

            // A SOLID stand-in for the window background, for anything small that needs to read
            // as "the same color as what is behind me". BackgroundBrush itself cannot be used
            // there: it is a full-window LinearGradientBrush on five themes, and a gradient
            // painted into a 16px box re-ramps its ENTIRE sweep inside those 16 pixels, so the
            // shape comes out some arbitrary color from the middle of the ramp instead of
            // matching its surroundings. That is what made the tree's expanded chevron a gray
            // wedge instead of disappearing into the sidebar (2026-08-09), and it is the same
            // trap the picker panes and the text fields both hit.
            if (!combined.Contains("SolidBackgroundBrush"))
            {
                if (combined["BackgroundBrush"] is LinearGradientBrush wg && wg.GradientStops.Count > 0)
                {
                    var solid = new SolidColorBrush(wg.GradientStops[0].Color);
                    solid.Freeze();
                    combined["SolidBackgroundBrush"] = solid;
                }
                else Mirror("SolidBackgroundBrush", "BackgroundBrush");
            }
            // The fill behind a tree chevron, whose only job is to mask the connecting line, so
            // it must be whatever surface that particular tree sits on. SolidBackgroundBrush is
            // right for the FOLDER tree, which shows the window through it - but the Registry
            // Editor's tree sits on its control's PaneBrush, so the same fill painted a wedge of
            // window color there (pink on the gradient themes, whose first stop is nothing like
            // the pane). RegistryEditorControl overrides this key on its own TreeView's
            // Resources, which is where the template's DynamicResource lookup finds it first.
            Mirror("TreeChevronMaskBrush", "SolidBackgroundBrush");
            // TRANSPARENT, not PaneBrush: the sidebar well is a 98SE idea (a sunken white list
            // box). Every other theme lets the window show through the tree exactly as before, so
            // wiring this must not hand them an opaque fill they never had.
            SetIfAbsent("SidebarPaneBrush", Transparent);
            Mirror("FileDialogPaneBrush", "PaneBrush");
            SetIfAbsent("SidebarPanelMargin", new Thickness(0));
            // The slider's unfilled groove - InputBorderBrush, which is what ThinSlider drew.
            // Transparent would have made the track vanish on every theme.
            Mirror("SliderTrack", "InputBorderBrush");
            // TRANSPARENT: a toolbar button has no face on any ordinary theme, it is a bare glyph
            // that washes on hover. Mirroring PaneBrush would have given every one of them an
            // opaque tile. 98SE states #c0c0c0 - there, a toolbar button IS a raised button.
            SetIfAbsent("SortButtonBrush", Transparent);
            Mirror("SurfaceHoverBrush", "RowHoverBrush");
            // A plain (non-accent) dialog button built in code takes the gray button's face and hover.
            // Trash Polka states a see-through face with a gray hover.
            Mirror("ButtonFaceBrush", "ChipFaceBrush");
            Mirror("ButtonHoverFaceBrush", "ChipHoverBrush");
            // The danger button stays on the pane color: its red outline already tells it apart, and a
            // lighter face would make its red words harder to read.
            Mirror("DangerFaceBrush", "PaneBrush");
            // A dialog list well's tint, drawn at half opacity. Trash Polka states black so its motif
            // darkens behind the rows the way the app's panels do, instead of washing gray.
            Mirror("WellFillBrush", "PaneBrush");
            // The hovered face of every toolbar button (Controls.xaml ToolbarButton, ViewToggleBtn and
            // AnnotationBarButton), never the list rows' RowHoverBrush, which can't be told from the pane in
            // some themes. 98SE states the flat button face and raises the button's edge instead.
            if (!combined.Contains("ToolHoverFaceBrush")) combined["ToolHoverFaceBrush"] = ColorContrast.ToolHover(combined);
            // An icon-only SurfaceButton's faces (Controls.xaml): the chip face, hover and pressed fills
            // every SurfaceButton already had. 98SE states them transparent, a Win98 toolbar button.
            // The hovered face is SurfaceButton's own: a toolbar button has no face at rest, so its wash can be darker.
            if (!combined.Contains("ChipHoverFaceBrush")) combined["ChipHoverFaceBrush"] = ColorContrast.ButtonHover(combined, "SurfaceHoverBrush");
            // Its hovered edge lights up too, because in some themes the words leave little room for a
            // lighter fill. A gray, never the accent, which is OutlineButton's.
            Mirror("ChipHoverEdgeBrush", "DimTextBrush");
            Mirror("IconButtonFaceBrush", "ChipFaceBrush");
            Mirror("IconButtonHoverFaceBrush", "ChipHoverFaceBrush");
            Mirror("IconButtonPressedFaceBrush", "SurfaceBrush");
            // The selection's EXISTING values, moved into the contract rather than replaced by
            // it: DarkTextBox drew a PrimaryBrush selection at 0.3. TextFieldBrush itself is
            // computed further up (before SearchFieldBrush mirrors it), where the gradient
            // themes get a solid field instead of the window sweep.
            Mirror("TextSelectionBrush", "PrimaryBrush");
            SetIfAbsent("TextSelectionOpacity", 0.3);
            // TextBrush, not SelectionFg. The existing selection is PrimaryBrush at 0.3 opacity -
            // a translucent wash the normal text shows through - so the text color must not
            // change or every selection in the app would repaint. 98SE states white, which it
            // needs because its selection is a solid navy fill at full opacity.
            Mirror("TextSelectionTextBrush", "TextBrush");
            SetIfAbsent("TitleBarBleed", new Thickness(0));
            // 29, so the bottom of the wordmark's drip meets the toolbar. It was 32, which left a 3px band of
            // empty title bar under the drip.
            SetIfAbsent("TitleBarHeight", 29.0);
            // These six are the title bar's EXISTING hardcoded numbers, moved into the contract
            // rather than replaced by it. A generic default would have quietly resized the icon
            // and the wordmark on all twelve non-flat themes the moment the markup started
            // binding them; 98SE states its own and is the only theme that changes.
            SetIfAbsent("TitleBarPadding", new Thickness(14, 0, 14, 0));
            // The main window logo (icon + wordmark) sits 5px off the top-left corner, as in KillerPDF.
            // The file picker's caption close (Controls/FileDialog.xaml): the caption button's size on a
            // theme that draws a dialog caption, a compact 28x26 everywhere else, flush with the
            // caption buttons' right inset.
            bool pickerCaption = combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool fp && fp;
            // Sized from the dialog band, not the main caption: Win98 made a caption button the
            // caption minus 4 tall and 2 wider than that, so a 20px band gets an 18x16 X.
            double bar = combined["DialogTitleBarHeight"] is double barH ? barH : 32.0;
            SetIfAbsent("DialogCloseWidth", pickerCaption ? bar - 2 : 28.0);
            SetIfAbsent("DialogCloseHeight", pickerCaption ? bar - 4 : 26.0);
            // Without a caption the bare X sits as far in from the card's right edge as its centre
            // sits below the card's top, the same corner as the overlay cards' X (AboutCloseMargin).
            // Flush right it sat 2px closer to the side than to the top (2026-11-26).
            SetIfAbsent("DialogCaptionButtonsMargin", new Thickness(0, 0,
                !pickerCaption ? 2 : combined["CaptionButtonsMargin"] is Thickness pickerButtons ? pickerButtons.Right : 0, 0));
            SetIfAbsent("TitleLogoMargin", combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool fc && fc
                ? combined["TitleBarPadding"] : new Thickness(4, 0, 0, 0));
            if (!combined.Contains("TitleLogoTransform"))
            {
                // The logo row gets the whole bar as its slot and moves down 3 with a transform, so the 27px icon
                // sits 4 below the top. A slot no taller than the icon let WPF's layout clip shave its top off.
                bool captionLogo = combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool fl && fl;
                var logoShift = new TranslateTransform(0, captionLogo ? 0 : 3);
                logoShift.Freeze();
                combined["TitleLogoTransform"] = logoShift;
            }
            // The UI face for everything that is not the app (mono) slot; a flat theme keeps its caption font.
            SetIfAbsent("UiFont", combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool fu && fu
                ? combined["ChromeFontFamily"] : KillerSansUiStack);
            // Primary headings (dialog headings, page and period titles): Lacquer, the app-name face of
            // the wordmark, falling back to Killer Sans UI for scripts Lacquer does not cover. 98SE keeps
            // Killer Sans. Secondary headings, the footer and the interface stay Killer Sans.
            SetIfAbsent("HeadingFont", combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool fh && fh
                ? new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Killer Sans") : LacquerHeadingStack);
            // KillerSearch is a product name, so it keeps Lacquer even on 98SE. The search box's own
            // section labels follow HeadingFont, except where 98SE sets them to its interface face.
            SetIfAbsent("SearchTitleFont", LacquerHeadingStack);
            SetIfAbsent("SearchSectionFont", combined["HeadingFont"]);
            SetIfAbsent("SearchSectionFontSize", 18.0);
            SetIfAbsent("SearchSectionFontWeight", FontWeights.Normal);
            SetIfAbsent("ModeButtonFontWeight", FontWeights.SemiBold);
            // The titlebar text beside the wordmark (the elevated caption) sits on the wordmark
            // baseline in Killer Sans, as KillerPDF's filename and KillerScan's subtitle do. A flat
            // theme keeps its caption font beside its plain title.
            bool flatTitle = combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool ft && ft;
            SetIfAbsent("FileNameFont", flatTitle ? combined["ChromeFontFamily"] : KillerSansTitleStack);
            // Every language keeps these sizes: the stacks scale CJK characters themselves (#490).
            SetIfAbsent("FileNameFontSize", flatTitle ? 11.0 : 18.0);
            SetIfAbsent("ToolbarCaptionFontSize", 16.0);
            SetIfAbsent("ToolbarCaptionUnderFontSize", 14.0);
            SetIfAbsent("ToolbarCaptionUnderMargin", new Thickness(0, UiFontStack.ToolbarCaptionUnderGap(UiLanguage), 0, 0));
            SetIfAbsent("StatusFontSize", 16.0);
            // A sidebar page number takes the caption gap above it and gives the same amount back below, so a
            // CJK label clears its thumbnail without making the item taller (#490).
            double thumbLabelGap = UiFontStack.ToolbarCaptionUnderGap(UiLanguage);
            SetIfAbsent("ThumbnailLabelMargin", new Thickness(0, thumbLabelGap, 0, 2 - thumbLabelGap));
            if (!combined.Contains("FileNameTransform"))
            {
                // 1 puts the name's baseline on the wordmark's in the running app. Screenshots of the real title bar
                // showed 3 leaving the name 2px low and 2 leaving it 1px low (#490).
                var fileNameShift = new TranslateTransform(0, flatTitle ? 0 : 1);
                fileNameShift.Freeze();
                combined["FileNameTransform"] = fileNameShift;
            }
            // The title bar lost 3px at the bottom. The file name takes a 3px top margin, so it stays centered
            // where it was and only the toolbar moves up. The logo row's offset lives in TitleLogoTransform.
            SetIfAbsent("FileNameMargin", new Thickness(16, flatTitle ? 0 : 3, 12, 0));
            // The open database's button (TitleNameButton): an outline 21px tall in the 29px bar, or on a flat
            // theme a raised caption button as tall as the others.
            SetIfAbsent("TitleNameInset", flatTitle ? new Thickness(8, 0, 0, 0) : new Thickness(8, 4, 0, 4));
            SetIfAbsent("TitleNameEdge", new Thickness(flatTitle ? 0 : 1));
            // The app (mono) slot: Killer Sans UI, the family UI face, over the Segoe stack. It is
            // completed here rather than in AppStyles.xaml so 98SE can state its own face; a font
            // picked in Fonts still overrides it from the top-level application dictionary.
            SetIfAbsent("MonoFont", KillerSansUiStack);
            // Top 2: the dialog caption icons are pinned to the band's top (27 in 32 centered is
            // 2.5, which rounds a pixel either way per dialog), 2 down matching DialogTitleBarPadding's
            // 2 in, so the icon sits square in the corner.
            SetIfAbsent("TitleIconMargin", new Thickness(0, 2, 7, 0));
            SetIfAbsent("TitleIconSize", 27.0);
            SetIfAbsent("TitleTextMargin", new Thickness(0));
            SetIfAbsent("TitleWordmarkBoldSize", 22.52);
            SetIfAbsent("TitleWordmarkSize", 15.0);
            SetIfAbsent("UseDialogCaption", false);
            // The family's 1px app border (KillerUI: WindowEdgeThickness 1). 98SE states 0 and
            // draws its own frame. At 0 the window had no visible edge on a dark desktop.
            Mirror("WindowEdgeBrush", "AppBorderBrush");
            SetIfAbsent("WindowEdgeThickness", new Thickness(1));
            // The frame's FACE. 98SE does not declare one, and a transparent default left a
            // see-through gutter around the window where its 5,4,5,5 padding
            // is. AppBorderBrush is the right source: it is already the frame's color,
            // #c0c0c0 on 98SE - the Win98 gray the bevels are cut into. Harmless on the other
            // twelve, whose WindowFramePadding is 0, so the Border has no visible area at all.
            // NOT BackgroundBrush, which is a full-window gradient on five themes and would have
            // re-ramped behind everything.
            Mirror("WindowFrameBrush", "AppBorderBrush");
            SetIfAbsent("WindowFrameMargin", new Thickness(0));
            SetIfAbsent("WindowFramePadding", new Thickness(0));
            SetIfAbsent("WindowFrameThickness", new Thickness(0));
            // The title bar wordmark's blurred copy. Defaults to the family WordmarkShadowOpacity, the
            // same strength the dialogs and About card use. A flat theme states 0 - no emboss behind a
            // Win98 caption. Copied rather than SetIfAbsent(0.0), which would have removed the
            // emboss from all twelve non-flat themes.
            if (!combined.Contains("WordmarkEmbossOpacity"))
                combined["WordmarkEmbossOpacity"] = combined["WordmarkShadowOpacity"] ?? 0.0;

                // Derived, not defaulted: these follow from whether the theme asked for a flat
                // Win98 caption at all, so they cannot be a fixed literal.
                bool flat = combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool f && f;

                // A Win98 caption has no logotype in it - just the icon and the window name in
                // plain bold - so the wordmark and the plain title trade places.
                combined["WordmarkVisibility"]   = flat ? Visibility.Collapsed : Visibility.Visible;
                combined["PlainTitleVisibility"] = flat ? Visibility.Visible   : Visibility.Collapsed;

                // The resize grip. Win98 drew three beveled DIAGONAL lines in the corner, not the
                // dotted triangle the rest of the family uses. The two shapes
                // are different geometry, not a recolor, so both sit in the markup and trade
                // visibility rather than one being restyled into the other.
                combined["GripDotsVisibility"]  = flat ? Visibility.Collapsed : Visibility.Visible;
                combined["GripLinesVisibility"] = flat ? Visibility.Visible   : Visibility.Collapsed;

                // A Win98 caption button reacted only to being PRESSED, never to hover.
                if (!combined.Contains("CaptionHoverBrush"))
                    combined["CaptionHoverBrush"] = flat ? (object)Transparent : combined["OutlineHoverBrush"];

                // A flat theme draws Win98's caption glyphs as pixel art instead of the MDL2 font: the
                // close X in ChromeCloseButton, and the app's own minimize line (8x2, 4px above the
                // bottom) and maximize box (11x10 outline with a 2px top bar). These pick which shows.
                combined["CaptionFontGlyphVisibility"]  = flat ? Visibility.Collapsed : Visibility.Visible;
                combined["CaptionDrawnGlyphVisibility"] = flat ? Visibility.Visible   : Visibility.Collapsed;

                // A 1px MDL2 stroke disappears against a gray button face at 16px.
                combined["CaptionGlyphWeight"] = flat ? FontWeights.Bold : FontWeights.Normal;

                // ...and at 10px the X fills a 98SE face edge to edge, which reads as off center.
                combined["CaptionGlyphSize"] = flat ? 8.0 : 10.0;

                // The About card only gets a caption band when the theme asks for one; 0 keeps
                // every other theme's card at the exact layout it already had.
                combined["AboutCaptionHeight"] = flat ? combined["DialogTitleBarHeight"] : 0.0;

                // The About card's close X, the shared OverlayCloseButton style: on a flat
                // theme a small Win98 caption button sitting inside the 20px band (16x14 with a
                // 3px gap, next to the band's 2,2,2 inset), elsewhere the 28x26 corner slot the
                // bare glyph always occupied (matching KillerNotes' card).
                combined["AboutCloseWidth"]  = flat ? 16.0 : 28.0;
                combined["AboutCloseHeight"] = flat ? 14.0 : 26.0;
                // The card X's centre sits 17px below the card's top and 17px in from its right,
                // where the file picker's and the confirm dialog's X sit on their title rows, so
                // every window's close lands in the same corner (2026-11-26: at 6,6 it sat
                // 20 and 21 in, and read as randomly placed against the dialogs).
                combined["AboutCloseMargin"] = flat ? new Thickness(0, 5, 5, 0) : new Thickness(0, 3, 2, 0);

                // ...and the rest of the OverlayCloseButton split (Controls.xaml): the ordinary
                // themes keep the card X's ORIGINAL look - muted U+2715, red glyph on hover, no
                // fill - and 98SE gets the black bold E8BB on the gray caption-button face with
                // no hover change at all.
                combined["AboutCloseGlyph"] = flat ? "\uE8BB" : "\u2715";
                combined["AboutCloseFont"]  = flat ? new System.Windows.Media.FontFamily("Segoe MDL2 Assets")
                                                   : new System.Windows.Media.FontFamily("Segoe UI");
                // 8 on 98SE: the 16x14 caption button has a 2 px bevel all round, and at the old
                // 11 the bold X filled the whole face, jammed against the left highlight and the
                // bottom shadow. 8 draws it centered with the bevel clear, the Win98 proportion.
                combined["AboutCloseFontSize"] = flat ? 8.0 : 11.0;
                // Segoe UI draws U+2715 1.5 px below the middle of its line box, and the button
                // centers the line box, so the card themes' X sat low in its 28x26 slot. A 3 px
                // bottom margin lifts the centered glyph by 1.5. The MDL2 X on 98SE needs none.
                combined["AboutCloseGlyphMargin"] = flat ? new Thickness(0) : new Thickness(0, 0, 0, 3);
                combined["AboutCloseFg"] = flat ? combined["CaptionCloseBrush"] : combined["MutedTextBrush"];
                combined["AboutCloseHoverFg"] = flat ? combined["CaptionCloseBrush"] : combined["DangerRed"];

                // The About wordmark's hard 1px WHITE offset copy - the Win98 chiseled
                // letterpress, only on a flat theme whose blurred shadow copy is off.
                combined["AboutEmbossOpacity"] = flat ? 1.0 : 0.0;

                // The elevation halo is an overlay ring on every ordinary theme; a flat theme
                // hides it and marks an admin window by repainting the frame's outermost ring in
                // the accent instead (Elevation.cs).
                combined["ElevationHaloVisibility"] = flat ? Visibility.Collapsed : Visibility.Visible;

                // Folder tree and places icons. An ordinary theme draws them smoothed at 20 in a
                // 16px slot. The 98SE pack is 32px pixel art, which a 20px draw smears, so a flat
                // theme draws it at 16 with nearest-neighbor sampling, the way Win98 drew small icons.
                combined["SidebarIconSize"]    = flat ? 16.0 : 20.0;
                combined["SidebarIconMargin"]  = flat ? new Thickness(0, 0, 4, 0) : new Thickness(-2, -2, 4, -2);
                combined["SidebarIconScaling"] = flat ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality;

                // Menu and flyout shadows. Win98 context menus cast a HARD solid drop shadow -
                // the one shadow this otherwise-flat theme keeps - while
                // every ordinary theme keeps exactly the soft treatment it had: the ContextMenu
                // template's 12px blur at FlyoutShadowOpacity, and the flyout cards' shared
                // CardShadowEffect.
                combined["MenuShadowOpacity"] = flat ? 1.0 : combined["FlyoutShadowOpacity"];
                if (!combined.Contains("MenuFontFamily")) combined["MenuFontFamily"] = flat ? new FontFamily(UiFontStack.WithFallbacks("Microsoft Sans Serif", UiLanguage)) : KillerSansUiStack;
                if (!combined.Contains("MenuFontSize")) combined["MenuFontSize"] = flat ? 11.0 : 12.0;
                if (!combined.Contains("MenuItemPadding")) combined["MenuItemPadding"] = new Thickness(8, 6, 10, 6);
                if (flat)
                {
                    // BlurRadius 5, not 0: fully hard-edged read as a black slab with too hard
                    // of an edge - this keeps the
                    // Win98 offset-shadow shape with just enough softening to sit right.
                    var hard = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 5, Direction = 315, Opacity = 0.35 };
                    hard.Freeze();
                    combined["MenuShadowEffect"] = hard;
                    // Rail flyouts follow KillerNotes/KillerPDF: the 98SE card is a raised,
                    // shadowless menu. Context menus and combo dropdowns keep their hard shadow.
                    combined["FlyoutCardEffect"] = null;
                    combined["ComboPopupShadow"] = hard;
                }
                else
                {
                    // 22/4, the family flyout shadow, matching FlyoutCardEffect below. The menu
                    // template's halo is sized to exactly this; change one and the other follows.
                    var soft = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.5 };
                    soft.Freeze();
                    combined["MenuShadowEffect"] = soft;
                    // Built HERE, not read from CardShadowEffect - that key is only created
                    // further DOWN this method, so reading it stored null and every flyout card
                    // lost its shadow on the ordinary themes. Same recipe CardShadowEffect uses.
                    double cardFso = combined["FlyoutShadowOpacity"] is double cf ? cf : 1.0;
                    var cardShadow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.55 * cardFso };
                    cardShadow.Freeze();
                    combined["FlyoutCardEffect"] = cardShadow;
                    // The ComboBox dropdown's own shadow - the literal its template hardcoded.
                    var combo = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.55 };
                    combo.Freeze();
                    combined["ComboPopupShadow"] = combo;
                }

                // The elevated flat-theme edge uses the lighter end of the titlebar gradient.
                // Every 98SE accent overlay supplies that gradient, so the edge follows accent
                // changes without repeating six color values here.
                Color fallbackEdge = combined["PrimaryBrush"] is SolidColorBrush primary
                    ? primary.Color : Colors.Transparent;
                var lightEdge = new SolidColorBrush(
                    LightTitleBarColor(combined["TitleBarBrush"] as Brush, fallbackEdge));
                lightEdge.Freeze();
                combined["ElevationEdgeBrush"] = flat ? lightEdge : combined["WindowEdgeBrush"];
                combined["ElevationEdgeThickness"] = flat ? new Thickness(2) : combined["WindowEdgeThickness"];

                // KillerScan is the family reference for overlay-card padding. The flat theme's
                // extra 12px clears its 20px caption band; ordinary themes use the bare-card inset.
                // The bottom inset is tighter: only the one-line hint sits there.
                combined["ShortcutsContentMargin"] = flat ? new Thickness(24, 30, 24, 12)
                                                          : new Thickness(24, 18, 24, 10);
                // The Fonts and File associations cards, which pad their own sides: the same 12px
                // more at the top clears the caption band.
                combined["OverlayCardContentMargin"] = flat ? new Thickness(0, 32, 0, 20)
                                                            : new Thickness(0, 20, 0, 20);

                // The details filename's family drop shadow - null on a flat theme, which casts
                // nothing (its 98SE depth comes from the hard white emboss copy instead).
                if (flat) combined["DetailsNameEffect"] = null;
                else
                {
                    var nameShadow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 2, Direction = 270, Opacity = 0.6 };
                    nameShadow.Freeze();
                    combined["DetailsNameEffect"] = nameShadow;
                }

                // Photo thumbnails in the icon views (TileArt): a small lift so pictures read as
                // prints sitting on the surface, distinct from the flat file-type icons around
                // them. NULL on a flat theme, same rule as every other shadow here.
                if (flat) combined["ThumbShadowEffect"] = null;
                else
                {
                    var thumbShadow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 8, ShadowDepth = 3, Direction = 270, Opacity = 0.55 };
                    thumbShadow.Freeze();
                    combined["ThumbShadowEffect"] = thumbShadow;
                }

                // A ready-made pane shadow at this theme's opacity, or NULL on a flat theme.
                // Built per load and FROZEN: a DynamicResource inside a shared keyed Freezable's
                // Opacity does not reliably resolve, which is how a flat theme ended up casting a
                // full-strength shadow in KillerNotes.
                if (combined["PaneShadowOpacity"] is double pso && pso > 0)
                {
                    var paneShadow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 5, Direction = 270, Opacity = pso };
                    paneShadow.Freeze();
                    combined["PaneShadowEffect"] = paneShadow;
                }
                else combined["PaneShadowEffect"] = null;

                // The lighter BAR-tier shadow, for things that sit just proud of their surface -
                // the active tab, toolbars. Same rule: NULL on a flat theme, which is what makes
                // 98SE genuinely shadowless rather than shadowless-except-the-bits-I-missed.
                if (combined["BarShadowOpacity"] is double bso && bso > 0)
                {
                    var barShadow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 9, ShadowDepth = 0, Opacity = bso };
                    barShadow.Freeze();
                    combined["BarShadowEffect"] = barShadow;
                }
                else combined["BarShadowEffect"] = null;

                // The scrollbar thumb's HOVER treatment - the 2px shrink and the soft glow the
                // template hardcoded. On a flat theme the thumb is a raised beveled button that
                // fills its track, so shrinking it on hover pulled the fill out from under its
                // own bevel ring, and the glow put a shadow on a theme that has none anywhere
                // (there, the scrollbars should read raised, not flat). Defaults are
                // exactly the literals the template carried, so the other twelve do not move.
                if (!combined.Contains("ScrollThumbHoverMargin"))
                    combined["ScrollThumbHoverMargin"] = flat ? new Thickness(0) : new Thickness(2);
                if (flat) combined["ScrollThumbHoverEffect"] = null;
                else
                {
                    var thumbGlow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 0, Opacity = 0.3 };
                    thumbGlow.Freeze();
                    combined["ScrollThumbHoverEffect"] = thumbGlow;
                }

                // The heavy CARD shadow - dialogs, the About card, floating overlays. Scaled by
                // FlyoutShadowOpacity, so a flat theme gets NULL and 98SE's dialogs sit flat
                // against the window the way a Win98 dialog does.
                if (combined["FlyoutShadowOpacity"] is double fso && fso > 0)
                {
                    var cardShadow = new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.55 * fso };
                    cardShadow.Freeze();
                    combined["CardShadowEffect"] = cardShadow;
                }
                else combined["CardShadowEffect"] = null;

                // The ACTIVE tab's accent outline runs across the top and both sides by default.
                // A flat theme gets none because a Win98 tab is identified by its bevel and join.
                // The padding compensates either way so the title never shifts on activation.
                if (!combined.Contains("TabStripeThickness"))
                    combined["TabStripeThickness"] = flat ? new Thickness(0) : new Thickness(1, 1, 1, 0);
                if (!combined.Contains("TabActivePadding"))
                    combined["TabActivePadding"] = flat ? new Thickness(12, 4, 5, 5)
                                                        : new Thickness(1, 2, 4, 3);

                // The tab's picture: larger on the rounded themes, overlapping the tab's padding by
                // a pixel top and bottom so the tab keeps its height. 98SE keeps its 20px box.
                if (!combined.Contains("TabIconSize")) combined["TabIconSize"] = flat ? 20.0 : 22.0;
                if (!combined.Contains("TabIconMargin"))
                    combined["TabIconMargin"] = flat ? new Thickness(2, 0, 3, 0) : new Thickness(1, -1, 4, -1);

                // A TAB is the panel radius on its TOP corners only - the bottom two are where it
                // joins the pane and must stay square. Derived so it tracks PanelCornerRadius and
                // squares off automatically on a flat theme rather than needing its own token.
                if (!combined.Contains("TabCornerRadius"))
                {
                    double p = combined["PanelCornerRadius"] is CornerRadius pcr2 ? pcr2.TopLeft : 6.0;
                    combined["TabCornerRadius"] = new CornerRadius(p, p, 0, 0);
                }

                // Menus, cards and dropdowns use their own copy of the panel radius. The workspace
                // pane overrides PanelCornerRadius for its subtree to square the tab side, and a
                // popup resolves resources through its placement target, so a card opened inside
                // the pane came out with a square corner where it read the pane's key.
                if (!combined.Contains("MenuCornerRadius"))
                    combined["MenuCornerRadius"] = combined["PanelCornerRadius"] is CornerRadius mcr ? mcr : new CornerRadius(6);

                // The close button's hover block follows the CARD's radius on its own corner and
                // stays square on the three interior edges.
                if (!combined.Contains("CaptionCloseCornerRadius"))
                {
                    double tr = combined["WindowCornerRadius"] is CornerRadius wcr ? wcr.TopRight : 0.0;
                    combined["CaptionCloseCornerRadius"] = new CornerRadius(0, tr, 0, 0);
                }
            }

            // OutlineButton's hover fills with OutlineBtnBrush but used to put OnPrimaryBrush on
            // top of it. Those are two different tokens, and on any theme where the outline color
            // is a MID tone they disagree badly: white on Sepulchre's #4faaa8 measures 2.75:1,
            // Delirium 2.83, Black's #00ff66 just 1.36 (the Install button in
            // the portable badge was the one that showed it). Derived rather than hand-picked per
            // theme so it cannot drift, and computed HERE, after the accent overlay, because
            // picking an accent replaces OutlineBtnBrush.
            combined["OnOutlineBtnBrush"] = ReadableOn(combined["OutlineBtnBrush"] as SolidColorBrush,
                                                       combined["OnPrimaryBrush"] as SolidColorBrush);

            // The dual-pane focus ring's brush: the active tab's side/stripe borders, the band's
            // TabEdge verticals and the lit TabBarRing all draw with it. PrimaryBrush on every
            // ordinary theme, exactly as they always did - but a theme may state its own, and 98SE
            // states Transparent, because a Win98 tab is identified by its bevel and its join to
            // the page, never by an accent ring (dual pane). Computed HERE,
            // after the accent overlay, so it follows the picked accent like OnOutlineBtnBrush.
            if (!combined.Contains("TabActiveRingBrush"))
                combined["TabActiveRingBrush"] = combined["PrimaryBrush"];

            // One pane open: the active tab's outline has no pane ring to join below it, so its
            // sides used to stop dead at the tab's foot. This copy of the ring fades from the full
            // accent at the top to clear at the bottom, so the sides melt into the tab instead.
            // A non-solid ring (98SE's is transparent anyway) is used as it is.
            if (!combined.Contains("TabActiveRingFadeBrush"))
            {
                if (combined["TabActiveRingBrush"] is SolidColorBrush ring)
                {
                    var c = ring.Color;
                    var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                    fade.GradientStops.Add(new GradientStop(c, 0));
                    fade.GradientStops.Add(new GradientStop(c, 0.3));
                    fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
                    fade.Freeze();
                    combined["TabActiveRingFadeBrush"] = fade;
                }
                else combined["TabActiveRingFadeBrush"] = combined["TabActiveRingBrush"];
            }

            // Split view: the unfocused pane's active tab keeps its accent line, desaturated to
            // the accent's own gray (same brightness), so only the focused pane carries color (#528).
            if (!combined.Contains("TabAccentDimBrush"))
            {
                if (combined["TabActiveRingBrush"] is SolidColorBrush ring)
                {
                    var c = ring.Color;
                    byte gray = (byte)Math.Round(0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B);
                    var dim = new SolidColorBrush(Color.FromArgb(c.A, gray, gray, gray));
                    dim.Freeze();
                    combined["TabAccentDimBrush"] = dim;
                }
                else combined["TabAccentDimBrush"] = combined["TabActiveRingBrush"];
            }

            // The hover line on a tab that isn't open: the accent line's place and fade, with the accent drained
            // to gray and dimmed, so a hover shows the mark a click will give without looking like a second open
            // tab. HSL lightness, not luminance: luminance turns a strong red into near black, which vanishes on
            // the dark themes. 98SE's ring is transparent, so its tabs get no line.
            if (!combined.Contains("TabHoverLineBrush"))
            {
                if (combined["TabActiveRingBrush"] is SolidColorBrush ring)
                {
                    var c = ring.Color;
                    byte gray = (byte)Math.Round((Math.Max(c.R, Math.Max(c.G, c.B)) + Math.Min(c.R, Math.Min(c.G, c.B))) / 2.0);
                    // A dark accent (Trash Polka's red) drains to a gray that barely shows on a dark theme, so a dark
                    // surface lifts it to at least 150, as bright as Dark's own line. A light surface keeps the darker gray.
                    var face = (combined.Contains("SurfaceBrush") ? combined["SurfaceBrush"] : null) as SolidColorBrush;
                    bool lightFace = face != null && 0.299 * face.Color.R + 0.587 * face.Color.G + 0.114 * face.Color.B > 140;
                    if (!lightFace && gray < 150) gray = 150;
                    var hover = new SolidColorBrush(Color.FromArgb(c.A, gray, gray, gray)) { Opacity = 0.75 };
                    hover.Freeze();
                    combined["TabHoverLineBrush"] = hover;
                }
                else combined["TabHoverLineBrush"] = Brushes.Transparent;
            }

            // The divider between inactive tabs fades out toward the top, so the tabs read as one
            // strip that only splits near the card (#528). 98SE keeps its solid frame.
            if (!combined.Contains("TabDividerFadeBrush"))
            {
                bool flatDivider = combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool flatTheme && flatTheme;
                if (!flatDivider && combined.Contains("PaneEdgeBrush") && combined["PaneEdgeBrush"] is SolidColorBrush divider)
                {
                    var c = divider.Color;
                    var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                    fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
                    fade.GradientStops.Add(new GradientStop(c, 0.6));
                    fade.GradientStops.Add(new GradientStop(c, 1));
                    fade.Freeze();
                    combined["TabDividerFadeBrush"] = fade;
                }
                else if (combined.Contains("PaneEdgeBrush"))
                    combined["TabDividerFadeBrush"] = combined["PaneEdgeBrush"];
            }

            // A flat-theme checkbox keeps its white sunken well when selected, so its mark uses
            // the live accent rather than the ordinary themes' on-accent foreground.
            if (combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is bool flatCheck && flatCheck)
                combined["CheckBoxCheckBrush"] = combined["PrimaryBrush"];

            // Selected DataGrid CELL text - see DarkDataGridCell: the PrimaryBrush its selected
            // trigger always set, so nothing changes off 98SE, which states white. HERE, after
            // the accent overlay, for the same reason as TabActiveRingBrush above.
            if (!combined.Contains("GridSelectedTextBrush"))
                combined["GridSelectedTextBrush"] = combined["PrimaryBrush"];

            // PrimaryButton's face and caption: the accent fill and its on-accent text, as it always
            // drew. A theme may state its own; 98SE states Win98's button gray and black, because a
            // Windows 98 push button is never colored. HERE, after the accent overlay, like the above.
            if (!combined.Contains("PrimaryButtonFaceBrush"))
                combined["PrimaryButtonFaceBrush"] = combined["PrimaryFillBrush"];
            if (!combined.Contains("PrimaryButtonTextBrush"))
                combined["PrimaryButtonTextBrush"] = combined["OnPrimaryBrush"];
            // What lies over that face under the pointer, picked for each accent so it shows on all of them.
            if (!combined.Contains("PrimaryButtonHoverTintBrush"))
                combined["PrimaryButtonHoverTintBrush"] = ColorContrast.AccentHoverTint(combined, "PrimaryButtonFaceBrush", "PrimaryButtonTextBrush");
            // An accent icon on a gray button, such as the color picker's crosshair: the accent, moved only as far as
            // it takes to be seen on that gray. Under the pointer the icon takes TextBrush.
            if (combined["PrimaryBrush"] is SolidColorBrush iconAccent && combined["ChipFaceBrush"] is SolidColorBrush iconFace)
                combined["ChipAccentBrush"] = Frozen(ColorContrast.ReadableOn(iconAccent.Color, iconFace.Color, 3));
            else combined["ChipAccentBrush"] = combined["PrimaryBrush"];
            // PrimaryButton's text and hover tint again, for a SurfaceToggle that is on, which is filled with the accent in every theme.
            combined["ToggleOnTextBrush"] = ColorContrast.ToggleOnText(combined);
            combined["ToggleOnHoverTintBrush"] = ColorContrast.AccentHoverTint(combined, "PrimaryFillBrush", "ToggleOnTextBrush");
            KillerFamily.Theming.InkTheme.Finish(combined);   // Light writes its accents in highlighter ink

            // Highlighted ComboBox item text - same shape: the PrimaryBrush the trigger always
            // set, white on 98SE where the highlight bar is the solid navy MenuHoverBrush.
            if (!combined.Contains("ComboHighlightTextBrush"))
                combined["ComboHighlightTextBrush"] = combined["PrimaryBrush"];
            if (theme == Theme.SE98 && !accentOwnsMenuHover)
                combined["MenuHoverBrush"] = combined["PrimaryBrush"];

            // A hovered menu or list item takes the accent for its text, nudged lighter or darker
            // only as far as it takes to read at 4.5:1 on that theme's hover fill. 98SE keeps its
            // Win98 highlight text.
            combined["MenuHoverTextBrush"] =
                combined.Contains("UseDialogCaption") && combined["UseDialogCaption"] is true
                    || combined["PrimaryBrush"] is not SolidColorBrush hoverAccent
                    || combined["MenuHoverBrush"] is not SolidColorBrush hoverFill
                ? combined["ComboHighlightTextBrush"]
                : Frozen(ColorContrast.ReadableOn(hoverAccent.Color, hoverFill.Color, 4.5));
            // Options that sit on the hover fill without being picked (a card segment's other choices) keep the
            // plain menu text color; the accent marks only the picked one.
            combined["MenuTrackTextBrush"] = ColorContrast.MenuTrackText(combined);

            // A dialog's caption band. TRANSPARENT by default, so the band shows the card's own
            // face and is invisible - the family look, where a dialog title blends into the
            // surface. A theme that genuinely wants a distinct caption declares UseDialogCaption
            // and gets TitleBarBrush instead. Computed HERE, after the accent overlay: reading it
            // earlier picks up the BASE TitleBarBrush, and the overlay then replaces that key
            // without touching this copy, so every dialog would keep the base theme's caption
            // color while the main window followed the accent.
            if (!combined.Contains("DialogTitleBarBrush"))
            {
                bool wantsCaption = combined.Contains("UseDialogCaption")
                                 && combined["UseDialogCaption"] is bool dc && dc;
                if (wantsCaption && combined.Contains("TitleBarBrush"))
                    combined["DialogTitleBarBrush"] = combined["TitleBarBrush"];
                else
                {
                    var clear = new SolidColorBrush(Colors.Transparent); clear.Freeze();
                    combined["DialogTitleBarBrush"] = clear;
                }
            }

            // The outline button's hover TEXT defaults to that AA-derived color. Set here rather
            // than in the contract block above, because OnOutlineBtnBrush does not exist until
            // this line - a theme that states its own OutlineHoverTextBrush (98SE wants plain
            // black) still wins, since this only fills a gap.
            if (!combined.Contains("OutlineHoverTextBrush"))
                combined["OutlineHoverTextBrush"] = combined["OnOutlineBtnBrush"];

            // About and Keyboard Shortcuts use the app's outer window surface verbatim. Assign
            // after every palette/accent merge so gradient brushes remain gradients.
            combined["OverlayWindowBrush"] = combined["BackgroundBrush"];

            // Their 1px edges. A single border color over a gradient surface reads as one end's
            // color stuck to the other end (Delirium's red border under its purple side), so a
            // gradient surface gets a gradient edge: the same stops lifted toward white. A solid
            // surface keeps the border it always had.
            Brush? gradientEdge = combined["BackgroundBrush"] is LinearGradientBrush surface ? LiftedEdge(surface) : null;
            combined["OverlayEdgeBrush"] = gradientEdge ?? combined["AppBorderBrush"];
            combined["OverlayRuleBrush"] = gradientEdge ?? combined["PaneBorderBrush"];

            ApplyFamilyAdditions(combined);
            AppDerivedTokens?.Invoke(combined, theme, accent);
            return combined;
        }

        /// <summary>
        /// Family tokens from the other apps that KillerShell's own views never needed: dialog
        /// frames, the About panel bevel, combo button metrics, the shortcut map colors and the
        /// picker's title tokens. Every default is what the flat themes already drew; 98SE states
        /// its own in its palette.
        /// </summary>
        private static void ApplyFamilyAdditions(ResourceDictionary d)
        {
            bool flat = d.Contains("UseDialogCaption") && d["UseDialogCaption"] is bool f && f;
            object Clear() { var b = new SolidColorBrush(Colors.Transparent); b.Freeze(); return b; }

            Mirror(d, "DialogFrameBrush", "AppBorderBrush");
            SetIfAbsent(d, "DialogFrameThickness", new Thickness(1));
            SetIfAbsent(d, "DialogFramePadding", new Thickness(0));
            SetIfAbsent(d, "DialogWindowFrameThickness", new Thickness(0));
            SetIfAbsent(d, "DialogWindowFramePadding", new Thickness(0));
            SetIfAbsent(d, "DialogCloseCornerRadius", new CornerRadius(0, 6, 0, 0));
            SetIfAbsent(d, "DialogTitleMargin", flat ? d["TitleBarPadding"] : new Thickness(6, 0, 0, 0));
            SetIfAbsent(d, "OverlayFrameBleed", new Thickness(0));
            SetIfAbsent(d, "InputDialogTitleBrush", Clear());
            Mirror(d, "AboutPanelBrush", "PaneBrush");
            Mirror(d, "AboutPanelEdgeBrush", "PaneBorderBrush");
            SetIfAbsent(d, "AboutPanelBorderThickness", flat ? new Thickness(0) : new Thickness(1));
            SetIfAbsent(d, "AboutPanelBevelTopBrush", Clear());
            SetIfAbsent(d, "AboutPanelBevelBottomBrush", Clear());
            SetIfAbsent(d, "AboutPanelBevelTopThickness", new Thickness(0));
            SetIfAbsent(d, "AboutPanelBevelBottomThickness", new Thickness(0));
            Mirror(d, "ComboButtonHoverBrush", "RowHoverBrush");
            Mirror(d, "ComboFieldHoverBrush", "RowHoverBrush");
            SetIfAbsent(d, "ComboButtonSize", 18.0);
            SetIfAbsent(d, "ComboButtonHeight", d["ComboButtonSize"]);
            Mirror(d, "ContentPaneBrush", "PaneBrush");
            SetIfAbsent(d, "PaneGrainCornerRadius", new CornerRadius(flat ? 0 : 5));
            // Accent swatches are round pills, and square where the small corners are (98SE).
            SetIfAbsent(d, "AccentSwatchCornerRadius",
                d.Contains("SmallCornerRadius") && d["SmallCornerRadius"] is CornerRadius small && small.TopLeft == 0
                    ? new CornerRadius(0) : new CornerRadius(9));
            Mirror(d, "FilenameBrush", "MutedTextBrush");
            SetIfAbsent(d, "TitleSubtitleSize", 18.0);
            Mirror(d, "TreeLineBrush", "PaneBorderBrush");
            SetIfAbsent(d, "TableRowBrush", Clear());
            // The kit's older styles call the outline hover fill by this name.
            d["OutlineHoverFillBrush"] = d["OutlineHoverBrush"];
            ApplyShortcutCategoryBrushes(d);
        }

        /// <summary>
        /// The F1 overlay's category colors (KsCat* brushes, Shell/ShortcutsOverlay.cs). A theme
        /// may state its own; otherwise a dark surface gets the neon set and a light surface
        /// (Light, 98SE) the deep set, because the neon is close to invisible on white. Pure
        /// black lifts Nav's violet so it still separates from the background.
        /// </summary>
        private static void ApplyShortcutCategoryBrushes(ResourceDictionary d)
        {
            var surface = (d.Contains("SurfaceBrush") ? d["SurfaceBrush"] : null) as SolidColorBrush;
            var background = (d.Contains("BackgroundBrush") ? d["BackgroundBrush"] : null) as SolidColorBrush;
            bool light = surface != null && 0.299 * surface.Color.R + 0.587 * surface.Color.G + 0.114 * surface.Color.B > 140;
            bool pureBlack = background != null && background.Color.R == 0 && background.Color.G == 0 && background.Color.B == 0;

            (string Cat, string Neon, string Deep)[] set =
            [
                ("File",   "#00fff9", "#009e99"),
                ("Tools",  "#ffd319", "#a67c00"),
                ("Edit",   "#ff2975", "#d1105a"),
                ("Nav",    pureBlack ? "#a64dff" : "#8c1eff", "#6a11cc"),
                ("View",   "#f222ff", "#a316b5"),
                ("Search", "#00b3ff", "#0077b3"),
                ("Help",   "#39ff14", "#128c07"),
                ("Ocr",    "#ff901f", "#cc6a00"),
            ];
            foreach (var (cat, neon, deep) in set)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? deep : neon));
                brush.Freeze();
                SetIfAbsent(d, "KsCat" + cat, brush);
            }
            SetIfAbsent(d, "ShortcutShadowOpacity", d.Contains("FlyoutShadowOpacity") ? d["FlyoutShadowOpacity"] : 0.6);
        }

        /// <summary>
        /// The surface gradient with every stop mixed one fifth of the way to white, which lands
        /// on each gradient theme's own border tone at that end (Delirium #641d25 to #834a51,
        /// against its #81423b border).
        /// </summary>
        internal static LinearGradientBrush LiftedEdge(LinearGradientBrush surface)
        {
            var edge = new LinearGradientBrush
            {
                StartPoint = surface.StartPoint,
                EndPoint = surface.EndPoint,
                MappingMode = surface.MappingMode,
                SpreadMethod = surface.SpreadMethod,
                ColorInterpolationMode = surface.ColorInterpolationMode,
            };
            static byte Lift(byte channel) => (byte)(channel + (255 - channel) / 5);
            foreach (var stop in surface.GradientStops)
                edge.GradientStops.Add(new GradientStop(
                    Color.FromArgb(255, Lift(stop.Color.R), Lift(stop.Color.G), Lift(stop.Color.B)), stop.Offset));
            edge.Freeze();
            return edge;
        }
    }
}
