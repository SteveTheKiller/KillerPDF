"""Translates an app's WPF XAML into Avalonia XAML at build time. The WPF file stays the source.
Anything it cannot translate is either listed as dropped or supplied by HAND below, and both are counted.
The app's own Linux/translate.py imports this, says what its lists hold and names the pages to translate."""
import re, collections, glob, os, shutil
from xml.dom import minidom
from xml.sax.saxutils import escape, quoteattr
KIT=os.path.dirname(os.path.abspath(__file__)); SRC=os.path.dirname(os.path.dirname(KIT)); OUT=os.path.join(SRC,'Linux','gen')
auto=collections.Counter(); dropped=collections.Counter(); hand=collections.Counter()
HEAD='xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:c="using:KillerFamily.Compat" xmlns:s="using:System.Windows" xmlns:controls="using:KillerPDF.Controls" xmlns:svc="using:KillerPDF.Services" xmlns:local="using:KillerPDF.Shell" xmlns:kfc="using:KillerFamily.Controls" xmlns:icons="using:KillerPDF.Controls" xmlns:theme="using:KillerFamily.Theming" xmlns:kl="using:KillerFamily.Layout" xmlns:a11y="using:KillerFamily.Accessibility"'
TYPES={**{'sys:'+t:'x:'+t for t in('Int32','Single','Byte','Char','Int64','Decimal','TimeSpan','Uri','Object')},'sys:Double':'x:Double','sys:Boolean':'x:Boolean','sys:String':'x:String','Visibility':'s:Visibility','BooleanToVisibilityConverter':'c:BooleanToVisibilityConverter','x:Null':'c:NullResource',
 'DropShadowEffect':'DropShadowDirectionEffect','a11y:Glyph':'TextBlock','ContextMenu':'c:ContextMenu','MenuItem':'c:MenuItem','Popup':'c:Popup','Control':'TemplatedControl','Grid':'c:Grid','kl:UnclippedGrid':'c:Grid','controls:PickerBorder':'controls:PickerBorder','icons:AppIcon':'controls:AppIcon','BitmapImage':'c:PackagedPicture'}
DROP_ATTR={'HasDropShadow','OverridesDefaultStyle','PopupAnimation','RenderOptions.EdgeMode','RecognizesAccessKey','po:Freeze','ColorInterpolationMode','SnapsToDevicePixels','AlternationCount','VirtualizingPanel.ScrollUnit','TextOptions.TextFormattingMode','TextOptions.TextRenderingMode',
 'ToolTipService.ShowDuration','CanContentScroll','ScrollViewer.CanContentScroll','KeyboardNavigation.DirectionalNavigation','FocusVisualStyle',
 'Stretch@ImageBrush','ViewportUnits','ViewboxUnits','WindowStyle','ResizeMode','mc:Ignorable','RenderOptions.BitmapScalingMode','HorizontalContentAlignment@ListBox','HorizontalContentAlignment@TreeViewItem','VerticalContentAlignment@TreeViewItem','LineStackingStrategy','QueryCursor','RenderingBias','RenderOptions.ClearTypeHint','PanningMode',
 'VirtualizingPanel.IsVirtualizing','VirtualizingPanel.VirtualizationMode','KeyboardNavigation.ControlTabNavigation',
 'VirtualizingStackPanel.IsVirtualizing','IsMoveToPointEnabled'}   # Avalonia's lists virtualize and its slider moves to the click on their own
# WPF events Avalonia has no match for: hooked up in a generated C# file, so the handlers keep their signatures.
EVENTS={'MouseWheel','MouseLeftButtonDown','MouseLeftButtonUp','ToolTipOpening','MouseDoubleClick','PreviewKeyDown','DragDelta','DragCompleted','ContextMenuOpening','PreviewMouseRightButtonDown','PreviewMouseLeftButtonDown','PreviewMouseWheel','MouseRightButtonDown','Checked','Unchecked','MouseMove','PreviewMouseMove','PreviewMouseLeftButtonUp','LostMouseCapture','PreviewMouseDown','MouseRightButtonUp','GotKeyboardFocus','LostKeyboardFocus','PreviewKeyUp','MouseDown','MouseUp','Drop','DragOver','DragEnter','DragLeave','SelectedItemChanged','ValueMoved'}
events=[]; ROW='x:Object'; rowtype=[ROW]; LATE_BOUND=set(); OWN_HINTS=set()   # configure() fills these in
REN={'Panel.ZIndex':'ZIndex','ToolTip':'ToolTip.Tip','SelectionTextBrush':'SelectionForegroundBrush','SelectionOpacity':'c:Wpf.SelectionOpacity','Viewport':'DestinationRect','ToolTipService.InitialShowDelay':'ToolTip.ShowDelay',
 'ColumnHeaderStyle':'ColumnHeaderTheme','RowStyle':'RowTheme','CellStyle':'CellTheme','Style':'Theme','ItemContainerStyle':'ItemContainerTheme','ContentTemplate':'ContentTemplate','Viewbox':'SourceRect','MappingMode':None,'WindowChrome.IsHitTestVisibleInChrome':'c:Wpf.InChrome','StrokeLineJoin':'StrokeJoin','AllowDrop':'DragDrop.AllowDrop','StrokeStartLineCap':'StrokeLineCap','StrokeEndLineCap':None,'ButtonBase.Click':'Button.Click'}
PSEUDO={('IsMouseOver','True'):':pointerover',('IsPressed','True'):':pressed',('IsEnabled','False'):':disabled',('IsSelected','True'):':selected',('IsKeyboardFocusWithin','True'):':focus-within',
 ('AlternationIndex','1'):':nth-child(even)',('SortDirection','{x:Static cm:ListSortDirection.Ascending}'):':sortascending',('SortDirection','{x:Static cm:ListSortDirection.Descending}'):':sortdescending',
 ('SortDirection','Ascending'):':sortascending',('SortDirection','Descending'):':sortdescending',('IsFocused','True'):':focus',('IsKeyboardFocused','True'):':focus',('DisplayIndex','0'):':nth-child(1)',('IsDragging','True'):':pressed',('IsChecked','True'):':checked',('IsHighlighted','True'):':selected',('IsDropDownOpen','True'):':dropdownopen',
 ('HasItems','False'):':empty',('HasItems','True'):':not(:empty)'}
COMPACT='{Binding Tag, ElementName=RootBorder}'
# What a keyed style's data triggers watch, bound on the element that uses the style.
WATCH={'PickerName':{'c:Wpf.On':'{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}','c:Wpf.Switch':'{Binding IsFolder}'},'PickerMeta':{'c:Wpf.On':'{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}'}}
late={}
def kids(e): return [k for k in e.childNodes if k.nodeType==k.ELEMENT_NODE]
def text(e):
    t=''.join(k.data for k in e.childNodes if k.nodeType in (k.TEXT_NODE,k.CDATA_SECTION_NODE))
    return t if e.getAttribute('xml:space')=='preserve' else t.strip()
def cls(v): return 'v-'+(re.sub(r'[^A-Za-z0-9]','',v) or 'empty')
class El:
    def __init__(s,tag,attrs=None,ch=None,txt=''): s.tag,s.a,s.ch,s.txt=tag,attrs or {},ch or [],txt
    def out(s,d=0):
        p='  '*d; a=''.join(f' {k}={quoteattr(v)}' for k,v in s.a.items())
        if not s.ch and not s.txt: return f'{p}<{s.tag}{a}/>\n'
        if not s.ch: return f'{p}<{s.tag}{a}>{escape(s.txt)}</{s.tag}>\n'
        if s.tag in('TextBlock','c:Hyperlink') and any(not isinstance(c,str) and c.tag in('Run','InlineUIContainer') for c in s.ch): return f'{p}<{s.tag}{a}>'+''.join(c.out(0).strip() for c in s.ch)+f'</{s.tag}>\n'
        return f'{p}<{s.tag}{a}>\n'+''.join(c if isinstance(c,str) else c.out(d+1) for c in s.ch)+f'{p}</{s.tag}>\n'
