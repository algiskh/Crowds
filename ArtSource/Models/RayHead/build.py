# Blender 5.2 batch script: the head of the detailed cutscene Ray (ArtSource/Persons/Ray/Ray_Cutscene.fbx) on another body.
#   blender -b --factory-startup -P ArtSource/Models/RayHead/build.py -- home   [out folder]   T-shirt body  -> Assets/Model/SurvivorHome
#   blender -b --factory-startup -P ArtSource/Models/RayHead/build.py -- winter [out folder]   UCP uniform   -> Assets/Model/Ray_Winter
# The head is cut above the jacket's collar, the body's own head is removed, the gap is closed with a skin-coloured neck whose
# weights run from one rim to the other; the skin of the body is brought to the tone of the face; one 2048 atlas (colour + normal).
# The rig is the body's own and does not change. Sources of the T-shirt body: ArtSource/Mixamo/SurvivorHome.fbx + the two
# textures next to this script. Then Unity: Build Cutscene Characters + the cutscenes / Build Player Skins. Docs/tasks/T-023.md.
import bpy,bmesh,sys,os,math,numpy as np
from mathutils import Vector,Matrix
from mathutils.kdtree import KDTree
HERE=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'
ROOT=os.path.abspath(HERE+'../../..').replace('\\','/')+'/'
ARG=sys.argv[sys.argv.index('--')+1:]
HOME=ARG[0]=='home'
RAY=ROOT+'ArtSource/Persons/Ray/Ray_Cutscene'
UCP=ROOT+'Assets/Model/SoldierUCP_Survivor/SoldierUCP_Survivor'
NAME='SurvivorHome' if HOME else 'Ray_Winter'
BODY=(ROOT+'ArtSource/Mixamo/SurvivorHome.fbx',HERE+'SurvivorHome_BaseColor.jpg',HERE+'SurvivorHome_Normal.png') if HOME else (UCP+'.fbx',UCP+'_BaseColor.jpg',UCP+'_Normal.png')
OUT=(ARG[1].rstrip('/') if len(ARG)>1 else ROOT+'Assets/Model/'+NAME)+'/';os.makedirs(OUT,exist_ok=True)
SHIFT=Vector((0,-.019,.002)) if HOME else Vector((0,-.022,.004))   # Ray's head to the place of the old one
HEAD_TRIS=None if HOME or 'full' in ARG else 7000                                   # the winter body is also the player on the phone
BODY_UV,HEAD_UV=(.6,1.) if HOME else (.9,.75)                       # relative texel density in the atlas

def lin(c): c=np.asarray(c,float);return np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
def pixels(path):
    im=bpy.data.images.load(path,check_existing=True);W,H=im.size;a=np.empty(W*H*4,np.float32);im.pixels.foreach_get(a);return a.reshape(H,W,4)
def at(px,uv): H,W=px.shape[:2];return px[int(uv[1]%1*H)%H,int(uv[0]%1*W)%W,:3]
def skinny(c): return c[0]-c[2]>.08 and c[0]>.2
def smooth(t): t=min(1.,max(0.,t));return t*t*(3-2*t)
def load(path):
    bpy.ops.object.select_all(action='DESELECT');bpy.ops.import_scene.fbx(filepath=path)
    o=[x for x in bpy.context.selected_objects if x.type=='MESH'][0];return o,o.parent
NORMALS=[]
def remember(o,shift=Vector()):   # the artist's normals, lost by the edits below: face centre, (corner, normal)
    d=o.data;cn=d.corner_normals;w=o.matrix_world;r=w.to_3x3().inverted().transposed()
    for p in d.polygons: NORMALS.append((w@p.center+shift,[(w@d.vertices[d.loops[i].vertex_index].co+shift,(r@cn[i].vector).normalized()) for i in p.loop_indices]))
def biggest(bm):
    seen=set();best=[]
    for f in bm.faces:
        if f in seen: continue
        st=[f];seen.add(f);c=[]
        while st:
            g=st.pop();c.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h);st.append(h)
        if len(c)>len(best): best=c
    b=set(best);bmesh.ops.delete(bm,geom=[f for f in bm.faces if f not in b],context='FACES')
def split(bm,planes):
    for co,no in planes: bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=co,plane_no=no,dist=1e-5)
