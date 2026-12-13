"""Draws KillerIcons.ttf: the icons the app uses, at Segoe MDL2 Assets' code points, since that font is Windows-only."""
import math
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
U=2048
def poly(p,pts,hole=False):
    area=sum(a[0]*b[1]-b[0]*a[1] for a,b in zip(pts,pts[1:]+pts[:1]))
    if (area>0)!=hole: pts=pts[::-1]
    p.moveTo(tuple(map(round,pts[0]))); [p.lineTo(tuple(map(round,q))) for q in pts[1:]]; p.closePath()
def stroke(p,a,b,w=128):
    dx,dy=b[0]-a[0],b[1]-a[1]; l=math.hypot(dx,dy); nx,ny=-dy/l*w/2,dx/l*w/2; ex,ey=dx/l*w/2,dy/l*w/2
    poly(p,[(a[0]+nx-ex,a[1]+ny-ey),(b[0]+nx+ex,b[1]+ny+ey),(b[0]-nx+ex,b[1]-ny+ey),(a[0]-nx-ex,a[1]-ny-ey)])
def line(p,*pts,w=128): [stroke(p,a,b,w) for a,b in zip(pts,pts[1:])]
def circ(cx,cy,r,a0=0,a1=360,n=48,ry=None): return [(cx+r*math.cos(math.radians(a0+(a1-a0)*i/n)),cy+(ry or r)*math.sin(math.radians(a0+(a1-a0)*i/n))) for i in range(n+(a1-a0!=360))]
def ring(p,cx,cy,r,w=128,ry=None): poly(p,circ(cx,cy,r,ry=ry)); poly(p,circ(cx,cy,r-w,ry=(ry-w if ry else None)),True)
def arc(p,cx,cy,r,a0,a1,w=128): poly(p,circ(cx,cy,r,a0,a1)+circ(cx,cy,r-w,a1,a0))
def rect(p,x0,y0,x1,y1,hole=False): poly(p,[(x0,y0),(x1,y0),(x1,y1),(x0,y1)],hole)
def box(p,x0,y0,x1,y1,w=128): rect(p,x0,y0,x1,y1); rect(p,x0+w,y0+w,x1-w,y1-w,True)
def down(p): line(p,(300,1320),(1024,600),(1748,1320))
def right(p): line(p,(700,1748),(1424,1024),(700,300))
def left(p): line(p,(1348,1748),(624,1024),(1348,300))
def funnel(p):
    poly(p,[(192,1792),(1856,1792),(1856,1600),(1216,860),(1216,320),(832,128),(832,860),(192,1600)])
    poly(p,[(330,1664),(1718,1664),(1718,1650),(1088,920),(1088,400),(960,336),(960,920),(330,1650)],True)
def pin(p): poly(p,circ(1024,1216,640,-25,205)+[(1024,64)]); poly(p,circ(1024,1216,512,-25,205)+[(1024,290)],True); ring(p,1024,1216,230,120)
def export(p): stroke(p,(1024,1900),(1024,480)); line(p,(560,920),(1024,460),(1488,920)); rect(p,384,64,1664,192)
def wifi(p):
    for r in (1500,1060,620): arc(p,1024,300,r,45,135)
    poly(p,circ(1024,300,170))
def ether(p): box(p,192,640,1856,1728); rect(p,960,256,1088,640); rect(p,576,192,1472,320)
def gear(p):
    pts=[]
    for k in range(8):
        for d,r in((-14,900),(14,900),(18,700),(27,700)): a=math.radians(k*45+d); pts.append((1024+r*math.cos(a),960+r*math.sin(a)))
    poly(p,pts); poly(p,circ(1024,960,330),True)
