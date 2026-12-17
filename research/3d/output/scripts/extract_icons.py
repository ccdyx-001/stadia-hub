import cv2, numpy as np, json, os, math
here=os.path.dirname(os.path.abspath(__file__)); ref=os.path.join(os.path.dirname(here),"references")
out={}

def circle_stats(mask):
    ys,xs=np.nonzero(mask)
    return (xs.min()+xs.max())/2,(ys.min()+ys.max())/2,(xs.max()-xs.min()+1+ys.max()-ys.min()+1)/4

def extract_general(name, target_diam, light_icon=False, eps=1.2, min_area=20):
    im=cv2.imdecode(np.fromfile(os.path.join(ref,"derived",name),dtype=np.uint8),cv2.IMREAD_COLOR)
    gray=cv2.cvtColor(im,cv2.COLOR_BGR2GRAY)
    dark=gray<100
    cx,cy,R=circle_stats(dark)
    H,W=gray.shape
    yy,xx=np.mgrid[0:H,0:W]
    rr=np.hypot(xx-cx,yy-cy)
    if light_icon:
        mask=((gray>135)&(rr<R*0.86)).astype(np.uint8)*255
    else:
        mask=((gray<110)&(rr<R*0.72)).astype(np.uint8)*255
    mask=cv2.morphologyEx(mask,cv2.MORPH_OPEN,np.ones((3,3),np.uint8))
    cnts,_=cv2.findContours(mask,cv2.RETR_EXTERNAL,cv2.CHAIN_APPROX_NONE)
    scale=target_diam/(2*R)  # mm per px
    shapes=[]
    for c in cnts:
        area=cv2.contourArea(c)
        if area<min_area: continue
        epsval=eps
        ap=cv2.approxPolyDP(c,epsval,True).reshape(-1,2)
        pts=[(round((p[0]-cx)*scale,2), round(-(p[1]-cy)*scale,2)) for p in ap]
        shapes.append({"area_px":round(area,1),"pts":pts})
    shapes.sort(key=lambda s:-s["area_px"])
    out[name.split('_zoom_')[-1]]={"button_diam_photo_px":round(2*R,1),"px_per_mm":round(1/scale,2),"target_diam_mm":target_diam,"shapes":shapes}
    print(name, "R_px",round(R,1),"center",round(cx,1),round(cy,1),"shapes",[(s["area_px"],len(s["pts"])) for s in shapes])

extract_general("_zoom_guide.png", 13.8, light_icon=False, eps=1.6, min_area=100)
extract_general("_zoom_assistant.png", 8.8, light_icon=True, eps=1.0, min_area=12)
extract_general("_zoom_capture.png", 8.8, light_icon=True, eps=1.5, min_area=25)
extract_general("_zoom_options.png", 12.4, light_icon=True, eps=1.0, min_area=12)
extract_general("_zoom_menu.png", 12.4, light_icon=True, eps=1.2, min_area=25)
json.dump(out, open(os.path.join(ref,"..","scratch","icons_raw.json"),"w"), ensure_ascii=False)
print("saved")

