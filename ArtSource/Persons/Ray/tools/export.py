# Ray cutscene face pipeline, see Docs/tasks/T-022.md. Work files go to Temp/RayFace (create it first).

import bpy,math,mathutils
import numpy as np
S='E:/Projects/Crowds/Temp/RayFace/';D='E:/Projects/Crowds/ArtSource/Persons/Ray/'
bpy.ops.wm.open_mainfile(filepath=S+'lo.blend')
o=bpy.data.objects['Ray'];me=o.data
V=np.zeros(len(me.vertices)*3);me.vertices.foreach_get('co',V);V=V.reshape(-1,3);R=V.copy()
for sg in(1,-1):
    X=V[:,0]*sg;m=(X>.27)&(V[:,2]>1.2)
    gx=np.arange(.27,.70,.02);cy=[];cz=[]
    for g in gx:
        k=m&(np.abs(X-g)<.02);q=V[k];cy.append((q[:,1].min()+q[:,1].max())/2);cz.append((q[:,2].min()+q[:,2].max())/2)
    # straight axis through the sleeve and the wrist
    py=np.polyfit(gx,cy,1);pz=np.polyfit(gx,cz,1);print('INFO axis',sg,py,pz)
    t=np.clip((X-.30)/(.66-.30),0,1);t=t*t*(3-2*t);a=t*math.pi/2
    ay=np.polyval(py,X);az=np.polyval(pz,X);dy=V[:,1]-ay;dz=V[:,2]-az
    R[m,1]=(ay+dy*np.cos(a)-dz*np.sin(a))[m];R[m,2]=(az+dy*np.sin(a)+dz*np.cos(a))[m]
me.vertices.foreach_set('co',R.ravel());me.update()
mat=bpy.data.materials.new('Ray_Cutscene');mat.use_nodes=True;nt=mat.node_tree;b=nt.nodes['Principled BSDF']
t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(D+'Ray_Cutscene_BaseColor.jpg');nt.links.new(t.outputs[0],b.inputs['Base Color'])
n=nt.nodes.new('ShaderNodeTexImage');n.image=bpy.data.images.load(D+'Ray_Cutscene_Normal.png');n.image.colorspace_settings.name='Non-Color';nm=nt.nodes.new('ShaderNodeNormalMap');nt.links.new(n.outputs[0],nm.inputs['Color']);nt.links.new(nm.outputs[0],b.inputs['Normal'])
b.inputs['Roughness'].default_value=.75;b.inputs['Metallic'].default_value=0
me.materials.clear();me.materials.append(mat)
for x in bpy.context.scene.objects: x.select_set(x==o)
bpy.context.view_layer.objects.active=o
bpy.ops.export_scene.gltf(filepath=D+'Ray_Cutscene.glb',use_selection=True,export_format='GLB',export_yup=True)
print('INFO tris',len(me.polygons),'verts',len(me.vertices))
bpy.ops.wm.save_as_mainfile(filepath=S+'final.blend')
