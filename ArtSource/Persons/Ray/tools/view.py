# Ray cutscene face pipeline, see Docs/tasks/T-022.md. Work files go to Temp/RayFace (create it first).

import bpy,mathutils,sys
import numpy as np
S='E:/Projects/Crowds/Temp/RayFace/';flat='flat' in sys.argv
bpy.ops.wm.open_mainfile(filepath=S+'lo.blend')
o=bpy.data.objects['Ray'];m=bpy.data.materials.new('v');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF']
t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(S+'Ray_BaseColor.png');nt.links.new(t.outputs[0],b.inputs['Base Color'])
nn=nt.nodes.new('ShaderNodeTexImage');nn.image=bpy.data.images.load(S+'Ray_Normal.png');nn.image.colorspace_settings.name='Non-Color';nm=nt.nodes.new('ShaderNodeNormalMap');nt.links.new(nn.outputs[0],nm.inputs['Color']);nt.links.new(nm.outputs[0],b.inputs['Normal'])
b.inputs['Roughness'].default_value=.75;b.inputs['Specular IOR Level'].default_value=.3
o.data.materials.clear();o.data.materials.append(m)
sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.samples=24;sc.cycles.use_denoising=False;sc.view_settings.view_transform='Standard'
w=bpy.data.worlds.new('w');w.use_nodes=True;w.node_tree.nodes['Background'].inputs[0].default_value=(.75,.78,.82,1);w.node_tree.nodes['Background'].inputs[1].default_value=.75;sc.world=w
l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN'));l.data.energy=1.6;l.rotation_euler=(.9,0,-.5);sc.collection.objects.link(l)
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c'));sc.collection.objects.link(cam);sc.camera=cam;cam.data.type='ORTHO'
sc.render.resolution_x=sc.render.resolution_y=800
V=np.array([v.co for v in o.data.vertices])
def shot(n,d,c,s):
    d=mathutils.Vector(d).normalized();cam.location=mathutils.Vector(c)+d*3;cam.rotation_euler=d.to_track_quat('Z','Y').to_euler();cam.data.ortho_scale=s;sc.render.filepath=S+'v_'+n+'.png';bpy.ops.render.render(write_still=True)
hd=(0,0,1.65)
shot('face',(0,-1,0),(0,0,1.62),.26);shot('head34',(.8,-1,.1),hd,.36);shot('head34r',(-.8,-1,.1),hd,.36)
T=V[V[:,0]>V[:,0].max()-.198];h=(T.min(0)+T.max(0))/2
shot('hf',(0,-1,0),h,.25);shot('hb',(0,1,0),h,.25);shot('body',(0,-1,0),(0,0,.9),1.9)