def ttype(t):
    t=re.sub(r'\{x:Type (.*)\}',r'\1',t).strip().replace('a11y:Glyph','TextBlock')
    return {'ContextMenu':'c:ContextMenu','MenuItem':'c:MenuItem','PasswordBox':'c:PasswordBox','Control':'TemplatedControl','Hyperlink':'c:Hyperlink'}.get(t,t)
def pseudo(p,v):
    """The selector for a property having a value, or for it not having the opposite one; None when there is none."""
    if (p,v) in PSEUDO: return PSEUDO[p,v]
    if p=='Tag' and v.isalnum(): return '.tag-'+v   # Wpf keeps a class for a Tag that is one word
    other=PSEUDO.get((p,{'True':'False','False':'True'}.get(v)))
    return ':not(%s)'%other if other else None
def watched(b,v):
    """One thing a data trigger compares -> the style class that stands for it and the binding that sets the class."""
    b=b.replace('Binding IsMouseOver','Binding IsPointerOver')
    if 'Binding Visibility' in b and v in('Visible','Collapsed'): b,v=b.replace('Binding Visibility','Binding IsVisible'),str(v=='Visible')
    path=re.match(r'\{Binding ([\w.]+)((?:, .*)?)\}$',b)   # the path, then anything else the binding names
    rest=path.group(2) if path else ''
    bound=path and ({'True':'{Binding %s%s}','False':'{Binding !%s%s}','{x:Null}':'{Binding %s%s, Converter={x:Static ObjectConverters.IsNull}}',
                     '':'{Binding %s%s, Converter={x:Static StringConverters.IsNullOrEmpty}}'}.get(v)
                    or ('{Binding %s%s, Converter={x:Static ObjectConverters.Equal}, ConverterParameter='+(v if re.fullmatch(r'\w+',v) else "'%s'"%v)+'}' if re.fullmatch(r'[\w /]+',v) else None))
    if not bound: raise SystemExit('wpf2ava: no rule for the data trigger on %s = %s'%(b,v))
    of=re.search(r'(?:ElementName=|AncestorType=)([\w:]+)',rest)   # the same path on two elements is two things
    return 'dt-'+re.sub(r'[^A-Za-z0-9]','',path.group(1)+(v or 'Empty')+(of.group(1) if of else '')),bound%(path.group(1),rest)
def conditions(t): return [t] if t.tagName in('Trigger','DataTrigger') else [c for g in kids(t) if g.tagName.endswith('.Conditions') for c in kids(g)]
def needs_classes(s):
    """Whether a style's data triggers watch more than the one thing c:Wpf.On or c:Wpf.Switch can carry."""
    trigs=[t for g in kids(s) if g.tagName=='Style.Triggers' for t in kids(g) if t.tagName in('DataTrigger','MultiDataTrigger')]
    conds=[c for t in trigs for c in conditions(t)]
    return len({c.getAttribute('Binding') for c in conds})>1 or any(t.tagName=='MultiDataTrigger' for t in trigs) or any(c.getAttribute('Value')=='{x:Null}' for c in conds)
watching={}   # a page's own keyed styles: the classes an element that uses one has to carry
hooked={}     # the same: the events a style's EventSetters hook. Avalonia's styles hook none, so the elements that use one do
def style_events(page):
    """Every keyed style an element of the page uses -> its events and those of the style it is based on."""
    found={}
    for s in page.getElementsByTagName('Style'):
        if not s.getAttribute('x:Key'): continue
        on=re.match(r'\{StaticResource (\w+)\}',s.getAttribute('BasedOn'))
        found[s.getAttribute('x:Key')]=(found.get(on.group(1),[]) if on else [])+[(k.getAttribute('Event'),k.getAttribute('Handler')) for k in kids(s) if k.tagName=='EventSetter']
    used={e.getAttribute('Style') for e in page.getElementsByTagName('*')}
    return {k:v for k,v in found.items() if v and '{StaticResource %s}'%k in used}
def point(v): return ','.join(f'{float(x)*100:g}%' for x in v.split(','))
def val(v):
    v=v.replace('pack://application:,,,/KillerPDF;component/','avares://KillerPDF/').replace('/KillerPDF;component/','avares://KillerPDF/').replace('pack://application:,,,/','avares://KillerPDF/')
    v=v.replace('sys:','x:')
    return v
def attr(tag,k,v):
    """One WPF attribute -> (name, value) or None when dropped."""
    if k.startswith('xmlns'): return None
    if k=='FocusVisualStyle' and v=='{x:Null}': return 'c:Wpf.NoRing','True'
    if k.startswith(('kl:','snap:')) or k in DROP_ATTR or f'{k}@{tag}' in DROP_ATTR: dropped[k]+=1; return None
    # WPF's routed editing commands: the text field card fills its own tiles as it opens.
    if k=='Command' and v.startswith('ApplicationCommands.'): dropped['routed editing command']+=1; return None
    # A slider's or scroll bar's paging commands: Avalonia's range controls page from their track themselves.
    if k=='Command' and re.match(r'(Slider|ScrollBar)\.\w+$',v): dropped['range command']+=1; return None
    auto['attributes']+=1
    v=val(v)
    if k=='x:Name' and (tag.startswith('DataGrid') and tag.endswith('Column') or tag.endswith(('Transform','Definition'))): return None
    if v.startswith('{Binding'): v=v.replace('Binding IsMouseOver','Binding IsPointerOver').replace('Binding ActualWidth','Binding Bounds.Width').replace('Binding ActualHeight','Binding Bounds.Height').replace('Binding ViewportWidth','Binding Viewport.Width').replace('Binding ViewportHeight','Binding Viewport.Height').replace('Path=ToolTip}','Path=(ToolTip.Tip)}')
    if k=='RenderTransformOrigin' and '%' not in v: v=point(v)
    # A native build can only read what it knows the type of. Items that carry their value as a Tag are controls, and so is a header with a name.
    if k=='SelectedValuePath': return 'SelectedValueBinding','{CompiledBinding Tag, DataType=Control}' if v=='Tag' else '{ReflectionBinding %s}'%v
    v=v.replace('{Binding Header.(','{Binding ((Control)Header).(')
    if k=='Visibility':
        # A model's own property holds WPF's three states, which IsVisible can't read: it would stay true.
        if re.match(r'\{Binding (?!Visibility\b)[\w.]+\}$',v): return 'c:Wpf.Visibility',v
        if v.startswith('{Binding'): return 'IsVisible',v.replace('Binding Visibility','Binding IsVisible')
        return ('c:Wpf.Visibility',v) if v.startswith('{') else ('IsVisible',str(v=='Visible'))
    if v=='{TemplateBinding ActualWidth}': v='{Binding Bounds.Width, RelativeSource={RelativeSource TemplatedParent}}'
    v=re.sub(r'\{TemplateBinding (ScrollViewer\.\w+)\}',r'{TemplateBinding (\1)}',v)
    if v=='Segoe MDL2 Assets': return k,'{DynamicResource KillerIcons}'
    if v=='Consolas': return k,'{DynamicResource MonoFont}'
    if k in('Height','Width') and v=='Auto' and not tag.endswith('Definition'): v='NaN'
    if k=='TextDecorations' and v=='None': v='{x:Null}'
    if k=='DisplayMemberPath': return 'DisplayMemberBinding','{Binding %s}'%v
    # A list's Extended is Avalonia's Multiple; a DataGrid keeps Extended, which is its own name for it.
    if k=='SelectionMode' and v=='Extended' and tag!='DataGrid': v='Multiple'
    if k=='Cursor': v={'SizeWE':'SizeWestEast','SizeNS':'SizeNorthSouth','SizeNWSE':'BottomRightCorner','SizeNESW':'BottomLeftCorner'}.get(v,v)
    if tag=='LinearGradientBrush' and k in('StartPoint','EndPoint') : v=point(v)
    k2=REN.get(k,k)
    if k2 is None: return None
    return k2,v
