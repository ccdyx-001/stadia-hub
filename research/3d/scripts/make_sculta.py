import json, math, os
from shapely.geometry import LineString
from shapely.ops import unary_union

here=os.path.dirname(os.path.abspath(__file__)); root=os.path.dirname(here)
A=json.load(open(os.path.join(root,"scratch","assets.json"),encoding="utf-8"))

SLOPE=A["top_slope"]; INT=A["top_intercept"]; RX=round(A["rx"],2)
def zt(y): return SLOPE*y + INT
def f(v, n=3):
    s=("%."+str(n)+"f")%v
    s=s.rstrip("0").rstrip(".") if "." in s else s
    return s if s not in ("-0","") else "0"
def pt(p): return "(" + ", ".join(f(x) for x in p) + ")"
def pts(poly, ind="  "): 
    chunks=[]
    for i in range(0,len(poly),8):
        chunks.append(ind + ", ".join(pt(p) for p in poly[i:i+8]))
    return "[\n" + ",\n".join(chunks) + "\n]"
def slices(sp):
    rows=[]
    for z,poly in sp:
        rows.append("  (" + f(z) + ", " + pts(poly, "    ").replace("\n"," ") + ")")
    return "[\n" + ",\n".join(rows) + "\n]"

MATS = {
 "shell_white": 'mat("shell_white", color=(0.95, 0.955, 0.962), roughness=0.44)',
 "shell_bezel": 'mat("shell_bezel", color=(0.84, 0.85, 0.862), roughness=0.50)',
 "rubber_black": 'mat("rubber_black", color=(0.042, 0.045, 0.050), roughness=0.46)',
 "rubber_matte": 'mat("rubber_matte", color=(0.052, 0.055, 0.060), roughness=0.66)',
 "rubber_trim": 'mat("rubber_trim", color=(0.085, 0.088, 0.095), roughness=0.58)',
 "stadia_orange": 'mat("stadia_orange", color=(0.93, 0.265, 0.085), roughness=0.40)',
 "guide_light": 'mat("guide_light", color=(0.80, 0.815, 0.83), roughness=0.35, metallic=0.25)',
 "legend": 'mat("legend", color=(0.87, 0.88, 0.895), roughness=0.36, metallic=0.15)',
 "logo_ink": 'mat("logo_ink", color=(0.035, 0.037, 0.042), roughness=0.42)',
 "gasket": 'mat("gasket", color=(0.022, 0.023, 0.026), roughness=0.82)',
 "seam": 'mat("seam", color=(0.16, 0.168, 0.18), roughness=0.72)',
 "metal_dark": 'mat("metal_dark", color=(0.34, 0.35, 0.37), metallic=0.85, roughness=0.30)',
 "port_black": 'mat("port_black", color=(0.010, 0.011, 0.013), roughness=0.90)',
 "led": 'mat("led", color=(0.86, 0.95, 1.0), emissive=(0.62, 0.84, 1.0), emissive_strength=2.4, roughness=0.30)',
}
def mat(k): return "  | " + MATS[k]

L=[]
w=L.append

w("# ============================================================================")
w("#  Stadia Hub - Google Stadia Controller (Clearly White edition)")
w("#  Sculta-Pipe source for sculta 0.4.7  (https://github.com/wrong-nebula/sculta)")
w("# ----------------------------------------------------------------------------")
w("#  * Model units: millimetres. Z-up in sculta; .glb export converts to Y-up.")
w("#  * Footprint ~164 x 109 mm, body thickness 60 mm, controls in mm.")
w("#  * Authored procedurally: lofted shell + lathed buttons/sticks + lofted triggers")
w("#    + swept bumpers + traced Stadia logo/icons + extruded text labels.")
w("#  * Every logical control is a named node (or group with its own pivot) so the")
w("#    Three.js runtime can map, press and tilt it. See README.md for the node map.")
w("#  * Rebuild:  pwsh -File scripts/build.ps1   (or see README.md)")
w("# ============================================================================")
w('units("mm")')
w("smooth(40)")
w("")
w("# Layout table (X: right, Y: far/top edge, Z: up toward the face)")
w("#   face plane after lattice droop:  z_top(y) = %.5f * y + %.5f   (tilt %.2f deg)" % (SLOPE, INT, RX))
w("#   D-pad (%s, 24.8) | ABXY cluster (49.0, 24.2) R=11.0 | Guide (0, 1.2)" % (-49.0))
w("#   Sticks (+-29.4, 3.4) | Assistant/Capture (+-12.6, 27.2) | Back/Start (+-20.6, 38.6)")
w("")

