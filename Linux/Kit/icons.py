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
def cancel(p): stroke(p,(300,300),(1748,1748),110); stroke(p,(300,1748),(1748,300),110)
# The title bar's marks fill the whole square with lines a tenth of it wide, so in the size title bars use (10) each line is one whole pixel.
def close(p): stroke(p,(145,145),(1903,1903),205); stroke(p,(145,1903),(1903,145),205)
def minimize(p): rect(p,0,1024,2048,1229)
def maximize(p): box(p,0,0,2048,2048,205)
def restore(p): box(p,0,0,1638,1638,205); rect(p,410,1843,2048,2048); rect(p,1843,410,2048,1843); rect(p,410,1638,615,1843); rect(p,1638,410,1843,615)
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
def more(p): [poly(p,circ(x,1024,120)) for x in(320,1024,1728)]
def lock(p,open_=False):
    box(p,352,128,1696,1152); arc(p,1024,1400,440,0,150 if open_ else 180); rect(p,584,1150,712,1400,) if not open_ else None; rect(p,1336,1150,1464,1400)
def star(p):
    f=lambda R,r:[(1024+(R if i%2==0 else r)*math.cos(math.radians(90+36*i)),960+(R if i%2==0 else r)*math.sin(math.radians(90+36*i))) for i in range(10)]
    poly(p,f(960,390)); poly(p,f(690,290),True)
def sheet(p): poly(p,[(320,1920),(1180,1920),(1728,1372),(1728,128),(320,128)]); poly(p,[(448,1792),(1060,1792),(1060,1252),(1600,1252),(1600,256),(448,256)],True); poly(p,[(1180,1740),(1548,1372),(1180,1372)],True)
def admin(p): line(p,(820,700),(192,700),(192,1664),(1792,1664),(1792,1400)); poly(p,[(1400,1250),(1860,1080),(1840,600),(1640,280),(1400,128),(1160,280),(960,600),(940,1080)]); poly(p,[(1400,1115),(1735,990),(1715,620),(1560,375),(1400,270),(1240,375),(1085,620),(1065,990)],True)
def wide(p): box(p,96,448,1952,1664)
def clock(p): ring(p,1024,1024,920); line(p,(1024,1560),(1024,960),(1400,960))
def opened(p): box(p,420,256,1700,1856); poly(p,[(420,1856),(960,1400),(960,64),(420,400)]); poly(p,[(540,1600),(840,1340),(840,290),(540,470)],True)
def preview(p): box(p,96,320,1952,1728); box(p,352,1180,1696,1470,110); rect(p,352,880,960,990); rect(p,352,540,960,650); box(p,1200,540,1696,990,110)
def lines(p,rows):
    for x,y in rows: rect(p,x,y-60,1920,y+60)
    for y in(rows[0][1],rows[-1][1]): rect(p,128,y-60,248,y+60)