def setter(s,of=''):
    p=s.getAttribute('Property')
    # A focus style with a place of its own for the ring keeps the place; the kit draws the ring (Accessible.cs).
    for r in s.getElementsByTagName('a11y:FocusRing') if p=='FocusVisualStyle' else ():
        if r.getAttribute('Margin'): return El('Setter',{'Property':'c:Wpf.Ring','Value':r.getAttribute('Margin')})
    if p=='FocusVisualStyle' and s.getAttribute('Value')=='{x:Null}': return El('Setter',{'Property':'c:Wpf.NoRing','Value':'True'})
    if p in DROP_ATTR or f'{p}@{of}' in DROP_ATTR or p=='ContextMenu' or s.getAttribute('Value')=='{Binding}' or p.startswith(('kl:','snap:','a11y:')): dropped['setter '+p]+=1; return None
    if 'kl:ComboDrop.' in s.getAttribute('Value'): return El('Setter',{'Property':'c:Wpf.Square','Value':'Top' if 'SquareTop' in s.getAttribute('Value') else 'Bottom'})
    if p=='AutomationProperties.Name' and 'ToolTip' in s.getAttribute('Value'): dropped['name read from tooltip']+=1; return None
    if p=='Placement' and s.getAttribute('Value')=='Top': return El('Setter',{'Property':p,'Value':'TopEdgeAlignedLeft'})   # plain Top centers it
    if s.hasAttribute('Value'):
        r=attr('',p,s.getAttribute('Value'))
        if r is None: return None
        if r[0]=='IsVisible' or not r[0].startswith('c:'): return El('Setter',{'Property':r[0],'Value':r[1]})
        return El('Setter',{'Property':r[0],'Value':r[1]})
    body=kids(kids(s)[0]); auto['elements']+=1
    return El('Setter',{'Property':REN.get(p,p) or p},[style(b,'inline') if b.tagName=='Style' else conv(b) for b in body])
def names(e,m):
    for k in kids(e):
        n=k.getAttribute('x:Name')
        if n: m[n]=TYPES.get(k.tagName,k.tagName)
        names(k,m)
    return m
ON_SWITCH='[(c|Wpf.Compact)=True]'
def theme_switch(t,b):
    """Whether a template's trigger asks if 98SE is on, through the Tag of one of the template's own parts."""
    of=re.match(r'\{Binding Tag, ElementName=(\w+)\}$',b)
    while of and t.nodeType==t.ELEMENT_NODE and t.tagName!='ControlTemplate': t=t.parentNode
    return bool(of) and t.nodeType==t.ELEMENT_NODE and any(k.getAttribute('x:Name')==of.group(1) and k.getAttribute('Tag')=='{DynamicResource UseDialogCaption}' for k in t.getElementsByTagName('*'))
def trigger(t,root,nm,classes=None):
    """A WPF trigger -> nested Avalonia styles. root is '^' in a theme. With classes, each thing a data trigger compares
    gets a style class of its own, and the bindings that set them are added there for the element to carry."""
    sel=''
    conds=conditions(t)
    if any('ShortcutHints' in c.getAttribute('Binding') or c.getAttribute('Property')=='AutomationProperties.AcceleratorKey' for c in conds): hand['shortcut line shown or not']+=1; return []
    for c in conds:
        b=c.getAttribute('Binding')
        if classes is not None and b:
            k,bound=watched(b,c.getAttribute('Value')); classes['Classes.'+k]=bound; sel+='.'+k; continue
        if theme_switch(t,b) and c.getAttribute('Value')=='True': sel+=ON_SWITCH; continue   # style() sets it
        if 'IsGlyphContent' in b: sel+='.glyph'; continue   # Wpf marks every button whose content is one icon
        if b.startswith('{Binding Visibility,'): sel+='.t-on'; continue   # On is bound to IsVisible
        own=re.match(r'\{Binding (IsMouseOver|IsPressed|IsDropDownOpen), RelativeSource=\{RelativeSource Self\}\}$',b)
        if own and sel.startswith(('.glyph',ON_SWITCH)): sel+=PSEUDO[(own.group(1),c.getAttribute('Value'))]; continue
        if t.tagName=='DataTrigger' and 'Converter=' in b: raise SystemExit('wpf2ava: no rule for the trigger on '+b)
        if t.tagName=='DataTrigger': sel+='.t-on' if c.getAttribute('Value')=='True' else '.'+cls(c.getAttribute('Value')); continue
        if t.tagName=='MultiDataTrigger': hand['MultiDataTrigger']+=1; return []
        key=(c.getAttribute('Property'),c.getAttribute('Value'))
        if key[0].startswith('snap:'): dropped['Windows snap layout state']+=1; return []
        if key[0]=='kl:ComboDrop.OpensUp': sel+='.opens-up'; continue   # set with the property (Compat/Shell.cs, RegisterAttached)
        sel+=pseudo(*key) or f'[{key[0]}={key[1]}]'
    groups=collections.OrderedDict()
    for s in kids(t):
        if s.tagName!='Setter': continue
        x=setter(s)
        if x is None: continue
        # The part is written by hand and has another name here, so nothing would answer to the rule.
        if (tn:=s.getAttribute('TargetName')) in HAND_EL and f'Name="{tn}"' not in HAND_EL[tn]: hand['rules for '+tn]+=1; continue
        part=f' /template/ {nm[tn].replace(":","|")}#{tn}' if tn else ''
        # A trigger that watches the part it changes: a row of a tree holds its children, so its own hover is not theirs.
        own=tn and t.getAttribute('SourceName')==tn
        groups.setdefault(root+(part+sel if own else sel+part),[]).append(x)
    auto['triggers']+=1
    return [El('Style',{'Selector':k},v) for k,v in groups.items()]
def data_triggers(trigs,root):
    """DataTemplate.Triggers -> a class bound on the template's root for each thing a trigger watches, and styles under
    the root in the triggers' order, so a later trigger wins as it does in WPF."""
    if not isinstance(root,El): raise SystemExit('wpf2ava: data triggers on a hand-written template')
    name=root.a.get('x:Name') or root.a.setdefault('x:Name','TemplateRoot')
    st=[]; types={}
    def walk(x):
        if not isinstance(x,El): return
        if x.a.get('x:Name'): types[x.a['x:Name']]=x.tag
        for k in x.ch: walk(k)
    walk(root)
    def typed(n): return types[n].replace(':','|')+'#'+n   # a setter needs its element's type to find the property
    for t in trigs:
        sel=typed(name)
        for c in conditions(t):
            b=c.getAttribute('Binding'); v=c.getAttribute('Value')
            over=re.match(r'\{Binding (IsMouseOver|IsPointerOver), ElementName=(\w+)\}$',b)
            if over and over.group(2)==name and v=='True': sel+=':pointerover'; continue
            k,bound=watched(b,v); root.a['Classes.'+k]=bound; sel+='.'+k
        groups=collections.OrderedDict()
        for s in kids(t):
            if s.tagName!='Setter': continue
            x=setter(s)
            if x is None: continue
            tn=s.getAttribute('TargetName')
            groups.setdefault(sel+(' '+typed(tn) if tn and tn!=name else ''),[]).append(x)
        auto['triggers']+=1
        st+=[El('Style',{'Selector':k},v) for k,v in groups.items()]
    themed_visibility([root],st)
    start_values(root,st,lambda n: typed(n) if n==name else typed(name)+' '+typed(n))
    own=[k for k in root.ch if isinstance(k,El) and k.tag==root.tag+'.Styles']
    if own: own[0].ch+=st
    else: root.ch.append(El(root.tag+'.Styles',{},st))
