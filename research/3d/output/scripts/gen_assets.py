import math, json, os, cv2, numpy as np
here=os.path.dirname(os.path.abspath(__file__)); root=os.path.dirname(here); ref=os.path.join(root,"references")
out={}

# ---------- basic helpers ----------
def norm(v):
    l=math.hypot(*v); return (v[0]/l, v[1]/l)
def cr2(p0,p1,p2,p3,t):
    t2=t*t; t3=t2*t
    return (0.5*((2*p1[0])+(-p0[0]+p2[0])*t+(2*p0[0]-5*p1[0]+4*p2[0]-p3[0])*t2+(-p0[0]+3*p1[0]-3*p2[0]+p3[0])*t3),
            0.5*((2*p1[1])+(-p0[1]+p2[1])*t+(2*p0[1]-5*p1[1]+4*p2[1]-p3[1])*t2+(-p0[1]+3*p1[1]-3*p2[1]+p3[1])*t3))
def closed_cr(ctrl, sub):
    pts=ctrl+[(-x,y) for x,y in reversed(ctrl[1:-1])]
    n=len(pts); res=[]
    for i in range(n):
        p0=pts[(i-1)%n]; p1=pts[i]; p2=pts[(i+1)%n]; p3=pts[(i+2)%n]
        for k in range(sub):
            res.append(cr2(p0,p1,p2,p3,k/sub))
    return res

ctrl = [
 (0,51.5),(14,51.5),(27,51.0),(37,50.0),(45,47.5),
 (53,43.5),(60,38.0),(66,31.0),(71,23.0),
 (75,15.0),(78,6.0),(80,-3.0),
 (81.5,-13.0),(82.0,-24.0),(82.0,-34.0),
 (81.0,-43.0),(78.0,-49.5),(73.0,-54.0),
 (67.0,-56.5),(60.0,-57.2),(54.0,-56.2),
 (48.0,-53.5),(44.0,-49.0),
 (41.5,-43.0),(39.5,-36.0),(36.5,-28.0),
 (33.0,-20.0),(28.5,-13.0),(23.0,-8.5),
 (17.0,-6.0),(9.0,-5.2),(0,-5.0),
]
outline=closed_cr(ctrl,2); N=len(outline)
xs=[p[0] for p in outline]; ys=[p[1] for p in outline]
XB=round(max(xs),2); XMIN=round(min(xs),2); YMAX=round(max(ys),2); YMIN=round(min(ys),2)
out['outline_bbox']=[XMIN,YMIN,XB,YMAX]
# inward normals (outline is clockwise)
def normals(poly):
    n=len(poly); res=[]
    for i in range(n):
        a=poly[(i-1)%n]; b=poly[i]; c=poly[(i+1)%n]
        e1=(b[0]-a[0],b[1]-a[1]); e2=(c[0]-b[0],c[1]-b[1])
        n1=norm((e1[1],-e1[0])); n2=norm((e2[1],-e2[0]))
        nx,ny=norm((n1[0]+n2[0],n1[1]+n2[1]))
        cosh=max(0.3, nx*n1[0]+ny*n1[1])
        res.append((nx,ny,cosh))
    return res
NRM=normals(outline)
def offset_poly(poly, nrms, d):
    res=[]
    for i,b in enumerate(poly):
        nx,ny,cosh=nrms[i]; dd=d/cosh
        res.append((b[0]+nx*dd, b[1]+ny*dd))
    return res
# ---------- body loft slices ----------
zins=[(-18,10.0),(-16.5,7.4),(-14.2,4.8),(-11.5,2.6),(-8.5,1.0),(-5.5,0.2),(-1.0,0.0),(6.0,0.0),(11.0,0.15),(14.5,0.35),(17.5,0.65),(20.0,1.05),(22.0,1.6),(23.6,2.05),(24.9,2.55),(25.6,3.0),(26.0,3.4)]
body_slices=[]
for z,d in zins:
    p=offset_poly(outline,NRM,d)
    body_slices.append((z,[(round(x,2),round(y,2)) for x,y in p]))
