# Compose a studio overview sheet from sculta renders.
# Usage: python make_contact_sheet.py <renders_dir> [out_path]
import os, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

renders=sys.argv[1] if len(sys.argv)>1 else os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),"output","renders")
out=sys.argv[2] if len(sys.argv)>2 else os.path.join(renders,"hero_sheet.png")

def font(size, bold=False):
    cands=[r"C:\Windows\Fonts\segoeuib.ttf" if bold else r"C:\Windows\Fonts\segoeui.ttf",
           r"C:\Windows\Fonts\seguisb.ttf" if bold else r"C:\Windows\Fonts\segoeui.ttf",
           r"C:\Windows\Fonts\arialbd.ttf" if bold else r"C:\Windows\Fonts\arial.ttf"]
    for c in cands:
        if os.path.exists(c):
            try: return ImageFont.truetype(c, size)
            except Exception: pass
    return ImageFont.load_default()

W,H=2000,1300
bg=Image.new("RGB",(W,H),(247,248,250)); px=bg.load()
for y in range(H):
    t=y/(H-1)
    r=int(247+(226-247)*t); g=int(248+(230-248)*t); b=int(250+(236-250)*t)
    for x in range(W): px[x,y]=(r,g,b)
glow=Image.new("RGBA",(W,H),(0,0,0,0)); gd=ImageDraw.Draw(glow)
gd.ellipse((1200,-300,2300,700), fill=(255,138,74,22)); glow=glow.filter(ImageFilter.GaussianBlur(150)); bg=Image.alpha_composite(bg.convert("RGBA"),glow).convert("RGB")
d=ImageDraw.Draw(bg)
d.text((72,44),"STADIA CONTROLLER",font=font(60,True),fill=(22,25,31))
d.text((74,120),"Google Stadia  ·  Clearly White edition  ·  procedural reference model built with sculta 0.4.7",font=font(23),fill=(92,99,112))
d.rectangle((72,160,1928,163),fill=(236,120,58))

def card(img_path, x, y, size, label, sub=None):
    im=Image.open(img_path).convert("RGB")
    w,h=im.size
    m=int(min(w,h)*0.075); im=im.crop((m,m,w-m,h-m))
    side=min(im.size); left=(im.size[0]-side)//2; top=(im.size[1]-side)//2; im=im.crop((left,top,left+side,top+side))
    im=im.resize((size,size),Image.LANCZOS)
    sh=Image.new("RGBA",(W,H),(0,0,0,0)); sd=ImageDraw.Draw(sh)
    sd.rounded_rectangle((x+4,y+7,x+size+4,y+size+7),radius=26,fill=(20,25,35,55)); sh=sh.filter(ImageFilter.GaussianBlur(18))
    base=bg.convert("RGBA"); base=Image.alpha_composite(base,sh)
    dd=ImageDraw.Draw(base)
    mask=Image.new("L",(size,size),0); md=ImageDraw.Draw(mask); md.rounded_rectangle((0,0,size-1,size-1),radius=24,fill=255)
    dd.rounded_rectangle((x-1,y-1,x+size+1,y+size+1),radius=25,fill=(255,255,255,255))
    base.paste(im,(x,y),mask)
    dd.text((x+4,y+size+12),label,font=font(18,True),fill=(47,53,64))
    if sub: dd.text((x+4,y+size+35),sub,font=font(15),fill=(118,124,136))
    bg.paste(base.convert("RGB"))

hero=os.path.join(renders,"hero_iso.png")
card(hero, 66, 186, 720, "ISOMETRIC  /  STUDIO VIEW", "sculta software rasterizer  ·  1400 px")
d=ImageDraw.Draw(bg)
d.text((72,958),"164.5 × 115.6 × 58.7 mm  ·  84 nodes  ·  70 meshes  ·  65,612 triangles",font=font(21,True),fill=(42,48,58))
d.text((72,992),"14 PBR materials  ·  1.41 MB GLB  ·  39,498 vertices  ·  all 70 solids WT=ok, NM=0",font=font(19),fill=(86,93,105))
d.text((72,1042),"Lofted 17-slice shell + lattice FFD  ·  lathed buttons & sticks",font=font(18),fill=(105,112,124))
d.text((72,1072),"swept shoulder bumpers  ·  pillow-lofted trigger paddles  ·  traced Stadia icons",font=font(18),fill=(105,112,124))
d.text((72,1102),"extruded A/B/X/Y labels  ·  14 named logical controls with runtime pivots",font=font(18),fill=(105,112,124))
d.text((72,1232),"research/3d/output/stadia-controller.glb  ·  stage GLB for Three.js  ·  Y-up, metres",font=font(17),fill=(126,132,144))
card(os.path.join(renders,"top.png"), 890, 186, 470, "TOP VIEW", "D-pad, ABXY, twin sticks, 5 system buttons")
card(os.path.join(renders,"front.png"), 1380, 186, 470, "FRONT  /  PLAYER SIDE", "notch, 3.5 mm headset jack, parting seam")
card(os.path.join(renders,"back.png"), 890, 730, 470, "BACK  /  TRIGGER SIDE", "USB-C, Btn_LB/RB bumpers, Trigger_L/R")
card(os.path.join(renders,"right.png"), 1380, 730, 470, "RIGHT SIDE", "drooped grips, stick height, trigger profile")
bg.save(out,quality=95)
print("saved",out,bg.size)