def start_values(root,st,place):
    """In WPF a data template's triggers win over what its elements say themselves; here an element's own value would win
    over every style. So a property a trigger changes starts out in a style too, ahead of the triggers."""
    parts={}
    def walk(x):
        if not isinstance(x,El): return
        if x.a.get('x:Name'): parts[x.a['x:Name']]=x
        for k in x.ch: walk(k)
    walk(root)
    def part(s): return re.search(r'#(\w+)[^#]*$',s.a['Selector']).group(1)
    first=collections.OrderedDict()
    for s in st:
        for k in s.ch:
            n,p=part(s),k.a.get('Property')
            if p in parts[n].a and (n,p) not in first: first[n,p]=parts[n].a.pop(p)
    starts=collections.OrderedDict()
    for (n,p),v in first.items(): starts.setdefault(place(n),[]).append(El('Setter',{'Property':p,'Value':v}))
    auto['start values']+=len(first)
    st[:0]=[El('Style',{'Selector':k},v) for k,v in starts.items()]
def themed_visibility(ch,st):
    """A part whose visibility one trigger or its start value takes from the theme uses c:Wpf.Visibility for its start
    value and in every trigger. With IsVisible in some of them the part would stay as the first one left it."""
    def part(s): return s.a.get('Selector','').rpartition('#')[2]
    parts={part(s) for s in st for k in s.ch if k.a.get('Property')=='c:Wpf.Visibility'}
    def started(e):
        if isinstance(e,str): return
        if 'c:Wpf.Visibility' in e.a and e.a.get('x:Name'): parts.add(e.a['x:Name'])
        for k in e.ch: started(k)
    for e in ch: started(e)
    if not parts: return
    def turn(v): return {'True':'Visible','False':'Collapsed'}.get(v,v)
    for s in st:
        for k in s.ch:
            if part(s) in parts and k.a.get('Property')=='IsVisible': k.a.update(Property='c:Wpf.Visibility',Value=turn(k.a['Value']))
    def walk(e):
        if e.a.get('x:Name') in parts and not e.a.get('IsVisible','').startswith('{') and 'c:Wpf.Visibility' not in e.a: e.a['c:Wpf.Visibility']=turn(e.a.pop('IsVisible','True'))
        for k in e.ch: walk(k)
    for e in ch: walk(e)
def template(e,root='^'):
    """ControlTemplate -> (template, styles made from its triggers)."""
    nm=names(e,{}); st=[]; ch=[]
    for k in kids(e):
        if k.tagName=='ControlTemplate.Triggers':
            for t in kids(k): st+=trigger(t,root,nm)
        else: ch.append(conv(k,intemplate=True))
    themed_visibility(ch,st)
    return El('ControlTemplate',{'TargetType':ttype(e.getAttribute('TargetType'))} if e.hasAttribute('TargetType') else {},ch),st
def style(e,key=None,classes=None):
    t=ttype(e.getAttribute('TargetType')); a={}
    if e.hasAttribute('x:Key'): a['x:Key']=e.getAttribute('x:Key')
    elif key is None: a['x:Key']='{x:Type %s}'%t
    a['TargetType']=t
    if t=='DataGridCell': a['x:DataType']=ROW
    b=e.getAttribute('BasedOn').replace('x:Type ContextMenu','x:Type c:ContextMenu')
    if b and 'StaticResource' in b: a['BasedOn']=b
    elif t in('DataGridRow',): a['BasedOn']='{StaticResource {x:Type %s}}'%t
    ch=[];st=[]
    if t=='DataGrid': a['TargetType']='DataGrid'; a['BasedOn']='{StaticResource {x:Type DataGrid}}'
    if t=='DataGridCell' and 'BasedOn' not in a: ch.append(El('Setter',{'Property':'c:Wpf.On','Value':'{Binding IsSelected, RelativeSource={RelativeSource AncestorType=DataGridRow}}'})); hand['cell follows row selection']+=1
    if t in('ListBox','ItemsControl') and 'BasedOn' not in a: a['BasedOn']='{StaticResource {x:Type %s}}'%t   # no template of its own: the toolkit's stays
    for k in kids(e):
        if k.tagName=='Setter':
            if t=='DataGrid' and k.getAttribute('Property') in('Template','CanUserAddRows','CanUserDeleteRows','SelectionUnit'): dropped['setter '+k.getAttribute('Property')]+=1; continue
            if k.getAttribute('Property')=='Template' and k.getAttribute('Value'):   # a template the dictionary keeps under a key
                ch.append(El('Setter',{'Property':'Template','Value':k.getAttribute('Value')})); continue
            if k.getAttribute('Property')=='Template':
                tm,s2=template(kids(kids(k)[0])[0]); st+=s2; ch.append(El('Setter',{'Property':'Template'},[tm])); continue
            x=setter(k,t)
            if x: ch.append(x)
        elif k.tagName=='Style.Triggers':
            for tr in kids(k):
                if tr.tagName=='DataTrigger' and t=='DataGridCell':
                    # A blank cell's own look or name. No element carries a cell's classes, so the style binds what it watches.
                    if tr.getAttribute('Value') not in('','{x:Null}'): dropped['cell data trigger']+=1; continue
                    blank=El('Setter',{'Property':'c:Wpf.Blank','Value':tr.getAttribute('Binding')}); told=[x.a['Value'] for x in ch if x.a.get('Property')=='c:Wpf.Blank']
                    if told and told!=[blank.a['Value']]: raise SystemExit('wpf2ava: a cell style watches two things for being blank')
                    if not told: ch.append(blank); st.append(El('Style',{'Selector':'^.blank'},[x for x in(setter(s,t) for s in kids(tr) if s.tagName=='Setter') if x])); auto['triggers']+=1
                    continue
                st+=[El('Style',{'Selector':x.a['Selector'].replace(':selected','.t-on') if t=='DataGridCell' else x.a['Selector']},x.ch) for x in trigger(tr,'^',{},classes)]
        elif k.tagName=='EventSetter':
            if e.getAttribute('x:Key') not in hooked: dropped['EventSetter '+k.getAttribute('Event')]+=1
        elif k.tagName=='Style.Resources': hand['Style.Resources']+=1
    # A trigger whose binding is written out as an element watches the styled element itself, so the style sets the class.
    for b in e.getElementsByTagName('DataTrigger.Binding'): ch.append(El('Setter',{'Property':'c:Wpf.On'},[conv(x) for x in kids(b)]))
    hk=a.get('x:Key')
    if t=='ComboBoxItem':
        for x in st:
            if x.ch[0].a.get('Value')!='{DynamicResource PrimaryBrush}': x.a['Selector']=', '.join(x.a['Selector'].replace(':selected',w) for w in(':pointerover',':focus'))
    for x in list(st):
        for y in x.ch:
            m=re.match(r'\{StaticResource (\w+)\}',y.a.get('Value','')) if y.a.get('Property')=='Template' else None
            if m and m.group(1) in late: st+=[El('Style',dict(z.a),z.ch) for z in late[m.group(1)]]
    if hk and any(d.getAttribute('Binding')==COMPACT for d in e.getElementsByTagName('DataTrigger')):
        if hk!='DialogPickerTextBox': ch.append(El('Setter',{'Property':'c:Wpf.Compact','Value':'{DynamicResource UseDialogCaption}'}))
        for x in st: x.a['Selector']=x.a['Selector'].replace('.t-on',ON_SWITCH)   # the dialog's tag is the same theme switch
    elif hk not in HAND_STYLE and any(ON_SWITCH in x.a['Selector'] for x in st if isinstance(x,El)): ch.append(El('Setter',{'Property':'c:Wpf.Compact','Value':'{DynamicResource UseDialogCaption}'}))
    if hk=='MenuGlyph': ch.append(El('Setter',{'Property':'c:Wpf.On','Value':'{Binding IsSelected, RelativeSource={RelativeSource AncestorType=c:MenuItem}}'}))
    if hk in HAND_STYLE: st.append(HAND_STYLE[hk]); hand['lines in '+hk]+=HAND_STYLE[hk].count('\n')
    auto['styles']+=1
    return El('ControlTheme',a,ch+st)