def check(p): line(p,(260,1000),(760,500),(1788,1528),w=150)
def close(p): stroke(p,(300,300),(1748,1748),110); stroke(p,(300,1748),(1748,300),110)
def minimize(p): rect(p,256,969,1792,1079)
def maximize(p): box(p,256,256,1792,1792,110)
def restore(p): box(p,256,256,1480,1480,110); rect(p,568,1682,1792,1792); rect(p,1682,568,1792,1792); rect(p,568,1480,678,1792); rect(p,1480,568,1792,678)
def history(p): arc(p,1060,1000,800,-150,150); line(p,(1060,1480),(1060,960),(1440,960)); line(p,(130,1480),(368,1400),(440,1640))
def importing(p): stroke(p,(1024,1900),(1024,800)); line(p,(600,1180),(1024,760),(1448,1180)); rect(p,192,192,320,900); rect(p,1728,192,1856,900); rect(p,192,192,1856,320)
def chart(p): rect(p,192,192,320,1856); rect(p,192,192,1856,320); line(p,(480,700),(860,1180),(1220,860),(1740,1560))
def language(p): line(p,(150,300),(560,1500),(970,300)); stroke(p,(300,700),(820,700)); stroke(p,(1130,1500),(1930,1500)); stroke(p,(1530,1740),(1530,1500)); line(p,(1800,1440),(1500,900),(1120,600)); line(p,(1270,1300),(1560,860),(1930,600))
def palette(p):
    poly(p,circ(1024,1024,860,-60,270)+[(1000,420),(1180,560),(1330,480)]); 
    for x,y in((600,1000),(780,1400),(1230,1480),(1530,1130)): poly(p,circ(x,y,130),True)
def up_(p): stroke(p,(1024,160),(1024,1800)); line(p,(440,1260),(1024,1840),(1608,1260))
def down_(p): stroke(p,(1024,1888),(1024,248)); line(p,(440,788),(1024,208),(1608,788))
def prompt(p): box(p,128,256,1920,1792); line(p,(440,1360),(800,1040),(440,720)); rect(p,960,600,1500,728)
def devices(p): box(p,128,640,1500,1728); rect(p,480,256,1100,384); rect(p,700,384,828,640); rect(p,1380,192,1920,1280); rect(p,1508,320,1792,1152,True)
def pulse(p): line(p,(100,1000),(560,1000),(800,1640),(1180,380),(1430,1000),(1948,1000))
def listing(p):
    for y in(1560,1024,488): rect(p,192,y-90,372,y+90); rect(p,600,y-64,1856,y+64)
def dock(p,x): box(p,128,320,1920,1728); rect(p,x,320,x+560,1728)
def home(p): line(p,(150,1000),(1024,1800),(1898,1000)); line(p,(420,1180),(420,256),(1628,256),(1628,1180)); box(p,830,256,1218,900,110)
def office(p):
    box(p,384,192,1664,1856)
    for x in(680,1140): [rect(p,x,y,x+228,y+190) for y in(1400,1020,640)]
def shop(p): box(p,256,192,1792,1340); arc(p,1024,1300,470,0,180)
def school(p): poly(p,[(64,1280),(1024,1760),(1984,1280),(1024,800)]); poly(p,[(340,1280),(1024,1620),(1708,1280),(1024,940)],True); line(p,(480,1040),(480,560),(1024,300),(1568,560),(1568,1040)); rect(p,1850,560,1960,1280)
def network(p): box(p,640,1280,1408,1856); box(p,128,192,832,704); box(p,1216,192,1920,704); rect(p,960,960,1088,1280); rect(p,416,920,1632,1040); rect(p,416,704,544,1000); rect(p,1504,704,1632,1000)
def cloud(p):
    poly(p,circ(560,820,400,90,270)+circ(1500,780,360,-90,60)+circ(1020,1150,520,20,150)); poly(p,circ(560,820,280,90,270)+circ(1500,780,240,-90,60)+circ(1020,1150,400,20,150),True)
def add(p): rect(p,960,256,1088,1792); rect(p,256,960,960,1088); rect(p,1088,960,1792,1088)
def globe(p): ring(p,1024,1024,860); ring(p,1024,1024,400,110,ry=860); rect(p,200,960,1848,1088)
G={0xE70D:down,0xE71C:funnel,0xE707:pin,0xE896:export,0xE701:wifi,0xE839:ether,0xE713:gear,0xE73E:check,0xE76B:left,0xE76C:right,0xE8BB:close,0xE921:minimize,0xE922:maximize,0xE923:restore,
 0xE81C:history,0xE8B5:importing,0xE9D2:chart,0xF2B7:language,0xE790:palette,0xE74A:up_,0xE74B:down_,0xE756:prompt,0xE772:devices,0xE9D9:pulse,0xE8FD:listing,0xE90C:lambda p:dock(p,128),0xE90D:lambda p:dock(p,1360),
 0xE80F:home,0xE821:office,0xE719:shop,0xE7BE:school,0xE968:network,0xE753:cloud,0xE710:add,0xE774:globe}