# ================= BODY =================
w("# ============================ 1. BODY SHELL ================================")
w("# 17 horizontal loft slices: rounded underside + soft top shoulder. A trilinear")
w("# lattice FFD then tilts the face and droops the two grips (17.4 deg surface tilt).")
w("Body = loft(" + slices(A["body_slices"]) + ")")
w('  | deform("lattice", corners=' + pts(A["body_lattice"]) + ")")
w("  | smooth(58)")
w(mat("shell_white"))
w("")
w("# Thin dark parting line between the front and rear shells, follows the side.")
w("Body_Seam = extrude2d(" + pts(A["seam"]["outer"]) + ", " + f(A["seam"]["z0"]) + ", " + f(A["seam"]["z1"]) + ", holes=[" + pts(A["seam"]["inner"]).replace("\n"," ") + "])")
w('  | deform("lattice", corners=' + pts(A["seam"]["lattice"]) + ")")
w(mat("seam"))
w("")

# ================= ABXY =================
AB = {"A": (49.0, 13.2), "B": (60.0, 24.2), "X": (38.0, 24.2), "Y": (49.0, 35.2)}
AB_PROF = [(0,-1.8),(5.9,-1.8),(5.9,2.15),(5.75,2.8),(5.3,3.17),(4.5,3.32),(3.3,3.3),(2.0,3.2),(0.8,3.12),(0,3.1)]
w("# ===================== 2. ABXY FACE BUTTONS (groups) =======================")
w("# Each Btn_* group pivot sits on the face at the button centre; children: cap + label.")
for k in ("A","B","X","Y"):
    x,y = AB[k]; zc=zt(y)
    w(f"# --- Btn_{k} ---")
    w(f"Btn_{k}_Cap = revolve({pts(AB_PROF, '  ').replace(chr(10),' ')}, segs=48)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(x)}, {f(y)}, {f(zc)})")
    w(mat("rubber_black"))
    w(f"Btn_{k}_Label = text3d(\"{k}\", height=4.2, depth=0.36)")
    w("  | move(0, 0, 3.14)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(x)}, {f(y)}, {f(zc)})")
    w(mat("legend"))
    w(f"Gasket_Btn_{k} = pipe(6.34, 5.94, 0.66, segs=48)")
    w("  | move(0, 0, -0.10)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(x)}, {f(y)}, {f(zc)})")
    w(mat("gasket"))
    w("")
w("group(\"Btn_A\", [\"Btn_A_Cap\", \"Btn_A_Label\"], pivot=(49.0, 13.2, %s))" % f(zt(13.2)))
w("group(\"Btn_B\", [\"Btn_B_Cap\", \"Btn_B_Label\"], pivot=(60.0, 24.2, %s))" % f(zt(24.2)))
w("group(\"Btn_X\", [\"Btn_X_Cap\", \"Btn_X_Label\"], pivot=(38.0, 24.2, %s))" % f(zt(24.2)))
w("group(\"Btn_Y\", [\"Btn_Y_Cap\", \"Btn_Y_Label\"], pivot=(49.0, 35.2, %s))" % f(zt(35.2)))
w("")

