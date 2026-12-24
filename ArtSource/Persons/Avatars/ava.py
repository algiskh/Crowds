
# Avatars for dialogue speakers from Blender head renders (transparent bg), same look as Portrait_Ray.png.
import sys
import numpy as np
from PIL import Image,ImageDraw
W='E:/Projects/Crowds/Temp/Avatars/';O='E:/Projects/Crowds/Assets/Sprites/Portraits/'
cols={'Jody':(255,102,117),'Pete':(255,179,211),'Doyle':(255,209,102),'Cheerleader':(115,242,153),'Soldier':(158,191,107),'Liquidator':(255,158,51),'Tape':(255,158,77)}
src={'Jody':'r_jody.png','Pete':'r_pete.png','Doyle':'r_doyle_old.png','Cheerleader':'r_cheer.png','Soldier':'r_soldier.png','Liquidator':'r_liquidator.png','Tape':'r_tape.png'}
yy,xx=np.mgrid[0:1024,0:1024];r=np.clip(np.hypot((xx-525)/500,(yy-350)/500),0,1)[...,None]
M=Image.new('L',(2048,2048),0);rad=int(22/(210-12)*2048);ImageDraw.Draw(M).rounded_rectangle((0,0,2047,2047),rad,fill=255);M=M.resize((512,512),Image.LANCZOS)
outs=[]
for k in (sys.argv[1:] or cols):
    im=np.asarray(Image.open(W+src[k]).convert('RGBA')).astype(float)
    c=np.array(cols[k],float);g=np.array([105,112,122.])
    ctr=g*.62+c*.38;edge=ctr*.4
    bg=ctr*(1-r)+edge*r
    a=im[...,3:]/255
    o=Image.fromarray((im[...,:3]*a+bg*(1-a)).round().clip(0,255).astype('uint8')).resize((512,512),Image.LANCZOS)
    o.putalpha(M);o.save(O+'Portrait_'+k+'.png');outs.append(o)
p=Image.new('RGBA',(30+542*len(outs),560),(18,20,34,255))
for i,o in enumerate(outs): p.alpha_composite(o,(20+542*i,24))
p.save(W+'ava_sheet.png')