def month(p): box(p,96,192,1952,1728); rect(p,96,1350,1952,1470); rect(p,480,1560,600,1920); rect(p,1448,1560,1568,1920)
def day(p): month(p); rect(p,420,1100,1628,1210); box(p,420,420,1628,980,110)
def week(p): month(p); [rect(p,x,460,x+110,1180) for x in(440,790,1150,1500)]
def today(p): line(p,(700,256),(160,256),(160,1664),(1888,1664),(1888,256),(1348,256)); rect(p,96,1350,1952,1470); rect(p,480,1560,600,1920); rect(p,1448,1560,1568,1920); box(p,860,900,1188,1228,110); stroke(p,(1024,64),(1024,700),120); line(p,(760,480),(1024,740),(1288,480),w=120)
def key(p): ring(p,700,1340,600); poly(p,circ(560,1500,120)); line(p,(1130,920),(1880,230),(1880,160),(1500,160),(1500,420),(1250,420),(1250,660),(1010,660),(1010,830),w=110)
def arrowin(p,x): stroke(p,(x,64),(x,800),120); line(p,(x-270,560),(x,830),(x+270,560),w=120)
def openlocal(p): line(p,(330,1000),(330,1856),(1650,1856),(1650,700)); line(p,(720,192),(1500,192)); box(p,1460,192,1740,900,100); arrowin(p,330)
def openfile(p): line(p,(1180,192),(300,192),(300,1856),(1150,1856),(1640,1366),(1640,960)); line(p,(1150,1856),(1150,1366),(1640,1366),w=110); arrowin(p,1660)
def repeat(p): arc(p,760,1024,700,95,235); line(p,(740,1660),(1500,1660)); arc(p,1288,1024,700,-85,55); line(p,(1308,388),(548,388)); line(p,(1230,1930),(1520,1660),(1230,1390),w=120); line(p,(818,658),(528,388),(818,118),w=120)
def stopwatch(p): ring(p,1024,900,800); line(p,(1024,1340),(1024,840),(1340,840)); rect(p,700,1840,1348,1960); rect(p,964,1660,1084,1880); stroke(p,(1540,1500),(1760,1720),120)
G={0xE70D:down,0xE711:cancel,0xE712:more,0xE72E:lock,0xE785:lambda p:lock(p,True),0xE734:star,0xE7C3:sheet,0xE7EF:admin,0xE7FB:wide,0xE823:clock,0xE838:opened,0xE8A1:preview,0xE8BF:day,0xE8C0:week,0xE8D1:today,
 0xE8A4:lambda p:lines(p,[(448,1640),(960,1230),(1440,820),(448,410)]),0xE8BC:lambda p:lines(p,[(448,1700),(448,1330),(448,700),(448,330)]),0xE8D7:key,0xE8DA:openlocal,0xE8E5:openfile,0xE8EE:repeat,0xE916:stopwatch,0xE97E:lambda p:letter(p,380,200,1288,130),0xE71C:funnel,0xE707:pin,0xE896:export,0xE701:wifi,0xE839:ether,0xE713:gear,0xE73E:check,0xE76B:left,0xE76C:right,0xE8BB:close,0xE921:minimize,0xE922:maximize,0xE923:restore,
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
def clear(p): cancel(p)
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
 0xE7F4:monitor,0xE7F8:tv,0xE80A:tiles9,0xE81E:layers,0xE890:lambda p:eye(p),0xE894:clear,0xE8A5:page,0xE8A7:newwin,0xE8A9:columns,0xE8AC:rename,0xE8B2:film,0xE8B3:selectall,0xE8B7:folder,0xE8C6:cut,0xE8C8:copy,0xE8CB:sort,0xE8CE:nas,
 0xE8D2:font,0xE8E9:fontsize,0xE8EA:phone,0xE8EC:tag,0xE8F1:library,0xE8F4:newfolder,0xE902:group,0xE90E:lambda p:(box(p,128,320,1920,1728),rect(p,128,320,1920,880)),0xE91B:picture,0xE943:code,0xE946:info,0xE95A:radial,0xE965:router,
 0xE977:desktop,0xE9A6:width,0xE9A9:chip,0xE9CE:unknown,0xE9F9:report,0xEA18:shield,0xEA3B:dot,0xEB9F:picture,0xECA5:tilesbig,0xED1A:hidden,0xEDA2:server,0xEDE1:export,0xF003:tree,0xF0E2:grid4,0xF16A:ringnodes}
G.update(G2)
def barIn(p): rect(p,1780,540,1908,1508); stroke(p,(1560,1024),(230,1024)); line(p,(620,1440),(200,1024),(620,608))
def barOut(p): rect(p,140,540,268,1508); stroke(p,(488,1024),(1818,1024)); line(p,(1428,1440),(1848,1024),(1428,608))
def grid22(p): box(p,240,240,1808,1808); rect(p,960,240,1088,1808); rect(p,240,960,960,1088); rect(p,1088,960,1808,1088)
def undo(p): line(p,(420,1850),(420,1150),(1120,1150)); stroke(p,(440,1170),(760,1500)); arc(p,1150,1110,600,-45,130); stroke(p,(1530,730),(900,130))
G.update({0xE8B5:barIn,0xEDE1:barOut,0xE8A9:grid22,0xE7A7:undo,0xE8FD:lambda p:[(rect(p,128,y-60,248,y+60),rect(p,448,y-60,1920,y+60)) for y in(1640,1230,820,410)]})
# The sidebar's icons are outlines. Cell (column, row) of the 16 by 16 grid is 128 units.
def cell(p,x,y,w=1,h=1): rect(p,x*128,2048-(y+h)*128,(x+w)*128,2048-y*128)
def calendar16(p):
    box(p,0,128,2048,1792); cell(p,1,4,14); [cell(p,x,1,1,2) for x in(3,12)]
    [cell(p,x,y) for y,xs in((7,(6,9,12)),(9,(3,6,9,12)),(11,(3,6,9,12)),(13,(3,6,9))) for x in xs]
