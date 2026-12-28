"""Translates KillerPDF's WPF XAML into Avalonia XAML at build time. The WPF file stays the source.
Anything it cannot translate is either listed as dropped or supplied by HAND below, and both are counted."""
import re, sys, collections, os
from xml.dom import minidom
from xml.sax.saxutils import escape, quoteattr
SRC=os.path.dirname(os.path.dirname(os.path.abspath(__file__))); OUT=os.path.join(SRC,'Linux','gen')
auto=collections.Counter(); dropped=collections.Counter(); hand=collections.Counter()
HEAD='xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:c="using:KillerFamily.Compat" xmlns:s="using:System.Windows" xmlns:controls="using:KillerPDF.Controls" xmlns:kl="using:KillerFamily.Layout" xmlns:local="using:KillerPDF.Controls" xmlns:icons="using:KillerPDF.Controls" xmlns:kfc="using:KillerFamily.Controls" xmlns:theme="using:KillerFamily.Theming" xmlns:shell="using:KillerPDF.Shell" xmlns:a11y="using:KillerFamily.Accessibility"'
TYPES={**{'sys:'+t:'x:'+t for t in('Int32','Single','Byte','Char','Int64','Decimal','TimeSpan','Uri','Object')},'sys:Double':'x:Double','sys:Boolean':'x:Boolean','sys:String':'x:String','Visibility':'s:Visibility','x:Null':'c:NullResource',
 'DropShadowEffect':'DropShadowDirectionEffect','a11y:Glyph':'TextBlock','ContextMenu':'c:ContextMenu','MenuItem':'c:MenuItem','Popup':'c:Popup','Control':'TemplatedControl','Grid':'c:Grid','Canvas':'c:Canvas','Image':'c:Image','kl:UnclippedGrid':'c:Grid','controls:PickerBorder':'controls:PickerBorder','icons:AppIcon':'controls:AppIcon','snap:TabDragPreview':'controls:TabDragPreview'}
DROP_ATTR={'StrokeEndLineCap','IsReadOnly@ComboBox','IsSelected@ComboBoxItem','controls:ThemeMotif.MotifBrush','IsMoveToPointEnabled','HasDropShadow','OverridesDefaultStyle','PopupAnimation','RenderOptions.EdgeMode','RecognizesAccessKey','po:Freeze','ColorInterpolationMode','SnapsToDevicePixels','AlternationCount','VirtualizingPanel.ScrollUnit','VirtualizingPanel.IsVirtualizing','VirtualizingPanel.VirtualizationMode','TextOptions.TextFormattingMode','TextOptions.TextRenderingMode',
 'ToolTipService.ShowDuration','ToolTipService.ShowsToolTipOnKeyboardFocus','CanContentScroll','ScrollViewer.CanContentScroll','KeyboardNavigation.DirectionalNavigation','FocusVisualStyle',
 'Stretch@ImageBrush','ViewportUnits','ViewboxUnits','KeyboardNavigation.TabIndex','WindowStyle','ResizeMode','mc:Ignorable','RenderOptions.BitmapScalingMode','HorizontalContentAlignment@ListBox','LineStackingStrategy','QueryCursor','RenderingBias','RenderOptions.ClearTypeHint','PanningMode','IsManipulationEnabled','x:Shared'}
# WPF events Avalonia has no match for: hooked up in a generated C# file, so the handlers keep their signatures.
EVENTS={'MouseWheel','MouseLeftButtonDown','MouseLeftButtonUp','ToolTipOpening','MouseDoubleClick','PreviewKeyDown','DragDelta','DragCompleted','ContextMenuOpening','PreviewMouseRightButtonDown','PreviewMouseLeftButtonDown','PreviewMouseWheel','MouseRightButtonDown','Checked','Unchecked','MouseDown','PreviewMouseDown','PreviewMouseUp','MouseRightButtonUp','Drop','DragOver','DragLeave','MouseMove','PreviewMouseMove','PreviewMouseLeftButtonUp','LostMouseCapture'}
events=[]; rowtype=['e:NetworkDevice']
REN={'AllowDrop':'DragDrop.AllowDrop','Panel.ZIndex':'ZIndex','ToolTip':'ToolTip.Tip','SelectionTextBrush':'SelectionForegroundBrush','SelectionOpacity':'c:Wpf.SelectionOpacity','Viewport':'DestinationRect','ToolTipService.InitialShowDelay':'ToolTip.ShowDelay','ToolTipService.ShowOnDisabled':'ToolTip.ShowOnDisabled',
 'ColumnHeaderStyle':'ColumnHeaderTheme','RowStyle':'RowTheme','CellStyle':'CellTheme','Style':'Theme','ItemContainerStyle':'ItemContainerTheme','ContentTemplate':'ContentTemplate','Viewbox':'SourceRect','MappingMode':None,'WindowChrome.IsHitTestVisibleInChrome':'c:Wpf.InChrome','StrokeLineJoin':'StrokeJoin','ButtonBase.Click':'Button.Click'}
PSEUDO={('IsMouseOver','True'):':pointerover',('IsPressed','True'):':pressed',('IsEnabled','False'):':disabled',('IsSelected','True'):':selected',('IsKeyboardFocusWithin','True'):':focus-within',
 ('AlternationIndex','1'):':nth-child(even)',('SortDirection','{x:Static cm:ListSortDirection.Ascending}'):':sortascending',('SortDirection','{x:Static cm:ListSortDirection.Descending}'):':sortdescending',
 ('SortDirection','Ascending'):':sortascending',('SortDirection','Descending'):':sortdescending',('IsFocused','True'):':focus',('IsKeyboardFocused','True'):':focus',('DisplayIndex','0'):':nth-child(1)',('IsDragging','True'):':pressed',('IsChecked','True'):':checked',('IsHighlighted','True'):':selected',('IsDropDownOpen','True'):':dropdownopen',('HasItems','False'):':empty'}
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
    return {'ContextMenu':'c:ContextMenu','MenuItem':'c:MenuItem','Control':'TemplatedControl'}.get(t,t)
def point(v): return ','.join(f'{float(x)*100:g}%' for x in v.split(','))
def val(v):
    v=v.replace('{StaticResource GrainBrushShared}','{DynamicResource GrainBrushShared}')   # the window's own, and it has one only once it is built
    v=v.replace('pack://application:,,,/KillerPDF;component/','avares://KillerPDF/').replace('/KillerPDF;component/','avares://KillerPDF/').replace('pack://application:,,,/','avares://KillerPDF/')
    v=v.replace('sys:','x:')
    return v