out['body_slices']=body_slices
# lattice params for body (input bbox z -18..26 and xy outline bbox)
BX0,BX1=out['outline_bbox'][0],out['outline_bbox'][2]; BY0,BY1=out['outline_bbox'][1],out['outline_bbox'][3]
out['body_bbox_input']=[BX0,BY0,-18,BX1,BY1,26]
# target: at YMIN: zbot -27, ztop -3 ; at YMAX: zbot -8, ztop 26
out['body_lattice']=[[BX0,BY0,-32],[BX1,BY0,-32],[BX0,BY1,-8],[BX1,BY1,-8],[BX0,BY0,-6],[BX1,BY0,-6],[BX0,BY1,28],[BX1,BY1,28]]
slope=(28-(-6))/(BY1-BY0)
icept=28 - slope*BY1
out['top_slope']=slope; out['top_intercept']=icept; out['rx']=math.degrees(math.atan(slope))
print('top plane z=%.5f*y + %.5f ; rx=%.2f deg'%(slope,icept,out['rx']))
# ---------- seam band ----------
def lattice_z_body(y,z):
    # linear interpolation of body lattice: z target
    # zmin target by y: at YMIN -27, at YMAX -8 ; zmax: at YMIN -3, at YMAX 26
    a0=(-32,-8); a1=(-6,28)
    t=(y-BY0)/(BY1-BY0)
    zlo=a0[0]+t*(a0[1]-a0[0]); zhi=a1[0]+t*(a1[1]-a1[0])
    s=(z-(-18))/44.0
    return zlo+s*(zhi-zlo)
seam_outer=offset_poly(outline,NRM,-0.18); seam_inner=offset_poly(outline,NRM,0.80)
sx=[p[0] for p in seam_outer]; sy=[p[1] for p in seam_outer]
sx0,sx1=min(sx),max(sx); sy0,sy1=min(sy),max(sy)
sz0,sz1=-5.28,-4.68
def seam_corner(x,y,z):
    return [round(x,2),round(y,2),round(lattice_z_body(y,z),3)]
out['seam']={
 'outer':[(round(x,2),round(y,2)) for x,y in seam_outer],
 'inner':[(round(x,2),round(y,2)) for x,y in seam_inner],
 'z0':sz0,'z1':sz1,
 'lattice':[seam_corner(sx0,sy0,sz0),seam_corner(sx1,sy0,sz0),seam_corner(sx0,sy1,sz0),seam_corner(sx1,sy1,sz0),
            seam_corner(sx0,sy0,sz1),seam_corner(sx1,sy0,sz1),seam_corner(sx0,sy1,sz1),seam_corner(sx1,sy1,sz1)]}
print('seam bbox',sx0,sx1,sy0,sy1,'lattice',out['seam']['lattice'])
# ---------- bumpers ----------
cand=[]
for i,p in enumerate(outline):
    x,y=p
    if x<0 and y>38 and -58.5<x<-39.5:
        nx,ny,cosh=NRM[i]; off=0.4
        qx=p[0]-nx*off; qy=p[1]-ny*off
        cand.append((i,qx,qy))
cand.sort(key=lambda t:-t[1])  # x from -24 to -74
# smooth z along path
bpath=[]
for i,qx,qy in cand:
    z=slope*qy+icept-8.5
    bpath.append((round(qx,2),round(qy,2),round(z,2)))
# reduce count to ~22 by striding
if len(bpath)>22:
    idx=[round(i*(len(bpath)-1)/21) for i in range(22)]
    bpath=[bpath[i] for i in idx]
print('bumper path n=',len(bpath),'start',bpath[0],'end',bpath[-1])
out['bumper_path_L']=bpath
out['bumper_path_R']=[(-x,y,z) for x,y,z in bpath]
# rounded rect profile: halfwidth 5.2 (local x), halfheight 5.6 (local y), corner r 2.3
def rounded_rect(hw,hh,r,ncorner=4):
    pts=[]
    corners=[(hw-r,hh-r,0),(-(hw-r),hh-r,90),(-(hw-r),-(hh-r),180),(hw-r,-(hh-r),270)]
    for cx,cy,a0 in corners:
        for k in range(ncorner+1):
            a=math.radians(a0+90*k/ncorner)
            pts.append((round(cx+r*math.cos(a),2),round(cy+r*math.sin(a),2)))
    return pts
out['bumper_profile']=rounded_rect(4.5,5.4,2.1,4)
out['bumper_sphere_r']=4.45
# ---------- triggers ----------
# ---- trigger paddle: broad rounded shield (XZ), pillow-lofted through its thickness (Y) ----
pctrl=[(0,18.5),(7.2,18.0),(12.2,15.2),(14.8,11.0),(15.8,6.0),(15.9,0.5),(14.9,-5.2),(12.8,-9.8),(10.0,-13.8),(6.6,-16.9),(3.2,-18.7),(0,-19.1)]
paddle=closed_cr(pctrl,2)
pxs=[q[0] for q in paddle]; pys=[q[1] for q in paddle]
pcx=(min(pxs)+max(pxs))/2; pcy=(min(pys)+max(pys))/2
paddle=[(q[0]-pcx,q[1]-pcy) for q in paddle]
out['trigger_paddle']=[(round(x,2),round(y,2)) for x,y in paddle]
TZ=[(0,0.68),(1.5,0.86),(3.2,0.95),(5.0,0.99),(6.25,1.0),(7.5,0.99),(9.3,0.95),(11.0,0.86),(12.5,0.68)]
out['trigger_paddle_slices']=[(z,[(round(x*s,2),round(y*s,2)) for x,y in paddle]) for z,s in TZ]
out['trigger_tilt']=20.0
out['trigger_center']=[53.2,48.0,-3.5]
out['trigger_pivot_L']=[-53.2,43.5,9.5]; out['trigger_pivot_R']=[53.2,43.5,9.5]
# ---------- dpad arms ----------
def stadium(half_w,half_len,narc=5):
    # centered at origin; y from -half_len to +half_len
    cy=half_len-half_w
    pts=[]
    # top semicircle: from angle 0 (right) to 180 (left) centered (0,cy)
    for k in range(narc+1):
        a=math.radians(90-180*k/narc)
        pts.append((half_w*math.cos(a), cy+half_w*math.sin(a)))
    # bottom semicircle: from 180 to 360 centered (0,-cy)
    for k in range(narc+1):
        a=math.radians(270-180*k/narc)
        pts.append((half_w*math.cos(a), -cy+half_w*math.sin(a)))
    return [(round(x,2),round(y,2)) for x,y in pts]