# The terminal prompt's arrow and branch. The terminal squeezes them to one character's width, so both are drawn wide.
G[0xE0B0]=lambda p:poly(p,[(0,1901),(2048,709),(0,-483)])
def branch(p): stroke(p,(560,1500),(560,0),220); line(p,(1500,1250),(1500,900),(560,420),w=200); [ring(p,x,y,270,150,ry=170) for x,y in((560,1560),(560,-40),(1500,1330))]
G[0xE0A0]=branch
# ---- Cards, menus, the picker and the map ----
def chevup(p): line(p,(300,728),(1024,1448),(1748,728))
def menu3(p): [rect(p,192,y-60,1856,y+60) for y in(1500,1024,548)]
def tower(p): stroke(p,(1024,1180),(560,160)); stroke(p,(1024,1180),(1488,160)); rect(p,740,520,1308,640); poly(p,circ(1024,1300,150)); [arc(p,1024,1300,r,a-45,a+45,110) for r in(440,720) for a in(0,180)]
def note(p): poly(p,[(320,1792),(1728,1792),(1728,720),(1264,256),(320,256)]); poly(p,[(448,1664),(1600,1664),(1600,800),(1184,800),(1184,384),(448,384)],True)
def pencil(p): poly(p,[(230,230),(330,660),(1440,1770),(1770,1440),(660,330)]); poly(p,[(400,400),(450,600),(1200,1350),(1350,1200),(600,450)],True)
def video(p): box(p,128,512,1344,1536); poly(p,[(1408,1120),(1920,1440),(1920,608),(1408,928)])
def pinned(p,off=False):
    poly(p,[(620,1856),(1428,1856),(1428,1728),(1320,1664),(1360,1120),(1620,900),(1620,760),(428,760),(428,900),(688,1120),(728,1664),(620,1728)]); rect(p,960,128,1088,760)
    if off: stroke(p,(240,1800),(1800,240),150)
def square(p): box(p,352,352,1696,1696)
def link(p):
    for s in(1,-1): f=lambda x,y:(1024+s*(x-1024),1024+s*(y-1024)); line(p,f(1180,1330),f(1420,1570),f(1660,1570),f(1800,1430),f(1800,1190),f(1400,790),f(1160,790),f(1020,930),w=130)
def lens(p): ring(p,1220,1220,600,130); stroke(p,(790,790),(250,250),170)
def zoomin(p): lens(p); rect(p,960,1160,1480,1280); rect(p,1160,960,1280,1480)
def fwd(p): stroke(p,(160,1024),(1800,1024)); line(p,(1260,1608),(1840,1024),(1260,440))
def back(p): stroke(p,(1888,1024),(248,1024)); line(p,(788,1608),(208,1024),(788,440))
def refresh(p): arc(p,1024,1024,780,60,370); line(p,(1790,1640),(1790,1130),(1290,1130))
def tabs(p): box(p,128,320,1920,1480); box(p,128,1352,900,1780)
def minus(p): rect(p,256,960,1792,1088)
def checks(p): line(p,(160,1480),(360,1280),(740,1700),w=120); line(p,(160,760),(360,560),(740,980),w=120); rect(p,960,1400,1856,1520); rect(p,960,680,1856,800)
def resize(p): stroke(p,(460,460),(1588,1588)); line(p,(300,900),(300,300),(900,300)); line(p,(1148,1748),(1748,1748),(1748,1148))
def printer(p): box(p,480,1280,1568,1856); poly(p,[(128,1344),(1920,1344),(1920,512),(128,512)]); rect(p,256,640,1792,1216,True); box(p,480,192,1568,880); rect(p,1400,1030,1560,1130)
def bin_(p): rect(p,256,1520,1792,1640); box(p,760,1520,1288,1856,110); poly(p,[(400,1580),(1648,1580),(1540,160),(508,160)]); poly(p,[(530,1470),(1518,1470),(1425,280),(623,280)],True); rect(p,850,460,950,1300); rect(p,1098,460,1198,1300)
def save(p): poly(p,[(224,1824),(1560,1824),(1824,1560),(1824,224),(224,224)]); poly(p,[(344,1704),(1510,1704),(1704,1510),(1704,344),(344,344)],True); box(p,560,1180,1380,1764,110); box(p,520,284,1528,860,110)
def person(p): ring(p,1024,1380,440,120); arc(p,1024,160,820,0,180,120); rect(p,204,160,324,200); rect(p,1724,160,1844,200)
def paste(p): box(p,320,192,1728,1728); rect(p,700,1500,1348,1860); rect(p,620,1080,1428,1180); rect(p,620,760,1428,860); rect(p,620,440,1200,540)
def play(p): ring(p,1024,1024,860,120); poly(p,[(800,1420),(1440,1024),(800,628)])
def calendar(p): box(p,192,192,1856,1664); rect(p,192,1300,1856,1420); rect(p,560,1500,680,1856); rect(p,1368,1500,1488,1856); [rect(p,x,y,x+170,y+170) for x in(520,940,1360) for y in(900,500)]
def grow(p): box(p,192,192,1100,1100); line(p,(1240,1856),(1856,1856),(1856,1240)); stroke(p,(1240,1240),(1800,1800))
def curve(p): arc(p,700,1024,560,90,270) ; arc(p,1348,1024,560,-90,90); rect(p,700,1456,1400,1584); rect(p,640,464,1348,592)
def sCurve(p): arc(p,704,1340,384,90,270); arc(p,1344,700,384,-90,90); rect(p,704,956,1344,1084); rect(p,704,1596,1800,1724); rect(p,248,316,1344,444)
def rotate(p): arc(p,1024,960,760,120,420); line(p,(500,1860),(640,1620),(400,1500))
def eye(p,slash=False):
    poly(p,[(80,1024),(400,1400),(1024,1620),(1648,1400),(1968,1024),(1648,648),(1024,428),(400,648)]); poly(p,[(240,1024),(480,1300),(1024,1495),(1568,1300),(1808,1024),(1568,748),(1024,553),(480,748)],True); poly(p,circ(1024,1024,300))
    if slash: stroke(p,(330,330),(1718,1718),130)