def attr(tag,k,v):
    """One WPF attribute -> (name, value) or None when dropped."""
    if k.startswith('xmlns'): return None
    if k=='FocusVisualStyle' and v=='{x:Null}': return 'c:Wpf.NoRing','True'
    if k.startswith(('kl:','snap:')) and k!='kl:GlyphInk.Center' or k in DROP_ATTR or f'{k}@{tag}' in DROP_ATTR: dropped[k]+=1; return None
    if v=='{TemplateBinding ToolTip}': dropped['a part repeating its control\'s tooltip']+=1; return None
    auto['attributes']+=1
    v=val(v)
    if k=='x:Name' and (tag.startswith('DataGrid') and tag.endswith('Column') or tag.endswith(('Transform','Definition'))): return None
    if v.startswith('{Binding'): v=v.replace('Binding IsMouseOver','Binding IsPointerOver').replace('Binding ActualWidth','Binding Bounds.Width')
    if k=='Visibility':
        if v.startswith('{Binding'): return 'IsVisible',v.replace('Binding Visibility','Binding IsVisible')
        return ('c:Wpf.Visibility',v) if v.startswith('{') else ('IsVisible',str(v=='Visible'))
    if v=='{TemplateBinding ActualWidth}': v='{Binding Bounds.Width, RelativeSource={RelativeSource TemplatedParent}}'
    v=re.sub(r'\{TemplateBinding (ScrollViewer\.\w+)\}',r'{TemplateBinding (\1)}',v)
    if k=='TextAlignment' and v=='Right': return k,'End'   # WPF's right is the far side in a window read from right to left too
    if k=='StrokeStartLineCap': return 'StrokeLineCap',v   # one cap for both ends
    if v=='Segoe MDL2 Assets': return k,'{DynamicResource KillerIcons}'
    if v=='Consolas': return k,'{DynamicResource MonoFont}'
    if k in('Height','Width') and v=='Auto' and not tag.endswith('Definition'): v='NaN'
    if k=='TextDecorations' and v=='None': v='{x:Null}'
    if k=='SelectionMode' and v=='Extended': v='Multiple'   # the toolkit's Multiple: a plain click replaces, Ctrl adds, Shift ranges
    if k=='Cursor': v={'SizeWE':'SizeWestEast'}.get(v,v)
    if tag=='LinearGradientBrush' and k in('StartPoint','EndPoint') : v=point(v)
    if k=='RenderTransformOrigin': v=point(v)
    k2=REN.get(k,k)
    if k2 is None: return None
    return k2,v
def setter(s):
    p=s.getAttribute('Property')
    # A focus style with a place of its own for the ring keeps the place; Compat/Accessible.cs draws the ring.
    for r in s.getElementsByTagName('a11y:FocusRing') if p=='FocusVisualStyle' else ():
        if r.getAttribute('Margin'): return El('Setter',{'Property':'c:Wpf.Ring','Value':r.getAttribute('Margin')})
    if p=='FocusVisualStyle' and s.getAttribute('Value')=='{x:Null}': return El('Setter',{'Property':'c:Wpf.NoRing','Value':'True'})
    if p in DROP_ATTR or p=='ContextMenu' or s.getAttribute('Value')=='{Binding}' or p.startswith(('kl:','snap:','a11y:')): dropped['setter '+p]+=1; return None
    if 'kl:ComboDrop.' in s.getAttribute('Value'): return El('Setter',{'Property':'c:Wpf.Square','Value':'Top' if 'SquareTop' in s.getAttribute('Value') else 'Bottom'})
    if p=='AutomationProperties.Name' and 'ToolTip' in s.getAttribute('Value'): dropped['name read from tooltip']+=1; return None
    if p=='Placement' and s.getAttribute('Value')=='Top': return El('Setter',{'Property':p,'Value':'TopEdgeAlignedLeft'})   # plain Top centers it
    if s.hasAttribute('Value'):
        r=attr('',p,s.getAttribute('Value'))
        if r is None: return None
        if r[0]=='IsVisible' or not r[0].startswith('c:'): return El('Setter',{'Property':r[0],'Value':r[1]})
        return El('Setter',{'Property':r[0],'Value':r[1]})
    body=kids(kids(s)[0]); auto['elements']+=1
    return El('Setter',{'Property':REN.get(p,p) or p},[conv(b) for b in body])
def names(e,m):
    for k in kids(e):
        n=k.getAttribute('x:Name')
        if n: m[n]=TYPES.get(k.tagName,k.tagName)
        names(k,m)
    return m
def conditions(t): return [t] if t.tagName in('Trigger','DataTrigger') else [c for g in kids(t) if g.tagName.endswith('.Conditions') for c in kids(g)]
ON_SWITCH='[(c|Wpf.Compact)=True]'
def theme_switch(t,b):
    """Whether a template's trigger asks if 98SE is on, through the Tag of one of the template's own parts."""
    of=re.match(r'\{Binding Tag, ElementName=(\w+)\}$',b)
    while of and t.nodeType==t.ELEMENT_NODE and t.tagName!='ControlTemplate': t=t.parentNode
    return bool(of) and t.nodeType==t.ELEMENT_NODE and any(k.getAttribute('x:Name')==of.group(1) and k.getAttribute('Tag')=='{DynamicResource UseDialogCaption}' for k in t.getElementsByTagName('*'))
def trigger(t,root,nm):
    """A WPF trigger -> nested Avalonia styles. root is '^' in a theme."""
    sel=''
    conds=conditions(t)
    if any('ShortcutHints' in c.getAttribute('Binding') or c.getAttribute('Property')=='AutomationProperties.AcceleratorKey' for c in conds): hand['shortcut line shown or not']+=1; return []
    if any(c.getAttribute('Property')=='Tag' and c.getAttribute('Value')=='strip' or 'AncestorType=TreeView' in c.getAttribute('Binding') for c in conds): dropped['sidebar along the top or bottom']+=1; return []
    src=t.getAttribute('SourceName')   # the part being watched, when it is not the control itself
    for c in conds:
        b=c.getAttribute('Binding')
        if theme_switch(t,b) and c.getAttribute('Value')=='True': sel+=ON_SWITCH; continue   # style() sets it
        if 'IsGlyphContent' in b: sel+='.glyph'; continue   # Wpf marks every button whose content is one icon
        own=re.match(r'\{Binding (IsMouseOver|IsPressed|IsDropDownOpen), RelativeSource=\{RelativeSource Self\}\}$',b)
        if own and sel.startswith(('.glyph',ON_SWITCH)): sel+=PSEUDO[(own.group(1),c.getAttribute('Value'))]; continue
        if t.tagName=='DataTrigger' and 'Converter=' in b: raise SystemExit('wpf2ava: no rule for the trigger on '+b)
        if t.tagName=='DataTrigger': sel+='.t-on' if c.getAttribute('Value')=='True' else '.'+cls(c.getAttribute('Value')); continue
        if t.tagName=='MultiDataTrigger': hand['MultiDataTrigger']+=1; return []
        key=(c.getAttribute('Property'),c.getAttribute('Value'))
        if key[0].startswith('snap:'): dropped['Windows snap layout state']+=1; return []
        if key[0]=='kl:ComboDrop.OpensUp': sel+='.opens-up'; continue   # set with the property (Compat/Shell.cs, RegisterAttached)
        sel+=PSEUDO.get(key) or f'[{key[0]}={key[1]}]'
    groups=collections.OrderedDict()
    for s in kids(t):
        if s.tagName!='Setter': continue
        x=setter(s)
        if x is None: continue
        tn=s.getAttribute('TargetName')
        if src and src!=tn: raise SystemExit('wpf2ava: no rule for a trigger on another part, '+src)
        groups.setdefault((root if src else f'{root}{sel}')+(f' /template/ {nm[tn].replace(":","|")}#{tn}' if tn else '')+(sel if src else ''),[]).append(x)
    auto['triggers']+=1
    return [El('Style',{'Selector':k},v) for k,v in groups.items()]
def template(e,root='^'):
    """ControlTemplate -> (template, styles made from its triggers)."""
    nm=names(e,{}); st=[]; ch=[]
    for k in kids(e):
        if k.tagName=='ControlTemplate.Triggers':
            for t in kids(k): st+=trigger(t,root,nm)
        else: ch.append(conv(k,intemplate=True))
    return El('ControlTemplate',{'TargetType':ttype(e.getAttribute('TargetType'))} if e.hasAttribute('TargetType') else {},ch),st
