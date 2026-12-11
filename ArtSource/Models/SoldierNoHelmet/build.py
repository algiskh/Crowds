# Blender 5.2 batch script: helmetless skin of the UCP soldier = SoldierUCP (rig, weights, body) with another head.
#   blender -b --factory-startup -P ArtSource/Models/SoldierNoHelmet/build.py -- survivor   the player's Survivor head
#   blender -b --factory-startup -P ArtSource/Models/SoldierNoHelmet/build.py -- ucp        the SurvivorUCP head
# Cuts the helmet/head faces off the soldier and the head off the survivor (by height + texture colour), extends the neck
# into the collar, weights it to Head/Neck, repacks the UVs into one 2048 atlas and bakes colour + normal map.
# Output: Assets/Model/SoldierUCP_Survivor/ or SoldierUCP_NoHelmet/. Then Unity: Tools > Crowds > Content > Build Ally Soldier.
import numpy as np
import bpy,bmesh,sys,math,os
from mathutils import Vector,Matrix
HERE=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'
P=os.path.abspath(HERE+'../../../Assets/Model').replace('\\','/')+'/'
S=HERE
SOL_C=P+'SoldierUCP/SoldierUCP_BaseColor.jpg'
SOL_N=P+'SoldierUCP/SoldierUCP_Normal.png'
BOY='survivor' in sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else False
HEAD_C=P+'Survivor/boy_5k_BaseColor.png' if BOY else S+'SurvivorUCP_Color.jpeg'
HEAD_N=P+'Survivor/boy_5k_Normal.png' if BOY else S+'SurvivorUCP_NormalGL.png'
def load_soldier():
    bpy.ops.import_scene.fbx(filepath=P+'SoldierUCP/Animations/SoldierUCP.fbx')
    o=[x for x in bpy.context.selected_objects if x.type=='MESH'][0]
    return o,o.parent
def load_survivor(scale=1.8):
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.import_scene.gltf(filepath=P+'SurvivorUCP/ucp_winter_soldier_tpose.glb',merge_vertices=True)
    o=[x for x in bpy.context.selected_objects if x.type=='MESH'][0]
    m=Matrix.Translation((0,0,scale/2))@Matrix.Scale(scale,4)@Matrix.Rotation(-math.pi/2,4,'Z')@o.matrix_world
    o.data.transform(m);o.matrix_world=Matrix()
    return o
NORMALS=[]
def load_boy(scale=1.8):
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.import_scene.fbx(filepath=P+'Survivor/survivor_boy_5k.fbx')
    sel=list(bpy.context.selected_objects)
    o=[x for x in sel if x.type=='MESH'][0]
    m=Matrix.Translation((.0105,-.022,.0))  # x: the source head sits off the body's symmetry plane
    m=m@Matrix.Scale(scale,4)@Matrix.Translation((0,0,.5))@Matrix.Rotation(-math.pi/2,4,'Z')@o.matrix_world
    o.parent=None;o.modifiers.clear();o.vertex_groups.clear();o.data.transform(m);o.matrix_world=Matrix()
    for x in sel:
        if x is not o: bpy.data.objects.remove(x)
    # the artist's normals (lost by the weld below): face centre, (corner position, normal) x3
    d=o.data;cn=d.corner_normals
    NORMALS.extend((p.center.copy(),[(d.vertices[d.loops[i].vertex_index].co.copy(),cn[i].vector.copy()) for i in p.loop_indices]) for p in d.polygons)
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.0002)   # split along the UV seams
    if any(len(f.verts)>3 for f in bm.faces): bmesh.ops.triangulate(bm,faces=bm.faces[:])
    bm.to_mesh(o.data);bm.free();o.data.update()
    return o
def boy_keep(o):
    c=facecol(o,HEAD_C);r=[]
    for p in o.data.polygons:
        q=p.center;k=c[p.index];warm=k[0]-k[2];lum=k.mean()
        skin=warm>.14
        stripe=lum>.35 and warm<.14
        hair=warm>.025 and lum<.3
        col=1.545+.6*(q.y-.08)                    # plane of the jacket's collar
        r.append(abs(q.x)<.16 and (q.z>1.62 or (skin and q.z>1.43 and abs(q.x)<.09) or (hair and q.z>col)) and not (stripe and q.z<1.6))
    return r