# ================= GUIDE =================
w("# ==================== 3. STADIA GUIDE BUTTON (Btn_Guide) ===================")
gx,gy=0.0,1.2; gz=zt(gy)
GUIDE_PROF=[(0,-1.8),(6.9,-1.8),(6.9,2.2),(6.75,2.9),(6.3,3.28),(5.4,3.46),(4.2,3.42),(2.4,3.28),(0,3.22)]
w("Btn_Guide_Cap = revolve(" + pts(GUIDE_PROF, "  ").replace("\n"," ") + ", segs=56)")
w(f"  | rot({RX}, 0, 0)")
w(f"  | move({f(gx)}, {f(gy)}, {f(gz)})")
w(mat("guide_light"))
w("Btn_Guide_Logo = extrude2d(" + pts(A["icon_guide"]) + ", 0, 0.46)")
w("  | move(0, 0, 3.30)")
w(f"  | rot({RX}, 0, 0)")
w(f"  | move({f(gx)}, {f(gy)}, {f(gz)})")
w(mat("logo_ink"))
w("Gasket_Guide = pipe(7.42, 6.96, 0.70, segs=56)")
w("  | move(0, 0, -0.10)")
w(f"  | rot({RX}, 0, 0)")
w(f"  | move({f(gx)}, {f(gy)}, {f(gz)})")
w(mat("gasket"))
w("")
w("group(\"Btn_Guide\", [\"Btn_Guide_Cap\", \"Btn_Guide_Logo\"], pivot=(0, 1.2, %s))" % f(gz))
w("")