def move(p):
    stroke(p,(1024,300),(1024,1748)); stroke(p,(300,1024),(1748,1024))
    for a in range(4):
        r=lambda x,y,a=a:[(x,y),(-y,x),(-x,-y),(y,-x)][a]; q=[r(-230,600),r(0,850),r(230,600)]; line(p,*[(1024+x,1024+y) for x,y in q])
def power(p): arc(p,1024,920,760,125,415); rect(p,960,960,1088,1860)
def monitor(p): box(p,128,560,1920,1728); rect(p,960,300,1088,560); rect(p,560,200,1488,328)
def tv(p): box(p,128,480,1920,1728); rect(p,500,240,1548,360)
def tiles9(p): [box(p,x,y,x+440,y+440,100) for x in(180,804,1428) for y in(180,804,1428)]
def layers(p):
    poly(p,[(1024,1860),(1920,1400),(1024,940),(128,1400)]); poly(p,[(1024,1720),(1640,1400),(1024,1080),(408,1400)],True)
    for y in(1040,680): line(p,(170,y),(1024,y-440),(1878,y),w=110)
def eraser(p): close(p)
def page(p): poly(p,[(384,1888),(1230,1888),(1664,1454),(1664,160),(384,160)]); poly(p,[(504,1768),(1130,1768),(1130,1354),(1544,1354),(1544,280),(504,280)],True); rect(p,680,960,1368,1060); rect(p,680,640,1368,740)
def newwin(p): line(p,(900,1600),(256,1600),(256,192),(1664,192),(1664,860)); line(p,(1180,1840),(1840,1840),(1840,1180)); stroke(p,(860,860),(1780,1780))
def columns(p): box(p,160,256,1888,1792); rect(p,680,256,780,1792); rect(p,1268,256,1368,1792); rect(p,160,1380,1888,1480)
def rename(p): box(p,128,640,1920,1408); rect(p,1180,256,1300,1792); rect(p,1040,1700,1440,1820); rect(p,1040,228,1440,348); rect(p,360,940,900,1100)
def film(p): box(p,128,384,1920,1664); poly(p,[(820,1400),(1400,1024),(820,648)]); [rect(p,x,y,x+130,y+110) for x in(300,1618) for y in(1390,969,548)]
def selectall(p): [rect(p,x,y,x+150,y+150) for x in(192,616,1282,1706) for y in(192,1706)]; [rect(p,x,y,x+150,y+150) for x in(192,1706) for y in(616,1282)]; rect(p,560,560,1488,1488)
def folder(p): poly(p,[(128,1664),(800,1664),(1000,1460),(1920,1460),(1920,320),(128,320)]); poly(p,[(248,1544),(750,1544),(950,1340),(1800,1340),(1800,440),(248,440)],True)
def cut(p): ring(p,520,460,290,110); ring(p,1528,460,290,110); stroke(p,(660,690),(1460,1860)); stroke(p,(1388,690),(588,1860))
def copy(p): box(p,700,192,1760,1400); line(p,(700,620),(288,620),(288,1800),(1300,1800),(1300,1400),w=120)
def sort(p): stroke(p,(600,220),(600,1800)); line(p,(240,1440),(600,1810),(960,1440),w=120); stroke(p,(1448,1828),(1448,248)); line(p,(1088,608),(1448,238),(1808,608),w=120)
def nas(p): box(p,256,192,1792,1856); rect(p,256,960,1792,1088); [poly(p,circ(1480,y,90)) for y in(1470,580)]; rect(p,500,1410,1100,1530); rect(p,500,520,1100,640)
def letter(p,x,y,s,w=130): line(p,(x,y),(x+s*.5,y+s*1.25),(x+s,y),w=w); stroke(p,(x+s*.2,y+s*.42),(x+s*.8,y+s*.42),w*.85)
def font(p): letter(p,200,360,1000); letter(p,1260,360,580,110)
def fontsize(p): letter(p,160,360,1050); line(p,(1400,1300),(1640,1540),(1880,1300),w=100); line(p,(1400,760),(1640,520),(1880,760),w=100)
def phone(p): box(p,512,128,1536,1920); rect(p,880,270,1168,370)
def tag(p): poly(p,[(1040,1880),(1880,1880),(1880,1040),(960,120),(120,960)]); poly(p,[(1090,1755),(1755,1755),(1755,1090),(960,295),(295,960)],True); poly(p,circ(1460,1460,140))
def library(p): [box(p,x,256,x+340,1792,110) for x in(192,620)]; poly(p,[(1180,1740),(1500,1820),(1880,300),(1560,220)]); poly(p,[(1300,1650),(1430,1680),(1760,390),(1630,360)],True)
def newfolder(p): folder(p); rect(p,960,600,1080,1180); rect(p,730,830,1310,950)
def group(p): ring(p,700,1340,340,110); arc(p,700,300,600,0,180,110); ring(p,1440,1420,260,100); arc(p,1440,420,480,10,110,100)
def picture(p): box(p,128,320,1920,1728); line(p,(250,600),(760,1120),(1100,780),(1360,1040),(1800,600),w=110); poly(p,circ(1440,1360,130))
def code(p): line(p,(620,1560),(100,1024),(620,488)); line(p,(1428,1560),(1948,1024),(1428,488)); stroke(p,(860,340),(1188,1708),110)
def info(p): ring(p,1024,1024,860,120); rect(p,954,520,1094,1180); poly(p,circ(1024,1420,100))
def radial(p):
    poly(p,circ(1024,1024,230))
    for a in range(0,360,60): x,y=math.cos(math.radians(a)),math.sin(math.radians(a)); stroke(p,(1024+x*230,1024+y*230),(1024+x*640,1024+y*640),80); poly(p,circ(1024+x*760,1024+y*760,150))