base=stadium(5.3,9.5,5)
arm_z=[(-1.3,0.93),(-0.6,0.985),(0.2,1.0),(2.6,1.0),(3.8,0.985),(4.7,0.945),(5.35,0.875),(5.75,0.77),(5.9,0.60)]
armslices=[(z,[(round(x*s,2),round(y*s,2)) for x,y in base]) for z,s in arm_z]
out['dpad_arm_base']=base
out['dpad_arm_slices']=armslices
out['dpad_profile']=[(0,-1.3),(6.7,-1.3),(6.7,5.6),(6.55,6.05),(6.1,6.35),(5.4,6.5),(4.4,6.4),(3.2,6.0),(1.8,5.45),(0,5.15)]
# ---------- icons from extracted contours ----------
ico=json.load(open(os.path.join(root,"scratch","icons_raw.json")))
g=ico["guide.png"]["shapes"][0]["pts"]; gy=(min(p[1] for p in g)+max(p[1] for p in g))/2
out['icon_guide']=[(round(x,2),round(y-gy,2)) for x,y in g]
# assistant dots: center and radius from bbox
ad=[]
for s in ico["assistant.png"]["shapes"]:
    p=s["pts"]; xs=[q[0] for q in p]; ys=[q[1] for q in p]
    ad.append(((min(xs)+max(xs))/2,(min(ys)+max(ys))/2,(max(xs)-min(xs)+max(ys)-min(ys))/4))
acx=sum(a[0] for a in ad)/4; acy=sum(a[1] for a in ad)/4
out['icon_assistant']=[(round(x-acx,2),round(y-acy,2),round(r,2)) for x,y,r in ad]
cd=[]
for s in ico["capture.png"]["shapes"]:
    p=s["pts"]; xs=[q[0] for q in p]; ys=[q[1] for q in p]
    cd.append(p)
allx=[q[0] for p in cd for q in p]; ally=[q[1] for p in cd for q in p]
ccx=(min(allx)+max(allx))/2; ccy=(min(ally)+max(ally))/2
out['icon_capture']=[[(round(x-ccx,2),round(y-ccy,2)) for x,y in p] for p in cd]
# options: the 3 dot shapes (area 2500-2600)
od=[]
for s in ico["options.png"]["shapes"]:
    if 2000<s["area_px"]<3000:
        p=s["pts"]; xs=[q[0] for q in p]; ys=[q[1] for q in p]
        od.append(((min(xs)+max(xs))/2,(min(ys)+max(ys))/2,(max(xs)-min(xs)+max(ys)-min(ys))/4))
ocx=sum(a[0] for a in od)/len(od); ocy=sum(a[1] for a in od)/len(od)
out['icon_options']=[(round(x-ocx,2),round(y-ocy,2),round(r,2)) for x,y,r in od]
# menu: 3 bars -> capsule polygons: width 5.9, height .86 at y +1.63,0,-1.63
def capsule_poly(w,h,n=4):
    hw=w/2; r=h/2; cy=hw-r
    pts=[]
    for k in range(n+1):
        a=math.radians(90-180*k/n); pts.append((cy+r*math.cos(a), r*math.sin(a)))
    for k in range(n+1):
        a=math.radians(270-180*k/n); pts.append((-cy+r*math.cos(a), r*math.sin(a)))
    return [(round(x,2),round(y,2)) for x,y in pts]
out['icon_menu_bars']=[capsule_poly(5.9,0.88) for _ in range(3)]
out['icon_menu_y']=[1.63,0.0,-1.63]
json.dump(out,open(os.path.join(root,"scratch","assets.json"),"w"),ensure_ascii=False)
print('assets saved; outline bbox',out['outline_bbox'])