def gearline(p):
    def teeth(tip,root,a,b): return [(1024+r*math.cos(math.radians(k*45+22.5+d)),1024+r*math.sin(math.radians(k*45+22.5+d))) for k in range(8) for d,r in((-b,root),(-a,tip),(a,tip),(b,root))]
    poly(p,teeth(1037,760,11.54,19.8)); poly(p,teeth(911,649,7.1,14.15),True); ring(p,1024,1024,376,112)
def paletteline(p):
    poly(p,circ(1024,1024,960,190,-98)+[(790,200),(790,640),(640,800),(200,800)]); poly(p,circ(1024,1024,832,186,-96)+[(918,240),(918,690),(700,928)],True)
    [poly(p,circ(x,y,115)) for x,y in((576,1216),(960,1472),(1472,1344),(1600,832),(1344,448))]
def languages(p):
    arc(p,640,1408,620,-12,192,110); stroke(p,(60,1408),(1220,1408),100); stroke(p,(140,1720),(1140,1720),90); stroke(p,(640,1980),(640,1100),100)
    for s in(-1,1): line(p,(640,1980),(640+s*290,1700),(640+s*290,1180),w=90)
    line(p,(130,30),(480,880),(830,30),w=120); stroke(p,(270,300),(690,300),110)
    stroke(p,(1480,1330),(1480,1180),120); line(p,(960,900),(960,1110),(1990,1110),(1990,900),w=110)
    stroke(p,(1180,820),(1790,820),110); line(p,(1790,820),(1480,640),(1480,60),(1280,60),w=120); stroke(p,(940,440),(2010,440),110)
G.update({0xE787:calendar16,0xE713:gearline,0xE790:paletteline,0xF2B7:languages})
# Marlett's four triangles, at its own characters: left, right, up, down.
G.update({0x33:lambda p:poly(p,[(1312,1536),(800,1024),(1312,512)]),0x34:lambda p:poly(p,[(736,1536),(1248,1024),(736,512)]),0x35:lambda p:poly(p,[(512,736),(1024,1248),(1536,736)]),0x36:lambda p:poly(p,[(512,1312),(1024,800),(1536,1312)])})
# KillerShot's capture, editor and library icons.
def camera(p): box(p,128,320,1920,1600); rect(p,640,1600,1408,1792); ring(p,1024,960,420,120)
def bars3(p,ws=(1792,1792,1792)): [rect(p,128,y-64,128+w,y+64) for y,w in zip((1560,1024,488),ws)]
def savedlist(p): bars3(p,(1100,1100,1792)); poly(p,[(1600,1900),(1680,1690),(1900,1690),(1720,1560),(1790,1340),(1600,1470),(1410,1340),(1480,1560),(1300,1690),(1520,1690)])
def corners(p,a=128,b=704,c=1920,w=128):
    for x0,x1 in((a,b),(c-(b-a),c)):
        for y0,y1 in((a,b),(c-(b-a),c)):
            rect(p,x0,y0 if y0==a else c-w,x1,y0+w if y0==a else c); rect(p,x0 if x0==a else c-w,y0,x0+w if x0==a else c,y1)
