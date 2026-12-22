# Ray cutscene face pipeline, see Docs/tasks/T-022.md. Work files go to Temp/RayFace (create it first).

import bpy,bmesh,mathutils,math,time
import numpy as np
S='E:/Projects/Crowds/Temp/RayFace/';t0=time.time()
def log(*a): print('INFO',round(time.time()-t0,1),*a,flush=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath='E:/Projects/Crowds/ArtSource/Persons/Ray/Ray_High.glb',merge_vertices=True)
hi=[o for o in bpy.context.scene.objects if o.type=='MESH'][0]
bpy.context.view_layer.objects.active=hi;hi.select_set(True)
bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM');bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
M=mathutils.Matrix(((0,1.8,0,0),(-1.8,0,0,0),(0,0,1.8,.9),(0,0,0,1)))
hi.data.transform(M);hi.data.update();hi.name='hi'
lo=hi.copy();lo.data=hi.data.copy();lo.name='Ray';bpy.context.scene.collection.objects.link(lo)
hi.select_set(False);lo.select_set(True);bpy.context.view_layer.objects.active=lo
V=np.zeros(len(lo.data.vertices)*3);lo.data.vertices.foreach_get('co',V);V=V.reshape(-1,3)
def region(V):
    r=np.zeros(len(V),int);r[V[:,2]>1.52]=1;r[np.abs(V[:,0])>.70]=2;return r
def tris(): 
    T=np.zeros(len(lo.data.polygons)*3,int);lo.data.polygons.foreach_get('vertices',T);return T.reshape(-1,3)
bpy.context.scene.tool_settings.mesh_select_mode=(True,False,False)
for reg,target in((0,17000),(1,17000),(2,9000)):
    V=np.zeros(len(lo.data.vertices)*3);lo.data.vertices.foreach_get('co',V);V=V.reshape(-1,3);r=region(V);T=tris()
    n=(r[T]==reg).all(1).sum()
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='DESELECT');bpy.ops.object.mode_set(mode='OBJECT')
    lo.data.vertices.foreach_set('select',r==reg)
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.decimate(ratio=target/n);bpy.ops.object.mode_set(mode='OBJECT')
    log('region',reg,n,'->',len(lo.data.polygons),'total')
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.quads_convert_to_tris();bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.object.mode_set(mode='OBJECT')
me=lo.data
for p in me.polygons: p.use_smooth=True
if me.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
while me.uv_layers: me.uv_layers.remove(me.uv_layers[0])
uv=me.uv_layers.new(name='UVMap')
# face island: front facing, front-most
C=np.array([p.center for p in me.polygons]);N=np.array([p.normal for p in me.polygons])
px=(C[:,0]/1.8/.2+.5)*2000;py=(.5-((C[:,2]-.9)/1.8-.405)/.2)*2000
dg=bpy.context.evaluated_depsgraph_get()
face=np.zeros(len(C),bool)
bvh=mathutils.bvhtree.BVHTree.FromObject(lo,dg)
for i in np.where((px>615)&(px<1365)&(py>780)&(py<1570)&(N[:,1]<-.22))[0]:
    h=bvh.ray_cast(mathutils.Vector((C[i,0],-2,C[i,2])),mathutils.Vector((0,1,0)));face[i]=h[2]==i
# keep the biggest connected part
bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table();left=set(np.where(face)[0].tolist());best=[]
while left:
    st=[left.pop()];g=[st[0]]
    while st:
        for e in bm.faces[st.pop()].edges:
            for f in e.link_faces:
                if f.index in left: left.discard(f.index);st.append(f.index);g.append(f.index)
    if len(g)>len(best): best=g
bm.free();face[:]=False;face[best]=True;log('face tris',face.sum())
def select(m):
    bpy.ops.object.mode_set(mode='EDIT');bpy.context.scene.tool_settings.mesh_select_mode=(False,False,True);bpy.ops.mesh.select_all(action='DESELECT');bpy.ops.object.mode_set(mode='OBJECT')
    me.polygons.foreach_set('select',m)
