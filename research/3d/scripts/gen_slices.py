import math
# control points (right half, top centre -> notch centre)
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
pts = ctrl + [(-x,y) for x,y in reversed(ctrl[1:-1])]
n=len(pts)
def cr(p0,p1,p2,p3,t):
    t2=t*t; t3=t2*t
    return (0.5*((2*p1[0])+(-p0[0]+p2[0])*t+(2*p0[0]-5*p1[0]+4*p2[0]-p3[0])*t2+(-p0[0]+3*p1[0]-3*p2[0]+p3[0])*t3),
            0.5*((2*p1[1])+(-p0[1]+p2[1])*t+(2*p0[1]-5*p1[1]+4*p2[1]-p3[1])*t2+(-p0[1]+3*p1[1]-3*p2[1]+p3[1])*t3))
out=[]; sub=2
for i in range(n):
    p0=pts[(i-1)%n]; p1=pts[i]; p2=pts[(i+1)%n]; p3=pts[(i+2)%n]
    for k in range(sub):
        x,y=cr(p0,p1,p2,p3,k/sub); out.append((x,y))
N=len(out)
def norm(v):
    l=math.hypot(*v); return (v[0]/l, v[1]/l)
# clockwise outline -> inward normal is right of edge = (dy, -dx)
def offset(d):
    res=[]
    for i in range(N):
        a=out[(i-1)%N]; b=out[i]; c=out[(i+1)%N]
        e1=(b[0]-a[0], b[1]-a[1]); e2=(c[0]-b[0], c[1]-b[1])
        n1=norm((e1[1],-e1[0])); n2=norm((e2[1],-e2[0]))
        nx,ny=norm((n1[0]+n2[0], n1[1]+n2[1]))
        # miter correction
        cosh=max(0.3, nx*n1[0]+ny*n1[1])
        dd=d/cosh
        res.append((b[0]+nx*dd, b[1]+ny*dd))
    return res
def check(poly, label):
    minlen=1e9; maxlen=0
    for i in range(N):
        a=poly[i]; b=poly[(i+1)%N]; l=math.hypot(b[0]-a[0],b[1]-a[1]); minlen=min(minlen,l); maxlen=max(maxlen,l)
    # self-intersection of non adjacent edges
    def inter(p1,p2,p3,p4):
        def cr(a,b,c): return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
        d1=cr(p3,p4,p1); d2=cr(p3,p4,p2); d3=cr(p1,p2,p3); d4=cr(p1,p2,p4)
        return ((d1>0)!=(d2>0)) and ((d3>0)!=(d4>0))
    bad=0
    for i in range(N):
        for j in range(i+2,N):
            if i==0 and j==N-1: continue
            if inter(poly[i],poly[(i+1)%N],poly[j],poly[(j+1)%N]): bad+=1
    print(f"{label}: min_edge={minlen:.2f} max_edge={maxlen:.2f} selfintersections={bad}")
# (z, inset)
slices=[(-18,10.0),(-16.5,7.4),(-14.2,4.8),(-11.5,2.6),(-8.5,1.0),(-5.5,0.2),(-1.0,0.0),(6.0,0.0),(11.0,0.25),(14.5,0.6),(18.0,1.1),(21.0,1.7),(23.4,2.45),(25.0,3.25),(26.0,4.0)]
lines=[]
for z,d in slices:
    poly=offset(d); check(poly,f"z={z} d={d}")
    pts_s="[" + ",".join(f"({x:.2f},{y:.2f})" for x,y in poly) + "]"
    lines.append(f"  ({z}, {pts_s})")
open(r"D:\Desktop\examples\手柄\stadia-hub\research\3d\scratch\slices.txt","w",encoding="utf-8").write("slices = [\n"+",\n".join(lines)+"\n]\n")
print("written", len(lines), "slices x", N, "pts")