def style(e,key=None):
    t=ttype(e.getAttribute('TargetType')); a={}
    if e.hasAttribute('x:Key'): a['x:Key']=e.getAttribute('x:Key')
    elif key is None: a['x:Key']='{x:Type %s}'%t
    a['TargetType']=t
    if t=='DataGridCell': a['x:DataType']='e:NetworkDevice'
    b=e.getAttribute('BasedOn').replace('x:Type ContextMenu','x:Type c:ContextMenu')
    if b and 'StaticResource' in b: a['BasedOn']=b
    elif t in('DataGridRow',): a['BasedOn']='{StaticResource {x:Type %s}}'%t
    ch=[];st=[]
    if t=='DataGrid': a['TargetType']='DataGrid'; a['BasedOn']='{StaticResource {x:Type DataGrid}}'
    if t=='DataGridCell' and 'BasedOn' not in a: ch.append(El('Setter',{'Property':'c:Wpf.On','Value':'{Binding IsSelected, RelativeSource={RelativeSource AncestorType=DataGridRow}}'})); hand['cell follows row selection']+=1
    if t in('ListBox','TreeView') and 'BasedOn' not in a: a['BasedOn']='{StaticResource {x:Type %s}}'%t  # no template of its own: the toolkit's stays
    for k in kids(e):
        if k.tagName=='Setter':
            if t in('ListBox','TreeViewItem') and k.getAttribute('Property').endswith('ContentAlignment'): dropped['setter '+k.getAttribute('Property')]+=1; continue
            if t=='DataGrid' and k.getAttribute('Property') in('Template','CanUserAddRows','CanUserDeleteRows','SelectionUnit'): dropped['setter '+k.getAttribute('Property')]+=1; continue
            if k.getAttribute('Property')=='Template':
                tm,s2=template(kids(kids(k)[0])[0]); st+=s2; ch.append(El('Setter',{'Property':'Template'},[tm])); continue
            x=setter(k)
            if x: ch.append(x)
        elif k.tagName=='Style.Triggers':
            for tr in kids(k):
                if tr.tagName=='DataTrigger' and t=='DataGridCell': dropped['cell name for screen readers']+=1; continue
                st+=[El('Style',{'Selector':x.a['Selector'].replace(':selected','.t-on') if t=='DataGridCell' else x.a['Selector']},x.ch) for x in trigger(tr,'^',{})]
        elif k.tagName=='EventSetter': dropped['EventSetter '+k.getAttribute('Event')]+=1
        elif k.tagName=='Style.Resources': hand['Style.Resources']+=1
    hk=a.get('x:Key')
    if t=='ComboBoxItem':
        for x in st:
            if x.ch[0].a.get('Value')!='{DynamicResource PrimaryBrush}': x.a['Selector']=', '.join(x.a['Selector'].replace(':selected',w) for w in(':pointerover',':focus'))
    for x in list(st):
        for y in x.ch:
            m=re.match(r'\{StaticResource (\w+)\}',y.a.get('Value','')) if y.a.get('Property')=='Template' else None
            if m and m.group(1) in late: st+=[El('Style',dict(z.a),z.ch) for z in late[m.group(1)]]
    if hk and (hk in('DarkSlider','DarkSliderThumb') or any(d.getAttribute('Binding')==COMPACT for d in e.getElementsByTagName('DataTrigger'))):
        if hk!='DialogPickerTextBox': ch.append(El('Setter',{'Property':'c:Wpf.Compact','Value':'{DynamicResource UseDialogCaption}'}))
        for x in st: x.a['Selector']=x.a['Selector'].replace('.t-on',ON_SWITCH)   # the dialog's tag is the same theme switch
    elif hk!='DarkTextBox' and any(ON_SWITCH in x.a['Selector'] for x in st if isinstance(x,El)): ch.append(El('Setter',{'Property':'c:Wpf.Compact','Value':'{DynamicResource UseDialogCaption}'}))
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
    dt={'x:DataType':'e:NetworkDevice'} if es else {}
    return El('DataGridTemplateColumn',out,[El('DataGridTemplateColumn.CellTemplate',{},[El('DataTemplate',dt,[El('TextBlock',tb,inner)])])])
unnamed=[0]
def inner(e):
    """Inside a template or a style, where code cannot reach an element by name."""
    while e.parentNode.nodeType==e.ELEMENT_NODE:
        e=e.parentNode
        if e.tagName in('ControlTemplate','DataTemplate','Style') or e.tagName.endswith('.Resources'): return True
    return False