def router(p): box(p,128,320,1920,860); poly(p,circ(440,590,80)); poly(p,circ(700,590,80)); rect(p,1380,860,1490,1300); [arc(p,1435,1300,r,45,135,100) for r in(300,560)]
def desktop(p): box(p,128,640,1300,1728); rect(p,420,320,1010,440); rect(p,660,440,780,640); box(p,1440,320,1920,1728,110); rect(p,1560,1440,1800,1530)
def width(p): rect(p,160,320,280,1728); rect(p,1768,320,1888,1728); stroke(p,(480,1024),(1568,1024)); line(p,(760,1340),(440,1024),(760,708)); line(p,(1288,1340),(1608,1024),(1288,708))
def chip(p): box(p,448,448,1600,1600); [rect(p,x,y,x+100,y+260) for x in(640,974,1308) for y in(188,1600)]; [rect(p,x,y,x+260,y+100) for y in(640,974,1308) for x in(188,1600)]; box(p,760,760,1288,1288,100)
def unknown(p): ring(p,1024,1024,860,120); arc(p,1024,1240,300,-60,190,130); rect(p,960,720,1088,1010); poly(p,circ(1024,540,95))
def report(p): page(p); rect(p,680,400,1368,500)
def shield(p): poly(p,[(1024,1920),(1780,1640),(1740,880),(1400,380),(1024,128),(648,380),(308,880),(268,1640)]); poly(p,[(1024,1785),(1655,1550),(1620,920),(1320,470),(1024,270),(728,470),(428,920),(393,1550)],True)
def dot(p): poly(p,circ(1024,1024,700))
def tilesbig(p): [rect(p,x,y,x+700,y+700) for x in(240,1108) for y in(240,1108)]
def hidden(p): eye(p,True)
def server(p): box(p,480,128,1568,1920); [rect(p,700,y,1348,y+100) for y in(1560,1300)]; poly(p,circ(1024,480,110))
def tree(p):
    box(p,760,1400,1288,1860,110); rect(p,970,1000,1078,1400); rect(p,330,940,1718,1050)
    for x in(120,790,1460): rect(p,x+218,650,x+326,1000); box(p,x,220,x+468,650,110)
