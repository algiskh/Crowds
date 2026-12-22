# Ray cutscene face pipeline, see Docs/tasks/T-022.md. Work files go to Temp/RayFace (create it first).

import numpy as np,time
from PIL import Image,ImageDraw,ImageFilter
S='E:/Projects/Crowds/Temp/RayFace/';D='E:/Projects/Crowds/ArtSource/Persons/Ray/';W=4096;t0=time.time()
Z=np.load(S+'mesh.npz');P,UV,N,face=Z['P'],Z['uv'],Z['N'],Z['face']
base=np.asarray(Image.open(S+'bk_color.png').convert('RGB')).astype(np.float32)
def raster(XY,size,attrs,depth=None,pad=0):
    out=[np.zeros((size,size,a.shape[2]),np.float32) for a in attrs];cov=np.zeros((size,size),bool);zb=np.full((size,size),1e9,np.float32)
    for i in range(len(XY)):
        t=XY[i];x0,y0=np.maximum(np.floor(t.min(0)-pad).astype(int),0);x1,y1=np.minimum(np.ceil(t.max(0)+pad).astype(int)+1,size)
        if x1<=x0 or y1<=y0: continue
        a,b,c=t;d=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if abs(d)<1e-9: continue
        yy,xx=np.mgrid[y0:y1,x0:x1]+.5
        l0=((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/d;l1=((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/d;l2=1-l0-l1
        m=(l0>=-1e-4)&(l1>=-1e-4)&(l2>=-1e-4)
        if not m.any(): continue
        ys,xs=np.where(m);B=np.stack([l0[m],l1[m],l2[m]],1);ys+=y0;xs+=x0
        if depth is not None:
            z=B@depth[i];k=z<zb[ys,xs];ys,xs,B=ys[k],xs[k],B[k];zb[ys,xs]=z[k]
        for o,A in zip(out,attrs): o[ys,xs]=B@A[i]
        cov[ys,xs]=True
    return out,cov,zb
uvp=UV.copy();uvp[...,0]*=W;uvp[...,1]=(1-UV[...,1])*W
(pos,nrm),cov,_=raster(uvp,W,[P,N]);print('raster',round(time.time()-t0,1),flush=True)
nrm/=np.maximum(np.linalg.norm(nrm,axis=2,keepdims=True),1e-6)
hx=lambda x:(x/1.8/.2+.5)*2000
hy=lambda z:(.5-((z-.9)/1.8-.405)/.2)*2000
F2=np.stack([hx(P[...,0]),hy(P[...,2])],2);sel=P[...,2].mean(1)>1.45
_,_,zb=raster(F2[sel],2000,[P[sel]],depth=P[sel][...,1])
u=hx(pos[...,0]);v=hy(pos[...,2]);head=cov&(pos[...,2]>1.45)&(np.abs(pos[...,0])<.2)
ui=np.clip(u,0,1999).astype(int);vi=np.clip(v,0,1999).astype(int)
vis=head&(pos[...,1]<zb[vi,ui]+.004)
# bake misses: black colour / broken normal
nm=np.asarray(Image.open(S+'bk_normal.png').convert('RGB')).astype(np.float32);nv=nm/127.5-1;nl_=np.linalg.norm(nv,axis=2)
miss=cov&((base.sum(2)<8)|(nl_<.6)|(nv[...,2]<.05));print('miss',miss.sum(),'of',cov.sum())
nm[miss|~cov]=(128,128,255)
big=np.asarray(Image.fromarray((miss*255).astype('uint8')).filter(ImageFilter.MaxFilter(5)))>0
Image.fromarray(nm.round().astype('uint8')).save(S+'Ray_Normal.png')
okm=cov&~big;b2=np.where(okm[...,None],base,0)
for _ in range(60):
    if not (big&cov&~okm).any(): break
    n_=np.zeros_like(b2);c_=np.zeros((W,W),np.float32)
    for a_,s_ in((0,1),(0,-1),(1,1),(1,-1)): n_+=np.roll(b2,s_,a_);c_+=np.roll(okm,s_,a_)
    k=(~okm)&cov&(c_>0);b2[k]=n_[k]/c_[k][:,None];okm=okm|k
lone=cov&~okm;hh=lone&(pos[...,2]>1.5);b2[hh]=(44,41,39);b2[lone&~hh]=(40,40,42);print('lone',lone.sum())
base=b2
# landmarks: model -> portrait
Lm=np.array([(795,958),(1157,955),(728,962),(866,965),(1092,962),(1222,958),(795,925),(1157,922),(795,990),(1157,988),
 (998,1222),(911,1165),(1088,1165),(945,1202),(1050,1202),(990,1060),(990,960),
 (992,1316),(862,1318),(1124,1318),(990,1293),(990,1357),(930,1300),(1050,1300),
 (990,1553),(700,1330),(750,1410),(800,1465),(850,1502),(900,1538),(1300,1310),(1250,1395),(1200,1455),(1150,1500),(1090,1540),
 (622,1000),(655,1180),(1358,1000),(1338,1180),(1043,900),(1213,850),(1293,885),(1130,840)],float)
Lp=np.array([(851,913),(1214,910),(782,916),(925,925),(1137,925),(1290,908),(851,882),(1214,880),(851,948),(1214,945),
 (1045,1190),(946,1130),(1130,1130),(980,1168),(1108,1168),(1045,1020),(1045,915),
 (1043,1292),(905,1300),(1157,1300),(1043,1258),(1043,1340),(980,1275),(1105,1275),
 (1045,1522),(752,1330),(800,1388),(850,1440),(900,1485),(950,1511),(1335,1320),(1295,1370),(1250,1415),(1200,1455),(1140,1505),
 (662,960),(693,1150),(1420,960),(1390,1150),(1100,855),(1270,805),(1350,840),(1187,795)],float)
def K(r2): return r2*np.log(np.maximum(r2,1e-9))
n=len(Lm);d2=((Lm[:,None]-Lm[None])**2).sum(2)/1e6;A=np.zeros((n+3,n+3));A[:n,:n]=K(d2)+np.eye(n)*2e-4;A[:n,n]=1;A[:n,n+1:]=Lm/1e3;A[n:,:n]=A[:n,n:].T
co=np.linalg.solve(A,np.vstack([Lp-Lm,np.zeros((3,2))]))
port=Image.open(D+'Ray_Portrait.png').convert('RGB');PO=np.asarray(port).astype(np.float32)
def warp(q):
    o=np.zeros_like(q)
    for s in range(0,len(q),200000):
        b=q[s:s+200000];r=((b[:,None]-Lm[None])**2).sum(2)/1e6;o[s:s+200000]=b+K(r)@co[:n]+co[n]+b/1e3@co[n+1:]
    return o
def samp(q):
    x=np.clip(q[:,0]-.5,0,2046.9);y=np.clip(q[:,1]-.5,0,2046.9);i=x.astype(int);j=y.astype(int);a=(x-i)[:,None];b=(y-j)[:,None]
    return PO[j,i]*(1-a)*(1-b)+PO[j,i+1]*a*(1-b)+PO[j+1,i]*(1-a)*b+PO[j+1,i+1]*a*b
print('landmark residual',np.abs(warp(Lm)-Lp).max())
def polymask(pts,blur=0):
    M=Image.new('L',(2000,2000),0);ImageDraw.Draw(M).polygon(pts,fill=255)
    if blur: M=M.filter(ImageFilter.GaussianBlur(blur))
    return np.asarray(M).astype(np.float32)/255
hl=[(560,955),(600,952),(622,951),(650,943),(672,926),(700,891),(722,869),(738,886),(745,909),(765,919),(800,912),(812,917),(850,899),(900,871),(930,855),(955,855),(950,886),(925,916),(914,937),(925,953),(945,949),(980,919),(1050,881),(1085,856),(1115,813),(1124,813),(1125,850),(1134,873),(1150,875),(1190,849),(1230,811),(1243,826),(1251,870),(1270,886),(1290,871),(1298,851),(1320,866),(1340,863),(1350,883),(1362,887),(1385,871),(1420,850)]
hair=polymask(hl+[(1420,560),(560,560)])
reg=polymask([(600,900),(1400,820),(1390,1000),(1360,1190),(1320,1320),(1215,1460),(1100,1556),(890,1556),(780,1470),(690,1340),(640,1200),(605,1000)],10)
ss=lambda x,a,b:(lambda t:t*t*(3-2*t))(np.clip((x-a)/(b-a),0,1))
isface=np.zeros((W,W),bool)
w=ss(-nrm[...,1],.12,.45)*vis*reg[vi,ui]*(hair[vi,ui]<.5)
ys,xs=np.where(w>0);q=np.stack([u[ys,xs],v[ys,xs]],1);col=samp(warp(q));ww=w[ys,xs][:,None]
out=base.copy()
skinness=lambda c:ss(c[...,0]-c[...,2],12,34)*ss(c.sum(-1),110,190)
sb=skinness(base[ys,xs]);sp=skinness(col);lum=lambda c:c.sum(-1)
k=(ww[:,0]>.9)&(sb>.9)&(sp>.9);gain=np.median(col[k],0)/np.median(base[ys,xs][k],0);print('skin gain',gain,'px',k.sum())
# whole skin to the portrait's tone
sk=skinness(base)*cov;sk[~(head|(np.abs(pos[...,0])>.68))]=0
g=1+(gain-1)*sk[...,None];out*=g
# skin colour printed on the locks -> hair
hs=head&(hair[vi,ui]>.5)&(v<960)&(v>600)
yh,xh=np.where(hs);c=out[yh,xh];s=ss(c[:,0]-c[:,2],8,20)
qh=np.stack([np.clip(u[yh,xh]+57,640,1440),np.clip(v[yh,xh]-45-190,430,700)],1)
hc=samp(qh);bad=lum(hc)>200;hc[bad]=(45,41,39);s=np.maximum(s,ss(lum(c),190,260))[:,None]
out[yh,xh]=c*(1-s)+hc*s
out[ys,xs]=out[ys,xs]*(1-ww)+col*ww
# hands
H=1.8;rng=np.random.default_rng(2);V=P.reshape(-1,3)
ax={'index':((330,243),(508,245),372),'middle':((335,300),(530,335),375),'ring':((325,355),(490,392),360),'pinky':((305,392),(422,460),332),'thumb':((205,222),(302,137),226)}
for sg in(1,-1):
    e=V[:,0]*sg;T=V[e>e.max()-.11*H];hc0=(T.min(0)+T.max(0))/2
    m=cov&(pos[...,0]*sg>.70);yy,xx=np.where(m);p=pos[yy,xx];nn=nrm[yy,xx]
    X=300+(p[:,0]-hc0[0])*sg*600/(.14*H);Y=300-(p[:,2]-hc0[2])*600/(.14*H)
    best=np.full(len(X),1e9);t=np.zeros(len(X));off=np.zeros(len(X));cut=np.zeros(len(X));ln=np.zeros(len(X))
    for a,b,cx in ax.values():
        a=np.array(a,float);b=np.array(b,float);L=np.linalg.norm(b-a);dr=(b-a)/L;tt=(X-a[0])*dr[0]+(Y-a[1])*dr[1];oo=(X-a[0])*-dr[1]+(Y-a[1])*dr[0]
        ds=np.hypot(oo,np.maximum(0,np.maximum(-tt,tt-L)));k=ds<best
        best[k]=ds[k];t[k]=tt[k];off[k]=oo[k];cut[k]=((cx-a[0])/dr[0]);ln[k]=L
    c=out[yy,xx];wrist=X<40
    isk=ss(t-cut,-1.2,1.2)*(best<45)*(~wrist)
    s0=skinness(c);good=(s0>.8)&(c.sum(1)<520);f_=good&(nn[:,1]<-.4);b_=good&(nn[:,1]>.4);tone=.5*np.array([196,150,120.])/np.median(c[f_],0)+.5;fr=np.median(c[f_],0);bc=np.median(c[b_],0);sc=(fr+(.5*fr+.5*bc-fr)*ss(nn[:,1],-.6,.6)[:,None])*tone;dark=c.sum(1)<140;gc=np.median(c[dark&~wrist],0);print('hand',sg,'front',fr,'back',bc,'glove',gc)
    gl=np.where(dark[:,None],gc+(c-gc)*.35,gc+rng.normal(0,1.,(len(c),1)));gw=ss(s0,.7,1.)*ss(-c.sum(1),-520,-440)*ss(c.sum(1),230,320);fs=sc+(c*tone-sc)*(.45*gw)[:,None]+rng.normal(0,1.2,(len(c),1))
    # hem of the glove, nails
    hem=np.exp(-((t-cut+4)/2.)**2)[:,None]*(best<45)[:,None];gl=gl*(1-.35*hem)
    nl=(ln-20-t)/15;no=off/10.5;r=np.sqrt(nl**2+no**2);bk=ss(nn[:,1],.25,.5)
    nail=ss(-r,-1.05,-.9)*bk;rim=np.exp(-((r-1.03)/.1)**2)*bk*.16
    fs=fs*(1-rim[:,None]);nc=np.clip(sc*np.array([1.12,1.16,1.2]),0,255);fs=fs*(1-nail[:,None])+nc*nail[:,None]
    r2=gl*(1-isk[:,None])+fs*isk[:,None];keep=wrist[:,None];out[yy,xx]=np.where(keep,c,r2)
# padding
cv=cov.copy();o=out*cv[...,None]
for _ in range(10):
    n_=np.zeros_like(o);c_=np.zeros((W,W),np.float32)
    for a_,s_ in((0,1),(0,-1),(1,1),(1,-1)): n_+=np.roll(o,s_,a_);c_+=np.roll(cv,s_,a_)
    k=(~cv)&(c_>0);o[k]=n_[k]/c_[k][:,None];cv|=k
o[~cv]=(40,40,42)
Image.fromarray(np.clip(o,0,255).round().astype('uint8')).save(S+'Ray_BaseColor.png');print('done',round(time.time()-t0,1))
