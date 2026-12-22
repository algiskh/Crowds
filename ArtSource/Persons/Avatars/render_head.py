# Head render for a dialogue avatar (Blender, see ArtSource/Persons/Avatars/README.md).
# blender -b --factory-startup -P render_head.py -- <model.glb|fbx> <+1|-1 face side> <out.png> <size> <samples> [span cz yaw pitch flip texture]
import bpy,sys,mathutils,math
import numpy as np
a=sys.argv[sys.argv.index('--')+1:]
p,sign,out,size,samples=a[0],float(a[1]),a[2],int(a[3]),int(a[4])
span=float(a[5]) if len(a)>5 else .17; cz=float(a[6]) if len(a)>6 else .085; yaw=float(a[7]) if len(a)>7 else 0; pitch=float(a[8]) if len(a)>8 else 0; flip=len(a)>9 and a[9]=='1'; tex=a[10] if len(a)>10 else ''
bpy.ops.wm.read_factory_settings(use_empty=True)
if p.endswith('.glb'): bpy.ops.import_scene.gltf(filepath=p)
else: bpy.ops.import_scene.fbx(filepath=p)
ms=[o for o in bpy.data.objects if o.type=='MESH']
if flip:
    for o in bpy.data.objects:
        if o.parent is None: o.rotation_mode='XYZ';o.rotation_euler.rotate(mathutils.Euler((0,math.pi,0)) if False else mathutils.Euler((math.pi,0,0)))
    bpy.context.view_layer.update()
if tex:
    img=bpy.data.images.load(tex)
    for o in ms:
        for m in o.data.materials:
            for n in m.node_tree.nodes:
                if n.type=='TEX_IMAGE' and 'Normal' not in (n.image.name if n.image else 'x') and (n.image is None or n.image.size[0]==0): n.image=img
dg=bpy.context.evaluated_depsgraph_get()
for m in bpy.data.materials:
    if not m.use_nodes: continue
    for n in m.node_tree.nodes:
        if n.type=='BSDF_PRINCIPLED':
            r=n.inputs['Roughness']
            for l in list(r.links): m.node_tree.links.remove(l)
            r.default_value=.62;n.inputs['Specular IOR Level'].default_value=.35
            mt=n.inputs['Metallic']
            if 'Pewter' not in m.name:
                for l in list(mt.links): m.node_tree.links.remove(l)
                mt.default_value=0
V=np.concatenate([np.array([o.matrix_world@v.co for v in o.evaluated_get(dg).to_mesh().vertices]) for o in ms])
zmax,zmin=V[:,2].max(),V[:,2].min();H=zmax-zmin
ext=V.max(0)-V.min(0)
fa=1 if ext[0]>ext[1] else 0  # face axis is the narrow horizontal one
Hd=V[V[:,2]>zmax-.13*H];c=(Hd.min(0)+Hd.max(0))/2;c[2]=zmax-cz*H
d=np.zeros(3);d[fa]=sign
d=mathutils.Vector(d)
d.rotate(mathutils.Euler((0,0,math.radians(yaw))));d.z=math.tan(math.radians(pitch));d.normalize()
sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.samples=samples;sc.cycles.use_denoising=True;sc.view_settings.view_transform='Standard'
sc.render.film_transparent=True;sc.render.resolution_x=sc.render.resolution_y=size
w=bpy.data.worlds.new('w');w.use_nodes=True;w.node_tree.nodes['Background'].inputs[0].default_value=(.55,.6,.68,1);w.node_tree.nodes['Background'].inputs[1].default_value=.35;sc.world=w
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c'));sc.collection.objects.link(cam);sc.camera=cam
dist=span*H*6.5;cam.data.lens=85;cam.data.sensor_width=36
C=mathutils.Vector(c);cam.location=C+d*dist;cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler()
cam.data.angle=2*math.atan(span*H/2/dist)
def light(name,dirv,energy,sz,col=(1,1,1)):
    L=bpy.data.lights.new(name,'AREA');L.energy=energy*(H**2);L.size=sz*H;L.color=col
    o=bpy.data.objects.new(name,L);sc.collection.objects.link(o)
    v=mathutils.Vector(dirv);v.normalize();o.location=C+v*(.9*H);o.rotation_euler=(-v).to_track_quat('-Z','Y').to_euler()
f=mathutils.Vector(d);side=mathutils.Vector((0,0,1)).cross(f)
light('key',f*1+side*.8+mathutils.Vector((0,0,.6)),18,.5,(1,.96,.9))
light('fill',f*1-side*.9+mathutils.Vector((0,0,.1)),7,.7,(.85,.9,1))
light('rim',-f*1-side*.6+mathutils.Vector((0,0,.8)),30,.3,(.9,.95,1))
sc.render.filepath=out;bpy.ops.render.render(write_still=True)