def keyboard(p): box(p,64,448,1984,1600); [rect(p,x,y,x+160,y+160) for x in(320,620,920,1220,1520) for y in(1180,880)]; rect(p,560,620,1488,740)
def pause(p): rect(p,512,256,832,1792); rect(p,1216,256,1536,1792)
def playtri(p): poly(p,[(448,1856),(1728,1024),(448,192)])
def crop(p): line(p,(512,2000),(512,512),(2000,512)); line(p,(48,1536),(1536,1536),(1536,48))
def flip(p): rect(p,960,128,1088,1920); poly(p,[(832,1600),(832,448),(128,448)]); poly(p,[(1216,1600),(1216,448),(1920,448)]); poly(p,[(1344,1260),(1344,690),(1690,690)],True)
def moveto(p): G[0xE8B7](p); line(p,(820,940),(1280,940)); line(p,(1100,1180),(1340,940),(1100,700))
def labelunder(p): box(p,512,768,1536,1792); rect(p,384,256,1664,400)
def labelbeside(p): box(p,128,512,1152,1536); rect(p,1344,960,1920,1088)
def pdf(p): G[0xE8A5](p); rect(p,640,700,1408,830); rect(p,640,1000,1408,1130)
def fill(p): rect(p,256,256,1792,1792)
def monitors2(p): box(p,64,768,1088,1600,110); box(p,960,448,1984,1280,110); rect(p,400,448,760,560)
def wrench(p): stroke(p,(330,330),(1180,1180),240); arc(p,1450,1450,520,-100,190,200)
def zoomout(p): lens(p); rect(p,960,1160,1480,1280)
def scroll(p): box(p,512,128,1536,1920); stroke(p,(1024,1550),(1024,600)); line(p,(760,860),(1024,560),(1288,860))
def qr(p):
    for x,y in((128,1216),(1216,1216),(128,128)): box(p,x,y,x+704,y+704,128); rect(p,x+256,y+256,x+448,y+448)
    [rect(p,x,y,x+192,y+192) for x,y in((1216,1216-300),(1600,128),(1216,512),(1600,900),(1408,700))]
def widths(p): rect(p,128,1600,1920,1660); rect(p,128,1100,1920,1200); rect(p,128,448,1920,640)
def tick(p): ring(p,1024,1024,860,120); line(p,(600,1040),(900,760),(1460,1320),w=130)
def step(p): ring(p,1024,1024,860,120); rect(p,960,560,1088,1480); stroke(p,(1024,1480),(820,1300),120)
def region(p):
    for i in range(6):
        t=128+i*300; rect(p,t,128,t+180,256); rect(p,t,1792,t+180,1920); rect(p,128,t,256,t+180); rect(p,1792,t,1920,t+180)
def halfdot(p): ring(p,1024,1024,860,120); poly(p,circ(1024,1024,740,90,270))
G.update({0xE722:camera,0xE728:savedlist,0xE740:corners,0xE765:keyboard,0xE768:playtri,0xE769:pause,0xE76F:lambda p:bars3(p),0xE771:G[0xE790],
 0xE792:lambda p:(G[0xE74E](p),stroke(p,(1300,300),(1900,900),150)),0xE7A8:crop,0xE8AB:flip,0xE8B9:G[0xE91B],0xE8DE:moveto,0xE8E3:labelunder,0xE8E4:labelbeside,
 0xE8ED:G[0xE72C],0xEA90:pdf,0xEB42:fill,0xEBC6:monitors2,0xEC87:wrench,0xECC8:G[0xE71E],0xECC9:zoomout,0xECE7:scroll,0xED14:qr,0xED61:G[0xE74D],0xEDA8:widths,
 0xF12B:tick,0xF146:step,0xF3B1:G[0xE7E8],0xF407:region,0xF413:G[0xE8C8],0xF570:halfdot,0xF7ED:G[0xE90E]})
