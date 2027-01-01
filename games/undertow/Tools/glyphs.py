"""Small UTF-32 raster dictionary for HUD strings. No system font files are shipped."""
import re,struct,os
from pathlib import Path
from PIL import Image,ImageFont, ImageDraw
r=Path(__file__).resolve().parents[1]
dir=Path(os.environ['WINDIR'])/'Fonts'
chars=set(chr(i) for i in range(32,127))
for path in (r/'Source/Undertow').glob('*.*'):
    if path.suffix in ['.cpp','.h']:
        chars.update(ch for ch in path.read_text(encoding='utf-8-sig') if ord(ch)>=127)
chars.update('＋×—·°〈〉「」｜↓↑←→▲▼◆…')
height=76
order=sorted(chars)
W=2048
sheet=Image.new('L',(W,4096))
p=ImageDraw.Draw(sheet)
x=4;y=4;line=0
metrics=[]
for pack,size in enumerate([height,17,23,30,32,58]):
  f=ImageFont.truetype(str(dir/('NotoSerifSC-VF.ttf' if pack>=4 else 'NotoSansSC-VF.ttf')),size)
  f.set_variation_by_axes([654 if pack>=4 else 678 if pack==0 else 543 if pack==1 else 584])
  for char in order:
    if pack==5 and ord(char)>127:continue
    l,t,u,b=f.getbbox(char,anchor='ls')
    gw=max(u-l,1);gh=max(b-t,1)
    if x+gw+8>W:x=4;y+=line+8;line=0
    p.text((x-l,y-t),char,font=f,anchor='ls',fill=255)
    metrics.append(struct.pack('<I6f',ord(char)+pack*65536,x,y,gw,gh,f.getlength(char),t))
    line=max(line,gh);x+=gw+8
H=(y+line+55)//8*8
for j in range(24):
    for i in range(512):
        t=i/511
        sheet.putpixel((i,H-1-j),round(255*(1-t*t*(3-2*t))))
if H>4096:raise RuntimeError('Atlas overflow')
alpha=sheet.tobytes()[:W*H]
file=r/'Content/Payload/hud.utg'
file.write_bytes(struct.pack('<4I',W,H,len(metrics),height)+b''.join(metrics)+alpha)
print(file,len(order),'glyphs',W,H)