def bake_world(o,bm): bm.to_mesh(o.data);bm.free();o.data.update()

bpy.ops.wm.read_factory_settings(use_empty=True)
body,arm=load(BODY[0]);head,harm=load(RAY+'.fbx')
bones={b.name:b.matrix_local.copy() for b in arm.data.bones}
# ---- head
remember(head,SHIFT)
bm=bmesh.new();bm.from_mesh(head.data);bm.transform(head.matrix_world)
ZR,KR,CR=1.567,.75,1.612                                            # above the jacket's collar everywhere
split(bm,[(Vector((0,0,ZR)),Vector((0,-KR,1))),(Vector((0,0,CR)),Vector((0,0,1)))])
bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.calc_center_median().z<min(ZR+KR*f.calc_center_median().y,CR)],context='FACES')
biggest(bm);bm.transform(Matrix.Translation(SHIFT));bmesh.ops.triangulate(bm,faces=bm.faces[:])
head.modifiers.clear();head.parent=None;head.matrix_world=Matrix();bake_world(head,bm)
bpy.data.objects.remove(harm)
if HEAD_TRIS:
    g=head.vertex_groups.new(name='_thin')
    rim={v for e in (lambda b:(b.from_mesh(head.data),b)[1])(bmesh.new()).edges if e.is_boundary for v in (e.verts[0].index,e.verts[1].index)}
    for v in head.data.vertices:
        face=v.co.y<-.03 and 1.5<v.co.z<1.69 and abs(v.co.x)<.08
        g.add([v.index],0. if v.index in rim else (.45 if face else 1.),'REPLACE')
    m=head.modifiers.new('d','DECIMATE');m.ratio=HEAD_TRIS/len(head.data.polygons);m.vertex_group='_thin';m.use_collapse_triangulate=True
    bpy.context.view_layer.objects.active=head;bpy.ops.object.modifier_apply(modifier='d');head.vertex_groups.remove(head.vertex_groups['_thin'])
# ---- body
remember(body)
bm=bmesh.new();bm.from_mesh(body.data);bm.transform(body.matrix_world)
if HOME:
    ZB,KB,CB=1.524,.8,1.560                                         # 1 cm above the neckline of the T-shirt, under the old hair
    split(bm,[(Vector((0,0,ZB)),Vector((0,-KB,1))),(Vector((0,0,CB)),Vector((0,0,1)))])
    bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.calc_center_median().z>max(min(ZB+KB*f.calc_center_median().y,CB),1.49)],context='FACES')
biggest(bm)                                                         # winter: the old head is a separate piece
if not HOME:                                                        # parts of the collar never painted in the source: black
    P0=pixels(BODY[1]);uv0=bm.loops.layers.uv.active;lum={}
    for f in bm.faces:
        c=f.calc_center_median()
        if 1.44<c.z<1.6 and abs(c.x)<.14:
            u=[l[uv0].uv for l in f.loops];lum[f]=(lambda s:0. if min(x.mean() for x in s)<.06 else np.mean(s))([at(P0,u[0]*a+u[1]*b+u[2]*(1-a-b)) for a,b in ((.33,.33),(.7,.15),(.15,.7),(.15,.15),(.45,.45),(.1,.45),(.45,.1))])
    good=max((f for f in lum if .4<lum[f]<.55),key=lambda f:f.calc_area());patch=[l[uv0].uv.copy() for l in good.loops];bad=[f for f in lum if lum[f]<.2]
    print('## unpainted collar faces',len(bad))
    for f in bad:
        for l,u in zip(f.loops,patch): l[uv0].uv=u
w=body.matrix_world.copy();bm.transform(w.inverted());bake_world(body,bm)
print('## head tris',len(head.data.polygons),'body tris',len(body.data.polygons))

# ---- skin tone of the neck
HP,BP=pixels(RAY+'_BaseColor.jpg'),pixels(BODY[1]).copy()
def tones(o,px,ok):
    uv=o.data.uv_layers[0].data;r=[]
    for p in o.data.polygons:
        c=o.matrix_world@p.center
        if ok(c):
            k=at(px,np.mean([uv[i].uv for i in p.loop_indices],0))
            if skinny(k): r.append(k)
    return np.median(np.array(r),0) if r else None