# KillerShot's editor tools, view and scene icons.
def starfull(p): poly(p,[(1024+(960 if i%2==0 else 390)*math.cos(math.radians(90+36*i)),960+(960 if i%2==0 else 390)*math.sin(math.radians(90+36*i))) for i in range(10)])
def redo(p): line(p,(1628,1850),(1628,1150),(928,1150)); stroke(p,(1608,1170),(1288,1500)); arc(p,898,1110,600,50,225); stroke(p,(518,730),(1148,130))
def flow(p): box(p,640,320,1408,1728,110); poly(p,[(128,512),(512,640),(512,1408),(128,1536)]); poly(p,[(1920,512),(1536,640),(1536,1408),(1920,1536)])
def pointer(p): poly(p,[(512,1920),(512,384),(860,720),(1100,200),(1340,320),(1100,830),(1560,830)])
def marker(p): poly(p,[(1200,1900),(1800,1300),(1000,500),(400,1100)]); poly(p,[(1050,1700),(1600,1150),(1000,650),(450,1100)],True); poly(p,[(400,1100),(1000,500),(700,300),(300,300),(200,900)]); rect(p,128,64,1920,192)
def letters(p): line(p,(200,256),(700,1792),(1200,256)); stroke(p,(400,860),(1000,860)); rect(p,1320,256,1900,370); rect(p,1320,700,1900,814); rect(p,1320,1144,1900,1258)
def callout(p): poly(p,[(128,1856),(1920,1856),(1920,640),(900,640),(500,192),(560,640),(128,640)]); poly(p,[(256,1728),(1792,1728),(1792,768),(860,768),(660,520),(690,768),(256,768)],True)
def webcam(p): ring(p,1024,1200,700,130); ring(p,1024,1200,260,110); line(p,(640,560),(500,128),(1548,128),(1408,560))
G.update({0xE71F:G[0xECC9],0xE8A3:G[0xE71E],0xE72D:G[0xEDE1],0xE735:starfull,0xE739:lambda p:box(p,256,256,1792,1792),0xE73B:G[0xEB42],
 0xE777:G[0xF570],0xE7A6:redo,0xE7C5:flow,0xE7C8:G[0xEA3B],0xE7C9:pointer,0xE7E6:marker,0xE8C1:letters,0xE90A:callout,0xE975:G[0xEBC6],
 0xEA3A:lambda p:ring(p,1024,1024,860,128),0xE960:webcam,0xEF20:G[0xF407]})
# KillerNotes' editor, dictation and tool icons.
def calc(p): box(p,256,64,1792,1984); box(p,512,1380,1536,1728,110); [rect(p,x,y,x+140,y+140) for x in(512,954,1396) for y in(1020,680,340)]
def capsule(p,x0,y0,x1,y1,w=128):
    c,r=(x0+x1)/2,(x1-x0)/2; shape=lambda r:circ(c,y1-(x1-x0)/2,r,0,180)+circ(c,y0+(x1-x0)/2,r,180,360)
    poly(p,shape(r)); poly(p,shape(r-w),True)
def mic(p): capsule(p,660,640,1388,1984); arc(p,1024,880,650,180,360); rect(p,374,870,502,1080); rect(p,1546,870,1674,1080); rect(p,960,120,1088,260); rect(p,680,40,1368,168)
def clip(p):
    arc(p,1117,450,410,180,360); rect(p,707,450,835,1700); arc(p,1007,1690,300,0,180); rect(p,1179,500,1307,1690)
    arc(p,1104,500,203,180,360); rect(p,901,500,1029,1480); rect(p,1399,450,1527,1640)
def enter(p): line(p,(1790,1700),(1790,980),(300,980)); line(p,(880,1560),(300,980),(880,400))
def eraser(p): line(p,(1250,1900),(1930,1190),(980,240),(500,240),(110,650),(1250,1900)); stroke(p,(500,1100),(1130,400)); stroke(p,(500,240),(1560,240))
def speaker(p,waves): line(p,(100,1350),(360,1350),(700,1700),(700,350),(360,700),(100,700),(100,1350)); [arc(p,700,1024,480+320*i,-42,42) for i in range(waves)]
def searchall(p):
    line(p,(340,940),(90,940),(90,1950),(1540,1950),(1540,1780)); line(p,(1180,690),(340,690),(340,1700),(1740,1700),(1740,1290)); ring(p,1660,770,370); stroke(p,(1390,500),(970,90),150)
def wrong(p): ring(p,1024,1024,920); rect(p,960,840,1088,1560); rect(p,960,500,1088,640)
def warning(p): poly(p,[(1024,2000),(1980,130),(68,130)]); poly(p,[(1024,1720),(1770,258),(278,258)],True); rect(p,960,740,1088,1260); rect(p,960,420,1088,560)
def target(p): ring(p,1024,1024,880); poly(p,circ(1024,1024,370))
def sync(p): arc(p,1024,1024,960,20,160); line(p,(1930,1780),(1930,1340),(1490,1340)); arc(p,1024,1024,960,200,340); line(p,(118,268),(118,708),(558,708))
def facing(p):
    for f in(lambda x:x,lambda x:2048-x): line(p,(f(1150),1590),(f(1540),1590),(f(1930),1200),(f(1930),450),(f(1150),450),(f(1150),1590)); line(p,(f(1540),1590),(f(1540),1200),(f(1930),1200))