def mat(name,color,wire=False):
    m=bpy.data.materials.new(name);m.use_nodes=True;nt=m.node_tree;nt.nodes.clear()
    t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(color,check_existing=True)
    d=nt.nodes.new('ShaderNodeBsdfDiffuse');om=nt.nodes.new('ShaderNodeOutputMaterial')
    nt.links.new(t.outputs[0],d.inputs[0]);out=d.outputs[0]
    if wire:
        w=nt.nodes.new('ShaderNodeWireframe');w.use_pixel_size=True;w.inputs[0].default_value=1.2
        e=nt.nodes.new('ShaderNodeEmission');e.inputs[0].default_value=(1,.1,.1,1)
        x=nt.nodes.new('ShaderNodeMixShader');nt.links.new(w.outputs[0],x.inputs[0]);nt.links.new(out,x.inputs[1]);nt.links.new(e.outputs[0],x.inputs[2]);out=x.outputs[0]
    nt.links.new(out,om.inputs[0]);return m
def setm(o,m):
    o.data.materials.clear();o.data.materials.append(m)
def facecol(o,img):
    im=bpy.data.images.load(img,check_existing=True);W,H=im.size
    px=np.empty(W*H*4,np.float32);im.pixels.foreach_get(px);px=px.reshape(H,W,4)[...,:3]
    uv=o.data.uv_layers[0].data;out=[]
    for p in o.data.polygons:
        u=[np.array(uv[i].uv) for i in p.loop_indices];acc=[]
        for a in (.15,.33,.6):
            for b in (.15,.33,.6):
                if a+b<=.9:
                    q=u[0]*(1-a-b)+u[1]*a+u[2]*b;acc.append(px[int(q[1]%1*H)%H,int(q[0]%1*W)%W])
        out.append(np.mean(acc,0))
    return np.array(out)
def soldier_del(o):
    c=facecol(o,SOL_C);r=[]
    for p in o.data.polygons:
        q=o.matrix_world@p.center;k=c[p.index];lum=k.mean();sat=(k.max()-k.min())/max(k.max(),.01)
        pl=1.505+.375*(q.y+.083)
        rad=math.hypot(q.x,q.y-.0)
        camo=lum>.24 and sat<.2
        r.append(q.z>1.597 or (q.z>pl and not camo and abs(q.x)<.1) or (q.z>1.46 and k[0]-k[2]>.04 and abs(q.x)<.1 and q.y<.08))
    return r
def survivor_keep(o):
    c=facecol(o,HEAD_C);r=[]
    for p in o.data.polygons:
        q=o.matrix_world@p.center;k=c[p.index];lum=k.mean();sat=(k.max()-k.min())/max(k.max(),.01)
        camo=sat<.17
        r.append(q.z>1.5 and abs(q.x)<.13 and not camo)
    return r
NAME='SoldierUCP_Survivor' if BOY else 'SoldierUCP_NoHelmet'
OUT=P+NAME+'/';os.makedirs(OUT,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
a,arm=load_soldier();b=load_boy() if BOY else load_survivor()
for n in ('Neck','Head','HeadTop_End','Spine2'):
    x=arm.data.bones.get('mixamorig:'+n)
    if x: print('BONE',n,tuple(round(v,3) for v in arm.matrix_world@x.head_local))
ra=soldier_del(a);rb=boy_keep(b) if BOY else survivor_keep(b);cb=facecol(b,HEAD_C)
for p in ([] if BOY else b.data.polygons):
    q=p.center;k=cb[p.index];lum=k.mean()
    pl=1.5+.726*(q.y+.043)
    if q.z>1.655 and abs(q.x)<.13: rb[p.index]=True
    elif lum<.22 and q.z<pl+(.014 if abs(q.x)>.06 else -.012): rb[p.index]=False
    elif q.z<1.565 and k[0]-k[2]<.12: rb[p.index]=False
def keepfaces(o,flags):
    bm=bmesh.new();bm.from_mesh(o.data);bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm,geom=[bm.faces[i] for i,x in enumerate(flags) if not x],context='FACES')
    # only the biggest connected piece (by edges)
    seen=set();best=[];sizes=[]
    for f in bm.faces:
        if f in seen: continue
        st=[f];seen.add(f);c=[]
        while st:
            g=st.pop();c.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h);st.append(h)
        sizes.append(len(c))
        if len(c)>len(best): best=c
    best=set(best);drop=[f for f in bm.faces if f not in best];print(o.name,'dropped loose faces',len(drop),'kept',len(best),sorted(sizes)[-6:])
    bmesh.ops.delete(bm,geom=drop,context='FACES')
    return bm
