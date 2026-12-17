# Validate and summarize the exported Stadia Hub controller GLB.
# Usage: python validate_glb.py <model.glb> [report.json]
import json, struct, sys, os, math

def read_glb(path):
    b=open(path,"rb").read()
    magic,ver,total=struct.unpack("<4sII",b[:12])
    assert magic==b"glTF" and ver==2, "not a glTF 2.0 binary"
    off=12; j=None; binlen=0
    while off < total:
        clen,ctype=struct.unpack("<I4s",b[off:off+8]); data=b[off+8:off+8+clen]; off+=8+clen
        if ctype==b"JSON": j=json.loads(data.decode("utf-8"))
        elif ctype==b"BIN\x00": binlen=clen
    return b,j,binlen

def main():
    path=sys.argv[1]
    outp=sys.argv[2] if len(sys.argv)>2 else None
    b,j,binlen=read_glb(path)
    nodes=j.get("nodes",[]); meshes=j.get("meshes",[]); mats=j.get("materials",[]); acc=j.get("accessors",[])
    parent={}
    for i,n in enumerate(nodes):
        for c in n.get("children",[]): parent[c]=i
    def world_t(i):
        t=[0.0,0.0,0.0]; k=i
        while k is not None:
            n=nodes[k]; tt=n.get("translation",[0,0,0])
            t=[t[0]+tt[0],t[1]+tt[1],t[2]+tt[2]]
            k=parent.get(k)
        return t
    def to_sculta_mm(t):
        return [round(t[0]*1000,2), round(-t[2]*1000,2), round(t[1]*1000,2)]
    def name_of(i): return nodes[i].get("name", f"node_{i}")
    # world bounds + triangle totals
    bmin=[1e9]*3; bmax=[-1e9]*3; total_v=0; total_t=0; total_prims=0
    per_node={}
    for i,n in enumerate(nodes):
        if "mesh" not in n: continue
        wt=world_t(i); m=meshes[n["mesh"]]; nv=0; nt=0; nmin=[1e9]*3; nmax=[-1e9]*3
        pnames=[]; p_tris=[]
        for p in m.get("primitives",[]):
            a=acc[p["attributes"]["POSITION"]]; mn=a["min"]; mx=a["max"]
            pc=p.get("indices"); nt+= (acc[pc]["count"]//3 if pc is not None else a["count"]//3)
            nv+=a["count"]; pnames.append(mats[p["material"]]["name"] if "material" in p else None); p_tris.append((acc[pc]["count"]//3 if pc is not None else a["count"]//3))
            for k in range(3):
                nmin[k]=min(nmin[k], mn[k]); nmax[k]=max(nmax[k], mx[k])
        wmin=[nmin[k]+wt[k] for k in range(3)]; wmax=[nmax[k]+wt[k] for k in range(3)]
        for k in range(3):
            bmin[k]=min(bmin[k], wmin[k]); bmax[k]=max(bmax[k], wmax[k])
        total_v+=nv; total_t+=nt; total_prims+=len(m.get("primitives",[]))
        per_node[i]={"name":name_of(i),"mesh":m.get("name"),"primitives":len(m.get("primitives",[])),
                     "vertices":nv,"triangles":nt,"materials":pnames,"triangles_per_primitive":p_tris,
                     "local_translation_gltf_m":[round(x,6) for x in wt],
                     "world_bbox_sculta_mm":{"min":[round(wmin[0]*1000,2),round(-wmax[2]*1000,2),round(wmin[1]*1000,2)],
                                             "max":[round(wmax[0]*1000,2),round(-wmin[2]*1000,2),round(wmax[1]*1000,2)]}}
    def node_entry(i, depth=0):
        n=nodes[i]; e={"name":name_of(i),"index":i,"kind":"group" if "mesh" not in n else "mesh"}
        if "mesh" in n:
            e.update({"mesh":meshes[n["mesh"]].get("name"),"triangles":per_node[i]["triangles"],"materials":per_node[i]["materials"]})
            e["world_bbox_sculta_mm"]=per_node[i]["world_bbox_sculta_mm"]
        if "children" in n: e["children"]=[name_of(c) for c in n["children"]]
        t=n.get("translation",[0,0,0]); e["local_translation_sculta_mm"]=to_sculta_mm(t)
        e["world_origin_sculta_mm"]=to_sculta_mm(world_t(i))
        if "mesh" not in n and ("children" in n): e["pivot_sculta_mm"]=to_sculta_mm(t)
        elif i not in parent: e["pivot_sculta_mm"]=to_sculta_mm(t)
        e["local_translation_gltf_m"]=[round(x,6) for x in t]
        e["world_translation_gltf_m"]=[round(x,6) for x in world_t(i)]
        return e
    roots=j["scenes"][j.get("scene",0)]["nodes"]
    tree=[node_entry(i) for i in roots]
    # d-pad arms are children of Btn_Dpad; include their pivots/bbox
    names={name_of(i):i for i in range(len(nodes))}
    controls={}
    ctrl_names=["Body","Btn_A","Btn_B","Btn_X","Btn_Y","Btn_Dpad","Btn_LB","Btn_RB","Trigger_L","Trigger_R",
                "Btn_Back","Btn_Start","Btn_Guide","Btn_Capture","Btn_Assistant","Stick_L","Stick_R"]
    for nm in ctrl_names:
        if nm in names:
            i=names[nm]; e=node_entry(i)
            if "children" in nodes[i]:
                e["child_details"]=[node_entry(c) for c in nodes[i]["children"]]
            controls[nm]=e
    dpad_children=["Dpad_Up","Dpad_Down","Dpad_Left","Dpad_Right","Dpad_Center"]
    dpad={k:node_entry(names[k]) for k in dpad_children if k in names}
    # material summary
    msum=[]
    for m in mats:
        pbr=m.get("pbrMetallicRoughness",{})
        msum.append({"name":m.get("name"),"baseColorFactor_linear":pbr.get("baseColorFactor"),
                     "metallicFactor":pbr.get("metallicFactor"),"roughnessFactor":pbr.get("roughnessFactor"),
                     "emissiveFactor":m.get("emissiveFactor"),"extensions":list(m.get("extensions",{}).keys())})
    # glTF (x,y,z) -> sculta (x,-z,y): swap/reflect when converting a min/max box
    sculta_bbox_mm={"min":[round(bmin[0]*1000,2),round(-bmax[2]*1000,2),round(bmin[1]*1000,2)],
                    "max":[round(bmax[0]*1000,2),round(-bmin[2]*1000,2),round(bmax[1]*1000,2)]}
    size_sculta=[round(sculta_bbox_mm["max"][k]-sculta_bbox_mm["min"][k],2) for k in range(3)]
    required=["Body","Btn_A","Btn_B","Btn_X","Btn_Y","Btn_Dpad","Dpad_Up","Dpad_Down","Dpad_Left","Dpad_Right",
              "Btn_LB","Btn_RB","Trigger_L","Trigger_R","Btn_Back","Btn_Start","Btn_Guide","Btn_Capture","Btn_Assistant",
              "Stick_L","Stick_R","Stick_L_Cap","Stick_R_Cap"]
    missing=[r for r in required if r not in names]
    rep={
      "file":os.path.abspath(path),"bytes":len(b),"bin_bytes":binlen,"generator":j.get("asset",{}).get("generator"),
      "node_count":len(nodes),"mesh_count":len(meshes),"mesh_node_count":sum(1 for n in nodes if "mesh" in n),
      "material_count":len(mats),"total_primitives":total_prims,"total_vertices":total_v,"total_triangles":total_t,
      "axes":{"gltf":"Y-up, right-handed; +Y = top face/up; +Z = player/notch/headphone-jack side (sculta -Y); -Z = far top edge with USB-C/bumpers/triggers (sculta +Y); +X = controller right (B / Stick_R); -X = controller left (X / D-pad / Stick_L)",
              "sculta_to_gltf":"gltf = (x, z, -y) * 0.001 (mm -> m)",
              "sculta_axes":"Z-up; +Y = far/top edge; -Y = player/notch side; +X = right"},
      "overall_bbox_sculta_mm":sculta_bbox_mm,
      "overall_size_sculta_mm_xyz":size_sculta,
      "overall_bbox_gltf_m":{"min":[round(bmin[0],4),round(bmin[1],4),round(bmin[2],4)],"max":[round(bmax[0],4),round(bmax[1],4),round(bmax[2],4)]},
      "overall_size_gltf_m_xyz":[round((bmax[0]-bmin[0]),4),round((bmax[1]-bmin[1]),4),round((bmax[2]-bmin[2]),4)],
      "overall_center_sculta_mm":[round((bmin[k]+bmax[k])*500,2) for k in range(3)],
      "missing_required":missing,"controls":controls,"dpad_children":dpad,"tree":tree,"materials":msum,
      "node_names":[name_of(i) for i in range(len(nodes))],
      "notes":["All lengths in *_sculta_mm are in the authored mm space (Z-up). glTF is metres, Y-up.",
               "pivot_sculta_mm is present for top-level nodes / group nodes / trigger meshes and equals the node origin in sculta mm (group pivot or trigger hinge); children of a pivot group carry a local translation that cancels the parent pivot so their geometry stays in authored world coordinates.",
               "For group pivots, rotate the group node. For Trigger_L/R the node itself is the mesh and its origin is the hinge.",
               "Dpad_* and Stick_*_* nodes are children of their group; lighting/press by group node."]
    }
    if outp:
        os.makedirs(os.path.dirname(os.path.abspath(outp)), exist_ok=True)
        json.dump(rep, open(outp,"w",encoding="utf-8"), ensure_ascii=False, indent=1)
    print("GLB bytes:",len(b),"nodes:",len(nodes),"mesh nodes:",rep["mesh_node_count"],"materials:",len(mats))
    print("verts:",total_v,"tris:",total_t,"prims:",total_prims)
    print("overall sculta bbox (mm):",sculta_bbox_mm["min"],"..",sculta_bbox_mm["max"],"size:",size_sculta)
    print("glTF size (X,Y,Z m):",rep["overall_size_gltf_m_xyz"])
    print("missing required:",missing)
    print("\nlogical controls:")
    for nm in ctrl_names:
        e=controls[nm]
        print("  %-14s %-6s pivot_sculta_mm=%s  children=%s" % (nm,e["kind"],e["pivot_sculta_mm"],e.get("children")))
    print("\nD-pad children (local offset relative to Btn_Dpad group; animate the group):")
    for nm,e in dpad.items(): print("  %-12s local=%s world_origin=%s" % (nm,e["local_translation_sculta_mm"],e["world_origin_sculta_mm"]))
    print("\nStick_L children:", [(c["name"],c["local_translation_sculta_mm"]) for c in controls["Stick_L"].get("child_details",[])])
    print("Btn_A children:", [(c["name"],c["local_translation_sculta_mm"],c["triangles"]) for c in controls["Btn_A"].get("child_details",[])])
    print("Btn_LB children:", [(c["name"],c["triangles"]) for c in controls["Btn_LB"].get("child_details",[])])
    print("Trigger pivots:",controls["Trigger_L"]["pivot_sculta_mm"], controls["Trigger_R"]["pivot_sculta_mm"])

if __name__=="__main__": main()
