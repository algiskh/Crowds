import bpy as b, os,numpy as np
from math import *
os.chdir(os.path.dirname(__file__))
b.ops.wm.read_factory_settings(use_empty=True)
C='eda882 191522 ef1979 892238 e2bd88 303047 fff3d8 afb7be 11101b 904257 39858a 422d46 b4314a ffc753 272236 dcd3ac'.split()
groups={}
g='Jody'
def loft(c,R,n=12,axis=0,s=1):
 V,F,U=groups.setdefault(g,([],[],[]))
 k=len(V)
 for i,(z,x,y,w,d) in enumerate(R):
  for j in range(n):
   a=2*pi*j/n
   X=x+w*sin(a);Y=y-d*cos(a)
   V.append(((X,Y,z),(s*z,Y,X),(X,z,Y))[axis])
  if i:
   for j in range(n):
    p=k+(i-1)*n+j;q=k+(i-1)*n+(j+1)%n
    F.append((p,q,q+n,p+n))
    U.append((c if type(c)==int else c[i-1],[(u/n,v/(len(R)-1)) for u,v in [(j,i-1),(j+1,i-1),(j+1,i),(j,i)]]))
 for h in [0,len(R)-1]:
  F.append(tuple(k+h*n+j for j in range(n)))
  U.append((c if type(c)==int else c[-1 if h else 0],[(.5,.5)]*n))
def ball(c,x,y,z,w,d,h,n=8,m=5):
 loft(c,[(z+h*sin(t),x,y,w*cos(t),d*cos(t)) for t in np.linspace(-1.48,1.48,m)],n)
def core(c,r,n=16):loft(c,[(z,0,y,w,d) for z,w,d,y in r],n)
core(5,[(79,14,9,1),(83,17,11,1),(89,17,11,1),(96,13,9,0)])
core(4,[(94,13,9,0),(99,12,8,0),(102,12.6,8.5,0),(103,12,8,0),(110,13,9,0),(117,15,10,-1),(122,16,12,-2),(126,16,11,-1),(131,17,8,0),(134,15,7,0),(137,6,5,0)])
core(0,[(134,5,5,0),(141,4.4,4.5,0),(148,6,6,0)])
core(1,[(138,4.95,5,0),(140.4,4.7,4.8,0)])
ball(7,0,-5,139,1,.4,1)
core(3,[(74,19,12,0),(75,19,12,0),(83,18.5,12,0),(90,17.6,12,0),(97,14,10,0)])
core(12,[(75,19.1,12.1,0),(75.6,19,12.1,0)])
core(8,[(93,16.3,11.5,0),(97,14.6,10.6,0)])
for j in range(20):
 t=j*pi/10;ball(7,15.4*sin(t),-11.1*cos(t),95,.49,.49,.49,6,4)
ball(7,0,-11.3,95,3,.6,1.85);ball(8,0,-11.8,95,2,.3,1.2)
for x,z,c in [(6,90,13),(10,87,2),(5,85,8)]:
 y=-12*sqrt(1-(x/18)**2)
 ball(c,x,y,z,2,1.3,2);ball(6,x,y-1.25,z,.8,.2,.7,6,4)