def textcolumn(e):
    """DataGridTextColumn + ElementStyle -> a template column holding the same TextBlock."""
    a=dict(e.attributes.items()); b=a.pop('Binding'); path=re.match(r'\{Binding (\w+)',b).group(1)
    tb={'Text':b,'VerticalAlignment':'Center'}; inner=[]
    es=[kids(k)[0] for k in kids(e) if k.tagName=='DataGridTextColumn.ElementStyle']
    if not es or es[0].hasAttribute('BasedOn'): tb['Margin']='2,0'
    for s in (kids(es[0]) if es else []):
        if s.tagName=='Setter' and s.hasAttribute('Value'):
            r=attr('TextBlock',s.getAttribute('Property'),s.getAttribute('Value'))
            if r: tb[r[0]]=r[1]
        elif s.tagName=='Setter': inner.append(El('ToolTip.Tip',{},[conv(x) for x in kids(kids(s)[0])]))
        elif s.tagName=='EventSetter': tb['ToolTip.'+s.getAttribute('Event')]=s.getAttribute('Handler')
        else: dropped['trigger that clears a tooltip']+=1
    out={}
    for k,v in a.items():
        r=attr('DataGridTemplateColumn',k,v)
        if r: out[r[0]]=r[1]
    out['SortMemberPath']=path; auto['elements']+=1
    dt={'x:DataType':ROW} if es else {}
    return El('DataGridTemplateColumn',out,[El('DataGridTemplateColumn.CellTemplate',{},[El('DataTemplate',dt,[El('TextBlock',tb,inner)])])])
def template_of(e):
    """The type whose control template this is inside, or nothing."""
    while e.parentNode.nodeType==e.ELEMENT_NODE:
        e=e.parentNode
        if e.tagName=='ControlTemplate': return ttype(e.getAttribute('TargetType'))
    return ''
def in_slider(e): return template_of(e)=='Slider'
unnamed=[0]; tevents=[]   # events inside data templates: (name, type, event, handler)
def in_data_template(e):
    """Inside a data template, and not in a control template or style within it."""
    while e.parentNode.nodeType==e.ELEMENT_NODE:
        e=e.parentNode
        if e.tagName in('ControlTemplate','Style'): return False
        if e.tagName in('DataTemplate','HierarchicalDataTemplate'): return True
    return False
def named_type(v):
    """{x:Type models:Note} -> models:Note, when the translated files have that prefix."""
    t=re.sub(r'\{x:Type (.*)\}',r'\1',v).strip()
    return t if f'xmlns:{t.partition(":")[0]}="using:' in HEAD else None
def rows_of(e):
    """What a list's rows are: what configure() says, or the type its item template names."""
    for k in(e.getAttribute('x:Name'),e.getAttribute('ItemsSource')):
        if k in ROWS: return ROWS[k]
    for k in kids(e):
        if k.tagName.endswith('.ItemTemplate') and kids(k): return named_type(kids(k)[0].getAttribute('DataType'))
    return None
def typed_templates(k):
    """The templates in a list's resources that WPF picks by the row's type."""
    return [t for t in kids(k) if t.tagName=='DataTemplate' and t.getAttribute('DataType') and not t.getAttribute('x:Key')] if k.tagName.endswith('.Resources') else []
def inner(e):
    """Inside a template or a style, where code cannot reach an element by name."""
    while e.parentNode.nodeType==e.ELEMENT_NODE:
        e=e.parentNode
        if e.tagName in('ControlTemplate','DataTemplate','Style') or e.tagName.endswith('.Resources'): return True
    return False
