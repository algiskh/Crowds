# Avatar of Ray in the winter uniform (dialogues of the intro): a render of Ray_Winter with the whole head, look of Portrait_Ray.png.
#   blender -b --factory-startup -P ArtSource/Models/RayHead/build.py -- winter Temp/RayWinterFull full
#   blender -b --factory-startup -P ArtSource/Persons/Ray/tools/ava_winter.py -- Temp/RayWinterFull Temp/RayWinterFull/head.png
#   python ArtSource/Persons/Ray/tools/ava_winter.py Temp/RayWinterFull/head.png
import sys
ROOT=__file__.replace('\\','/').split('ArtSource/')[0]
if '--' in sys.argv:
    import bpy,math
    from mathutils import Vector
    src,out=sys.argv[sys.argv.index('--')+1:][:2];f=src.rstrip('/')+'/Ray_Winter'
    bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=f+'.fbx');sc=bpy.context.scene;o=[x for x in sc.objects if x.type=='MESH'][0]
    m=bpy.data.materials.new('v');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(f+'_BaseColor.jpg');nt.links.new(t.outputs[0],b.inputs['Base Color'])
    nn=nt.nodes.new('ShaderNodeTexImage');nn.image=bpy.data.images.load(f+'_Normal.png');nn.image.colorspace_settings.name='Non-Color';nm=nt.nodes.new('ShaderNodeNormalMap');nt.links.new(nn.outputs[0],nm.inputs['Color']);nt.links.new(nm.outputs[0],b.inputs['Normal'])
    b.inputs['Roughness'].default_value=.75;b.inputs['Specular IOR Level'].default_value=.22;o.data.materials.clear();o.data.materials.append(m)
    sc.render.engine='CYCLES';sc.cycles.samples=160;sc.cycles.use_denoising=True;sc.view_settings.view_transform='Standard';sc.render.film_transparent=True;sc.render.resolution_x=sc.render.resolution_y=1024
    w=bpy.data.worlds.new('w');w.use_nodes=True;w.node_tree.nodes['Background'].inputs[0].default_value=(.55,.6,.68,1);w.node_tree.nodes['Background'].inputs[1].default_value=.5;sc.world=w
    C=Vector((0,-.02,1.645));cam=bpy.data.objects.new('c',bpy.data.cameras.new('c'));sc.collection.objects.link(cam);sc.camera=cam;D=2.2;cam.location=C+Vector((0,-D,0));cam.rotation_euler=(math.pi/2,0,0);cam.data.angle=2*math.atan(.17/D)
    def light(d,e,s,c):
        L=bpy.data.lights.new('l','AREA');L.energy=e*3.24;L.size=s*1.8;L.color=c;x=bpy.data.objects.new('l',L);sc.collection.objects.link(x);v=Vector(d).normalized();x.location=C+v*1.62;x.rotation_euler=(-v).to_track_quat('-Z','Y').to_euler()
    light((.55,-1,.45),5.5,.7,(1,.96,.9));light((-.9,-1,.0),2.6,.8,(.85,.9,1));light((-.6,1,.8),10,.3,(.9,.95,1))
    sc.render.filepath=out;bpy.ops.render.render(write_still=True)
else:
    import numpy as np
    from PIL import Image,ImageDraw
    im=np.asarray(Image.open(sys.argv[1]).convert('RGBA')).astype(float);yy,xx=np.mgrid[0:1024,0:1024];r=np.clip(np.hypot((xx-525)/500,(yy-350)/500),0,1)[...,None]
    bg=np.array([112,150,152.])*(1-r)+np.array([44,66,76.])*r;a=im[...,3:]/255
    o=Image.fromarray((im[...,:3]*a+bg*(1-a)).round().clip(0,255).astype('uint8')).resize((512,512),Image.LANCZOS)
    M=Image.new('L',(2048,2048),0);ImageDraw.Draw(M).rounded_rectangle((0,0,2047,2047),int(22/198*2048),fill=255);o.putalpha(M.resize((512,512),Image.LANCZOS))
    o.save(sys.argv[2] if len(sys.argv)>2 else ROOT+'Assets/Sprites/Portraits/Portrait_RayWinter.png')
