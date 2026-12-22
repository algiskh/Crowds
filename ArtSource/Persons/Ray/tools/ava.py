# Ray cutscene face pipeline, see Docs/tasks/T-022.md. Work files go to Temp/RayFace (create it first).

from PIL import Image,ImageDraw,ImageFilter
import numpy as np
im=Image.open('E:/Projects/Crowds/ArtSource/Persons/Ray/Ray_Portrait.png').convert('RGB')
a=np.asarray(im).astype(float)
near=((np.abs(a-a[20,20]).max(2)<26)&(a.max(2)-a.min(2)<12)).astype('uint8')*255
q=Image.fromarray(near).copy();b=(230,10,1870,1650)
for s in [(5,5),(2042,5),(5,1200),(2042,1200)]:
    if q.getpixel(s)==255: ImageDraw.floodfill(q,s,128)
m=np.asarray(Image.fromarray(((np.asarray(q)==128)*255).astype('uint8')).filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.5))).astype(float)[...,None]/255
yy,xx=np.mgrid[0:2048,0:2048];r=np.clip(np.hypot((xx-1050)/1000,(yy-700)/1000),0,1)[...,None]
bg=np.array([112,150,152.])*(1-r)+np.array([44,66,76.])*r
o=Image.fromarray((a*(1-m)+bg*m).round().astype('uint8')).crop(b).resize((512,512),Image.LANCZOS)
M=Image.new('L',(2048,2048),0);rad=int(22/(210-12)*2048);ImageDraw.Draw(M).rounded_rectangle((0,0,2047,2047),rad,fill=255)
o.putalpha(M.resize((512,512),Image.LANCZOS))
import os;os.makedirs('E:/Projects/Crowds/Assets/Sprites/Portraits',exist_ok=True)
o.save('E:/Projects/Crowds/Assets/Sprites/Portraits/Portrait_Ray.png')
p=Image.new('RGBA',(760,560),(18,20,34,255));p.alpha_composite(o,(20,24));s=o.resize((210,210));p.alpha_composite(s,(545,24));p.save('E:/Projects/Crowds/Temp/RayFace/ava.png')