def conv(e,intemplate=False):
    tag={'Grid.LayoutTransform':'c:Grid.LayoutTransform'}.get(e.tagName,e.tagName); hk=e.getAttribute('x:Name') or tag
    if tag=='DataTemplate' and e.getAttribute('x:Key') in ROWS: hk=e.getAttribute('x:Key')
    if tag=='TextBlock' and 'FilterPlaceholder' in e.getAttribute('Text'): hand['filter hint']+=1; return None
    if hk in HAND_EL: hand['lines in '+hk]+=HAND_EL[hk].count('\n') or 1; return HAND_EL[hk]
    if tag=='Style': return style(e)
    if tag=='DataGridTextColumn': return textcolumn(e)
    if tag=='ControlTemplate':
        tm,st=template(e)
        if e.getAttribute('x:Key'): tm.a['x:Key']=e.getAttribute('x:Key'); late[tm.a['x:Key']]=st
        return tm
    auto['elements']+=1
    a={}
    for k,v in e.attributes.items():
        if k in EVENTS and not e.getAttribute('x:Name') and e.parentNode.nodeType==e.ELEMENT_NODE:
            if inner(e): dropped['event on an unnamed element']+=1; continue
            if 'x:Name' not in a: unnamed[0]+=1; a['x:Name']=f'Unnamed{unnamed[0]}'
            events.append((a['x:Name'],k,v)); auto['events']+=1; continue
        if k in EVENTS: events.append((e.getAttribute('x:Name') or 'this',k,v)); auto['events']+=1; continue
        r=attr(tag,k,v)
        if r: a[r[0]]=r[1]
    used=re.match(r'\{StaticResource (\w+)\}',e.getAttribute('Style'))
    if used and used.group(1) in WATCH: a.update(WATCH[used.group(1)])
    if used and used.group(1)=='PickerRowContent': a.pop('Theme')   # an empty style
    if tag=='Popup':
        if a.get('Placement')=='Bottom': a['Placement']='BottomEdgeAlignedLeft'
        # WPF lines up the card, not the shadow room around it.
    if tag=='Line': a={'StartPoint':a.pop('X1')+','+a.pop('Y1'),'EndPoint':a.pop('X2')+','+a.pop('Y2'),'StrokeThickness':'1',**a}
    if 'RenderTransform' in a or any(k.tagName.endswith('.RenderTransform') for k in kids(e)): a.setdefault('RenderTransformOrigin','0%,0%')
    if tag=='ItemsPresenter':
        if 'x:Name' not in a: a.setdefault('Name','PART_ItemsPresenter')
        a.setdefault('ItemsPanel','{TemplateBinding ItemsPanel}')
    if hk=='ResizeGripDots': a['Cursor']='BottomRightCorner'
    outer=rowtype[0]
    if hk in ROWS: rowtype[0]=ROWS[hk]
    if e.getAttribute('ItemsSource') in ROWS: rowtype[0]=ROWS[e.getAttribute('ItemsSource')]
    ch=[]; own=tag.split('.')[0].replace('a11y:Glyph','TextBlock')
    for k in kids(e):
        n=k.tagName
        if n=='Thumb' and 'HeaderGripper' in k.getAttribute('x:Name'): dropped['header gripper (built in)']+=1; continue
        if n in('DataGrid.Template','DataGrid.Resources','ListBox.Resources','ContentPresenter.Resources','Canvas.Resources','WindowChrome.WindowChrome'): dropped[n]+=1; continue
        if n.endswith('.ItemContainerStyle'):
            th=style(kids(k)[0],key='inline')
            # The list makes the container, so what its triggers watch is bound by the theme itself.
            watch={'c:Wpf.On' if t.getAttribute('Value')=='True' else 'c:Wpf.Switch':t.getAttribute('Binding') for t in kids(k)[0].getElementsByTagName('DataTrigger')}
            th.ch[:0]=[El('Setter',{'Property':p,'Value':b}) for p,b in watch.items()]
            if watch: th.a['x:CompileBindings']='False'
            ch.append(El(own+'.ItemContainerTheme',{},[th])); continue
        if n.endswith('.Template'):
            # A part whose own template asks for its Tag: the class has to be set on the part.
            itself='{Binding Tag, RelativeSource={RelativeSource Self}}'
            if e.getAttribute('Tag') and any(c.getAttribute('Binding')==itself and c.getAttribute('Value')=='True' for t in k.getElementsByTagName('DataTrigger') for c in conditions(t)): a.setdefault('c:Wpf.On',itself)
            tm,st=template(kids(k)[0],own); ch.append(El(n,{},[tm])); ch.append(El(own+'.Styles',{},st)); continue
        if n.endswith('.Style') and kids(k)[0].tagName=='Style':
            s=kids(k)[0]
            # One attached binding per thing the triggers watch, rather than one per value they compare.
            for t in s.getElementsByTagName('DataTrigger'):
                a['c:Wpf.On' if t.getAttribute('Value')=='True' else 'c:Wpf.Switch']=t.getAttribute('Binding').replace('Binding IsMouseOver','Binding IsPointerOver')
            # A trigger can only win over the style's own setter, so nothing local moves.
            ch.append(El(own+'.Theme',{},[style(s,key='inline')])); continue
        if n.endswith('.ColumnHeaderStyle'): ch.append(El('DataGrid.ColumnHeaderTheme',{},[style(kids(k)[0],key='inline')])); continue
        if n.endswith('.ToolTip'): ch.append(El('ToolTip.Tip',{},[conv(x) for x in kids(k)])); continue
        if n.endswith('.Background') and kids(k) and kids(k)[0].tagName=='ImageBrush': a['Background']='{DynamicResource GrainTileBrush}'; auto['elements']+=1; continue
        r=conv(k,intemplate)
        if r: ch.append(r)
    if a.pop('ContentSource',None)=='Header': a['Content']='{TemplateBinding Header}'; a['ContentTemplate']='{TemplateBinding HeaderTemplate}'
    if tag=='ContentPresenter' and intemplate:
        a.setdefault('Content','{TemplateBinding Content}'); a.setdefault('ContentTemplate','{TemplateBinding ContentTemplate}')
    if tag=='a11y:Glyph': a['AutomationProperties.AccessibilityView']='Raw'
    if tag=='DataTemplate': a.pop('DataType',None); a.setdefault('x:DataType',rowtype[0])
    rowtype[0]=outer
    if a.get('x:Name')=='ServicesGrid': a['x:CompileBindings']='False'
    if a.get('x:Name')=='SidebarRailStack': tag='c:ScaledStack'   # its icons shrink to the room they have
    if a.get('x:Name')=='TabStrip': a['ClipToBounds']='False'   # the open tab's foot curves out past the last tab; WPF does not cut a list at its own edge
    if a.get('x:Name') in('TabStripBorder','ToolbarRowBorder'):   # what is in it grows with the app's size, see ScaledBody
        inside=[c for c in ch if not(isinstance(c,El) and c.tag.startswith('Border.'))]
        ch=[c for c in ch if c not in inside]+[El('c:ScaledBody',{},inside)]
    if tag=='DataGrid': tag='c:SharedDataGrid'
    if tag=='TextBox': tag='c:TextBox'
    if tag=='TextBlock' and a.get('TextWrapping')=='WrapWithOverflow': tag='c:WholeWordText'
    if tag=='Hyperlink': return El('InlineUIContainer',{},[El('c:Hyperlink',a,ch,val(text(e)) if not ch else '')])
    if tag.startswith('DataGrid.'): pass
    return El(TYPES.get(tag,tag),a,ch,val(text(e)) if not ch else '')
ROWS={'HistoryList':'svc:ScanHistoryEntry','LocationsList':'local:LocationRow','WatchCardTemplate':'controls:WatchCard','{Binding Checks}':'controls:CheckRow','{Binding Events}':'controls:CardEvent','PlacesList':'controls:PickerPlace','FileList':'controls:PickerEntry','RowTemplate':'controls:PickerEntry','IconTemplate':'controls:PickerEntry','DetailsTemplate':'controls:PickerEntry','RecentsList':'x:String','PageList':'vm:PageThumbnailVm'}
# ---- What had to be written by hand -----------------------------------------------------------
HAND_STYLE={
'FooterZoomCombo':'''<Style Selector="^[IsEditable=True] /template/ ContentPresenter#ContentSite"><Setter Property="IsVisible" Value="False"/></Style>
<Style Selector="^ /template/ TextBox#PART_EditableTextBox"><Setter Property="IsHitTestVisible" Value="False"/><Setter Property="Focusable" Value="False"/></Style>
''',   # the level is picked or stepped, never typed
'DarkComboBox':'''<Style Selector="^[IsEditable=True] /template/ ContentPresenter#ContentSite"><Setter Property="IsVisible" Value="False"/></Style>
''',
'BareButton':'''<Style Selector="^ /template/ Border#ink"><Setter Property="IsVisible" Value="False"/></Style>
''',
'DarkDataGridRow':'''<Style Selector="^:selected /template/ Rectangle#BackgroundRectangle, ^:pointerover /template/ Rectangle#BackgroundRectangle"><Setter Property="IsVisible" Value="False"/></Style>
''',
'DarkTextBox':'''<Setter Property="c:Wpf.Compact" Value="{DynamicResource UseDialogCaption}"/>
<Style Selector="^[(c|Wpf.Compact)=True]">
<Style Selector="^[AcceptsReturn=False] /template/ c|Grid#InputRoot"><Setter Property="MinHeight" Value="{DynamicResource CompactInputMinHeight}"/></Style>
<Style Selector="^[AcceptsReturn=False] /template/ ScrollViewer#PART_ScrollViewer"><Setter Property="Margin" Value="{DynamicResource CompactInputPadding}"/><Setter Property="VerticalAlignment" Value="Center"/></Style>
</Style>
''',
}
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
# A slider's moving part: the toolkit names its halves and needs its range handed over.
'PART_Track':'''<Track Name="PART_Track" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" Value="{TemplateBinding Value, Mode=TwoWay}" Orientation="{TemplateBinding Orientation}" IsDirectionReversed="{TemplateBinding IsDirectionReversed}">
<Track.DecreaseButton><RepeatButton Name="PART_DecreaseButton" Theme="{DynamicResource DarkSliderRepeat}"/></Track.DecreaseButton>
<Track.IncreaseButton><RepeatButton Name="PART_IncreaseButton" Theme="{DynamicResource DarkSliderRepeat}"/></Track.IncreaseButton>
<Thumb Theme="{DynamicResource DarkSliderThumb}"/>
</Track>
''',
'PART_EditableTextBox':'''<TextBox Name="PART_EditableTextBox" Grid.Column="0" Margin="5,0,0,0" Padding="0" MinHeight="0" Background="Transparent" BorderThickness="0" Foreground="{DynamicResource TextBrush}" FontFamily="{DynamicResource UiFont}" FontSize="11" VerticalAlignment="Center" IsVisible="{TemplateBinding IsEditable}" Text="{TemplateBinding Text, Mode=TwoWay}" SelectionBrush="{DynamicResource TextSelectionBrush}" SelectionForegroundBrush="{DynamicResource TextSelectionTextBrush}" c:Wpf.SelectionOpacity="{DynamicResource TextSelectionOpacity}" CaretBrush="{DynamicResource PrimaryBrush}"/>
<!-- The edit box is hidden, not gone, on Windows, and its line and padding set the height of a combo with no height of its own. -->
<TextBlock Text=" " Margin="0,3" Width="0" FontFamily="{DynamicResource UiFont}" FontSize="11" Opacity="0" IsHitTestVisible="False" AutomationProperties.AccessibilityView="Raw"/>
''',
'FolderTreeCtl':'''<TreeView x:Name="FolderTreeCtl" IsVisible="False"/>
''',
'GridSplitter':'',
# A bookmark's title, in the ticker that cuts it short and scrolls it on hover in a top or bottom sidebar (Controls/HoverTicker.cs).
'HeaderTicker':'''<local:HoverTicker Name="HeaderTicker" Grid.Column="1" HoverSource="{Binding #Bd}" HorizontalAlignment="Left" VerticalAlignment="Center">
<ContentPresenter Name="PART_Header" Margin="{TemplateBinding Padding}" Content="{TemplateBinding Header}" ContentTemplate="{TemplateBinding HeaderTemplate}" HorizontalAlignment="Left" VerticalAlignment="Center"/>
</local:HoverTicker>
''',
'ToggleButton':'',   # the toolkit's combo opens itself
'HintText':'''<TextBlock Name="HintText" Text="{TemplateBinding PlaceholderText}" Margin="{TemplateBinding Padding}" Padding="2,0" IsHitTestVisible="False" FontStyle="Italic" Foreground="{DynamicResource DimTextBrush}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}" IsVisible="{TemplateBinding Text, Converter={x:Static StringConverters.IsNullOrEmpty}}"/>
''',
}
def load(p):
    raw=open(os.path.join(SRC,p),encoding='utf-8-sig').read()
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
    s=s.replace('Effect="{DynamicResource PaneShadowEffect}"','local:EdgeShadow.From="{DynamicResource PaneShadowEffect}"')   # see EdgeShadow.cs
    s=re.sub(r'(x:Key="BareScrollViewer".*?<ControlTemplate><Grid)(?= ColumnDefinitions)',r'\1 Background="{TemplateBinding Background}"',s,count=1,flags=re.S)   # the page view's own template has one, and the gray around a page takes clicks
    p=os.path.join(OUT,p); os.makedirs(os.path.dirname(p),exist_ok=True); open(p,'w',encoding='utf-8').write(s)