def paneopen(p): box(p,64,500,1984,1600); rect(p,1400,500,1528,1600); stroke(p,(680,1050),(1200,1050)); line(p,(920,1310),(660,1050),(920,790))
def lettercolor(p): line(p,(560,340),(1024,1860),(1488,340)); stroke(p,(720,800),(1328,800)); rect(p,256,20,1792,150)
def italic(p): stroke(p,(840,1840),(1560,1840)); stroke(p,(500,220),(1200,220)); stroke(p,(1190,1840),(860,220))
def bold(p):
    d=lambda x,y0,y1,c,h=False:poly(p,[(x,y1)]+circ(c,(y0+y1)/2,(y1-y0)/2,90,-90)+[(x,y0)],h)
    poly(p,[(500,256),(500,1860),(830,1860),(830,256)]); d(780,1080,1860,1130); d(830,1300,1640,1080,True); d(780,256,1120,1180); d(830,490,890,1120,True)
def handwriting(p): line(p,(900,1600),(110,1600),(110,560),(1938,560),(1938,1600),(1760,1600)); line(p,(420,720),(500,1030),(1400,1930),(1660,1670),(740,770),(420,720),w=110)
def strike(p): ring(p,500,680,390); stroke(p,(850,360),(850,1010)); stroke(p,(1200,360),(1200,1780)); ring(p,1550,680,390); rect(p,40,800,2008,920)
def spelling(p):
    ring(p,390,1430,240,100); stroke(p,(600,1240),(600,1630),100); stroke(p,(860,1240),(860,1940),100); ring(p,1070,1430,240,100); arc(p,1660,1430,240,50,310,100); line(p,(560,600),(960,200),(1660,900),w=140)
G.update({0xE1D0:calc,0xE720:mic,0xE723:clip,0xE751:enter,0xE75C:eraser,0xE767:lambda p:speaker(p,3),0xE773:searchall,0xE783:wrong,0xE7BA:warning,0xE81D:target,0xE895:sync,0xE89A:facing,
 0xE8A0:paneopen,0xE8D3:lettercolor,0xE8DB:italic,0xE8DD:bold,0xE929:handwriting,0xE993:lambda p:speaker(p,1),0xE995:lambda p:speaker(p,3),0xEA37:lambda p:bars3(p,(1500,1792,1150)),0xEDE0:strike,0xF87B:spelling})
# Icons that show the same picture as Windows' own, at its size (tests/Test-LinuxIconShapes.py).
def person1(p): ring(p,1024,1408,640); arc(p,1024,0,896,0,180)
def people3(p):
    ring(p,1024,1024,384); arc(p,1024,256,512,0,180)
    for x,a,b in((384,12,180),(1664,0,168)): ring(p,x,1536,256); arc(p,x,1024,384,a,b)
def tilewall(p):
    for x0,y0,x1,y1 in((0,1152,1280,1792),(1408,1152,2048,1792),(0,384,640,1024),(768,384,2048,1024)): box(p,x0,y0,x1,y1)
def quoted(p):
    poly(p,[(0,1920),(2048,1920),(2048,512),(741,512),(256,27),(256,512),(0,512)]); poly(p,[(128,1792),(1920,1792),(1920,640),(688,640),(384,336),(384,640),(128,640)],True)
    for x in(640,1152): poly(p,[(x,1408),(x+256,1408)]+circ(x+128,1152,128,0,-90,12)+[(x+128,1152),(x,1152)])
def ticked(p): box(p,0,0,2048,2048); line(p,(430,858),(768,520),(1605,1357))
def spanner(p):
    for a,b in((60,193),(257,390)): arc(p,1472,1472,576,a,b)
    arc(p,338,338,334,135,315); stroke(p,(170,552),(950,1332)); stroke(p,(552,170),(1332,950)); line(p,(1690,1874),(1352,1536),(1536,1352),(1874,1690))