def conv(e,intemplate=False):
    tag=e.tagName; hk=e.getAttribute('x:Name') or tag
    if tag=='DataTemplate' and e.getAttribute('x:Key') in ROWS: hk=e.getAttribute('x:Key')
    if tag=='TextBlock' and any(h in e.getAttribute('Text') for h in OWN_HINTS): hand['filter hint']+=1; return None
    if hk in HAND_EL and (hk!='HintText' or intemplate): hand['lines in '+hk]+=HAND_EL[hk].count('\n') or 1; return HAND_EL[hk]
    # A page's own keyed style: the elements that use it carry the classes. A dictionary's are in WATCH.
    if tag=='Style' and e.ownerDocument.documentElement.tagName!='ResourceDictionary' and e.getAttribute('x:Key') not in WATCH and any(g.tagName=='Style.Triggers' and 'DataTrigger' in g.toxml() for g in kids(e)) and COMPACT not in e.toxml():
        own=watching[e.getAttribute('x:Key')]={}; return style(e,None,own)
    if tag=='Style': return style(e)
    if tag=='DataGridTextColumn': return textcolumn(e)
    if tag=='ControlTemplate':
        tm,st=template(e)
        if e.getAttribute('x:Key'): tm.a['x:Key']=e.getAttribute('x:Key'); late[tm.a['x:Key']]=st
        return tm
    auto['elements']+=1
    a={}
    used=re.match(r'\{StaticResource (\w+)\}',e.getAttribute('Style'))
    for k,v in [*e.attributes.items(),*hooked.get(used.group(1) if used else '',[])]:
        if k=='ValueChanged' and tag=='Slider': k='ValueMoved'   # the kit's hook, with WPF's old and new value
        if k in EVENTS and in_data_template(e):   # each copy is hooked as it joins the page
            n=e.getAttribute('x:Name') or a.get('x:Name')
            if not n: unnamed[0]+=1; n=a['x:Name']=f'Unnamed{unnamed[0]}'
            a['c:Wpf.Hook']=n; tevents.append((n,TYPES.get(tag,tag),k,v)); auto['events']+=1; continue
        if k in EVENTS and not e.getAttribute('x:Name') and e.parentNode.nodeType==e.ELEMENT_NODE:
            if inner(e): dropped['event on an unnamed element']+=1; continue
            if 'x:Name' not in a: unnamed[0]+=1; a['x:Name']=f'Unnamed{unnamed[0]}'
            events.append((a['x:Name'],k,v)); auto['events']+=1; continue
        if k in EVENTS: events.append((e.getAttribute('x:Name') or 'this',k,v)); auto['events']+=1; continue
        # Hooked in code, where it is the kit's event, raised at once. In the page it would be Avalonia's own, which comes late.
        if k=='TextChanged' and tag=='TextBox' and e.getAttribute('x:Name') and not inner(e): events.append((e.getAttribute('x:Name'),k,v)); auto['events']+=1; continue
        if v=='{TemplateBinding HorizontalContentAlignment}' and template_of(e)=='TreeViewItem': v='Left'   # Avalonia's has no such property
        r=attr(tag,k,v)
        if r: a[r[0]]=r[1]
    if used and used.group(1) in WATCH: a.update(WATCH[used.group(1)])
    if used and used.group(1) in watching: a.update(watching[used.group(1)])
    if used and used.group(1)=='PickerRowContent': a.pop('Theme')   # an empty style
    # Avalonia keeps the space a line wrapped at, which pushes a full right-to-left line up to 3px past the name. The tile has room.
    if used and used.group(1)=='PickerName' and a.get('TextWrapping')=='Wrap': a['ClipToBounds']='False'
    # WPF turns Right around in a right-to-left window. Avalonia only does that with End.
    if used and used.group(1)=='PickerMeta' and a.get('TextAlignment')=='Right': a['TextAlignment']='End'
    if tag=='Popup':
        if a.get('Placement')=='Bottom': a['Placement']='BottomEdgeAlignedLeft'
        # WPF lines up the card, not the shadow room around it.
    if tag=='Line': a={'StartPoint':a.pop('X1')+','+a.pop('Y1'),'EndPoint':a.pop('X2')+','+a.pop('Y2'),'StrokeThickness':'1',**a}
    if 'RenderTransform' in a or any(k.tagName.endswith('.RenderTransform') for k in kids(e)): a.setdefault('RenderTransformOrigin','0%,0%')
    if tag=='ItemsPresenter': a.setdefault('Name','PART_ItemsPresenter'); a.setdefault('ItemsPanel','{TemplateBinding ItemsPanel}')
    # WPF's TextBlock.Text starts empty and Avalonia's starts null; code that reads a named one keeps WPF's.
    # A style or a tooltip of its own is not text, unless the style sets the text.
    own=''.join(n.toxml() for n in e.childNodes if n.nodeType!=n.COMMENT_NODE and not (getattr(n,'tagName','').startswith('TextBlock.') and n.tagName not in('TextBlock.Text','TextBlock.Inlines') and not re.search(r'<Setter [^>]*Property="Text"',n.toxml())))
    if tag=='TextBlock' and e.getAttribute('x:Name') and 'Text' not in a and not own.strip():
        a['Text']=''; auto['empty text']+=1
    if tag=='Track' and 'Value' not in a and in_slider(e):   # WPF's Track follows its slider by itself
        a.update({'Minimum':'{TemplateBinding Minimum}','Maximum':'{TemplateBinding Maximum}','Value':'{TemplateBinding Value, Mode=TwoWay}'})
        a.setdefault('Orientation','Horizontal')   # its default there, and Vertical here
    if hk=='ResizeGripDots': a['Cursor']='BottomRightCorner'
    outer=rowtype[0]
    if hk in ROWS: rowtype[0]=ROWS[hk]
    if e.getAttribute('ItemsSource') in ROWS: rowtype[0]=ROWS[e.getAttribute('ItemsSource')]
    ch=[]; own=tag.split('.')[0].replace('a11y:Glyph','TextBlock').replace('Hyperlink','c:Hyperlink'); dtrig=[]; shared=[]
    for k in kids(e):
        n=k.tagName
        if n in('DataTemplate.Triggers','HierarchicalDataTemplate.Triggers'): dtrig=kids(k); continue
        if n=='DataTemplate.Resources': shared=[conv(x) for x in kids(k)]; continue
        if typed_templates(k): ch.append(El(own+'.DataTemplates',{},[conv(x) for x in typed_templates(k)])); hand['templates by type']+=1
        if n=='Thumb' and 'HeaderGripper' in k.getAttribute('x:Name'): dropped['header gripper (built in)']+=1; continue
        if n in('DataGrid.Template','DataGrid.Resources','ListBox.Resources','ContentPresenter.Resources','Canvas.Resources','WindowChrome.WindowChrome'): dropped[n]+=1; continue
        if n.endswith('.ItemContainerStyle'):
            one=style(kids(k)[0],key='inline')
            # The list makes the row, so the theme itself has to set what its triggers watch.
            conds=[c for g in kids(kids(k)[0]) if g.tagName=='Style.Triggers' for t in kids(g) if t.tagName in('DataTrigger','MultiDataTrigger') for c in conditions(t)]
            for p,seen in(('c:Wpf.On',{c.getAttribute('Binding') for c in conds if c.getAttribute('Value')=='True'}),('c:Wpf.Switch',{c.getAttribute('Binding') for c in conds if c.getAttribute('Value')!='True'})):
                if len(seen)>1: raise SystemExit('wpf2ava: a row style watches more than it can carry: '+', '.join(sorted(seen)))
                for b in seen: one.ch.insert(0,El('Setter',{'Property':p,'Value':b}))
            # What its bindings read: the rows' type, or whatever row it turns out to be when they are of several types.
            # One that names its own source reads that instead of the row.
            if re.search(r'\{Binding(?![^{}]*(?:RelativeSource|ElementName|Source)=)',kids(k)[0].toxml()): one.a.update({'x:DataType':rows_of(e)} if rows_of(e) else {'x:CompileBindings':'False'})
            ch.append(El(own+'.ItemContainerTheme',{},[one])); continue
        if n.endswith('.Template'):
            # A part whose own template asks for its Tag: the class has to be set on the part.
            itself='{Binding Tag, RelativeSource={RelativeSource Self}}'
            if e.getAttribute('Tag') and any(c.getAttribute('Binding')==itself and c.getAttribute('Value')=='True' for t in k.getElementsByTagName('DataTrigger') for c in conditions(t)): a.setdefault('c:Wpf.On',itself)
            tm,st=template(kids(k)[0],own); ch.append(El(n,{},[tm])); ch.append(El(own+'.Styles',{},st)); continue
        if n.endswith('.Style') and kids(k)[0].tagName=='Style':
            s=kids(k)[0]; on=re.match(r'\{StaticResource (\w+)\}',s.getAttribute('BasedOn'))
            if on and on.group(1) in watching: a.update(watching[on.group(1)])
            if needs_classes(s):
                own_classes={}; ch.append(El(own+'.Theme',{},[style(s,'inline',own_classes)])); a.update(own_classes); continue
            # One attached binding per thing the triggers watch, rather than one per value they compare.
            for t in s.getElementsByTagName('DataTrigger'):
                a['c:Wpf.On' if t.getAttribute('Value') in('True','Visible') else 'c:Wpf.Switch']=t.getAttribute('Binding').replace('Binding IsMouseOver','Binding IsPointerOver').replace('Binding Visibility','Binding IsVisible')
            # A trigger can only win over the style's own setter, so nothing local moves.
            ch.append(El(own+'.Theme',{},[style(s,key='inline')])); continue
        if n.endswith('.ColumnHeaderStyle'): ch.append(El('DataGrid.ColumnHeaderTheme',{},[style(kids(k)[0],key='inline')])); continue
        if n.endswith('.ToolTip'): ch.append(El('ToolTip.Tip',{},[conv(x) for x in kids(k)])); continue
        if n.endswith('.Background') and kids(k) and kids(k)[0].tagName=='ImageBrush': a['Background']='{DynamicResource GrainTileBrush}'; auto['elements']+=1; continue
        r=conv(k,intemplate)
        # A PickerBorder is no Border here, so what WPF writes as Border.Effect has to name its own class.
        if tag=='controls:PickerBorder' and n.startswith('Border.'): r.tag=tag+n[6:]
        if r: ch.append(r)
    if tag=='Track':
        for c in ch:
            if isinstance(c,El) and c.tag in('Track.DecreaseRepeatButton','Track.IncreaseRepeatButton'):
                c.tag=c.tag.replace('RepeatButton','Button')
                if in_slider(e):   # Avalonia's slider finds its track by these names, and without them a click on it does nothing
                    for b in c.ch:
                        if isinstance(b,El) and 'x:Name' not in b.a: b.a.setdefault('Name','PART_'+c.tag[6:])
    if a.pop('ContentSource',None)=='Header': a['Content']='{TemplateBinding Header}'; a['ContentTemplate']='{TemplateBinding HeaderTemplate}'
    if tag=='ContentPresenter' and intemplate:
        a.setdefault('Content','{TemplateBinding Content}'); a.setdefault('ContentTemplate','{TemplateBinding ContentTemplate}')
    if tag=='a11y:Glyph': a['AutomationProperties.AccessibilityView']='Raw'
    if dtrig: data_triggers(dtrig,next(c for c in ch if isinstance(c,El)))
    if shared: top=next(c for c in ch if isinstance(c,El)); top.ch.insert(0,El(TYPES.get(top.tag,top.tag)+'.Resources',{},shared))
    if tag in('DataTemplate','HierarchicalDataTemplate'):
        said=named_type(a.pop('DataType',''))
        # A template a list picks by the row's type keeps its own, also where the rows have a type in common.
        picked=not e.getAttribute('x:Key') and e.parentNode.tagName.endswith('.Resources')
        a.setdefault('x:DataType',said if said and (picked or rowtype[0]=='x:Object') else rowtype[0])
    if tag=='HierarchicalDataTemplate': tag='TreeDataTemplate'; a['DataType']=a.pop('x:DataType')
    rowtype[0]=outer
    if a.get('x:Name') in LATE_BOUND: a['x:CompileBindings']='False'
    # The page's own members: compiled, the binding would look on Avalonia's UserControl instead of the page.
    if any('AncestorType=UserControl}' in v for v in a.values()): a['x:CompileBindings']='False'
    if tag=='DataGrid': tag='c:SharedDataGrid'
    if tag in('TextBox','PasswordBox'): tag='c:'+tag
    if tag=='Hyperlink': return El('InlineUIContainer',{},[El('c:Hyperlink',a,ch,val(text(e)) if not ch else '')])
    if tag.startswith('DataGrid.'): pass
    return El(TYPES.get(tag,tag),a,ch,val(text(e)) if not ch else '')
