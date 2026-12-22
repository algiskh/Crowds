
# Doyle: moustache + older face painted over the head render (r_doyle.png -> r_doyle_old.png).
import numpy as np, random, math
from PIL import Image,ImageDraw,ImageFilter
W='E:/Projects/Crowds/Temp/Avatars/'
src=Image.open(W+'r_doyle.png').convert('RGBA');A=np.asarray(src).astype(float);rgb=A[...,:3].copy();al=A[...,3:]
H,Wd=rgb.shape[:2];random.seed(7)
def soft(draw_fn,blur,w=None):
    m=Image.new('L',(Wd,H),0);draw_fn(ImageDraw.Draw(m));return np.asarray(m.filter(ImageFilter.GaussianBlur(blur))).astype(float)[...,None]/255
def curve(d,pts,width,fill=255):
    for a,b in zip(pts,pts[1:]): d.line((a,b),fill=fill,width=width)
    for p in pts: d.ellipse((p[0]-width/2,p[1]-width/2,p[0]+width/2,p[1]+width/2),fill=fill)
def bez(p0,p1,p2,n=24): return [((1-t)**2*p0[0]+2*(1-t)*t*p1[0]+t*t*p2[0],(1-t)**2*p0[1]+2*(1-t)*t*p1[1]+t*t*p2[1]) for t in [i/n for i in range(n+1)]]
# patch the hole in the fringe with hair from the left of it
edge=[(580,418)]+[(575-i*7,(430 if i%2 else 420)+random.uniform(-3,6)) for i in range(15)]+[(470,422)]
pm=soft(lambda d:d.polygon([(470,330),(580,330)]+edge,fill=255),2.5)*np.clip((np.arange(H)[:,None,None]-335)/45,0,1)*soft(lambda d:d.rectangle((488,0,562,H),fill=255),10)
sh_=np.roll(rgb,95,axis=0);ref=np.concatenate([rgb[380:420,425:465].reshape(-1,3),rgb[380:415,585:625].reshape(-1,3)]).mean(0);sh_=sh_*(ref/sh_[360:415,480:570].reshape(-1,3).mean(0));rgb=rgb*(1-pm)+sh_*pm
pe=soft(lambda d:curve(d,edge,3),2);rgb=rgb*(1-.2*pe)
lum=rgb.mean(2,keepdims=True)
# --- ageing: darken folds, light rims next to them
def fold(pts,k,blur,width,hi=None,hk=.12):
    global rgb
    m=soft(lambda d:curve(d,pts,width),blur);rgb=rgb*(1-k*m)
    if hi: h=soft(lambda d:curve(d,hi,width),blur*1.3);rgb=rgb+(255-rgb)*hk*h
cx=528
# nasolabial folds
fold(bez((492,612),(452,650),(428,748)),.5,5,5,bez((500,618),(462,655),(440,752)),.10)
fold(bez((590,612),(630,650),(632,748)),.5,5,5,bez((582,618),(620,655),(620,752)),.10)
# under-eye bags and crow's feet
for ex,sg in ((412,-1),(616,1)):
    fold(bez((ex-40,508),(ex,528),(ex+40,506)),.32,4,4,bez((ex-38,516),(ex,536),(ex+38,514)),.08)
    for dy in (-10,4,18): fold([(ex+sg*62,488+dy*.6),(ex+sg*90,484+dy)],.26,2,3)
