"""Copies the shared C# files for the Linux build, shortening WPF names written out in full so the aliases in
Compat/Usings.cs decide what they mean. The Windows file stays the source, and #line points errors back at it.

usage: wpf2cs.py <list of source files, one per line> <output folder>"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
NAMES = open(os.path.join(HERE, 'wpfnames.txt'), encoding='utf-8').read().split()
FULL = re.compile(r'(?:global::)?\bSystem\.Windows\.(?:[A-Z]\w*\.)*?(?=(?:%s)\b)' % '|'.join(NAMES))
ALIAS = re.compile(r'^using (\w+) = System\.Windows\.[\w.]*?(\w+);', re.M)
# Avalonia's Border is sealed against drawing, so a class that draws its own derives from the compat one.
DRAWN = re.compile(r'(class RetroTabBorder : )Border\b')
PEER = 'protected override AutomationPeer OnCreateAutomationPeer()'
# Avalonia's Rect, Point and Vector never change in place: their methods hand back a new value, so a bare call would
# compile and do nothing. Each is put back into the variable it was called on.
IN_PLACE = re.compile(r'(^\s*|[;){]\s*|\belse\s+)([A-Za-z_][\w.]*)\.(Inflate|Offset|Union|Intersect|Normalize)\(')
SET_PART = re.compile(r'^(\s*)(\w+)\.([XY]) = (Math\..*);\s*$')
GRADIENT = re.compile(r'\bnew LinearGradientBrush\s*\{[^;]*?\};?', re.S)
# One-off lines, by file: the WPF spelling and what it becomes here.
LINES = {
    'Services/AnnotationArrange.cs': [(re.compile(r'\bbox with \{ (X|Y|Width|Height) = (.*?) \}'), r'box.With\1(\2)')],
    'Services/LocaleManager.cs': [(re.compile(r'Application\.Current\.Resources\.MergedDictionaries'), 'new MergedDictionaries(Application.Current!.Resources.MergedDictionaries)')],
    'Services/ThemeManager.cs': [(re.compile(r'new LinearGradientBrush\(top, bottom, 90\)'), 'GradientPoint.Down(top, bottom)')],
    'Services/BitmapHelpers.cs': [(re.compile(r'static readonly (.*\bPngEncoder) ='), r'static \1 =>')],   # GDI+ is only asked for when used
    'Services/PdfEngineBurn.cs': [(re.compile(r'(?<![\w.])(Image\.FromStream|Bitmap\(source)'), r'System.Drawing.\1'), (re.compile(r'(?<![\w.])Rectangle\('), 'System.Drawing.Rectangle('), (re.compile(r'new FontFamily\('), 'new Avalonia.Media.FontFamily(')],
    'Services/PdfImageJpeg.cs': [(re.compile(r'\bPixelFormat format\b'), 'PixelFormats format')],
    'Controls/Viewer/PdfViewer.Redaction.cs': [(re.compile(r'\bRoutedEventHandler click\b'), 'EventHandler<RoutedEventArgs> click')],
    'Services/PrintPagePlacement.cs': [(re.compile(r'\bpage\.Format,'), 'page.PixelLayout,')],
    'Controls/CardBuilder.cs': [(re.compile(r'RenderTransformOrigin = new Point\('), 'RenderTransformOrigin = GradientPoint.At('),
        # A menu row has its own bridge to the toolkit's peer (Compat/Menus.cs), so it keeps the WPF signature.
        (re.compile(r'private protected override FrameworkElementAutomationPeer\? WpfPeer\(\)'), PEER),
        # The chevron that turns with the reading direction: no style triggers here, so it watches the direction itself.
        (re.compile(r'var arrow = new Style\(typeof\(TextBlock\)\);'), 'void Aim() => chevron.Text = char.ConvertFromUtf32(chevron.FlowDirection == FlowDirection.RightToLeft ? 0xE76B : 0xE76C);'),
        (re.compile(r'^\s*(?:(?:arrow|mirrored)\.Setters\.Add\(|var mirrored = |arrow\.Triggers\.).*'), ''),
        (re.compile(r'chevron\.Style = arrow;'), 'chevron.PropertyChanged += (_, e) => { if (e.Property == FrameworkElement.FlowDirectionProperty) Aim(); }; Aim();')],
    'Controls/GlyphInk.cs': [(re.compile(r'BindingOperations\.ClearBinding\(text, (\S+)\);'), r'text.ClearValue(\1);'), (re.compile(r'new\[\] \{ TextBlock'), 'new AvaloniaProperty[] { TextBlock'),
        (re.compile(r'new Binding \{ Path = new PropertyPath\(dp\), '), 'new Binding(dp.Name) { ')],
    'Controls/CapCenterMargin.cs': [(re.compile(r'null, TextFormattingMode\.Display, 1\.0'), '1.0')],
    'Controls/GrainTexture.cs': [(re.compile(r'nameof\(ImageBrush\.ImageSource\)'), 'nameof(ImageBrush.Source)')],
    'Controls/RetroTabBorder.cs': [(re.compile(r'linear\.RelativeTransform\.Value\.IsIdentity && linear\.Transform\.Value\.IsIdentity'), 'linear.Transform == null'),
        (re.compile(r'linear\.(Start|End)Point\b(?!\.)'), r'linear.\1Point.Point')],
    'Controls/TrashPolkaInk.cs': [(re.compile(r'var dir = b - a;'), 'Vector dir = b - a;'), (re.compile(r'PushOpacityMask\(fade\)'), 'PushOpacityMask(fade, r)')],
    'Controls/Viewer/PdfViewer.Annotations.cs': [(re.compile(r'to\.PointFromScreen\(from\.PointToScreen\((r\.\w+)\)\)'), r'GradientPoint.Across(from, to, \1)')],
    'Controls/Viewer/PdfViewer.Forms.cs': [(re.compile(r'new Style\(typeof\(ComboBoxItem\), TryFindResource\("DarkComboItem"\) as Style\)'), 'new Avalonia.Styling.ControlTheme(typeof(ComboBoxItem)) { BasedOn = TryFindResource("DarkComboItem") as Avalonia.Styling.ControlTheme }')],
}
# Parts a file carries for screens this build does not have yet. The lines stay, empty, so every line number still matches.
CUT = {'Controls/TabTitleScroll.cs': [('        public static void PlayWhenShown(', '        private static void OnLeave(')],
       # The app-wide wheel hook is WPF's; only the size of a step is shared.
       'Controls/WheelScroll.cs': [('        private static bool _registered;', '        /// <summary>Pixels one wheel movement scrolls.'), ('        private static void OnWheel(', '    }\n}')]}
# A picture made from raw pixels: no GDI+ here, the toolkit takes them as they are.
CUT['Models/PageThumbnailVm.cs'] = [('        private static BitmapFrame? EncodeToBitmapSource(', '    }\n}')]
LINES['Models/PageThumbnailVm.cs'] = [(re.compile(r'\bEncodeToBitmapSource\('), 'Pixels.Picture(')]
CUT['Shell/SidebarSide.cs'] = [("        /// <summary>The side menu's icon for this side", '    }\n\n    /// <summary>\n    /// The grid track')]
LINES['Shell/ToolSelection.cs'] = [(re.compile(r'\b(From|To)( +)= new GridLength\((.*)\),'), r'\1\2= \3,'), (re.compile(r'= TimeSpan\.FromMilliseconds\(280\)'), '= new Duration(TimeSpan.FromMilliseconds(280))'), (re.compile(r'\bEasing( +)='), r'EasingFunction\1=')]
LINES['Shell/SidebarLayout.cs'] = [(re.compile(r'strip \? new Point\(height, 0\) : new Point\(0, height\)'), 'strip ? GradientPoint.Px(height, 0) : GradientPoint.Px(0, height)'),
    (re.compile(r'new MouseEventArgs\($'), 'Mouse.LastMove);'), (re.compile(r'^\s*(?:Mouse\.PrimaryDevice, Environment\.TickCount\)|\{ RoutedEvent = .*\}\);)$'), ''),
    (re.compile(r'new ScrollChangedEventHandler\(\(_, _\) => SyncPageListEdgeFades\(\)\)'), '(EventHandler<ScrollChangedEventArgs>)((_, _) => SyncPageListEdgeFades())')]
# The Windows window is one class over many files. From these only the parts a reader uses are compiled, each from its
# first line up to the second one; the rest comes in with the feature that needs it.
KEEP = {
    'Shell/SidebarOutline.cs': [('        private void SidebarPagesTab_Click(', '        private void ApplyEngineBookmarkEdit(')],
    'Shell/SidebarPanels.cs': [('        private SidebarPanel _sidebarPanel =', '        private CommentsFilter _commentsFilter'), ('        private double SidebarMaxFor(', '        private void SwitchSidebarToListPanel('), ('        /// <summary>Shows Pages or Outline in the shared header', '        private IEnumerable<(Button Button, SidebarPanel Panel)> RailPanelButtons()')],
    'Shell/SidebarLayout.cs': [('        private void SidebarGrip_DragStarted(', '        // A Border with a CornerRadius does not clip'), ('        private void UpdateSidebarToggleGlyph()', "        // The footer's and the strip's scroll buttons"), ('        private void ScrollSidebarTree(', '        private void PageList_StripWheel('),
        ('        private void WirePageListEdgeFades()', "        /// <summary>\n        /// The page list's edge fades for any"), ('        private static double EdgeFadeRamp(', '    }\n}')],
    'Shell/ToolSelection.cs': [('        private void SidebarToggle_Click(', '    }\n}')],
    'Shell/PageOperations.cs': [('        private static readonly TimeSpan ThumbnailRenderDeadline', "        // A page's annotation space before a turn"), ('        private System.Threading.CancellationTokenSource? _thumbCts', '    }\n}')],
    'Shell/KeyboardShortcuts.cs': [('        private bool HasReadingDocument =>', '        // Mouse back / forward buttons')],
    'Shell/ToolSearch.cs': [('        private static string CapName(', '        // English names are searched')],
    'Shell/ShortcutGestures.cs': [('        internal string GestureFor(', '        /// <summary>\n        /// Rebuilds every tooltip that names a shortcut')],
    'Shell/ShortcutsOverlay.cs': [('        private static string ResolveKeyLabel(', '        // #230: the key column')],
    # The nav row keeps Back, Forward, Book layout, zoom and the page; Undo, Redo and Print come in with editing.
    'Shell/ContextMenu.cs': [('        private (object target, int annotIndex)? LinkAt(', '        // A short human label'), ('        private void AddNavRow(', '            var rule = new Border'),
        ('            // Book layout, in the two-page views', "        // The row's host item draws only"), ('        private ContextMenu MakeThemedMenu()', '        // Document-wide actions for'),
        ('        internal void DocPaneBackground_RightClick(', '        private MenuItem MakeTransformMenuItem(')],
    'Shell/PageCard.cs': [('        private static readonly ConditionalWeakTable<', '    }\n}')],
    'Shell/AnnotationCard.cs': [('        private static MenuItem ObjectCardHeader(', "        // The Arrange tile's grid")],
    'Shell/Comments.cs': [('        private void CopyCommentText(', '        private void DeleteComment(')],
}
# Icons the icon font here has no drawing of, as the nearest one it has.
LINES['Shell/ContextMenu.cs'] = [(re.compile(r'0xE736'), '0xE8F1'), (re.compile(r'item\.Click \+= click;'), 'item.Click += (s, e) => click(s!, e);')]
LINES['Shell/Comments.cs'] = [(re.compile(r'\bClipboard\.SetText'), 'KillerFamily.Compat.Clipboard.SetText')]   # a window has a Clipboard of its own here
LINES['Controls/Viewer/PdfViewer.TabStrip.cs'] = [(re.compile(r'0xED62'), '0xE737'), (re.compile(r'0xE8AB'), '0xE7C2'),
    (re.compile(r'(TearOutTab\(this, s\)), movable\)'), r'\1, false)')]   # one window for now, so the tile holds its place, dimmed
CUT['Controls/Viewer/PdfViewer.TabStrip.cs'] = [('        private static void OpenContainingFolder(', '        private void CloseTab_Click(')]   # Platform/PdfViewer.Folder.cs
SKIP = re.compile(r'\s*(?:using\s+(?:static\s+)?[\w.]+;|namespace |//)')


def gradient(match):
    """Gradient ends are points with a unit here."""
    text = match.group(0)
    return re.sub(r'\bnew Point\(', 'GradientPoint.Px(' if 'BrushMappingMode.Absolute' in text else 'GradientPoint.At(', text)


def keep(text, parts):
    """Empties every line of the window's class outside the parts asked for."""
    at = text.index('{\n', text.index(' partial class MainWindow')) + 2
    end = text.rindex('    }\n}')
    out = [text[:at]]
    for first, after in parts:
        a = text.index(first, at)
        b = end if after == '    }\n}' else text.index(after, a)
        out += ['\n' * text.count('\n', at, a), text[a:b]]
        at = b
    return ''.join(out) + '\n' * text.count('\n', at, end) + text[end:]