TONE=tones(head,HP,lambda c:c.z<1.575 and c.y>-.07)                # the shade under the jaw: the upper end of the new neck
FACE=tones(head,HP,lambda c:1.57<c.z<1.64 and c.y<-.03)
LOW=TONE*.45+FACE*.55
print('## tone of Ray: neck',TONE.round(3),'face',FACE.round(3))
if HOME:
    neck=tones(body,BP,lambda c:c.z>1.47 and abs(c.x)<.09);arms=tones(body,BP,lambda c:.3<abs(c.x)<.6)
    print('## body neck',neck.round(3),'arms',arms.round(3))
    gain=lin(FACE)/lin(arms)
    r,b=BP[...,0],BP[...,2];mask=np.clip((r-b-.09)/.08,0,1)[...,None]
    BP[...,:3]=BP[...,:3]*(1-mask)+np.clip(np.where(True,(lambda l:np.where(l<=.0031308,l*12.92,1.055*np.maximum(l,1e-9)**(1/2.4)-.055))(np.clip(lin(BP[...,:3])*gain,0,1)),0),0,1)*mask
    im=bpy.data.images.new('body_toned',BP.shape[1],BP.shape[0],alpha=False);im.pixels.foreach_set(BP.astype(np.float32).ravel());im.pack()
    BODY_IMG=im
    LOW=tones(body,BP,lambda c:c.z>1.47 and abs(c.x)<.09);print('## toned neck',LOW.round(3),'arms',tones(body,BP,lambda c:.3<abs(c.x)<.6).round(3))
else: BODY_IMG=bpy.data.images.load(BODY[1],check_existing=True)

# ---- join, then the neck between the two rims
for o,i in ((body,0),(head,1)):
    o.data.materials.clear()
    for n in ('body','head','neck'): o.data.materials.append(bpy.data.materials.get(n) or bpy.data.materials.new(n))
    for p in o.data.polygons: p.material_index=i
    while len(o.data.uv_layers)>1: o.data.uv_layers.remove(o.data.uv_layers[-1])
    o.data.uv_layers[0].name='UVMap'
    for a in list(o.data.color_attributes): o.data.color_attributes.remove(a)
head.data.transform(body.matrix_world.inverted());head.matrix_world=body.matrix_world.copy()
bpy.ops.object.select_all(action='DESELECT');head.select_set(True);body.select_set(True);bpy.context.view_layer.objects.active=body;bpy.ops.object.join()
o=body;W=o.matrix_world.copy()
bm=bmesh.new();bm.from_mesh(o.data);bm.transform(W)
uvl=bm.loops.layers.uv['UVMap'];dl=bm.verts.layers.deform.verify();col=bm.loops.layers.float_color.new('Neck')
def rim(mi,low):
    E={e for e in bm.edges if e.is_boundary and e.link_faces[0].material_index==mi and all(v.co.z>low and abs(v.co.x)<.12 for v in e.verts)};best=[]
    while E:
        e=E.pop();a,v=e.verts;l=[a]
        while v is not a:
            l.append(v);n=next(x for x in v.link_edges if x in E);E.discard(n);v=n.other_vert(v)
        if len(l)>len(best): best=l
    c=Vector((0,.02,0));k=min(range(len(best)),key=lambda i:(best[i].co.y,abs(best[i].co.x)));best=best[k:]+best[:k]   # from the throat
    s=sum((best[i].co-c).to_2d().cross((best[(i+1)%len(best)].co-c).to_2d()) for i in range(len(best)))
    return best if s>0 else [best[0]]+best[:0:-1]
def param(l):   # 0..1 round the neck by length
    d=[0];
    for i in range(len(l)): d.append(d[-1]+(l[(i+1)%len(l)].co-l[i].co).length)
    return [x/d[-1] for x in d]
def sample(l,P,t):
    i=max(j for j in range(len(l)) if P[j]<=t+1e-9);j=(i+1)%len(l);f=(t-P[i])/max(P[i+1]-P[i],1e-9);return l[i],l[j],f