# frown lines between brows
fold([(500,440),(504,468)],.18,3,4);fold([(552,440),(548,468)],.18,3,4)
# chin/jaw crease and mouth corners down
fold(bez((470,790),(528,806),(586,790)),.18,5,5)
fold([(430,712),(420,742)],.2,3,4);fold([(626,712),(636,742)],.2,3,4)
# hollower cheeks, heavier jaw shadow
cheek=soft(lambda d:(d.ellipse((350,610,440,760),fill=255),d.ellipse((620,610,710,760),fill=255)),30);rgb=rgb*(1-.14*cheek)
# skin: less rosy, slight weathering + stubble noise on the lower face
low=soft(lambda d:d.ellipse((400,640,660,860),fill=255),30)
g=rgb.mean(2,keepdims=True);rgb=rgb*(1-.06)+g*.06
n=np.random.default_rng(3).normal(0,1,(H,Wd,1));n=np.asarray(Image.fromarray(((n*40+128).clip(0,255)).astype('uint8')[...,0]).filter(ImageFilter.GaussianBlur(.7))).astype(float)[...,None]/255-.5
rgb=rgb*(1-low*(.12+n*.25))
# weathered skin: warmer, darker, less shine, heavier stubble on cheeks and jaw
skin=soft(lambda d:(d.ellipse((350,420,712,890),fill=255),d.ellipse((300,470,370,640),fill=255),d.ellipse((690,470,760,640),fill=255)),12)*(1-pm)
L_=rgb.mean(2,keepdims=True);over=np.clip(L_-175,0,None);rgb=rgb-over*.75*skin*(rgb/np.maximum(L_,1))
rgb=rgb*(1-skin*.22)+rgb*np.array([.86,.74,.64])*skin*.22
hi=np.clip((rgb.mean(2,keepdims=True)-200)/55,0,1);rgb=rgb*(1-.25*hi*skin)
beard=soft(lambda d:(d.polygon([(380,640),(440,700),(470,800),(528,830),(586,800),(616,700),(676,640),(690,760),(600,870),(528,885),(456,870),(366,760)],fill=255)),18)
sn=np.random.default_rng(9).random((H,Wd,1));rgb=rgb*(1-beard*skin*(.18+.22*(sn>.6)))
# grey temples / hair
hsv_l=rgb.mean(2,keepdims=True);sat=rgb.max(2,keepdims=True)-rgb.min(2,keepdims=True)
hair=((hsv_l<120)&(al>200)).astype(float)
temple=soft(lambda d:(d.ellipse((240,330,400,620),fill=255),d.ellipse((650,330,810,620),fill=255),d.rectangle((300,140,760,330),fill=40)),35)
streak=np.asarray(Image.fromarray((np.random.default_rng(5).random((H,Wd))>.55).astype('uint8')*255).filter(ImageFilter.GaussianBlur(1.2)).resize((Wd,H))).astype(float)[...,None]/255
gk=hair*temple*(.25+.45*streak);rgb=rgb*(1-gk)+(hsv_l*.6+150*.4+30)*gk
# --- moustache
top=bez((446,694),(470,620),(cx,622))+bez((cx,622),(586,620),(610,694))[1:]
bot=bez((618,726),(598,690),(cx,684))+bez((cx,684),(458,690),(438,726))[1:]
poly=top+bot
M=Image.new('L',(Wd,H),0);ImageDraw.Draw(M).polygon(poly,fill=255);Mb=np.asarray(M.filter(ImageFilter.GaussianBlur(3))).astype(float)[...,None]/255
base=np.array([66,58,52.])
L=Image.new('RGBA',(Wd,H),(0,0,0,0));d=ImageDraw.Draw(L)
xs=[p[0] for p in poly];ys=[p[1] for p in poly]
for i in range(5200):
    x=random.uniform(min(xs),max(xs));y=random.uniform(min(ys),max(ys))
    if M.getpixel((int(x),int(y)))<128: continue
    off=(x-cx)/90;ang=math.pi/2-off*1.0+random.uniform(-.25,.25);ln=random.uniform(10,22)
    c=random.random()
    col=(int(random.uniform(120,150)),)*3 if c<.12 else tuple(int(v*random.uniform(.7,1.25)) for v in (60,52,46))
    dx=math.sin(off)*ln*.9;d.line((x,y,x+dx,y+ln),fill=col+(int(random.uniform(90,170)),),width=2)
L=L.filter(ImageFilter.GaussianBlur(.8));Ls=np.asarray(L).astype(float);la=Ls[...,3:]/255*Mb
shade=(lum/ (lum[600:720,440:620].mean()+1e-3))**.6
mbase=base*shade
rgb=rgb*(1-Mb*.9)+mbase*Mb*.9
rgb=rgb*(1-la)+Ls[...,:3]*shade*la
# soft shadow under the moustache on the lip
sh=soft(lambda d:d.line(bot,fill=255,width=8),6);rgb=rgb*(1-.25*sh*(1-Mb))
out=np.concatenate([rgb.clip(0,255),al],2).astype('uint8');Image.fromarray(out,'RGBA').save(W+'r_doyle_old.png')