# ================= ASSISTANT / CAPTURE =================
SMALL_PROF=[(0,-1.6),(4.4,-1.6),(4.4,1.8),(4.25,2.3),(3.8,2.62),(3.0,2.76),(1.5,2.68),(0,2.64)]
w("# ============= 4. ASSISTANT & CAPTURE (Btn_Assistant / Btn_Capture) =========")
for name,cx,key in (("Assistant",-12.6,"assistant"),("Capture",12.6,"capture")):
    cy=27.2; zc=zt(cy)
    w(f"# --- Btn_{name} ---")
    w(f"Btn_{name}_Cap = revolve(" + pts(SMALL_PROF, "  ").replace("\n"," ") + ", segs=44)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("rubber_black"))
    w(f"Gasket_Btn_{name} = pipe(4.86, 4.44, 0.56, segs=40)")
    w("  | move(0, 0, -0.10)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("gasket"))
    if key=="assistant":
        for i,(ix,iy,ir) in enumerate(A["icon_assistant"],1):
            w(f"Assistant_Dot_{i} = cyl({f(ir)}, 0.32, segs=24)")
            w(f"  | move({f(ix)}, {f(iy)}, 2.76)")
            w(f"  | rot({RX}, 0, 0)")
            w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
            w(mat("legend"))
        kids = ["Btn_Assistant_Cap"] + [f"Assistant_Dot_{i}" for i in range(1,5)]
        w("group(\"Btn_Assistant\", [%s], pivot=(%s, %s, %s))" % (", ".join('"'+k+'"' for k in kids), f(cx), f(cy), f(zc)))
    else:
        for i,poly in enumerate(A["icon_capture"],1):
            w(f"Capture_Bracket_{i} = extrude2d(" + pts(poly, "  ").replace("\n"," ") + ", 0, 0.32)")
            w("  | move(0, 0, 2.63)")
            w(f"  | rot({RX}, 0, 0)")
            w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
            w(mat("legend"))
        kids = ["Btn_Capture_Cap"] + [f"Capture_Bracket_{i}" for i in range(1,5)]
        w("group(\"Btn_Capture\", [%s], pivot=(%s, %s, %s))" % (", ".join('"'+k+'"' for k in kids), f(cx), f(cy), f(zc)))
    w("")


# ====================== 5. BACK / START PILL BUTTONS ========================
def capsule(w,h,n=4):
    hw=w/2; r=h/2; cy=hw-r; p=[]
    for k in range(n+1):
        a=math.radians(90-180*k/n); p.append((cy+r*math.cos(a), r*math.sin(a)))
    for k in range(n+1):
        a=math.radians(270-180*k/n); p.append((-cy+r*math.cos(a), r*math.sin(a)))
    return [(round(x,2),round(y,2)) for x,y in p]
PILL=capsule(12.4,6.6,4)
PILL_G_OUT=capsule(13.02,7.22,4); PILL_G_IN=capsule(12.42,6.62,4)
w("# =============== 5. OPTIONS (Btn_Back) & MENU (Btn_Start) PILLS =============")
w("# '...' pill = Btn_Back (Options);  three-line hamburger = Btn_Start (Menu).")
for name,cx,yoff in (("Back",-20.6,0.0),("Start",20.6,0.0)):
    cy=38.6; zc=zt(cy)
    w(f"# --- Btn_{name} ---")
    w(f"Btn_{name}_Cap = extrude2d({pts(PILL)}, -1.6, 2.55)")
    w("  | bevel(top_rim, 1.0, segs=3)")
    w("  | bevel(bottom_rim, 0.45, segs=2)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("rubber_black"))
    w(f"Gasket_Btn_{name} = extrude2d({pts(PILL_G_OUT).replace(chr(10),' ')}, -0.5, 0.22, holes=[{pts(PILL_G_IN).replace(chr(10),' ')}])")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("gasket"))
    if name=="Back":
        for i,(dx,dy,dr) in enumerate(A["icon_options"],1):
            w(f"Option_Dot_{i} = cyl({f(dr)}, 0.32, segs=24)")
            w(f"  | move({f(dx)}, {f(dy)}, 2.71)")
            w(f"  | rot({RX}, 0, 0)")
            w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
            w(mat("legend"))
        kids=["Btn_Back_Cap"]+[f"Option_Dot_{i}" for i in range(1,4)]
        w("group(\"Btn_Back\", [%s], pivot=(%s, %s, %s))" % (", ".join('"'+k+'"' for k in kids), f(cx), f(cy), f(zc)))
    else:
        for i,(poly,dy) in enumerate(zip(A["icon_menu_bars"], A["icon_menu_y"]),1):
            w(f"Menu_Bar_{i} = extrude2d({pts(poly).replace(chr(10),' ')}, 0, 0.28)")
            w(f"  | move(0, {f(dy)}, 2.55)")
            w(f"  | rot({RX}, 0, 0)")
            w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
            w(mat("legend"))
        kids=["Btn_Start_Cap"]+[f"Menu_Bar_{i}" for i in range(1,4)]
        w("group(\"Btn_Start\", [%s], pivot=(%s, %s, %s))" % (", ".join('"'+k+'"' for k in kids), f(cx), f(cy), f(zc)))
    w("")

# ================================ 6. D-PAD ==================================
w("# ============ 6. DIRECTIONAL PAD (Btn_Dpad group -> 4 arms + hub) ===========")
w("# Cross silhouette split along its 4 diagonals into Up/Down/Left/Right meshes.")
w("# Every slice is scaled about the cross centre, so the 4 pieces tile exactly")
w("# while rounding into soft pillow-like arms. A small dished hub covers the seam.")
dcx,dcy = -49.0, 24.8; dzc = zt(dcy)
from shapely.geometry import Polygon
BUF=5.6; HALF=9.3
cross = unary_union([
    LineString([(-HALF,0),(HALF,0)]).buffer(BUF, cap_style=1, quad_segs=8),
    LineString([(0,-HALF),(0,HALF)]).buffer(BUF, cap_style=1, quad_segs=8),
]).simplify(0.015, preserve_topology=True)
quads = {"Up":Polygon([(-40,40),(40,40),(0,0)]),
         "Right":Polygon([(40,40),(40,-40),(0,0)]),
         "Down":Polygon([(40,-40),(-40,-40),(0,0)]),
         "Left":Polygon([(-40,-40),(-40,40),(0,0)])}
DZ=[(-1.3,0.90),(-0.7,0.975),(0.0,1.0),(2.8,1.0),(4.0,0.99),(4.85,0.955),(5.5,0.895),(5.85,0.80),(6.0,0.66)]
gasket_poly=[(round(x*1.065,2),round(y*1.065,2)) for x,y in list(cross.exterior.coords)[:-1]]
w("Dpad_Gasket = extrude2d(" + pts(gasket_poly).replace("\n"," ") + ", -0.45, 0.22)")
w(f"  | rot({RX}, 0, 0)")
w(f"  | move({f(dcx)}, {f(dcy)}, {f(dzc)})")
w(mat("gasket"))
for nm,q in quads.items():
    piece = cross.intersection(q).simplify(0.01, preserve_topology=True)
    base=[(round(x,2),round(y,2)) for x,y in list(piece.exterior.coords)[:-1]]
    sl=[(z, [(round(x*sc,2),round(y*sc,2)) for x,y in base]) for z,sc in DZ]
    w(f"Dpad_{nm} = loft({slices(sl)}, segs={len(base)})")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(dcx)}, {f(dcy)}, {f(dzc)})")
    w("  | smooth(50)")
    w(mat("rubber_black"))
    w("")