def nocolor(p):
    arc(p,1024,1024,1024,-7,180); arc(p,256,1024,256,180,296); arc(p,640,640,384,-26,116); arc(p,1024,256,256,154,290)
    poly(p,[(366,793),(530,871),(475,987),(311,908)]); poly(p,[(986,474),(908,311),(793,366),(871,530)])   # the lines that touch both arcs
    for x,y in((512,1280),(896,1536),(1408,1408)): poly(p,circ(x,y,128))
    ring(p,1600,448,448); stroke(p,(1380,668),(1820,228))
def wholeview(p):
    box(p,0,256,2048,1792)
    for x,y,s,t in((320,1472,1,-1),(1728,1472,-1,-1),(320,576,1,1),(1728,576,-1,1)): line(p,(x+256*s,y),(x,y),(x,y+256*t))
def tabfolder(p):
    poly(p,circ(128,1664,128,180,90,12)+circ(608,1560,232,90,46.4,8)+circ(928,1896,232,226.4,270,8)+circ(1920,1536,128,90,0,12)+[(2048,256),(0,256)])
    poly(p,[(128,1664)]+circ(608,1487.5,176.5,90,39.6,8)+circ(608,1712.5,176.5,-39.6,-90,8)+[(128,1536)],True)
    poly(p,[(128,1408)]+circ(608,1640,232,270,313.6,8)+circ(928,1304,232,133.6,90,8)+[(1920,1536),(1920,384),(128,384)],True)
def leave(p): line(p,(1088,192),(192,192),(192,1984),(1088,1984)); stroke(p,(704,1088),(1780,1088)); line(p,(1408,1536),(1855,1088),(1408,640),w=113)
def swaparrows(p):
    rect(p,0,1408,1880,1536); line(p,(1725,1245),(1952,1472),(1725,1699)); rect(p,168,512,2048,640); line(p,(323,349),(96,576),(323,803))
def addwindow(p):
    line(p,(192,448),(64,448),(64,1984),(1600,1984),(1600,1856)); line(p,(1344,192),(320,192),(320,1728),(1856,1728),(1856,704)); rect(p,1152,384,2048,512); rect(p,1536,0,1664,896)
def wiredscreen(p):
    rect(p,0,1024,640,1792); rect(p,128,1536,512,1664,True); poly(p,[(128,1152),(512,1152),(512,1408),(384,1408),(384,1280),(256,1280),(256,1408),(128,1408)],True)
    rect(p,256,256,384,1024); rect(p,384,640,2048,768); rect(p,1920,768,2048,1792); rect(p,640,1664,1920,1792); rect(p,1024,384,1152,640); rect(p,640,256,1536,384)
def bend(a,c,b,n=10): return [((1-t)**2*a[0]+2*t*(1-t)*c[0]+t*t*b[0],(1-t)**2*a[1]+2*t*(1-t)*c[1]+t*t*b[1]) for t in(i/n for i in range(n+1))]
def openbook(p):
    half=[(1920,128),(1920,1792),(1664,1792),(1664,1920)]+bend((1280,1920),(1090,1920),(960,1812))
    poly(p,half+[(1920-x,y) for x,y in half[-2::-1]])
    for m in(lambda q:q,lambda q:[(1920-x,y) for x,y in q]):
        poly(p,m(bend((1280,1792),(1130,1792),(1024,1700))+bend((1024,446),(1140,512),(1280,512))+[(1536,512),(1536,1792)]),True)
        poly(p,m([(1792,1664),(1664,1664),(1664,384)]+bend((1280,384),(1115,384),(986,256))+[(1792,256)]),True)
def backtostart(p): arc(p,1024,1024,1024,-164.5,155); rect(p,0,1280,128,1792); rect(p,128,1280,512,1408)
def barsheet(p):
    poly(p,[(256,0),(256,2048),(1243,2048),(1792,1499),(1792,0)]); poly(p,[(384,128),(384,1920),(1152,1920),(1152,1408),(1664,1408),(1664,128)],True); poly(p,[(1280,1829),(1573,1536),(1280,1536)],True)
    for x,y in((512,896),(896,640),(1280,1152)): rect(p,x,256,x+256,y)