bm=keepfaces(a,[not x for x in ra]);bm.to_mesh(a.data)
bm=keepfaces(b,rb)
# neck: pull the open lower rim down into the collar
edges=[e for e in bm.edges if e.is_boundary and all(v.co.z<1.6 for v in e.verts)]
print('rim edges',len(edges))
r=bmesh.ops.extrude_edge_only(bm,edges=edges)
vs=[g for g in r['geom'] if isinstance(g,bmesh.types.BMVert)]
for v in vs: v.co.x*=.95;v.co.y=.01+(v.co.y-.01)*.95;v.co.z-=.05
bmesh.ops.recalc_face_normals(bm,faces=[f for f in bm.faces if all(v in set(vs) or True for v in f.verts) and any(v in vs for v in f.verts)])
bmesh.ops.triangulate(bm,faces=bm.faces[:])
uvl=bm.loops.layers.uv.verify();nv=set(vs)
img=bpy.data.images.load(HEAD_C,check_existing=True);W,H=img.size
px=np.empty(W*H*4,np.float32);img.pixels.foreach_get(px);px=px.reshape(H,W,4)
def col(f):
    u=sum((l[uvl].uv for l in f.loops),Vector((0,0)))/3;return px[int(u.y*H)%H,int(u.x*W)%W,:3]
neck=[f for f in bm.faces if not any(v in nv for v in f.verts) and (1.46 if BOY else 1.51)<f.calc_center_median().z<1.555 and f.calc_center_median().y<.02 and abs(f.calc_center_median().x)<.06 and f.normal.z<.1]
neck=[f for f in neck if col(f)[0]-col(f)[2]>.2 and col(f)[0]<.75]
src=max(neck,key=lambda f:f.calc_area());print('neck patch',col(src),len(neck))
suv=[l[uvl].uv.copy() for l in src.loops]
for f in bm.faces:
    if any(v in nv for v in f.verts):
        for l,u in zip(f.loops,suv): l[uvl].uv=u
if BOY:
    def samples(f):
        u=[l[uvl].uv for l in f.loops];o=[]
        for x in range(1,8):
            for y in range(1,8-x):
                q=u[0]*(1-(x+y)/8)+u[1]*x/8+u[2]*y/8;o.append(px[int(q.y*H)%H,int(q.x*W)%W,:3])
        return np.array(o)
    hair=max((f for f in bm.faces if f.calc_center_median().z>1.72 and .12<samples(f).mean()<.3 and samples(f).std()<.03),key=lambda f:f.calc_area())
    skin=np.array(col(src)).copy();huv=[l[uvl].uv.copy() for l in hair.loops];nb=nd=0
    for f in bm.faces:
        if any(v in nv for v in f.verts): continue
        c=f.calc_center_median();sm=samples(f).mean(1)
        if c.z>1.6 and (sm<.04).mean()>.5:                                   # never painted in the source texture
            nb+=1
            for l,u in zip(f.loops,huv): l[uvl].uv=u
        elif c.z<1.585 and -.035<c.y<.045 and abs(c.x)>.04 and sm.min()<.36: # the jacket painted on the neck: skin over it
            nd+=1;u=[Vector((l[uvl].uv.x*W,l[uvl].uv.y*H)) for l in f.loops]
            x0,x1=int(min(q.x for q in u))-3,int(max(q.x for q in u))+4;y0,y1=int(min(q.y for q in u))-3,int(max(q.y for q in u))+4
            e1,e2=u[1]-u[0],u[2]-u[0];det=e1.cross(e2)
            if abs(det)<1e-6: continue
            for y in range(max(y0,0),min(y1,H)):
                for x in range(max(x0,0),min(x1,W)):
                    q=Vector((x+.5,y+.5))-u[0];s_=q.cross(e2)/det;t_=e1.cross(q)/det
                    if min(s_,t_,1-s_-t_)<-.06: continue
                    k=min(1,max(0,(.46-px[y,x,:3].mean())/.08))
                    px[y,x,:3]=px[y,x,:3]*(1-k)+skin*k
    import tempfile
    im=bpy.data.images.new('head_fixed',W,H,alpha=False);im.pixels.foreach_set(px.ravel())
    HEAD_C=tempfile.gettempdir().replace('\\','/')+'/crowds_head_fixed.png';im.filepath_raw=HEAD_C;im.file_format='PNG';im.save()
    print('repainted: hair',nb,'neck',nd)
bm.normal_update();bm.to_mesh(b.data)
print('head tris',len(b.data.polygons),'body tris',len(a.data.polygons))
# weights
zh=(arm.matrix_world@arm.data.bones['mixamorig:Head'].head_local)
gH=b.vertex_groups.new(name='mixamorig:Head');gN=b.vertex_groups.new(name='mixamorig:Neck')
for v in b.data.vertices:
    h=v.co.z-.375*(v.co.y+.083)          # height above the tilted collar plane
    t=min(1,max(0,(h-1.475)/(1.525-1.475)));t=t*t*(3-2*t)
    if v.co.z<1.50: t=min(t,.35)
    if t>0: gH.add([v.index],t,'REPLACE')
    if t<1: gN.add([v.index],1-t,'REPLACE')