DPAD_HUB=[(0,-1.3),(4.25,-1.3),(4.25,5.45),(4.1,6.0),(3.65,6.25),(2.95,6.3),(2.15,6.14),(1.2,5.82),(0,5.62)]
w("Dpad_Center = revolve(" + pts(DPAD_HUB, "  ").replace("\n"," ") + ", segs=56)")
w(f"  | rot({RX}, 0, 0)")
w(f"  | move({f(dcx)}, {f(dcy)}, {f(dzc)})")
w("  | smooth(52)")
w(mat("rubber_black"))
w("")
w("group(\"Btn_Dpad\", [\"Dpad_Up\", \"Dpad_Down\", \"Dpad_Left\", \"Dpad_Right\", \"Dpad_Center\"], pivot=(%s, %s, %s))" % (f(dcx),f(dcy),f(dzc)))
w("")

# ================================ 7. STICKS =================================
STICK_PROFILE=[(0,0.8),(3.4,0.8),(3.2,7.2),(4.2,7.6),(8.6,7.2),(11.2,7.8),(11.7,9.0),(11.85,10.4),(11.55,11.8),(10.8,12.8),(9.4,13.6),(7.6,14.1),(5.4,14.25),(3.2,14.0),(1.4,13.6),(0,13.4)]
w("# ============== 7. ANALOG STICKS (Stick_L / Stick_R groups) =================")
w("# Pivot of each group = centre of the stick base ON the face. Children: cap + trim.")
for side,cx in (("L",-29.4),("R",29.4)):
    cy=3.4; zc=zt(cy)
    w(f"# --- Stick_{side} ---")
    w(f"StickRing_{side} = torus(10.35, 2.30, segs=56, rings=20)")
    w("  | move(0, 0, -0.35)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("stadia_orange"))
    w(f"StickBezel_{side} = torus(13.15, 0.95, segs=56, rings=14)")
    w("  | move(0, 0, -0.22)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("shell_bezel"))
    w(f"StickWell_{side} = cyl(8.5, 1.2, segs=40)")
    w("  | move(0, 0, 0.05)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("gasket"))
    w(f"Stick_{side}_Cap = revolve(" + pts(STICK_PROFILE, "  ").replace("\n"," ") + ", segs=56)")
    w("  | smooth(55)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("rubber_matte"))
    w(f"Stick_{side}_Trim = torus(10.55, 0.62, segs=56, rings=14)")
    w("  | move(0, 0, 12.45)")
    w(f"  | rot({RX}, 0, 0)")
    w(f"  | move({f(cx)}, {f(cy)}, {f(zc)})")
    w(mat("rubber_trim"))
    w("group(\"Stick_%s\", [\"Stick_%s_Cap\", \"Stick_%s_Trim\"], pivot=(%s, %s, %s))" % (side, side, side, f(cx), f(cy), f(zc)))
    w("")

# ================================ 8. TRIGGERS ================================
w("# ============ 8. ANALOG TRIGGERS (Trigger_L / Trigger_R, pivoted) ==========")
w("# Broad rounded-shield paddles: pillow loft through the 12.5 mm thickness, then")
w("# Rx(90) + 20 deg droop. Pivot at the top hinge; press = rotate about local X.")
TP_SL = slices(A["trigger_paddle_slices"])
TILT = A["trigger_tilt"]; T0 = A["trigger_center"]
for side,pivkey in (("L","trigger_pivot_L"),("R","trigger_pivot_R")):
    piv = A[pivkey]
    cxw = T0[0] if side=="R" else -T0[0]
    w(f"Trigger_{side} = loft({TP_SL}, segs=44)")
    w("  | rot(90, 0, 0)")
    w("  | move(0, 6.25, 0)")
    w(f"  | rot({f(TILT)}, 0, 0)")
    w(f"  | move({f(cxw)}, {f(T0[1])}, {f(T0[2])})")
    w("  | smooth(60)")
    w(mat("rubber_matte"))
    w(f"  | pivot(({f(piv[0])}, {f(piv[1])}, {f(piv[2])}))")
    w("")

# ================================ 9. BUMPERS =================================
w("# ============== 9. SHOULDER BUMPERS (Btn_LB / Btn_RB groups) ================")
w("# Rounded-rect profile swept along an offset of the body shoulder, spherical ends.")
for side,key in (("LB","bumper_path_L"),("RB","bumper_path_R")):
    path=A[key]
    mid=path[len(path)//2]
    w(f"# --- Btn_{side} ---")
    w(f"Btn_{side}_Body = sweep({pts(A['bumper_profile'])}, {pts(path)}, scale_end=0.94)")
    w("  | smooth(58)")
    w(mat("rubber_black"))
    w(f"Btn_{side}_EndA = sphere({f(A['bumper_sphere_r'])}, segs=32, rings=16) | move({f(path[0][0])}, {f(path[0][1])}, {f(path[0][2])}) | smooth(55)")
    w(mat("rubber_black"))
    w(f"Btn_{side}_EndB = sphere({f(A['bumper_sphere_r'])}, segs=32, rings=16) | move({f(path[-1][0])}, {f(path[-1][1])}, {f(path[-1][2])}) | smooth(55)")
    w(mat("rubber_black"))
    w(f"group(\"Btn_{side}\", [\"Btn_{side}_Body\", \"Btn_{side}_EndA\", \"Btn_{side}_EndB\"], pivot=({f(mid[0])}, {f(mid[1])}, {f(mid[2])}))")
    w("")

# =========================== 10. PORTS AND DETAILS ==========================
w("# ============== 10. USB-C, HEADSET JACK, MIC, STATUS LED ===================")
USBC_Y=51.22; USBC_Z=10.2
w("USBC_Trim = extrude2d(" + pts(capsule(10.6,4.7,4), "  ").replace("\n"," ") + ", 0, 0.9)")
w("  | rot(-90, 0, 0)")
w(f"  | move(0, {f(USBC_Y)}, {f(USBC_Z)})")
w(mat("metal_dark"))
w("USBC_Port = extrude2d(" + pts(capsule(9.2,3.35,4), "  ").replace("\n"," ") + ", 0, 0.45)")
w("  | rot(-90, 0, 0)")
w(f"  | move(0, {f(USBC_Y+0.55)}, {f(USBC_Z)})")
w(mat("port_black"))
w(f"USBC_Tongue = box(5.8, 0.45, 0.62, at=(0, {f(USBC_Y+0.98)}, {f(USBC_Z)}))")
w("  | smooth(35)")
w(mat("metal_dark"))
w("")
w("Headphone_Jack_Ring = pipe(3.2, 2.05, 2.0, segs=36) | rot(90, 0, 0) | move(0, -4.0, 4.6)")
w(mat("metal_dark"))
w("Headphone_Jack_Core = cyl(2.06, 0.5, segs=36) | rot(90, 0, 0) | move(0, -4.25, 4.6)")
w(mat("port_black"))
w("Mic_Hole = cyl(0.62, 0.5, segs=20) | rot(90, 0, 0) | move(0, -4.86, 0.9)")
w(mat("port_black"))
w("")
w("Status_LED = cyl(0.85, 0.34, segs=24)")
w("  | move(0, 0, 0.17)")
w(f"  | rot({RX}, 0, 0)")
w(f"  | move(9.3, 2.4, {f(zt(2.4))})")
w(mat("led"))
w("")
w("# ============================== 11. GROUPS DONE ============================")
w("# (Group statements are placed directly after their parts above.)")
w("")

dst=os.path.join(root,"stadia_controller.sculta")
open(dst,"w",encoding="utf-8").write("\n".join(L)+"\n")
print("WROTE",dst,"lines",len(L))