top=rim(1,1.4);PT=param(top)
if HOME: bot=rim(0,1.48);PB=param(bot);print('## rims',len(top),len(bot));print('## back rim',[tuple(round(x,3) for x in v.co)+tuple(at(BP,v.link_loops[0][uvl].uv).round(2)) for v in bot if v.co.y>.03])
else:
    ck=[v for v in bm.verts if v.link_faces and v.link_faces[0].material_index==0 and v.co.z>1.40 and abs(v.co.x)<.14];collar=KDTree(len(ck))
    for i,v in enumerate(ck): collar.insert(v.co,i)
    collar.balance()
N,RINGS=48,5
def wmix(parts):
    d={}
    for v,k in parts:
        for g,x in v[dl].items(): d[g]=d.get(g,0)+x*k
    return d
rings=[]
for r in range(1,RINGS+(0 if HOME else 1)):
    t=r/RINGS;ring=[]
    for n in range(N):
        a,b,f=sample(top,PT,n/N);p=a.co.lerp(b.co,f);ws=[(a,(1-f)),(b,f)]
        hair=smooth((p.y-.03)/.04)                                  # under the hair the neck starts deeper
        if HOME:
            c,d,g=sample(bot,PB,n/N);q=c.co.lerp(d.co,g);s=t**(1-.65*hair)
            x=Vector((p.x+(q.x-p.x)*s,p.y+(q.y-p.y)*s,p.z+(q.z-p.z)*t));ws=[(v,k*(1-t)) for v,k in ws]+[(c,(1-g)*t),(d,g*t)]
        else:
            s=1-(.05+.12*hair)*min(1,t*2)+.13*smooth((t-.45)/.55);x=Vector((p.x*s,.012+(p.y-.012)*s,p.z-.075*t))   # wide at the bottom, inside the collar, and moving with it
            c=ck[collar.find(x)[1]];h=smooth((t-.1)/.7);ws=[(v,k*(1-h)) for v,k in ws]+[(c,h)]
        v=bm.verts.new(x);v[dl].clear()
        for k,y in wmix(ws).items():
            if y>1e-4: v[dl][k]=y
        ring.append(v)
    rings.append(ring)
new=[]
def stitch(A,PA,B,PB_):
    i=j=0;n,m=len(A),len(B)
    while i<n or j<m:
        a,b=A[i%n],B[j%m]
        if j>=m or (i<n and PA[i+1]<=PB_[j+1]): f=(a,b,A[(i+1)%n]);uvt=((PA[i],1),(PB_[j],0),(PA[i+1],1));i+=1
        else: f=(a,b,B[(j+1)%m]);uvt=((PA[i],1),(PB_[j],0),(PB_[j+1],0));j+=1
        if len(set(f))==3: new.append((bm.faces.new(f),uvt))
even=[n/N for n in range(N+1)]
chain=[(top,PT)]+[(r,even) for r in rings]+([(bot,PB)] if HOME else [])
for k,((A,PA),(B,PB_)) in enumerate(zip(chain,chain[1:])):
    s=len(new);stitch(A,PA,B,PB_)
    for f,uvt in new[s:]:
        f.material_index=2
        for l,(u,v) in zip(f.loops,uvt): l[uvl].uv=(u*.5,(len(chain)-2-k+v)*.02)
# locks of hair over the nape: the jacket's collar cut the hair off in a straight line
import random
random.seed(7)
def on_neck(u,t,out):   # a point of the neck (or above it, on the hair) by the way round and down
    u%=1;q=t*(len(chain)-1);k=min(int(q),len(chain)-2);f=q-k;r=[]
    for l,P in chain[k:k+2]:
        a,b,g=sample(l,P,u);r.append((a.co.lerp(b.co,g),[(a,1-g),(b,g)]))
    x=r[0][0].lerp(r[1][0],f);o_=Vector((x.x,x.y-.02,0)).normalized();return x+o_*out,[(v,k_*(1-f)) for v,k_ in r[0][1]]+[(v,k_*f) for v,k_ in r[1][1]]