ma=mat('msol',SOL_C);mb=mat('msur',HEAD_C)
setm(a,ma);setm(b,mb)
for o in (a,b): o.data.uv_layers[0].name='UVMap'
# b into a's local space, join
b.data.transform(a.matrix_world.inverted()@b.matrix_world);b.matrix_world=a.matrix_world.copy()
bpy.ops.object.select_all(action='DESELECT');b.select_set(True);a.select_set(True);bpy.context.view_layer.objects.active=a;bpy.ops.object.join()
# atlas
new=a.data.uv_layers.new(name='Atlas');a.data.uv_layers.active=new
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.pack_islands(rotate=False,scale=True,margin_method='FRACTION',margin=.003,shape_method='CONCAVE')
bpy.ops.object.mode_set(mode='OBJECT')
ol=a.data.uv_layers['UVMap'].data;nl=a.data.uv_layers['Atlas'].data
def area(l):
    t=0
    for p in a.data.polygons:
        x,y,z=[l[i].uv for i in p.loop_indices];t+=abs((y-x).cross(z-x))/2
    return t
ao,an=area(ol),area(nl);print('uv area old %.3f new %.3f linear scale %.3f'%(ao,an,(an/ao)**.5))
s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.samples=1;s.cycles.device='CPU'
for nm,files,cs in (('BaseColor',(SOL_C,HEAD_C),'sRGB'),('Normal',(SOL_N,HEAD_N),'Non-Color')):
    im=bpy.data.images.new(nm,2048,2048,alpha=False);im.colorspace_settings.name=cs
    for m,f in zip((ma,mb),files):
        nt=m.node_tree;nt.nodes.clear()
        u=nt.nodes.new('ShaderNodeUVMap');u.uv_map='UVMap'
        t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(f);t.image.colorspace_settings.name=cs
        e=nt.nodes.new('ShaderNodeEmission');o=nt.nodes.new('ShaderNodeOutputMaterial')
        nt.links.new(u.outputs[0],t.inputs[0]);nt.links.new(t.outputs[0],e.inputs[0]);nt.links.new(e.outputs[0],o.inputs[0])
        k=nt.nodes.new('ShaderNodeTexImage');k.image=im;nt.nodes.active=k
    a.data.uv_layers.active=a.data.uv_layers['Atlas']
    bpy.ops.object.bake(type='EMIT',margin=12,use_clear=True)
    ext='.jpg' if nm=='BaseColor' else '.png'
    s.render.image_settings.file_format='JPEG' if ext=='.jpg' else 'PNG';s.render.image_settings.quality=94
    im.filepath_raw=OUT+NAME+'_'+nm+ext;im.file_format='JPEG' if ext=='.jpg' else 'PNG';im.save()
s.render.image_settings.file_format='PNG'
a.data.uv_layers.remove(a.data.uv_layers['UVMap']);a.data.uv_layers[0].name='UVMap';a.data.uv_layers[0].active_render=True
m=bpy.data.materials.new(NAME);m.use_nodes=True
t=m.node_tree.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(OUT+NAME+'_BaseColor.jpg');m.node_tree.links.new(t.outputs[0],m.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
for p in a.data.polygons: p.material_index=0
setm(a,m);a.name=a.data.name=NAME
for p in a.data.polygons: p.use_smooth=True
if NORMALS:
    from mathutils.kdtree import KDTree
    kd=KDTree(len(NORMALS))
    for i,n in enumerate(NORMALS): kd.insert(n[0],i)
    kd.balance();d=a.data;mw=a.matrix_world;inv=mw.inverted().to_3x3();nr=[c.vector.copy() for c in d.corner_normals];hit=0
    for p in d.polygons:
        w=mw@p.center
        if w.z<1.4: continue
        _,i,dist=kd.find(w)
        if dist>.0005: continue
        hit+=1
        for li in p.loop_indices:
            v=mw@d.vertices[d.loops[li].vertex_index].co
            nr[li]=(inv@min(NORMALS[i][1],key=lambda t:(t[0]-v).length)[1]).normalized()
    d.normals_split_custom_set(nr);print('normals restored on',hit,'faces')
# at most 4 weights, normalised
bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL',limit=4);bpy.ops.object.vertex_group_normalize_all(group_select_mode='ALL',lock_active=False)
if os.environ.get('SAVE_BLEND'): bpy.ops.wm.save_as_mainfile(filepath=os.environ['SAVE_BLEND'])
print('FINAL tris',len(a.data.polygons),'verts',len(a.data.vertices),[x.name for x in a.modifiers])
bpy.ops.object.select_all(action='DESELECT');a.select_set(True);arm.select_set(True)
arm.animation_data_clear()
bpy.ops.export_scene.fbx(filepath=OUT+NAME+'.fbx',use_selection=True,object_types={'MESH','ARMATURE'},add_leaf_bones=False,bake_anim=False,path_mode='STRIP',embed_textures=False,apply_scale_options='FBX_SCALE_ALL',mesh_smooth_type='FACE')
