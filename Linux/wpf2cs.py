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
    'Controls/CapCenterMargin.cs': [(re.compile(r'null, TextFormattingMode\.Display, 1\.0'), '1.0')],
    'Controls/GrainTexture.cs': [(re.compile(r'nameof\(ImageBrush\.ImageSource\)'), 'nameof(ImageBrush.Source)')],
    'Controls/RetroTabBorder.cs': [(re.compile(r'linear\.RelativeTransform\.Value\.IsIdentity && linear\.Transform\.Value\.IsIdentity'), 'linear.Transform == null'),
        (re.compile(r'linear\.(Start|End)Point\b(?!\.)'), r'linear.\1Point.Point')],
    'Controls/TrashPolkaInk.cs': [(re.compile(r'var dir = b - a;'), 'Vector dir = b - a;'), (re.compile(r'PushOpacityMask\(fade\)'), 'PushOpacityMask(fade, r)')],
    'Controls/Viewer/PdfViewer.Annotations.cs': [(re.compile(r'to\.PointFromScreen\(from\.PointToScreen\((r\.\w+)\)\)'), r'GradientPoint.Across(from, to, \1)')],
    'Controls/Viewer/PdfViewer.Forms.cs': [(re.compile(r'new Style\(typeof\(ComboBoxItem\), TryFindResource\("DarkComboItem"\) as Style\)'), 'new Avalonia.Styling.ControlTheme(typeof(ComboBoxItem)) { BasedOn = TryFindResource("DarkComboItem") as Avalonia.Styling.ControlTheme }')],
}
# Parts a file carries for screens this build does not have yet. The lines stay, empty, so every line number still matches.
CUT = {'Controls/TabTitleScroll.cs': ('        public static void PlayWhenShown(', '        private static void OnLeave(')}
SKIP = re.compile(r'\s*(?:using\s+(?:static\s+)?[\w.]+;|namespace |//)')


def gradient(match):
    """Gradient ends are points with a unit here."""
    text = match.group(0)
    return re.sub(r'\bnew Point\(', 'GradientPoint.Px(' if 'BrushMappingMode.Absolute' in text else 'GradientPoint.At(', text)


def translate(text, rel=''):
    used = {a: 'ShapePath' if n == 'Path' else n for a, n in ALIAS.findall(text)}
    shapes = 'using System.Windows.Shapes;' in text and 'using System.IO;' not in text
    text = GRADIENT.sub(gradient, ALIAS.sub('', text))
    if rel in CUT:
        a, b = (text.index(mark) for mark in CUT[rel])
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