select(~face);bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.uv.smart_project(angle_limit=math.radians(60),island_margin=0.001,area_weight=.3)
bpy.ops.object.mode_set(mode='OBJECT')
uv=me.uv_layers[0]
L=np.zeros(len(me.loops)*2);uv.data.foreach_get('uv',L);L=L.reshape(-1,3,2)
VI=np.zeros(len(me.loops),int);me.loops.foreach_get('vertex_index',VI);VI=VI.reshape(-1,3)
V=np.zeros(len(me.vertices)*3);me.vertices.foreach_get('co',V);V=V.reshape(-1,3);P=V[VI]
L[face]=P[face][:,:,[0,2]]
ar3=np.linalg.norm(np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]),axis=1)
d1=L[:,1]-L[:,0];d2=L[:,2]-L[:,0];ar2=np.abs(d1[:,0]*d2[:,1]-d1[:,1]*d2[:,0])
base=np.sqrt(ar2[~face].sum()/ar3[~face].sum())
# islands
key={};par=list(range(len(L)))
def find(a):
    while par[a]!=a: par[a]=par[par[a]];a=par[a]
    return a
for i in range(len(L)):
    for k in range(3):
        a,b=VI[i,k],VI[i,(k+1)%3];ua,ub=L[i,k],L[i,(k+1)%3]
        q=tuple(sorted(((a,round(ua[0],5),round(ua[1],5)),(b,round(ub[0],5),round(ub[1],5)))))
        if q in key: par[find(i)]=find(key[q])
        else: key[q]=i
root=np.array([find(i) for i in range(len(L))]);C=P.mean(1);
for rt in np.unique(root):
    m=root==rt;c=C[m].mean(0)
    s=2.6*base if face[m].any() else (1.7 if c[2]>1.52 else 1.5 if abs(c[0])>.70 else 1.0)
    L[m]*=s
log('islands',len(np.unique(root)))
uv.data.foreach_set('uv',L.ravel())
select(np.ones(len(L),bool));bpy.ops.object.mode_set(mode='EDIT');bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.pack_islands(rotate=True,scale=True,margin_method='ADD',margin=.0015)
bpy.ops.object.mode_set(mode='OBJECT');uv=me.uv_layers[0]
L=np.zeros(len(me.loops)*2);uv.data.foreach_get('uv',L);log('uv range',L.min(),L.max())
fl=L.reshape(-1,3,2)[face].reshape(-1,2);log('face px',(fl.max(0)-fl.min(0))*4096)
NL=np.zeros(len(me.loops)*3);me.corner_normals.foreach_get('vector',NL)
np.savez(S+'mesh.npz',P=P,uv=L.reshape(-1,3,2),N=NL.reshape(-1,3,3),face=face,VI=VI)
# bake
src=hi.data.materials[0];nt=src.node_tree;bs=[n for n in nt.nodes if n.type=='BSDF_PRINCIPLED'][0];out=[n for n in nt.nodes if n.type=='OUTPUT_MATERIAL'][0]
imgs={}
def texof(sock):
    n=sock.links[0].from_node
    while n.type!='TEX_IMAGE': n=[i for i in n.inputs if i.is_linked][0].links[0].from_node
    return n
tc=texof(bs.inputs['Base Color']);tr=texof(bs.inputs['Roughness'])
mat=bpy.data.materials.new('Ray');mat.use_nodes=True;me.materials.clear();me.materials.append(mat);nn=mat.node_tree.nodes
sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.device='CPU';sc.cycles.samples=1
b=sc.render.bake;b.use_selected_to_active=True;b.cage_extrusion=.012;b.max_ray_distance=.03;b.margin=12
hi.select_set(True);lo.select_set(True);bpy.context.view_layer.objects.active=lo
em=nt.nodes.new('ShaderNodeEmission')
for nm in('color','orm','normal'):
    im=bpy.data.images.new(nm,4096,4096,alpha=False,is_data=nm!='color');t=nn.new('ShaderNodeTexImage');t.image=im;nn.active=t
    if nm=='normal':
        nt.links.new(bs.outputs[0],out.inputs[0]);sc.cycles.samples=4;bpy.ops.object.bake(type='NORMAL')
    else:
        nt.links.new((tc if nm=='color' else tr).outputs['Color'],em.inputs[0]);nt.links.new(em.outputs[0],out.inputs[0]);bpy.ops.object.bake(type='EMIT')
    im.filepath_raw=S+'bk_'+nm+'.png';im.file_format='PNG';im.save();log('baked',nm)
bpy.data.objects.remove(hi);bpy.ops.wm.save_as_mainfile(filepath=S+'lo.blend')