def dictionary(p,keys=None,dest=None):
    ch=[]
    root=load(p)
    # A combo's edit field shows itself here (HAND_EL and HAND_STYLE), so the trigger that does it on Windows stays behind.
    for t in list(root.getElementsByTagName('Trigger')):
        if t.getAttribute('Property')=='IsEditable': t.parentNode.removeChild(t)
    if p in('App.xaml','Shell/MainWindow.xaml'):
        for n in root.getElementsByTagName('*'):   # the toolkit looks for a tree row's children by this name
            for a in('x:Name','TargetName'):
                if n.getAttribute(a)=='ItemsHost': n.setAttribute(a,'PART_ItemsPresenter')
        while kids(root)[0].tagName in('Application.Resources','Window.Resources','ResourceDictionary'): root=kids(root)[0]
    for k in kids(root):
        key=k.getAttribute('x:Key') or k.getAttribute('TargetType')
        if 'SystemColors.' in key: dropped['Windows system color']+=1; continue
        if keys is not None and key not in keys: continue
        ch.append(conv(k))
    extra=''
    if p=='Controls/Controls.xaml': extra=''.join(open(os.path.join(SRC,'Linux','Kit',f+'.axaml.txt')).read() for f in('ScrollBar','Menus')); hand['lines in ScrollBar and Menus']+=extra.count('\n')
    tail=open(os.path.join(SRC,'Linux','Kit','Scrolling.axaml.txt')).read() if extra else ''; hand['lines in Scrolling']+=tail.count('\n')
    write(dest or p.replace('.xaml','.axaml'),f'<ResourceDictionary {HEAD}>\n'+extra+''.join(c if isinstance(c,str) else c.out(1) for c in ch)+tail+'</ResourceDictionary>\n')
    return len(ch)