def translate(text, rel=''):
    if rel in KEEP:
        text = keep(text, KEEP[rel])
    used = {a: 'ShapePath' if n == 'Path' else n for a, n in ALIAS.findall(text)}
    shapes = 'using System.Windows.Shapes;' in text and 'using System.IO;' not in text
    text = GRADIENT.sub(gradient, ALIAS.sub('', text))
    for first, after in CUT.get(rel, []):
        a, b = text.index(first), text.rindex(after)
        text = text[:a] + '\n' * text.count('\n', a, b) + text[b:]
    own = LINES.get(rel, [])
    out = []
    for line in text.split('\n'):
        if not SKIP.match(line):
            # System.IO.Path keeps the bare name, so WPF's path shape takes another.
            line = re.sub(r'(?:System\.Windows\.Shapes|Shapes)\.Path\b', 'ShapePath', line)
            if shapes:
                line = re.sub(r'(?<![.\w"])Path\b(?=\s*[>{(?,\[]|\s+\w|\.\w+Property)', 'ShapePath', line)
            line = DRAWN.sub(r'\1DrawnBorder', line)
            line = FULL.sub('', line).replace(PEER, 'private protected override FrameworkElementAutomationPeer? WpfPeer()')
            line = re.sub(r'\.Format == PixelFormats\b', '.PixelLayout == PixelFormats', line)
            line = line.replace('.ItemContainerGenerator.ContainerFromItem(', '.ContainerFromItem(')
            line = re.sub(r'\bnew MatrixTransform\((?=[^()]*,)', 'GradientPoint.Matrix(', line)
            line = IN_PLACE.sub(lambda m: m[0] if m[2] in ('Rect', 'Vector') else '%s%s = %s.Wpf%s(' % (m[1], m[2], m[2], m[3]), line)
            line = SET_PART.sub(r'\1\2 = \2.With\3(\4);', line)
            line = re.sub(r'\bRect\.(Intersect|Offset|Transform)\(', r'GradientPoint.\1(', line)
            for find, put in own:
                line = find.sub(put, line)
            for alias, name in used.items():
                line = re.sub(r'\b%s\b' % alias, name, line)
        out.append(line)
    return '\n'.join(out)


def main():
    listing, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    wanted = set()
    for rel in open(listing, encoding='utf-8-sig').read().splitlines():
        rel = rel.strip().replace('\\', '/').removeprefix('../')
        if not rel:
            continue
        path = os.path.join(ROOT, rel)
        name = rel.replace('/', '__')
        wanted.add(name)
        source = open(path, encoding='utf-8-sig').read()
        text = '#line 1 "%s"\n%s' % (path.replace('\\', '/'), translate(source, rel))
        target = os.path.join(out, name)
        # An unchanged file keeps its time, so the compiler can skip it.
        if not os.path.exists(target) or open(target, encoding='utf-8').read() != text:
            with open(target, 'w', encoding='utf-8', newline='\n') as f:
                f.write(text)
    for name in os.listdir(out):
        if name.endswith('.cs') and name not in wanted:
            os.remove(os.path.join(out, name))


main()