for s in (-1,1):
 loft(3,[(127,s*5,-12,0.2,.3),(132,s*5,-8,4,1.5),(136,s*5,-5,4,2),(138,s*4,-3,2,2)],8)
 loft(5,[(z,s*x,y,w,d) for z,x,y,w,d in [(7,11,0,3.8,4),(16,11,0,4,4),(23,11,1,4.4,5),(32,11,1,5.6,6),(40,11,0,5,5),(44,11,-1,5,5.7),(47,11,-1,5.6,6),(50,11,-1,5.8,6),(61,10,0,7,7.6),(72,9,0,8.4,9),(80,8,0,9,10),(84,8,1,8.8,10)]])
 x=s*11
 loft([6,6,1,1,1,6],[(z,x,y,w,d) for z,y,w,d in [(0,-5,5.2,12),(1,-5,5.6,12.5),(3,-5,5.6,12.5),(6,-5,5.5,12),(10,-1,5,7),(15,0,5,5.6),(16,0,5,5.6)]])
 ball(6,x,-13,4,4.9,5,3)
 for i in range(4):ball(6,x,-11+i*1.9,8+i*1.5,3,.6,.42,8,4)
 def arm(c,r,n=12):loft(c,[(a,z,y,w,d) for a,z,y,w,d in r],n,1,s)
 arm([4,4,4,3,3],[(12,128,0,6,6),(17,128,0,6.6,7),(22,128,0,6,6),(26,128,0,5.6,5.6),(26.5,128,0,5.8,5.8),(29,128,0,5.6,5.6)])
 arm(0,[(27,128,0,5,5),(34,128,0,4.3,4.5),(40,128,0,3.6,4),(43,128,0,3.6,4),(46,128,0,3.8,4),(50,128,0,4,4)])
 arm([1,2]*5+[1,1],[(47+i*2,128,0,w,d) for i,(w,d) in enumerate([(4.3,4.5),(4.5,4.6),(4.4,4.6),(4,4.3),(3.6,4),(3.2,3.7),(2.9,3.4),(2.6,3.1),(2.3,3),(2.3,3),(2.1,3.6),(2,4),(1.6,4)])])
 for i,l in enumerate([8,9,8,6.5,5]):
  a=70 if i<4 else 66;y=(i-1.5)*1.95 if i<4 else -2.7
  arm(0,[(a+l*t,128-t*t,y*(1+t*.48) if i<4 else y-4*t,w,w) for t,w in [(0,1),(.4,.86),(.75,.74),(.95,.62),(1,.32)]],8)
for z,y in [(105,-8.7),(111,-10.4),(117,-12),(122,-14),(127,-11)]:
 ball(3,0,y,z,.58,.45,.58,6,4)
g='LeftShinWrap'
loft([15,6,15,6,15],[(z,11,1,6.1,6.6) for z in range(26,37,2)])
g='Face'
core(0,[(142,2,3,-5),(144,5,6,-3),(147,7,8,-1.7),(151,8.5,9,-1),(154,8.8,9,-.6),(159,9,9,0),(164,7,7,0),(166,4,4,0)],24)
ball(0,0,-9.6,149.8,1.25,1.55,1.9)
for s in [-1,1]:
 ball(0,8.5*s,0,150,1.4,1.5,2.4)
 for c,x,y,z,w,d,h in [(8,3.65,-9,152.6,3.15,1,1.65),(6,3.5,-9.35,152.35,2.55,.9,1.14),(10,3.25,-10,152.45,1.15,.42,1.18),(8,3.25,-10.34,152.48,.65,.22,.85),(6,3,-10.53,152.9,.27,.12,.27)]:
  ball(c,s*x,y,z,w,d,h)
 loft(8,[(154.8,s*1.4,-9.35,.2,.25),(155.65,s*3.6,-8.95,2.5,.65),(156.3,s*5,-8,.9,.4)],8)
ball(9,0,-9.55,146.5,2.55,.6,.59)
ball(8,0,-10,146.65,2.45,.25,.19)
ball(7,-1.45,-10,146,.27,.35,.72)
g='Hair'
core(1,[(155,10,10,1),(160,10.6,11,1),(164,9,9,1),(167,5,6,1),(168,2,2,1)])
for i in range(-5,6):
 t=i*.395;x=9*sin(t);y=10*cos(t)+1
 loft(1 if i%2 else 14,[(131+i%4*2,x*1.38,y*1.2,.15,.15),(142,x*1.14,y,3,3),(154,x,y,3.4,3.5),(161,x*.8,y*.8,3,3),(165,x*.5,y*.5,2,2)],10)
for i in range(5):
 loft(1 if i%2 else 14,[(145+i*1.35,-10+i*2.35,-9-i*.7,.12,.12),(152+i,-6+i*2,-10-i*.55,3,1.9),(160,0+i*1.6,-9,4,3),(165,3,-4,3,2)],10)