if __name__=='__main__':
    import glob
    OUT=sys.argv[1] if len(sys.argv)>1 else OUT
    stats={}
    def run(name,f):
        for c in(auto,dropped,hand): c.clear()
        f(); stats[name]=(dict(auto),dict(dropped),dict(hand))
    def files(pattern): return [os.path.relpath(p,SRC).replace(os.sep,'/') for p in glob.glob(SRC+'/'+pattern,recursive=True)]
    themes,strings=files('Themes/**/*.xaml'),files('Strings/*.xaml')
    run('themes (%d files)'%len(themes),lambda:[dictionary(p) for p in themes])
    run('languages (%d files)'%len(strings),lambda:[dictionary(p) for p in strings])
    write('ShippedLanguages.cs','// Generated from the Strings folder by wpf2ava.py.\nnamespace KillerPDF.Services;\ninternal static class ShippedLanguages\n{\n    private static readonly HashSet<string> Own = ['+', '.join('"%s"'%os.path.basename(p)[:-5] for p in strings)+'];\n    internal static bool Ships(string? file) => file is null || Own.Contains(file);\n}\n')
    # The app's own controls, each brought in when something on screen uses it.
    run('Controls.xaml (used part)',lambda:dictionary('Controls/Controls.xaml',{'WordmarkFont','WordmarkAccentFont','BrandSansFont','PrimaryButton','OutlineButton','BareButton','SurfaceButton','SurfaceToggle','DarkTextBox','TextBox','ComboBox','ComboBoxItem','DarkComboItem','DarkComboBox','MenuGlyph','MenuIcon','CardMenu','CardQuickButton','CardSwatch','CardSegment','CardToggle','MenuRowButton','CardSlot','CardLabel','ThinSlider','CardCaptionWidth','FlyoutCard','FlyoutGrain','Card','ChromeButton','OverlayCloseButton','CheckBox','RadioButton','ThemeCheck','DangerRed','WarningAmber','InfoBlue','ScrollCueBase','ScrollTopCue','ScrollBottomCueBrush','ScrollBottomCue','ScrollLeftCueBrush','ScrollLeftCue','ScrollRightCue'}))
    run('MainWindow.xaml (used part)',lambda:dictionary('Shell/MainWindow.xaml',{'ToolbarButton','ToolbarButtonAccent','ToolbarSplitMain','ToolbarSplitMainAccent','ComparisonBarButton','ComparisonCloseButton','OverflowMenuButton','DangerCloseButton','FooterNavButton','FooterOverflowButton','FooterModeButton','FooterZoomComboItem','FooterZoomCombo','AccentDot','ThemeRadio','ThemeCheck','ToolbarButtonDanger','ToolbarToggleButton','DarkButton','TabCloseButton','TabNewButton','FormFieldTextBox','FormFieldListBoxItem','PageListBox','ListBoxItem','SidebarTabBtn','RailChevronBtn','RailPanelBtn','DocumentToolRowBtn','PanelMenuItem','OutlineTreeStyle','OutlineExpander','OutlineItemStyle'},'AppStyles.axaml'))
    run('App.xaml (used part)',lambda:dictionary('App.xaml',{'PaneBevelOverlay','DarkSliderRepeat','DarkSliderThumb','DarkSlider'},'AppShared.axaml'))
    def hook(e,owner=''):
        n,k,v=e
        if k in('Drop','DragOver','DragLeave'): return '        %s%s.AddHandler(Avalonia.Input.DragDrop.%sEvent, %s);\n'%(owner,n,k,v)
        return '        %s%s.%s += %s;\n'%(owner,n,k,v)
    def tab(t):
        """The tab's template, as a control of its own plus the list of triggers that restyle it."""
        events.clear(); nm=names(t,{}); body,trig=kids(t); P={'Margin':'Avalonia.Layout.Layoutable','Padding':'Avalonia.Controls.Decorator','Opacity':'Avalonia.Visual','MaxWidth':'Avalonia.Layout.Layoutable','Foreground':'TextBlock','local:ThemeMotif.Part':'ThemeMotif','local:ThemeMotif.BaseBrush':'ThemeMotif','Visibility':'KillerFamily.Compat.Wpf'}
        els={}
        def find(e):
            if e.getAttribute('x:Name'): els[e.getAttribute('x:Name')]=e
            for k in kids(e): find(k)
        find(body)
        def prop(n,p):
            short=p.split('.')[-1]
            return (P.get(p) or ('RetroTabBorder' if short in('FlareLeft','FlareRight','PageEdgeLeft','JoinsPage') else 'Border'))+'.'+short+'Property'
        def value(p,v):
            m=re.match(r'\{DynamicResource (\w+)\}$',v)
            if m: return 'new TemplateTriggers.Res("%s")'%m.group(1)
            short=p.split('.')[-1]
            if short in('Margin','Padding','BorderThickness'): return 'new Thickness(%s)'%v
            if short=='CornerRadius': return 'new CornerRadius(%s)'%v
            if short=='Visibility': return 'Visibility.'+v
            if short in('FlareLeft','FlareRight','PageEdgeLeft','JoinsPage'): return v.lower()
            if short in('Opacity','MaxWidth'): return v+'d'
            if short=='Part': return 'MotifPart.'+v
            if short=='BaseBrush': return '"%s"'%v
            if short=='Background' and v=='Transparent': return 'Brushes.Transparent'
            raise SystemExit('wpf2ava: no rule for the tab value %s=%s'%(p,v))
        def cond(c):
            m=re.match(r'\{Binding (\w+)(?:, ElementName=(\w+))?\}$',c.getAttribute('Binding')); own=m.group(2)
            return ('' if c.getAttribute('Value')=='True' else '!')+((own+'.'+m.group(1).replace('IsMouseOver','IsPointerOver')) if own else 'item.'+m.group(1))
        rest={}; whens=[]
        for tr in kids(trig):
            conds=[tr] if tr.tagName=='DataTrigger' else [c for g in kids(tr) if g.tagName.endswith('.Conditions') for c in kids(g)]
            if any('HighContrastResources' in c.getAttribute('Binding') for c in conds): dropped['Windows contrast theme trigger']+=1; continue
            sets=[]
            for s in kids(tr):
                if s.tagName!='Setter': continue
                n,p,v=s.getAttribute('TargetName'),s.getAttribute('Property'),s.getAttribute('Value')
                if p=='Effect': dropped['effect a tab never had']+=1; continue
                sets.append('new TemplateTriggers.Set(%s, %s, %s)'%(n,prop(n,p),value(p,v)))
                a=els[n].getAttribute(p) if els[n].hasAttribute(p) else None
                rest[n,p]='new TemplateTriggers.Set(%s, %s, %s)'%(n,prop(n,p),'TemplateTriggers.Unset' if a is None and p!='Visibility' else value(p,a or 'Visible'))
            whens.append('            new(() => %s, %s)'%(' && '.join(map(cond,conds)),', '.join(sets))); auto['triggers']+=1
        out=conv(body)
        # The open tab's foot curves out past the tab's own sides too, and this toolkit cuts a UserControl at its edge. 98SE has no
        # curve and keeps the cut: UseDialogCaption is on only there.
        write('Controls/Viewer/ViewerTab.axaml',f'<c:UserControl {HEAD} x:Class="KillerPDF.Controls.ViewerTab" x:CompileBindings="False" ClipToBounds="{{DynamicResource UseDialogCaption}}">\n'+out.out(1)+'</c:UserControl>\n')
        write('Controls/Viewer/ViewerTab.Events.cs','// Generated from PdfViewer.xaml by wpf2ava.py.\nnamespace KillerPDF.Controls;\npublic partial class ViewerTab : UserControl\n{\n    public ViewerTab() => InitializeComponent(true);\n    internal void Follow(PdfViewer.DocumentSession item)\n    {\n        DataContext = item;\n        var triggers = new TemplateTriggers(this, item,\n            [\n                '+',\n                '.join(rest.values())+'\n            ],\n'+',\n'.join(whens)+');\n        tabBd.PropertyChanged += (_, e) => { if (e.Property == IsPointerOverProperty || e.Property == RetroTabBorder.RetroBottomEdgesProperty) triggers.Apply(); };\n    }\n}\n')
        clicks=re.findall(r'x:Name="(\w+)"[^>]*? Click="(\w+)"',open(os.path.join(OUT,'Controls/Viewer/ViewerTab.axaml'),encoding='utf-8').read())
        path=os.path.join(OUT,'Controls/Viewer/ViewerTab.axaml'); txt=re.sub(r' Click="\w+"','',open(path,encoding='utf-8').read()); open(path,'w',encoding='utf-8').write(txt)
        return '    private ViewerTab MakeTab(DocumentSession item)\n    {\n        var tab = new ViewerTab();\n        tab.Follow(item);\n'+''.join(hook(x,'tab.') for x in events)+''.join(hook((n,'Click',h),'tab.') for n,h in clicks)+'        return tab;\n    }\n'
    def viewer():
        unnamed[0]=0
        e=load('Controls/Viewer/PdfViewer.xaml')
        made=tab(kids(e.getElementsByTagName('ItemsControl.ItemTemplate')[0])[0])
        events.clear()
        for k in list(e.getElementsByTagName('ItemsControl.ItemTemplate'))+list(e.getElementsByTagName('ScrollViewer.Template'))+list(e.getElementsByTagName('Border.ContextMenu')):
            k.parentNode.removeChild(k)
        body=conv(e).out()
        # The vertical bar covers the corner, the same layout as the Windows template.
        body=body.replace('<ScrollViewer x:Name="PagePreviewPanel"','<ScrollViewer Theme="{StaticResource BareScrollViewer}" Focusable="True" FocusAdorner="{x:Null}" x:Name="PagePreviewPanel"')
        body=body.replace('<UserControl','<c:UserControl '+HEAD,1).replace('</UserControl>','</c:UserControl>')
        write('Controls/Viewer/PdfViewer.axaml',body)
        write('Controls/Viewer/PdfViewer.Events.cs','// Generated from PdfViewer.xaml by wpf2ava.py.\nnamespace KillerPDF.Controls;\npublic partial class PdfViewer\n{\n    private void InitializeComponent()\n    {\n        InitializeComponent(true);\n        TabStrip.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<DocumentSession>((item, _) => item == null ? null : MakeTab(item));\n'+''.join(map(hook,events))+'    }\n'+made+'}\n')
    def sidebar():
        """The window's sidebar, as a control of its own, with the rail buttons whose panels are here. The window keeps
        the handlers, so it gets the parts under their own names and hooks them up."""
        unnamed[0]=0; events.clear(); root=load('Shell/MainWindow.xaml')
        e=next(g for g in root.getElementsByTagName('Grid') if g.getAttribute('x:Name')=='SidebarOuterGrid')
        wired={'SplitPaneRailBtn_Click','ShortcutHelp_Click','LangButton_Click','SettingsButton_Click','ThemeButton_Click','DocInfo_Click','SidebarToggle_Click','SidebarPagesTab_Click','SidebarOutlinesTab_Click','SidebarCommentsTab_Click','SidebarAttachmentsTab_Click','SidebarLayersTab_Click','SidebarSignaturesTab_Click','SidebarDocumentToolsTab_Click','SidebarPanelEdit_Click','OutlineExpandCollapseAll_Click','PageJumpBox_KeyDown','PageJumpBox_GotFocus','PageList_SelectionChanged','OutlineScroll_PreviewMouseWheel','OutlineTree_PreviewMouseRightButtonDown','OutlineTree_PreviewMouseLeftButtonDown','OutlineTree_PreviewKeyDown','SidebarGrip_DragStarted','SidebarGrip_DragCompleted','SidebarGrip_DragDelta'}
        parts=[]; hooks=[]
        for n in list(e.getElementsByTagName('*')):
            name=n.getAttribute('x:Name')
            if n.tagName=='DataTemplate.Triggers': dropped['thumbnail trigger']+=1; n.parentNode.removeChild(n)
        for n in e.getElementsByTagName('*'):
            name=n.getAttribute('x:Name')
            if n.tagName=='GradientStop' and name: n.removeAttribute('x:Name'); continue
            for k in EVENTS|{'Click','KeyDown','GotFocus','SelectionChanged','DragStarted','AllowDrop'}:
                if not n.hasAttribute(k): continue
                if n.getAttribute(k) in wired: hooks.append((name,k,n.getAttribute(k)))
                n.removeAttribute(k)
            if n.tagName=='Button' and n.hasAttribute('ToolTip'): n.setAttribute('AutomationProperties.Name',n.getAttribute('ToolTip'))
            if name=='OutlineTree':   # the panel around it scrolls; given endless width, the toolkit's grid widens the indent column by each title
                for k in('Horizontal','Vertical'): n.setAttribute(f'ScrollViewer.{k}ScrollBarVisibility','Disabled')
            glyph={'':'','':''}.get(n.getAttribute('Content'))   # the icon font has these two drawings under other names
            if glyph: n.setAttribute('Content',glyph)
            if name=='ThumbBorder': n.setAttribute('Visibility','{Binding Thumbnail, Converter={x:Static ObjectConverters.IsNotNull}}')   # no empty white sheet before the picture is there
            if name and not inner(n) and not n.tagName.endswith('Definition'): parts.append((TYPES.get(n.tagName,n.tagName).split(':')[-1],name))
        body=conv(e).out(1).replace('<c:Image ','<c:Image RenderOptions.BitmapInterpolationMode="HighQuality" ')
        # The page number's color follows its row: a style on the list, where a binding would look for the row before it has one.
        on=' c:Wpf.On="{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}"'
        if body.count(on)!=1 or body.count('<ListBox.ItemTemplate>')!=1: raise SystemExit('wpf2ava: the page list is not as expected')
        body=body.replace(on,'').replace('<ListBox.ItemTemplate>','<ListBox.Styles><Style Selector="ListBoxItem:selected TextBlock"><Setter Property="Foreground" Value="{DynamicResource SelectionFg}"/></Style></ListBox.Styles>\n<ListBox.ItemTemplate>')
        write('Shell/Sidebar.axaml',f'<c:UserControl {HEAD} xmlns:vm="using:KillerPDF" x:Class="KillerPDF.Shell.Sidebar">\n'+body+'</c:UserControl>\n')
        write('Shell/Sidebar.Parts.cs','// Generated from MainWindow.xaml by wpf2ava.py.\nnamespace KillerPDF.Shell;\npublic partial class Sidebar : UserControl { public Sidebar() => InitializeComponent(true); }\npublic sealed partial class MainWindow\n{\n    private readonly Sidebar _sidebar = new();\n'+''.join(f'    internal {"Avalonia.Controls.Shapes.Rectangle" if t=="Rectangle" else t} {n} => _sidebar.{n};\n' for t,n in parts)+'    private void WireSidebar()\n    {\n'+''.join(f'        {n}.{k} += (s, e) => {{ if (s is {{ }} from) {h}(from, e); }};\n' for n,k,h in hooks)+'    }\n}\n')
    run('MainWindow.xaml sidebar',sidebar)
    def bar(name,root,holds=None,styles=(),tag='Border'):
        """The toolbar, the footer or the two document panes, whole, as a control of its own. Every handler stays the window's, under its
        Windows name. The window's frame comes the same way: its grid keeps the parts in holds, and the window puts the other rows in."""
        unnamed[0]=0; events.clear(); page=load('Shell/MainWindow.xaml')
        e=next(g for g in page.getElementsByTagName(tag) if g.getAttribute('x:Name')==root)
        for k in('Grid.Row','Grid.RowSpan','Grid.Column','Panel.ZIndex'):
            if e.hasAttribute(k): e.removeAttribute(k)
        # The sidebar's code sets the panes' margin. A theme's own would replace it here, at the start and at every theme change.
        if root=='ContentPane': e.removeAttribute('Margin')
        if holds:
            grid=next(g for g in e.getElementsByTagName('Grid') if g.getAttribute('x:Name')=='RootGrid'); grid.removeAttribute('Opacity')   # Windows fades it in
            for k in kids(grid):
                if k.getAttribute('x:Name') not in holds and k.tagName!='Grid.RowDefinitions': grid.removeChild(k)
            for k in kids(grid.parentNode):   # the sheets over the window come in with their own features
                if k.getAttribute('x:Name') and k is not grid: grid.parentNode.removeChild(k)
            for b in e.getElementsByTagName('Button'):   # the code needs a name for what it hooks up
                if not b.getAttribute('x:Name'): b.setAttribute('x:Name',b.getAttribute('Click').split('_')[0])
        # The window's own version of a style, where the shared dialogs have another under the same name.
        own_styles=''.join(x if isinstance(x,str) else x.out(2) for x in (conv(s) for s in page.getElementsByTagName('Style') if s.getAttribute('x:Key') in styles))
        parts=[]; hooks=[]
        for n in [e]+list(e.getElementsByTagName('*')):
            if n.tagName=='Button' and n.hasAttribute('Click') and not n.hasAttribute('x:Name') and not inner(n): n.setAttribute('x:Name',n.getAttribute('Click').split('_')[0])
            own=n.getAttribute('x:Name')
            if n.tagName=='ImageBrush' and own: n.removeAttribute('x:Name'); continue
            for k in sorted(EVENTS|{'Click','SelectionChanged','Checked','SizeChanged','ScrollChanged','PortableClick','ButtonBase.Click'}):
                if not n.hasAttribute(k): continue
                h=n.getAttribute(k); n.removeAttribute(k)
                if k=='Checked': hooks.append(f'{own}.IsCheckedChanged += (s, e) => {{ if ({own}.IsChecked == true) {h}(s!, e); }};')
                elif k=='ButtonBase.Click': hooks.append(f'{own}.AddHandler(Button.ClickEvent, {h});')
                elif k=='MouseRightButtonUp' and h.endswith('_Click'): hooks.append(f'{own}.{k} += (s, e) => {h}(s!, e);')   # the button beside it opens the same menu
                else: hooks.append(f'{own}.{k} += (s, e) => {{ if (s is {{ }} from) {h}(from, e); }};')
            if n.tagName=='Button' and n.hasAttribute('ToolTip') and not n.hasAttribute('AutomationProperties.Name'): n.setAttribute('AutomationProperties.Name',n.getAttribute('ToolTip'))
            if own and not inner(n) and not n.tagName.endswith('Definition'): parts.append((TYPES.get(n.tagName,n.tagName).split(':')[-1],own))
        body=conv(e).out(1)
        if holds:   # this toolkit sets the caption's tall line higher than WPF does
            if body.count('<TranslateTransform Y="-5"/>')!=1: raise SystemExit('wpf2ava: the wordmark in the title bar is not as expected')
            body=body.replace('<TranslateTransform Y="-5"/>','<TranslateTransform Y="0"/>')
        if name=='DocumentPanes':   # a style for every text in the comparison bar also reaches its tooltips here, so the bar hands its color down instead
            body,n=re.subn(r'(<c:Grid HorizontalAlignment="Center" MaxWidth="[^"]*")>\s*<Grid\.Resources>\s*<ControlTheme x:Key="\{x:Type TextBlock\}" TargetType="TextBlock">\s*<Setter Property="Foreground" Value="(\{DynamicResource ComparisonBarForegroundBrush\})"/>\s*</ControlTheme>\s*</Grid\.Resources>',r'\1 TextElement.Foreground="\2">',body)
            if n!=1: raise SystemExit('wpf2ava: the comparison bar is not as expected')
        if own_styles: body='  <c:UserControl.Resources>\n'+own_styles+'  </c:UserControl.Resources>\n'+body
        write(f'Shell/{name}.axaml',f'<c:UserControl {HEAD} x:Class="KillerPDF.Shell.{name}">\n'+body+'</c:UserControl>\n')
        field='_'+name[0].lower()+name[1:]
        write(f'Shell/{name}.Parts.cs',f'// Generated from MainWindow.xaml by wpf2ava.py.\nusing AppIcon = KillerPDF.Controls.AppIcon;\nusing FooterCorner = KillerFamily.Controls.FooterCorner;\nusing PdfViewer = KillerPDF.Controls.PdfViewer;\nnamespace KillerPDF.Shell;\npublic partial class {name}: UserControl {{ public {name}() => InitializeComponent(true); }}\npublic sealed partial class MainWindow\n{{\n    private readonly {name} {field} = new();\n'+''.join(f'    internal {t} {n} => {field}.{n};\n' for t,n in parts)+f'    private void Wire{name}()\n    {{\n'+''.join(f'        {h}\n' for h in hooks)+'    }\n}\n')
    def sheet(name,root,tag='Grid'):
        """A card over the whole window, as a control of its own. The window takes the sheet out of it and lays it over everything."""
        unnamed[0]=0; events.clear(); page=load('Shell/MainWindow.xaml')
        e=next(g for g in page.getElementsByTagName(tag) if g.getAttribute('x:Name')==root); e.removeAttribute('Grid.RowSpan')
        parts=[]; hooks=[]; named=0
        for n in [e]+list(e.getElementsByTagName('*')):
            if n.tagName=='ImageBrush' and n.hasAttribute('x:Name'): n.removeAttribute('x:Name'); continue
            found=[k for k in sorted(EVENTS|{'Click','SizeChanged','RequestNavigate'}) if n.hasAttribute(k)]
            if found and not n.hasAttribute('x:Name'): named+=1; n.setAttribute('x:Name',f'{root}Part{named}')
            own=n.getAttribute('x:Name')
            for k in found: hooks.append(f'{own}.{k} += (s, e) => {{ if (s is {{ }} from) {n.getAttribute(k)}(from, e); }};'); n.removeAttribute(k)
            if n.tagName=='Button' and n.getAttribute('Content')=='{DynamicResource AboutCloseGlyph}': n.setAttribute('AutomationProperties.Name','{DynamicResource Str_DocumentTools_Close}')
            if own and not inner(n) and not n.tagName.endswith('Definition'): parts.append((TYPES.get(n.tagName,n.tagName).split(':')[-1],own))
        write(f'Shell/{name}.axaml',f'<c:UserControl {HEAD} x:Class="KillerPDF.Shell.{name}">\n'+conv(e).out(1)+'</c:UserControl>\n')
        field='_'+name[0].lower()+name[1:]
        write(f'Shell/{name}.Parts.cs',f'// Generated from MainWindow.xaml by wpf2ava.py.\nusing AppIcon = KillerPDF.Controls.AppIcon;\nusing TabDragPreview = KillerPDF.Controls.TabDragPreview;\nnamespace KillerPDF.Shell;\npublic partial class {name} : UserControl {{ public {name}() => InitializeComponent(true); }}\npublic sealed partial class MainWindow\n{{\n    private readonly {name} {field} = new();\n'+''.join(f'    internal {t} {n} => {field}.{n};\n' for t,n in parts)+f'    private void Wire{name}()\n    {{\n        {field}.Content = null;\n'+''.join(f'        {h}\n' for h in hooks)+'    }\n}\n')
    run('MainWindow.xaml shortcuts',lambda:sheet('ShortcutsSheet','ShortcutsOverlay'))
    run('MainWindow.xaml About',lambda:sheet('AboutSheet','AboutOverlay'))
    run("MainWindow.xaml What's new",lambda:sheet('WhatsNewSheet','WhatsNewOverlay'))
    run('MainWindow.xaml toolbar',lambda:bar('ToolbarRow','ToolbarRowBorder'))
    run('MainWindow.xaml footer',lambda:bar('FooterRow','FooterBorder'))
    run('MainWindow.xaml document panes',lambda:bar('DocumentPanes','ContentPane',tag='Grid'))
    run('MainWindow.xaml tab drag layer',lambda:sheet('TabDragSheet','DragLayer','Canvas'))
    run('MainWindow.xaml frame and title bar',lambda:bar('WindowFrame','RootBorder',{'TitleBarBorder','FooterGrip'},{'ChromeButton','PageNavigationButton','ChromeCloseButton'}))
    run('PdfViewer.xaml',viewer)
    def picker():
        """The family's file picker, by the kit's own translator, with the shared styles only it uses."""
        import importlib.util
        spec=importlib.util.spec_from_file_location('kit',os.path.join(SRC,'Linux','Kit','wpf2ava.py')); kit=importlib.util.module_from_spec(spec); spec.loader.exec_module(kit); kit.OUT=OUT
        keys={'DialogPickerTextBox','PickerPlaceRow','PickerRow','PickerName','PickerMeta','PickerViewBtn','PickerColBtn','RowTemplate','IconTemplate','DetailsTemplate','PanelStack','PanelListCols','PanelIconGrid'}
        styles=[kit.conv(k) for k in kit.kids(kit.load('Controls/Controls.xaml')) if k.getAttribute('x:Key') in keys]
        kit.write('Controls/Picker.axaml',f'<ResourceDictionary {kit.HEAD}>\n'+''.join(s if isinstance(s,str) else s.out(1) for s in styles)+'</ResourceDictionary>\n')
        for name in('FileDialog','ConfirmDialog'):
            kit.dialog('Controls/'+name)
            # This toolkit centers the caption's tall line higher than WPF does; this puts it on the line the other windows' captions have.
            path=os.path.join(OUT,'Controls',name+'.axaml'); txt=open(path,encoding='utf-8').read()
            if txt.count('<TranslateTransform Y="-5"/>')!=1: raise SystemExit('wpf2ava: the caption of '+name+' is not as expected')
            open(path,'w',encoding='utf-8').write(txt.replace('<TranslateTransform Y="-5"/>','<TranslateTransform Y="-2"/>'))
        for mine,theirs in((auto,kit.auto),(dropped,kit.dropped),(hand,kit.hand)): mine.update(theirs)
    run('FileDialog.xaml',picker)
    for k,v in stats.items(): print(k,'\n  translated',v[0],'\n  dropped',v[1],'\n  by hand',v[2])
