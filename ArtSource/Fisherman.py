"""Blender background build, run from project root. Units are metres."""
import bpy as b, math, os
from mathutils import Quaternion, Vector
from math import sin,cos,pi
b.ops.wm.read_factory_settings(use_empty=True)
path=os.path.abspath('Assets/_Prefabs/Npc/Fisherman')
colors=['cf8659','e9a443','b07023','dbc195','f6eddb','483127','84512d','a83223','eeac79','282021','bd9565','563c28','efc574','fff8eb','804b38','d59232']
im=b.data.images.new('DayTrip',512,512)
pixels=[]
for y in range(512):
 for x in range(512):
  c=bytes.fromhex(colors[y//128*4+x//128])
  v=.90+.09*(y%128)/128+.015*sin(x*12+y*9)+.01*cos(y*3)
  pixels.extend([i*v/255 for i in c]+[1])
im.pixels[:]=pixels
im.filepath_raw=path+'.png'
im.file_format='PNG'
im.save()
mat=b.data.materials.new('DayTrip')
mat.use_nodes=True
nt=mat.node_tree
tex=nt.nodes.new('ShaderNodeTexImage');tex.image=im
nt.links.new(tex.outputs[0],nt.nodes.get('Principled BSDF').inputs['Base Color'])
b.ops.object.armature_add(enter_editmode=True)
rig=b.context.object;rig.name='FishermanRig'
bones=rig.data.edit_bones;bones.remove(bones[0])
def bone(name,parent,h,t):
 o=bones.new('mixamorig:'+name);o.head=h;o.tail=t
 if parent:o.parent=bones['mixamorig:'+parent]
bone('Hips',None,(0,0,.91),(0,0,1))
bone('Spine','Hips',(0,0,1),(0,0,1.18))
bone('Spine1','Spine',(0,0,1.18),(0,0,1.36))
bone('Spine2','Spine1',(0,0,1.36),(0,0,1.47))
bone('Neck','Spine2',(0,0,1.47),(0,0,1.55))
bone('Head','Neck',(0,0,1.55),(0,0,1.78))
verts=[];faces=[];groups={};uv=[]
def part(g,c,rings,n=10,arm=False):
 n=max(4,round(n*.77))
 k=len(verts)
 for z,x,y,w,d in rings:
  for i in range(n):
   a=(i+.5)*2*pi/n
   p=(x+w*sin(a),y-d*cos(a),z)
   verts.append((p[2],p[1],p[0]) if arm else p)
   groups.setdefault('mixamorig:'+g,[]).append(len(verts)-1)
 for j in range(len(rings)-1):
  for i in range(n):
   a=k+j*n+i;d=k+j*n+(i+1)%n
   faces.append((a,d,d+n,a+n));uv.append(c)
 faces.extend([tuple(range(k,k+n))[::-1],tuple(range(len(verts)-n,len(verts)))]);uv.extend([c,c])
 if arm:
  for i in range(len(faces)-(len(rings)-1)*n-2,len(faces)):faces[i]=faces[i][::-1]
def oval(g,c,x,y,z,w,d,h,n=8):
 part(g,c,[(z+h*a,x,y,w*f,d*f) for a,f in [(-1,.52),(-.24,1),(.48,.92),(1,.42)]],n)
part('Spine',1,[(.84,0,0,.208,.15),(.98,0,0,.18,.146),(1.1,0,-.013,.185,.15),(1.32,0,0,.21,.14),(1.43,0,0,.226,.12),(1.48,0,0,.095,.085)],16)
oval('Neck',0,0,0,1.51,.072,.07,.092)
part('Head',8,[(1.519,0,-.04,.054,.064),(1.57,0,-.02,.087,.094),(1.65,0,0,.103,.119),(1.72,0,0,.098,.103),(1.755,0,.01,.067,.067)],12)
oval('Head',5,0,.014,1.728,.111,.124,.055,12)
oval('Head',0,0,-.117,1.614,.02,.026,.032)
oval('Head',14,0,-.111,1.571,.036,.009,.006)
oval('Spine',15,.093,-.126,1.285,.058,.014,.056)
for i in range(6):oval('Spine',12,0,-.144-.012*sin(i*.7),.9+.09*i,.01,.012,.01,6)
for s,name in [(1,'Left'),(-1,'Right')]:
 x=s*.104
 bone(name+'UpLeg','Hips',(x,0,.91),(x,0,.49))
 bone(name+'Leg',name+'UpLeg',(x,0,.49),(x,0,.1))
 bone(name+'Foot',name+'Leg',(x,0,.1),(x,-.18,.05))
 for g,p,a,d in [('Shoulder','Spine2',.05,.19),('Arm',name+'Shoulder',.19,.47),('ForeArm',name+'Arm',.47,.74),('Hand',name+'ForeArm',.74,.90)]:
  bone(name+g,p,(a*s,0,1.398),(d*s,0,1.398))
 oval('Head',0,s*.098,.004,1.61,.024,.021,.036)
 oval('Head',5,s*.087,.032,1.677,.022,.071,.061)
 for c,y,z,w,h in [(13,-.11,1.64,.022,.011),(9,-.119,1.64,.008,.01),(5,-.11,1.663,.03,.008)]:oval('Head',c,s*.04,y,z,w,.008,h,6)
 oval('Spine2',2,s*.071,-.105,1.422,.048,.036,.062)
 part(name+'UpLeg',3,[(z,x,0,w,d) for z,w,d in [(.49,.089,.092),(.53,.094,.1),(.79,.106,.13),(.94,.093,.122)]])
 part(name+'Leg',0,[(z,x,0,w,w) for z,w in [(.09,.039),(.33,.072),(.45,.061),(.54,.075)]])
 oval(name+'Leg',4,x,0,.159,.06,.062,.082)
 for c,z,h in [(9,.024,.024),(6,.077,.064)]:oval(name+'Foot',c,x,-.056,z,.079,.151,h)
 def sleeve(g,c,*rows):
  part(name+g,c,sorted([(s*a,1.398,0,r,r) for a,r in rows]),10,True)
 sleeve('Arm',1,(.13,.079),(.208,.105),(.365,.095))
 sleeve('Arm',8,(.3,.071),(.4,.062),(.49,.053))
 sleeve('ForeArm',8,(.448,.052),(.54,.06),(.748,.034))
 if s==1:
  sleeve('ForeArm',4,(.518,.062),(.55,.067),(.681,.051))
  oval(name+'ForeArm',7,.589,-.059,1.413,.022,.007,.015)
 oval(name+'Hand',8,s*.8,0,1.398,.084,.032,.05)
 oval(name+'Hand',8,s*.78,-.012,1.448,.046,.021,.024,6)
 for i in range(4):oval(name+'Hand',8,s*.87,0,1.362+i*.023,.051-.005*abs(i-2),.014,.011,5)
b.ops.object.mode_set(mode='OBJECT')
mesh=b.data.meshes.new('DayTrip');mesh.from_pydata(verts,[],faces);mesh.update()
obj=b.data.objects.new('DayTrip',mesh);b.context.collection.objects.link(obj)
obj.parent=rig;obj.modifiers.new('Skin','ARMATURE').object=rig
for g,ids in groups.items():obj.vertex_groups.new(name=g).add(ids,1,'REPLACE')
layer=mesh.uv_layers.new()
for poly,c in zip(mesh.polygons,uv):
 for i in poly.loop_indices:
  v=verts[mesh.loops[i].vertex_index]
  layer.data[i].uv=((c%4+.5+v[0]*.44)/4,(c//4+.06+v[2]*.49)/4)
mesh.materials.append(mat)
scene=b.context.scene;scene.render.fps=24;scene.frame_end=192;scene.frame_start=0
def pose(g,f,rx=0,ry=0,rz=0):
 p=rig.pose.bones['mixamorig:'+g];q=p.bone.matrix_local.to_quaternion()
 p.rotation_quaternion=q.inverted() @ Quaternion((1,0,0),math.radians(rx)) @ Quaternion((0,1,0),math.radians(ry)) @ Quaternion((0,0,1),math.radians(rz)) @ q
 p.keyframe_insert('rotation_quaternion',frame=f)
for f in list(range(0,97,6))+[108,120,128,134,144,151,159,165,175,192]:
 t=f/24;wave=sin(t*2*pi);lift=min(1,max(0,(f-60)/33));fall=min(1,max(0,(f-144)/21))
 pose('Hips',f,-90*fall)
 p=rig.pose.bones['mixamorig:Hips']
 p.location=p.bone.matrix_local.to_quaternion().inverted() @ Vector((0,.93*fall,-.79*fall-.028*abs(wave)*(f<96)))
 p.keyframe_insert('location',frame=f)
 pose('Spine',f,10-8*lift-13*sin(pi*fall))
 pose('Head',f,6-15*lift+10*fall,0,6*sin(t*3))
 for s,n in [(1,'Left'),(-1,'Right')]:
  a=wave*s if f<96 else 0
  pose(n+'UpLeg',f,24*a+22*sin(pi*fall))
  pose(n+'Leg',f,-max(0,-a)*23-39*sin(pi*fall))
  pose(n+'Arm',f,-a*13,s*(76-102*lift+84*fall),-s*6)
  pose(n+'ForeArm',f,0,-s*(lift*(39+6*sin(6*t))*(1-fall)), -s*14)
rig.animation_data.action.name='Approach_Surrender_Fall'
scene.frame_set(0)
im.pack()
print('Triangles',sum(len(p.vertices)-2 for p in mesh.polygons))
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=os.path.abspath('ArtSource/Fisherman.blend'))
b.ops.export_scene.fbx(filepath=path+'.fbx',add_leaf_bones=False,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,apply_scale_options='FBX_SCALE_UNITS')