ROWS={'PlacesList':'controls:PickerPlace','FileList':'controls:PickerEntry','RowTemplate':'controls:PickerEntry','IconTemplate':'controls:PickerEntry','DetailsTemplate':'controls:PickerEntry','RecentsList':'x:String'}
# ---- What had to be written by hand -----------------------------------------------------------
HAND_STYLE={
'BareButton':'''<Style Selector="^ /template/ Border#ink"><Setter Property="IsVisible" Value="False"/></Style>
''',
'DarkDataGridRow':'''<Style Selector="^:selected /template/ Rectangle#BackgroundRectangle, ^:pointerover /template/ Rectangle#BackgroundRectangle"><Setter Property="IsVisible" Value="False"/></Style>
''',
'DarkTextBox':'''<Setter Property="c:Wpf.Compact" Value="{DynamicResource UseDialogCaption}"/>
<Style Selector="^[(c|Wpf.Compact)=True]">
<Style Selector="^[AcceptsReturn=False] /template/ c|Grid#InputRoot"><Setter Property="MinHeight" Value="{DynamicResource CompactInputMinHeight}"/></Style>
<Style Selector="^[AcceptsReturn=False] /template/ ScrollViewer#PART_ScrollViewer"><Setter Property="Margin" Value="{DynamicResource CompactInputPadding}"/><Setter Property="VerticalAlignment" Value="Center"/></Style>
<Style Selector="^:disabled"><Setter Property="Opacity" Value="1"/></Style>
<Style Selector="^:disabled /template/ Border#border"><Setter Property="Background" Value="{DynamicResource BackgroundBrush}"/></Style>
<Style Selector="^:disabled /template/ ScrollViewer#PART_ScrollViewer"><Setter Property="Opacity" Value="0.5"/></Style>
</Style>
''',
}
HAND_STYLE['DarkPasswordBox']=HAND_STYLE['DarkTextBox']   # a text box there, so the same rule
HAND_EL={
'Shortcut':'''<TextBlock Name="Shortcut" FlowDirection="LeftToRight" FontSize="10" Margin="0,2,0,0" HorizontalAlignment="Center" TextAlignment="Center" TextTrimming="CharacterEllipsis" Foreground="{DynamicResource DimTextBrush}" Text="{Binding (AutomationProperties.AcceleratorKey), RelativeSource={RelativeSource TemplatedParent}, Converter={x:Static kfc:TileKeysConverter.Instance}}">
<TextBlock.IsVisible><MultiBinding Converter="{x:Static BoolConverters.And}"><Binding Path="(AutomationProperties.AcceleratorKey)" RelativeSource="{RelativeSource TemplatedParent}" Converter="{x:Static StringConverters.IsNotNullOrEmpty}"/><Binding Path="Enabled" Source="{x:Static kl:ShortcutHints.Current}"/></MultiBinding></TextBlock.IsVisible></TextBlock>
''',
'PART_ContentHost':'''<ScrollViewer Name="PART_ScrollViewer" Margin="{TemplateBinding Padding}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}" HorizontalScrollBarVisibility="{TemplateBinding (ScrollViewer.HorizontalScrollBarVisibility)}" VerticalScrollBarVisibility="{TemplateBinding (ScrollViewer.VerticalScrollBarVisibility)}">
<TextPresenter Name="PART_TextPresenter" Margin="2,0" PasswordChar="{TemplateBinding PasswordChar}" RevealPassword="{TemplateBinding RevealPassword}" Text="{TemplateBinding Text, Mode=TwoWay}" CaretIndex="{TemplateBinding CaretIndex}" SelectionStart="{TemplateBinding SelectionStart}" SelectionEnd="{TemplateBinding SelectionEnd}"
 TextAlignment="{TemplateBinding TextAlignment}" TextWrapping="{TemplateBinding TextWrapping}" SelectionForegroundBrush="{TemplateBinding SelectionForegroundBrush}" CaretBrush="{TemplateBinding CaretBrush}">
<TextPresenter.SelectionBrush><MultiBinding Converter="{x:Static c:Wpf.SelectionFill}"><Binding Path="SelectionBrush" RelativeSource="{RelativeSource TemplatedParent}"/><Binding Path="(c:Wpf.SelectionOpacity)" RelativeSource="{RelativeSource TemplatedParent}"/></MultiBinding></TextPresenter.SelectionBrush>
</TextPresenter>
</ScrollViewer>
''',
'FolderTreeCtl':'''<TreeView x:Name="FolderTreeCtl" IsVisible="False"/>
''',
'GridSplitter':'',
'ToggleButton':'',   # the toolkit's combo opens itself
'HintText':'''<TextBlock Name="HintText" Text="{TemplateBinding PlaceholderText}" Margin="{TemplateBinding Padding}" Padding="2,0" IsHitTestVisible="False" FontStyle="Italic" Foreground="{DynamicResource DimTextBrush}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}" IsVisible="{TemplateBinding Text, Converter={x:Static StringConverters.IsNullOrEmpty}}"/>
''',
}
def load(p):
    raw=open(os.path.join(SRC,p),encoding='utf-8-sig').read()
    raw=raw.replace('shell:WindowChrome','WindowChrome')
    # One name for each namespace, whatever the file calls it.
    ours=dict(re.findall(r'xmlns:(\w+)="using:([^"]+)"',HEAD)); first={}
    for k,v in ours.items(): first.setdefault(v,k)
    for k,ns in re.findall(r'xmlns:(\w+)="clr-namespace:([^";]+)',raw):
        if ns in first and ours.get(k)!=ns: raw=re.sub(r' xmlns:%s="[^"]*"'%k,'',raw,count=1); raw=re.sub(r'(?<![\w:])%s:(?=[A-Z])'%k,'@@'+first[ns]+':',raw)
    raw=raw.replace('@@','')
    for k,ns in ours.items():
        if re.search(r'[<\s"{(]%s:[A-Z]'%k,raw) and f'xmlns:{k}=' not in raw: raw=raw.replace(' xmlns=',f' xmlns:{k}="using:{ns}" xmlns=',1)
    return minidom.parseString(raw.encode('utf-8')).documentElement
def write(p,s):
    p=os.path.join(OUT,p); os.makedirs(os.path.dirname(p),exist_ok=True); open(p,'w',encoding='utf-8').write(s)