for s in [-1,1]:
 loft(1,[(138,s*9,-6,.2,.2),(153,s*9,-6,2,3),(160,s*8,-5,3,4),(165,s*5,-3,2,2)])
for dx in [0,2.3]:
 loft(2,[(149+dx,-8+dx,-12.1-dx*.4,.08,.08),(155,-4+dx,-13.1-dx*.4,.85,.7),(160,1+dx,-12,.95,.8),(165,3+dx,-7,.95,.85),(167.6,2+dx,0,.72,.68),(165,1+dx,8,.35,.4)],8)
mat=b.data.materials.new('Jody');mat.use_nodes=True
nodes=mat.node_tree.nodes
bs=nodes.get('Principled BSDF')
for normal in [False,True]:
 name='Normal' if normal else 'Color'
 im=b.data.images.new(name,2048,2048)
 if normal:im.colorspace_settings.name='Non-Color'
 A=np.ones((2048,2048,4),np.float32)
 Y,X=np.mgrid[:512,:512]
 for i,c in enumerate(C):
  tile=A[i//4*512:i//4*512+512,i%4*512:i%4*512+512,:3]
  if normal:
   tile[:]=[.5,.5,1]
   if i in (3,4,5):tile[:,:,0]+=.035*np.sin(X*1.6+Y*1.6)
  else:tile[:]=np.array(list(bytes.fromhex(c)))/255*(.83+.18*np.sin(Y*pi/650)+.03*np.cos(X*.024))[:,:,None]
 im.pixels.foreach_set(A.ravel());im.filepath_raw=os.path.abspath(name+'.png');im.file_format='PNG';im.save();im.pack()
 t=nodes.new('ShaderNodeTexImage');t.image=im
 link=mat.node_tree.links.new
 if normal:
  m=nodes.new('ShaderNodeNormalMap');link(t.outputs[0],m.inputs['Color']);link(m.outputs[0],bs.inputs['Normal'])
 else:link(t.outputs[0],bs.inputs[0])
total=0
for name,(V,F,U) in groups.items():
 me=b.data.meshes.new(name);me.from_pydata(np.array(V)*.01,[],F)
 ob=b.data.objects.new(name,me);b.context.collection.objects.link(ob);me.materials.append(mat)
 uv=me.uv_layers.new()
 for p,(c,coords) in zip(me.polygons,U):
  for j,(u,v) in zip(p.loop_indices,coords):uv.data[j].uv=((c%4+.03+.94*u)/4,(c//4+.03+.94*v)/4)
  total+=len(coords)-2;p.use_smooth=True
 ob.select_set(True);b.context.view_layer.objects.active=ob
b.ops.object.mode_set(mode='EDIT');b.ops.mesh.select_all(action='SELECT');b.ops.mesh.normals_make_consistent();b.ops.object.mode_set(mode='OBJECT')
print('TRIS',total)
b.context.preferences.filepaths.save_version=0
b.ops.export_scene.fbx(filepath=os.path.abspath('Jody.fbx'),use_selection=True,path_mode='COPY',embed_textures=True)
sc=b.context.scene
b.ops.object.camera_add(location=(0,-5,.84),rotation=(pi/2,0,0))
cam=sc.camera=b.context.object;cam.data.type='ORTHO';cam.data.ortho_scale=1.83
sc.render.engine='BLENDER_WORKBENCH';sh=sc.display.shading;sh.color_type='TEXTURE';sh.show_cavity=True;sh.cavity_type='BOTH';sc.view_settings.view_transform='Standard'
for n in nodes:n.select=False
nodes.active=next(n for n in nodes if n.type=='TEX_IMAGE' and n.image.name=='Color')
sc.render.resolution_x=sc.render.resolution_y=900;sc.render.resolution_percentage=100
sc.render.filepath=os.path.abspath('Preview.png')
b.ops.wm.save_as_mainfile(filepath=os.path.abspath('Jody.blend'))
b.ops.render.render(write_still=True)