def grid4(p): [box(p,x,y,x+660,y+660,120) for x in(240,1148) for y in(240,1148)]
def ringnodes(p): ring(p,1024,1024,640,90); [poly(p,circ(1024+640*math.cos(math.radians(a)),1024+640*math.sin(math.radians(a)),190)) for a in range(30,390,60)]
def apple(p): poly(p,circ(760,900,560,60,300)+circ(1288,900,560,-120,120)); poly(p,[(1040,1500),(1080,1760),(1340,1900),(1300,1640)])
G2={0xE12B:globe,0xE700:menu3,0xE704:tower,0xE70B:note,0xE70E:chevup,0xE70F:pencil,0xE714:video,0xE718:pinned,0xE71A:square,0xE71B:link,0xE71E:zoomin,0xE721:lens,0xE72A:fwd,0xE72B:back,0xE72C:refresh,0xE737:tabs,0xE738:minus,
 0xE73A:checks,0xE743:resize,0xE749:printer,0xE74D:bin_,0xE74E:save,0xE77A:lambda p:pinned(p,True),0xE77B:person,0xE77F:paste,0xE786:play,0xE787:calendar,0xE799:grow,0xE7A7:sCurve,0xE7AD:rotate,0xE7B3:lambda p:(eye(p),poly(p,circ(1024,1024,170),True)),0xE7C2:move,0xE7E8:power,
 0xE7F4:monitor,0xE7F8:tv,0xE80A:tiles9,0xE81E:layers,0xE890:lambda p:eye(p),0xE894:eraser,0xE8A5:page,0xE8A7:newwin,0xE8A9:columns,0xE8AC:rename,0xE8B2:film,0xE8B3:selectall,0xE8B7:folder,0xE8C6:cut,0xE8C8:copy,0xE8CB:sort,0xE8CE:nas,
 0xE8D2:font,0xE8E9:fontsize,0xE8EA:phone,0xE8EC:tag,0xE8F1:library,0xE8F4:newfolder,0xE902:group,0xE90E:lambda p:(box(p,128,320,1920,1728),rect(p,128,1168,1920,1728)),0xE91B:picture,0xE943:code,0xE946:info,0xE95A:radial,0xE965:router,
 0xE977:desktop,0xE9A6:width,0xE9A9:chip,0xE9CE:unknown,0xE9F9:report,0xEA18:shield,0xEA3B:dot,0xEB9F:picture,0xECA5:tilesbig,0xED1A:hidden,0xEDA2:server,0xEDE1:export,0xF003:tree,0xF0E2:grid4,0xF16A:ringnodes}
G.update(G2)
# Marlett's four triangles, at its own characters: left, right, up, down.
G.update({0x33:lambda p:poly(p,[(1312,1536),(800,1024),(1312,512)]),0x34:lambda p:poly(p,[(736,1536),(1248,1024),(736,512)]),0x35:lambda p:poly(p,[(512,736),(1024,1248),(1536,736)]),0x36:lambda p:poly(p,[(512,1312),(1024,800),(1536,1312)])})
fb=FontBuilder(U,isTTF=True); order=['.notdef']+['u%X'%c for c in G]; fb.setupGlyphOrder(order); fb.setupCharacterMap({c:'u%X'%c for c in G})
gl={'.notdef':TTGlyphPen(None).glyph()}
for c,f in G.items(): p=TTGlyphPen(None); f(p); gl['u%X'%c]=p.glyph()
fb.setupGlyf(gl); fb.setupHorizontalMetrics({g:(U,getattr(gl[g],'xMin',0)) for g in order}); fb.setupHorizontalHeader(ascent=2048,descent=0)
fb.setupNameTable({'familyName':'Killer Icons','styleName':'Regular'}); fb.setupOS2(sTypoAscender=2048,sTypoDescender=0,usWinAscent=2048,usWinDescent=0); fb.setupPost(); fb.save('KillerIcons.ttf')