def dictionary(p,keys=None,dest=None,parts=()):
    """parts names hand-written themes in Kit, such as Slider, for the controls whose WPF template Avalonia cannot take."""
    ch=[]
    root=load(p)
    # No combo here is typed into, so the dark one's edit field and the trigger that shows it stay behind.
    for t in list(root.getElementsByTagName('TextBox'))+list(root.getElementsByTagName('Trigger')):
        if t.getAttribute('x:Name')=='PART_EditableTextBox' or t.getAttribute('Property')=='IsEditable': t.parentNode.removeChild(t)
    if p=='App.xaml':
        while kids(root)[0].tagName in('Application.Resources','ResourceDictionary'): root=kids(root)[0]
    for k in kids(root):
        key=k.getAttribute('x:Key') or k.getAttribute('TargetType')
        if keys is not None and key not in keys: continue
        ch.append(conv(k))
    extra=''
    if p=='Controls/Controls.xaml': extra=''.join(open(os.path.join(KIT,f+'.axaml.txt')).read() for f in('ScrollBar','Menus')); hand['lines in ScrollBar and Menus']+=extra.count('\n')
    for f in parts: own=open(os.path.join(KIT,f+'.axaml.txt')).read(); extra+=own; hand['lines in '+f]+=own.count('\n')
    tail=open(os.path.join(KIT,'Scrolling.axaml.txt')).read() if p=='Controls/Controls.xaml' else ''; hand['lines in Scrolling']+=tail.count('\n')
    write(dest or p.replace('.xaml','.axaml'),f'<ResourceDictionary {HEAD}>\n'+extra+''.join(c if isinstance(c,str) else c.out(1) for c in ch)+tail+'</ResourceDictionary>\n')
    return len(ch)
# ---- What an app's translate.py calls ----------------------------------------------------------
stats={}
def configure(namespaces='',row='x:Object',rows=None,late_bound=(),own_hints=()):
    """The app's own side: extra xmlns declarations, the type its main table lists, the types its other lists and
    templates hold, tables whose bindings stay late-bound, and the hint texts its code draws itself."""
    global HEAD,ROW
    if namespaces: HEAD=HEAD.replace(' xmlns:svc=',f' {namespaces} xmlns:svc=',1)
    ROW=rowtype[0]=row
    ROWS.update(rows or {}); LATE_BOUND.update(late_bound); OWN_HINTS.update(own_hints)
FOLLOWS={'Content','Text','Foreground','Background','BorderBrush','BorderThickness','CornerRadius','Margin','Padding','FontFamily','FontSize','Fill'}
def followed(s):
    """Named elements outside templates and styles take their theme references through c:Wpf.Follow."""
    depth=0; out=[]
    for part in re.split(r'(<[^<>]*>)',s):
        m=re.match(r'<(/?)(\w+:)?(ControlTemplate|DataTemplate|Style|ControlTheme)\b',part)
        if m and not part.endswith('/>'): depth+=-1 if m.group(1) else 1
        elif depth==0 and part.startswith('<') and re.search(r'\sx?:?Name="',part):
            refs=[(k,v) for k,v in re.findall(r'\s(\w+)="\{DynamicResource ([^}"]+)\}"',part) if k in FOLLOWS]
            if refs:
                for k,v in refs: part=part.replace(' %s="{DynamicResource %s}"'%(k,v),'',1)
                cut=-2 if part.endswith('/>') else -1
                part=part[:cut]+' c:Wpf.Follow="%s"'%';'.join('%s=%s'%r for r in refs)+part[cut:]; auto['followed']+=len(refs)
        out.append(part)
    return ''.join(out)
def follow_named():
    """Call it once, before the pages, when the app's code sets colors, texts or margins on elements it named: in WPF
    such a value stays, and a plain DynamicResource here would write over it at the next theme change."""
    global write
    plain=write
    def write(p,s): plain(p,followed(s) if p.endswith('.axaml') and not s.startswith('<ResourceDictionary') else s)
def run(name,f):
    for c in(auto,dropped,hand): c.clear()
    f(); stats[name]=(dict(auto),dict(dropped),dict(hand))
def themes_and_languages():
    """Starts over: clears the last translation, then does every theme and language the app ships."""
    shutil.rmtree(OUT,ignore_errors=True)
    themes=[os.path.relpath(p,SRC).replace(os.sep,'/') for p in glob.glob(SRC+'/Themes/**/*.xaml',recursive=True)]
    run('themes (%d files)'%len(themes),lambda:[dictionary(p) for p in themes])
    strings=[os.path.relpath(p,SRC).replace(os.sep,'/') for p in glob.glob(SRC+'/Strings/*.xaml')]
    run('languages (%d files)'%len(strings),lambda:[dictionary(p) for p in strings])
    write('ShippedLanguages.cs','// Generated from the Strings folder by wpf2ava.py.\nnamespace KillerPDF.Services;\ninternal static class ShippedLanguages\n{\n    private static readonly HashSet<string> Own = ['+', '.join('"%s"'%os.path.basename(p)[:-5] for p in strings)+'];\n    internal static bool Ships(string? file) => file is null || Own.Contains(file);\n}\n')
def clr(tag):
    """The C# name of a translated element's type."""
    pre,_,name=tag.rpartition(':')
    return (dict(re.findall(r'xmlns:(\w+)="using:([^"]+)"',HEAD))[pre] if pre else 'Avalonia.Controls')+'.'+name
def hooks(p,ns,cls,init=False):
    named=''.join(f'        {n}.{k} += {v};\n' for n,k,v in events)
    held=''.join(f'        KillerFamily.Compat.Wpf.HookTemplate<{clr(t)}>(this, "{n}", x => {{ '+' '.join(f'x.{k} += {v};' for m,_,k,v in tevents if m==n)+' });\n'
        for n,t in dict.fromkeys((n,t) for n,t,_,_ in tevents))
    write(p+'.Events.cs',f'// Generated from {p}.xaml by wpf2ava.py.\nnamespace {ns};\npartial class {cls}\n{{\n    private void HookEvents()\n    {{\n'+named+held+'    }\n'+('    private void InitializeComponent() { InitializeComponent(true); HookEvents(); }\n' if init else '')+'}\n')
def begin(p):
    """Reads one page or window and starts its own list of events."""
    events.clear(); tevents.clear(); watching.clear(); hooked.clear(); unnamed[0]=0
    page=load(p+'.xaml'); hooked.update(style_events(page))
    return page
def control(e):
    """A translated page's text, under the compat layer's UserControl."""
    return conv(e).out().replace('<UserControl','<c:UserControl '+HEAD,1).replace('</UserControl>','</c:UserControl>').replace('UserControl.Resources','c:UserControl.Resources')
def window(p,ns='KillerPDF.Shell'):
    write(p+'.axaml',conv(begin(p)).out().replace('<Window','<c:Window '+HEAD,1).replace('</Window>','</c:Window>'))
    hooks(p,ns,os.path.basename(p))
def dialog(p):
    doc=begin(p)
    clear=doc.getAttribute('AllowsTransparency')=='True'
    for k in('AllowsTransparency','Icon'):
        if doc.hasAttribute(k): doc.removeAttribute(k)
    if doc.getAttribute('ResizeMode')=='NoResize': doc.setAttribute('CanResize','False')
    doc.setAttribute('WindowDecorations','None')
    if clear: doc.setAttribute('TransparencyLevelHint','Transparent')
    write(p+'.axaml',conv(doc).out().replace('<Window','<c:Window '+HEAD,1).replace('</Window>','</c:Window>').replace('<Window.','<c:Window.').replace('</Window.','</c:Window.'))
    hooks(p,'KillerPDF.Controls',os.path.basename(p),True)
def report():
    for k,v in stats.items(): print(k,'\n  translated',v[0],'\n  dropped',v[1],'\n  by hand',v[2])