def dark(i): return at(HP,[l for l in top[i].link_loops if l.face.material_index==1][0][uvl].uv).mean()<.3
U0=max(PT[i] for i in range(len(top)) if PT[i]<.5 and not dark(i))+.004;U1=min(PT[i] for i in range(len(top)) if PT[i]>.5 and not dark(i))-.004
print('## hair rim',round(U0,3),round(U1,3))
from mathutils.bvhtree import BVHTree
tmp=bm.copy();bmesh.ops.delete(tmp,geom=[f for f in tmp.faces if f.material_index!=1],context='FACES');skull=BVHTree.FromBMesh(tmp);tmp.free()
def on_hair(u,up):      # the surface of the hair above the rim
    x,ws=on_neck(u,0,0);o_=Vector((x.x,x.y-.02,0)).normalized();z=x.z+up
    h=skull.ray_cast(Vector((0,.02,z))+o_*.3,-o_)[0];return (h if h and (h-Vector((x.x,x.y,z))).length<.03 else Vector((x.x,x.y,z))),ws
lockfaces={};depth=on_neck(.5,0,0)[0].z-on_neck(.5,1,0)[0].z;UP=.016
for layer,(cnt,reach) in enumerate(((11,.040),(9,.027))):
    cuts=[0.]
    for i in range(cnt): cuts.append(cuts[-1]+random.uniform(.7,1.4))
    for i in range(cnt):
        a,b=(U0+(U1-U0)*c/cuts[-1] for c in cuts[i:i+2]);wd=b-a;a=max(U0,a-wd*.18);b=min(U1,b+wd*.18);m=a+(b-a)*random.uniform(.4,.6)
        mid=1-abs(m-.5)/((U1-U0)/2);L=min(reach*(.4+.6*smooth(mid*1.8))*random.uniform(.8,1.2)/depth,.85);tip=m+(b-a)*random.uniform(-.35,.35)
        rows=[]
        for d,shrink,lift in ((0.,1.,-.0015),(.3,1.,.0012+.0015*layer),(.62,.72,.001+.002*layer),(1.,0.,0.)):
            c=m+(tip-m)*d**2;row=[]
            for e,bulge in ((a,-.0012),(m,.0022),(b,-.0012)) if shrink else ((m,0),):
                u=c+(e-m)*shrink;h,ws=on_hair(u,UP*max(0,1-d/.3));n,wn=on_neck(u,L*d,.0022);k=d**1.7
                o_=Vector((h.x,h.y-.02,0)).normalized();x=Vector((h.x+(n.x-h.x)*k,h.y+(n.y-h.y)*k,h.z if d==0 else (h.z-UP*max(0,1-d/.3))-L*depth*d))+o_*(lift+(bulge if d else 0))
                v=bm.verts.new(x);v[dl].clear()
                for g,y in wmix([(q,y*(1-k)) for q,y in ws]+[(q,y*k) for q,y in wn]).items():
                    if y>1e-4: v[dl][g]=y
                row.append(v)
            rows.append(row)
        shade=random.uniform(.9,1.15);quads=[]
        for r,s in zip(rows,rows[1:]):
            if len(s)==3: quads+=[(r[0],r[1],s[1],s[0]),(r[1],r[2],s[2],s[1])]
            else: quads+=[(r[0],r[1],s[0]),(r[1],r[2],s[0])]
        vs=[v for r in rows for v in r]
        for q in quads:
            f=bm.faces.new(q);f.normal_update();c=f.calc_center_median()
            if f.normal.dot(Vector((c.x,c.y-.02,0)))<0: f.normal_flip()
            f.material_index=2;lockfaces[f]=shade
            for l in f.loops: j=vs.index(l.vert);l[uvl].uv=(.55+(i%8)*.05+(j%3 if j<9 else 1)*.02,layer*.2+(i//8)*.1+(j//3)*.02)
HAIR=lin(np.median([at(HP,[l for l in v.link_loops if l.face.material_index==1][0][uvl].uv) for v in top if .4<PT[top.index(v)]<.6],0));print('## hair',HAIR.round(4))
faces=[f for f,_ in new]
dent=set()   # a fold of the old nape at the neckline
if HOME:
    for v in bm.verts:
        if v.link_faces and v.link_faces[0].material_index==0 and (v.co-Vector((-.0043,.0806,1.5372))).length<.0015: dent.add(v)
    print('## dent',[tuple(round(x,3) for x in v.co) for v in dent])
    for v in dent: v.co=Vector((-.0043,.0835,1.5445))
nz=sum((f.normal if not f.normal_update() else f.normal).dot(Vector((f.calc_center_median().x,f.calc_center_median().y-.02,0))) for f in faces)
if nz<0: bmesh.ops.reverse_faces(bm,faces=faces)
TL,TB=lin(TONE),lin(LOW)
level={v:i/(len(chain)-1) for i,(l,_) in enumerate(chain) for v in l}
kd=KDTree(len(top)+(len(bot) if HOME else 0))
for i,v in enumerate(top+(bot if HOME else [])): kd.insert(v.co,i)
kd.balance()
old=set()   # leftovers of the body's own hair over the neckline
if HOME:
    for f in bm.faces:
        c=f.calc_center_median()
        if f.material_index==0 and c.z>1.525 and c.y>.02 and abs(c.x)<.085:
            u=[l[uvl].uv for l in f.loops];g=[at(BP,sum(((a*x+b*y+c_*z) for a,b,c_ in [u[:3]]),Vector((0,0)))) for x,y,z in ((.34,.33,.33),(.8,.1,.1),(.1,.8,.1),(.1,.1,.8))]
            if any(k[0]-k[2]>.02 and k.mean()<.33 for k in g): old.add(f)
    print('## old hair faces',len(old))
for f in bm.faces:
    for l in f.loops:
        k=1.
        if f in old or (l.vert in dent and f.calc_center_median().y<.0815 and f.material_index==0): k=1.
        elif f.material_index==0: k=smooth(1-kd.find(l.vert.co)[2]/.011) if HOME and skinny(at(BP,l[uvl].uv)) else 0.
        elif f.material_index==1: k=smooth(1-kd.find(l.vert.co)[2]/.012) if skinny(at(HP,l[uvl].uv)) else 0.
        if f in lockfaces: t=HAIR*lockfaces[f];l[col]=(t[0],t[1],t[2],1.);continue
        t=TL+(TB-TL)*(level.get(l.vert,0.) if f.material_index==2 else float(f.material_index==0))
        l[col]=(t[0],t[1],t[2],max(k,.002) if l.vert in dent else k)
for f in bm.faces: f.smooth=True
bm.normal_update();bm.transform(W.inverted());bm.to_mesh(o.data);bm.free();o.data.update()

# ---- atlas
src=o.data.uv_layers['UVMap'];atlas=o.data.uv_layers.new(name='Atlas');src=o.data.uv_layers['UVMap'];atlas=o.data.uv_layers['Atlas']
for p in o.data.polygons:
    k=(BODY_UV,HEAD_UV,HEAD_UV*.8)[p.material_index]
    for i in p.loop_indices: u=src.data[i].uv;atlas.data[i].uv=(u[0]*k+3*p.material_index,u[1]*k)
o.data.uv_layers.active=atlas
def area(l,mi):
    t=0
    for p in o.data.polygons:
        if p.material_index==mi:
            x=[Vector(l.data[i].uv) for i in p.loop_indices];t+=sum(abs((x[i]-x[0]).cross(x[i+1]-x[0]))/2 for i in range(1,len(x)-1))
    return t
bpy.context.view_layer.objects.active=o;bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.pack_islands(rotate=False,scale=True,margin_method='FRACTION',margin=.002,shape_method='CONCAVE')
bpy.ops.object.mode_set(mode='OBJECT')
src=o.data.uv_layers['UVMap'];atlas=o.data.uv_layers['Atlas']
for mi,n in enumerate(('body','head')): print('## atlas',n,'area %.3f, linear scale %.3f of its source'%(area(atlas,mi),(area(atlas,mi)/area(src,mi))**.5))
sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.samples=1;sc.cycles.device='CPU'
for nm,imgs,cs in (('BaseColor',(BODY_IMG,bpy.data.images.load(RAY+'_BaseColor.jpg',check_existing=True)),'sRGB'),('Normal',(bpy.data.images.load(BODY[2]),bpy.data.images.load(RAY+'_Normal.png')),'Non-Color')):
    im=bpy.data.images.new(nm,2048,2048,alpha=False);im.colorspace_settings.name=cs
    for mi,m in enumerate(o.data.materials):
        m.use_nodes=True;nt=m.node_tree;nt.nodes.clear();e=nt.nodes.new('ShaderNodeEmission');ou=nt.nodes.new('ShaderNodeOutputMaterial');nt.links.new(e.outputs[0],ou.inputs[0])
        vc=nt.nodes.new('ShaderNodeVertexColor');vc.layer_name='Neck'
        if mi<2:
            u=nt.nodes.new('ShaderNodeUVMap');u.uv_map='UVMap';t=nt.nodes.new('ShaderNodeTexImage');t.image=imgs[mi];t.image.colorspace_settings.name=cs;nt.links.new(u.outputs[0],t.inputs[0])
            mx=nt.nodes.new('ShaderNodeMixRGB');nt.links.new(vc.outputs[1],mx.inputs[0]);nt.links.new(t.outputs[0],mx.inputs[1])
            if nm=='BaseColor': nt.links.new(vc.outputs[0],mx.inputs[2])
            else: mx.inputs[2].default_value=(.5,.5,1,1)
            nt.links.new(mx.outputs[0],e.inputs[0])
        elif nm=='BaseColor': nt.links.new(vc.outputs[0],e.inputs[0])
        else: e.inputs[0].default_value=(.5,.5,1,1)
        k=nt.nodes.new('ShaderNodeTexImage');k.image=im;nt.nodes.active=k;k.select=True
    bpy.ops.object.bake(type='EMIT',margin=10,use_clear=True)
    jpg=nm=='BaseColor';sc.render.image_settings.file_format='JPEG' if jpg else 'PNG';sc.render.image_settings.quality=95
    im.filepath_raw=OUT+NAME+'_'+nm+('.jpg' if jpg else '.png');im.file_format='JPEG' if jpg else 'PNG';im.save()
o.data.uv_layers.remove(o.data.uv_layers['UVMap']);o.data.uv_layers[0].name='UVMap';o.data.uv_layers[0].active_render=True

# ---- the artist's normals back, except at the seam
seam=o.data.color_attributes['Neck'].data;kd=KDTree(len(NORMALS))
for i,n in enumerate(NORMALS): kd.insert(n[0],i)
kd.balance();d=o.data;inv=W.inverted().to_3x3();cur=[c.vector.copy() for c in d.corner_normals];hit=0
for p in d.polygons:
    if p.material_index==2: continue
    _,i,dist=kd.find(W@p.center)
    if dist>.0004: continue
    hit+=1
    for li in p.loop_indices:
        if seam[li].color[3]>0: continue
        v=W@d.vertices[d.loops[li].vertex_index].co;cur[li]=(W.to_3x3().transposed()@min(NORMALS[i][1],key=lambda t:(t[0]-v).length)[1]).normalized()
d.normals_split_custom_set(cur);print('## normals kept on',hit,'of',len(d.polygons))
d.color_attributes.remove(d.color_attributes['Neck'])
m=bpy.data.materials.new(NAME);m.use_nodes=True
for p in d.polygons: p.material_index=0
d.materials.clear();d.materials.append(m);o.name=d.name=NAME
used={g.group for v in d.vertices for g in v.groups if g.weight>0}
for g in [g for g in o.vertex_groups if g.index not in used and g.name not in arm.data.bones]: o.vertex_groups.remove(g)
print('## groups without a bone',[g.name for g in o.vertex_groups if g.name not in arm.data.bones])
bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL',limit=4);bpy.ops.object.vertex_group_normalize_all(group_select_mode='ALL',lock_active=False)
none=sum(1 for v in d.vertices if sum(g.weight for g in v.groups)<.99);print('## FINAL tris',len(d.polygons),'verts',len(d.vertices),'without weights',none,[x.type for x in o.modifiers])
bpy.ops.object.select_all(action='DESELECT');o.select_set(True);arm.select_set(True);arm.animation_data_clear()
bpy.ops.export_scene.fbx(filepath=OUT+NAME+'.fbx',use_selection=True,object_types={'MESH','ARMATURE'},add_leaf_bones=False,bake_anim=False,path_mode='STRIP',embed_textures=False,apply_scale_options='FBX_SCALE_ALL',mesh_smooth_type='FACE')
# ---- the rig must come back the same: holds and grips of the cutscenes are in the axes of the bones
bpy.ops.wm.read_factory_settings(use_empty=True);_,arm=load(OUT+NAME+'.fbx')
print('## bones',len(bones),len(arm.data.bones),'largest change %.6f'%max(max(abs(a-b) for r,q in zip(bones[n],arm.data.bones[n].matrix_local) for a,b in zip(r,q)) for n in bones))
