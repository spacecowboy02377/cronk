"""Small painted UV maps for Croco's modeled desk things. Generate in the bake project."""
from pathlib import Path
import math
import sys
from PIL import Image, ImageDraw

from cardboard import write_board

out=Path(sys.argv[1]);out.mkdir(parents=True,exist_ok=True)
def canvas(color):
    im=Image.new("RGB",(256,256),color)
    return im,ImageDraw.Draw(im)
def star(cx,cy,r):
    return [(cx+math.sin(i*math.pi/5)*r*(.45 if i%2 else 1),
             cy-math.cos(i*math.pi/5)*r*(.45 if i%2 else 1)) for i in range(10)]
def save(im,name):
    im.save(out/(name+".png"))

im,d=canvas("#92c9cc")
for i in range(0,256,42):
    d.rectangle((i,0,i+12,255),fill="#73adb6")
    d.rectangle((0,i,255,i+12),fill="#a9d8d6")
    for j in range(0,256,42):d.rectangle((i,j,i+12,j+12),fill="#88bcc3")
for inset in (7,14):d.rectangle((inset,inset,255-inset,255-inset),outline="#e3edd8",width=3)
for i in range(14,243,12):
    d.line((i,10,i+5,10),fill="#588b96",width=2)
save(im,"linen")

for side in ("left","right"):
    im,d=canvas("#f4dfb6")
    d.rounded_rectangle((14,15,243,240),radius=9,outline="#cfb283",width=3)
    if side=="left":
        d.arc((39,37,216,218),12,168,fill="#9ca075",width=6)
        d.polygon([(76,102),(91,83),(119,84),(143,79),(166,92),(172,113),
                   (157,145),(132,175),(120,181),(94,156),(77,130)],fill="#bc5750")
        for x,y in [(96,108),(125,111),(151,105),(110,130),(143,132),(124,153)]:
            d.ellipse((x-3,y-3,x+3,y+5),fill="#ffdd8e")
        d.polygon([(92,87),(103,74),(117,88),(125,65),(132,86),(154,74),(146,91),(126,103)],fill="#728655")
    else:
        d.ellipse((106,39,148,80),fill="#d79c57")
        for j,length in enumerate((154,164,125,155,140,96)):
            y=100+17*j;d.rounded_rectangle((45,y,45+length,y+4),radius=2,fill="#ad8c69")
    save(im,"page_"+side)

im,d=canvas("#37737b")
d.rounded_rectangle((12,10,244,246),radius=8,outline="#d6b77d",width=5)
d.rounded_rectangle((23,20,233,235),radius=6,outline="#96aa91",width=2)
# Gilt strawberry bookplate, corner flourishes and a cloth hinge.
d.rectangle((0,0,15,255),fill="#23535c")
d.ellipse((63,50,194,183),outline="#cfb378",width=4)
d.polygon([(90,100),(102,91),(125,93),(148,87),(164,99),(163,117),
           (147,140),(127,158),(106,137),(91,116)],fill="#dca177")
d.polygon([(94,98),(105,84),(117,93),(126,74),(136,91),(151,80),(146,96),(125,104)],fill="#e5c688")
for x,y in [(107,109),(127,113),(145,107),(118,126),(136,129),(128,141)]:
    d.ellipse((x-2,y-2,x+2,y+4),fill="#8d6456")
for x,y in [(39,38),(217,38),(39,213),(217,213)]:
    d.polygon(star(x,y,7),fill="#e1c68a")
d.rounded_rectangle((91,200,167,206),radius=3,fill="#c9ae77")
save(im,"cover")

im,d=canvas("#d97754")
d.rectangle((0,0,255,12),fill="#eab07e");d.rectangle((0,239,255,255),fill="#ac584b")
d.rectangle((8,0,22,255),fill="#f0c797");d.polygon(star(104,120,62),fill="#ffe2a1")
save(im,"pennant")

im,d=canvas("#d99448")
d.line([(22,239),(99,160),(169,90),(233,24)],fill="#8d583a",width=6)
for i in range(3):
    x=62+i*45;y=199-i*45
    d.line((x,y,x-9,y-56),fill="#af6c3e",width=4)
    d.line((x,y,x+51,y+1),fill="#af6c3e",width=4)
save(im,"leaf")

im,d=canvas("#e9a953")
d.polygon([(0,198),(70,140),(138,96),(222,14),(255,0),(255,42),(160,122),(54,188)],fill="#ba7450")
d.ellipse((144,37,225,112),fill="#765850");d.ellipse((159,46,213,94),fill="#f6db95")
d.ellipse((177,50,207,78),fill="#8d694f")
for x,y in [(83,65),(116,37),(201,154)]:d.ellipse((x-9,y-10,x+9,y+10),fill="#fbe8b6")
save(im,"wing")

write_board(out / "sign_board.glb")
