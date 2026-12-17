import math
# Right-half control points of the top-view silhouette, from top centre clockwise to notch top centre.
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
# closed Catmull-Rom through full mirrored loop
pts = ctrl + [(-x,y) for x,y in reversed(ctrl[1:-1])]
n=len(pts)
def cr(p0,p1,p2,p3,t):
    t2=t*t; t3=t2*t
    return (0.5*((2*p1[0])+(-p0[0]+p2[0])*t+(2*p0[0]-5*p1[0]+4*p2[0]-p3[0])*t2+(-p0[0]+3*p1[0]-3*p2[0]+p3[0])*t3),
            0.5*((2*p1[1])+(-p0[1]+p2[1])*t+(2*p0[1]-5*p1[1]+4*p2[1]-p3[1])*t2+(-p0[1]+3*p1[1]-3*p2[1]+p3[1])*t3))
out=[]
sub=3
for i in range(n):
    p0=pts[(i-1)%n]; p1=pts[i]; p2=pts[(i+1)%n]; p3=pts[(i+2)%n]
    for k in range(sub):
        t=k/sub
        x,y=cr(p0,p1,p2,p3,t)
        out.append((round(x,2), round(y,2)))
print("N",len(out))
line="outline = ["
for i,(x,y) in enumerate(out):
    line += f"({x}, {y}),"
    if (i+1)%6==0: line += "\n  "
print(line.rstrip()+"]")
xs=[p[0] for p in out]; ys=[p[1] for p in out]
print("bbox", min(xs),max(xs),min(ys),max(ys))