def laptopscreen(p):
    rect(p,512,1664,1920,1792); rect(p,1920,768,2048,1792); rect(p,1280,640,2048,768); rect(p,512,1280,640,1664); box(p,128,512,1280,1280)
    poly(p,[(128,597)]+circ(128,384,128,145,270,10)+circ(1280,384,128,-90,35,10)+[(1280,597)]); poly(p,[(133,384),(225,512),(1183,512),(1275,384)],True)
def waves(p):
    f=lambda y,i: y-192*(1-math.cos(math.pi*i/24))
    for y,h in((1856,64),(1536,128),(1152,192),(768,256)): poly(p,[(2048*i/24,f(y,i)) for i in range(25)]+[(2048*i/24,f(y-h,i)) for i in range(24,-1,-1)])
def caster(p):
    rect(p,128,1536,1152,1664); rect(p,0,384,128,1536); rect(p,128,256,1664,384); rect(p,1664,384,1792,1024)
    for x,y,a in((128,1536,90),(128,384,180),(1664,384,270)): poly(p,circ(x,y,128,a,a+90,10)+[(x,y)])
    for r in(256,512,768): arc(p,1280,1152,r,0,90)
def pcscreen(p):
    box(p,640,512,2048,1408)
    for q in((1280,384,1408,512),(1024,256,1664,384),(0,256,128,1920),(128,1792,896,1920),(768,1408,896,1792),(128,256,896,384),(768,384,896,512),(256,1536,640,1664),(256,768,640,896),(256,512,640,640)): rect(p,*q)
def laptop(p):
    box(p,256,640,1792,1664); poly(p,[(256,731)]+circ(128,384,128,128,270,10)+circ(1920,384,128,-90,52,10)+[(1792,731)])
    poly(p,[(347,640),(144,438),(128,384),(1920,384),(1904,438),(1701,640)],True)
def fivenet(p):
    for x,y in((384,384),(1664,384),(384,1664),(1664,1664),(1024,1024)): ring(p,x,y,256)
    for x,y in((1,1),(1,-1),(-1,1),(-1,-1)): stroke(p,(1024+x*165,1024+y*165),(1024+x*485,1024+y*485))
def heartbeat(p):
    poly(p,[(347,1024),(308,1024),(1024,308),(1612,896),(1793,896),(1024,127),(159,991)]+bend((159,991),(82,1070),(50,1152))+[(293,1152),(576,1434),(1024,987),(1344,1306),(1499,1152)]
        +circ(1504,1377,416,-32.7,140)+[(1024,1484)]+circ(544,1377,416,40,193.5)+circ(544,1377,543,190.3,53.5)+[(1024,1665)]+circ(1504,1377,543,126.5,-40.7)+[(1445,1024),(1344,1126),(1024,805),(576,1254)])
G.update({0xEC15:caster,0xE977:pcscreen,0xE770:laptop,0xF0B9:fivenet,0xE95E:heartbeat,0xE736:openbook,0xE777:backtostart,0xE9F9:barsheet,0xEBC6:laptopscreen,0xEDA8:waves})
G.update({0xE77B:person1,0xECA5:tilewall,0xE90A:quoted,0xE73A:ticked,0xE902:people3,0xE90F:spanner,0xF570:nocolor,0xE9A6:wholeview,0xF12B:tabfolder,0xF3B1:leave,
 0xE8AB:swaparrows,0xF7ED:addwindow,0xE839:wiredscreen})
fb=FontBuilder(U,isTTF=True); order=['.notdef']+['u%X'%c for c in G]; fb.setupGlyphOrder(order); fb.setupCharacterMap({c:'u%X'%c for c in G})
gl={'.notdef':TTGlyphPen(None).glyph()}
for c,f in G.items(): p=TTGlyphPen(None); f(p); gl['u%X'%c]=p.glyph()
fb.setupGlyf(gl); fb.setupHorizontalMetrics({g:(U,getattr(gl[g],'xMin',0)) for g in order}); fb.setupHorizontalHeader(ascent=2048,descent=0)
fb.setupNameTable({'familyName':'Killer Icons','styleName':'Regular'}); fb.setupOS2(sTypoAscender=2048,sTypoDescender=0,usWinAscent=2048,usWinDescent=0); fb.setupPost(); fb.save('KillerIcons.ttf')
