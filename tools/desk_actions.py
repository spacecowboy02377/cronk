"""Key the desktop performances on the workshop rig. Source frames are 1/60 second."""
from collections import defaultdict
from pathlib import Path
import json
import math
import struct
import sys
import desk_acting

# Keys describe the snout, trunk, paws and tail independently. Pitch opens toward
# the desk, negative pitch looks up. The soles stay planted during the anticipation.
BEATS = {
    "Berry_Hop": [
        (0, {}), (10, dict(look=12, head=-20, arm=24, tail=-14)),
        (23, dict(dy=-.085, pitch=18, head=-33, arm=7, tail_pitch=-23)),
        (31, dict(dy=-.09, pitch=22, head=-36, arm=4, jaw=6)),
        (38, dict(pitch=-17, head=-18, arm=75, jaw=30, tail_pitch=30)),
        (47, dict(pitch=-19, head=-27, jaw=49, arm=100, roll=-6, tail_pitch=30)),
        (51, dict(pitch=-8, head=-19, jaw=0, arm=80, roll=-4)),
        (58, dict(pitch=8, head=-10, arm=35, tail_pitch=-22)),
        (65, dict(dy=-.082, pitch=21, head=-9, jaw=0, arm=87, tail_pitch=-22)),
        (74, dict(dy=.014, pitch=-6, head=-8, arm=30, jaw=10)),
        (83, dict(head=-12, roll=6, arm=60)), (102, {})],
    "Berry_Scoop": [
        (0, {}), (12, dict(look=20, head=17, twist=-8, arm=20)),
        (27, dict(dy=-.043, pitch=-15, roll=9, head=16, tail=-35, arm=16)),
        (35, dict(dy=-.055, pitch=-17, head=18, jaw=21, roll=10, tail=-41, arm=9)),
        (44, dict(dy=-.061, dz=.065, pitch=25, head=12, jaw=38, arm=82, tail=16)),
        (49, dict(dy=-.066, dz=.079, pitch=30, head=8, jaw=31, arm=92, tail=26)),
        (53, dict(dy=-.042, dz=.062, pitch=22, head=-5, jaw=0, arm=60, tail=39)),
        (63, dict(pitch=-12, head=-12, roll=-9, arm=35, tail=-15)),
        (75, dict(head=-7, look=-21, roll=-5, arm=63)), (92, {})],
    "Soft_Landing": [
        (0,dict(dy=.065, arm=79, head=-9, tail_pitch=13)),
        (7,dict(dy=.037, arm=82, head=-15, jaw=9)),
        (14,dict(dy=-.076, pitch=16, head=-13, arm=17, tail_pitch=-33)),
        (21,dict(dy=-.052, pitch=10, head=7, arm=55, tail_pitch=18)),
        (31,dict(dy=.011, pitch=-7, head=-6, arm=51, roll=-4)),
        (42,dict(head=-7, look=11, tail=9)), (56,{})],
    "Belly_Dangle": [(0, dict(arm=30,head=8,jaw=8)),(84,dict(arm=30,head=8,jaw=8))],
    "Swipe_Away": [
        (0, {}), (5, dict(look=-25, jaw=33, arm=88, roll=-7)),
        (13, dict(dy=-.072, pitch=18, head=-13, roll=-14, arm=17, tail=-29)),
        (22, dict(dy=.021, pitch=-15, head=3, jaw=17, roll=13, arm=83, tail=35)),
        (31, dict(pitch=-10, head=7, roll=7, arm=65, tail=45)),
        (42, dict(head=-8, look=-30, roll=-8, arm=87, tail=-15)), (51,{})],
    "Alert_Skid": [
        (0, {}), (6, dict(dy=.018, pitch=19, arm=18, head=-23, look=-12)),
        (13, dict(dy=-.047, pitch=-20, head=18, jaw=31, roll=-10, arm=107, tail_pitch=34)),
        (22, dict(dy=-.066, pitch=-24, head=17, jaw=32, roll=-12, arm=109, tail_pitch=36)),
        (30, dict(dy=-.054, pitch=-22, head=10, jaw=21, roll=-10, arm=95)),
        (38, dict(dy=.015, pitch=13, head=-21, arm=46, roll=6, tail_pitch=-18)),
        (50, dict(head=-16, look=-17, jaw=10, arm=53, roll=4)),
        (61, dict(head=-12, look=-17, arm=50, roll=2)), (74,{})]
}
CONTACT = {"Berry_Hop":47, "Berry_Scoop":49}


def author(example, output):
    sys.path.insert(0, str(example / "authoring"))
    import finish_croco as rig
    import croco_moves
    croco_moves.BEATS.update(BEATS)
    raw = (example / "croco.glb").read_bytes()
    size = struct.unpack_from("<I", raw, 12)[0]
    g = json.loads(raw[20:20+size])
    data = bytearray(raw[28+size:])
    nodes = g["nodes"]
    lookup = {n["name"]: i for i,n in enumerate(nodes)}
    skin = g["skins"][0]

    def read(i):
        a = g["accessors"][i]
        view = g["bufferViews"][a["bufferView"]]
        start = view.get("byteOffset",0) + a.get("byteOffset",0)
        width = {"MAT4":16,"VEC3":3,"VEC4":4}[a["type"]]
        fmt = "<" + str(width) + {5121:"B",5123:"H",5126:"f"}[a["componentType"]]
        stride = view.get("byteStride", struct.calcsize(fmt))
        return [struct.unpack_from(fmt,data,start+i*stride) for i in range(a["count"])]

    def store(rows, kind):
        data.extend(bytes(-len(data)%4))
        start = len(data)
        for row in rows: data.extend(struct.pack("<"+"f"*len(row),*row))
        g["bufferViews"].append(dict(buffer=0,byteOffset=start,byteLength=len(data)-start))
        accessor = dict(bufferView=len(g["bufferViews"])-1,componentType=5126,type=kind,count=len(rows))
        if kind == "SCALAR": accessor.update(min=[min(r[0] for r in rows)],max=[max(r[0] for r in rows)])
        g["accessors"].append(accessor)
        return len(g["accessors"])-1

    a=g["meshes"][0]["primitives"][0]["attributes"]
    verts, joints, weights = (read(a[k]) for k in ("POSITION","JOINTS_0","WEIGHTS_0"))
    bind=read(skin["inverseBindMatrices"])
    parents={c:i for i,n in enumerate(nodes) for c in n.get("children",[])}
    lips=[min(range(len(verts)),key=lambda i: math.dist(verts[i],p)) for p in [(0,.674,.486),(0,.643,.466)]]
    soles={side:{(y,z) for (_,y,z),ids,ws in zip(verts,joints,weights) if y<.075 and
                 any(skin["joints"][j]==lookup["Hip."+side] and w>.99 for j,w in zip(ids,ws))}
           for side in ("L","R")}

    def lip_center(rot,loc):
        world={}
        for i in skin["joints"]:
            q, xyz = rot[i], loc[i]
            if i in parents:
                pq, pt = world[parents[i]]
                xyz=rig.add(pt,rig.rotate(pq,xyz)); q=rig.multiply(pq,q)
            world[i]=q,xyz
        center=[0.,0.,0.]
        for v in lips:
            for j,w in zip(joints[v],weights[v]):
                if not w: continue
                q,pt=world[skin["joints"][j]]
                pos=rig.add(pt,rig.rotate(q,rig.add(verts[v],bind[j][12:15])))
                for d in range(3): center[d]+=w*pos[d]/2
        return center

    for name in [*BEATS, "Alert_Dash", *desk_acting.LENGTH]:
        end=desk_acting.LENGTH[name] if name in desk_acting.LENGTH else (40 if name=="Alert_Dash" else BEATS[name][-1][0])
        tracks=defaultdict(list);travel=[]
        for f in range(end+1):
            wave=math.tau*f/end
            accents={}
            if name=="Alert_Dash":
                # Four very short footsteps per cycle. Offset the wrists from the shoulders.
                accents=dict(lift_R=20+35*math.sin(2*wave),lift_L=20-35*math.sin(2*wave),
                             wrist_R=20*math.cos(2*wave),wrist_L=-20*math.cos(2*wave),
                             jaw=18+9*math.sin(2*wave),tilt=9*math.cos(wave),look=-8)
                plan=dict(name="Scramble_Run",frames=end,stride_pairs=2,travel=.55)
            else:
                plan=dict(name=name,frames=end)
                if name=="Swipe_Away":
                    accents["lift_R"]=47*rig.ramp(10,19,f)*(1-rig.ramp(42,end,f))
                    accents["wrist_R"]=32*math.sin((f-18)*.49)*rig.ramp(14,23,f)*(1-rig.ramp(42,end,f))
                if name=="Alert_Skid":
                    accents["lift_R"]=41*rig.ramp(2,11,f)*(1-rig.ramp(24,38,f))
                    accents["wrist_L"]=-26*rig.ramp(4,14,f)*(1-rig.ramp(25,37,f))
            rot,loc=rig.full_body(plan,f,nodes,lookup,bind,soles,accents)
            expression=None
            if name in desk_acting.LENGTH:
                rot,loc,expression=desk_acting.perform(rig,name,f,nodes,lookup,bind,soles,travel)
            if name=="Belly_Dangle":
                # Support the belly, leaving the head, tail, shoulders and feet free.
                root=lookup["Hips"]; loc[root]=rig.add(loc[root],(0,.07,0))
                rot[lookup["Head"]]=rig.euler(11*math.sin(wave),7*math.sin(wave-.5),11+8*math.sin(2*wave))
                rot[lookup["LowerJaw"]]=rig.quat(0,10+7*math.sin(wave-.8))
                rot[lookup["Tail"]]=rig.euler(19*math.sin(wave-.55),0,19+6*math.sin(wave))
                rot[lookup["TailTip"]]=rig.euler(27*math.sin(wave-1.02),0,12)
                for side,sign in [("L",1),("R",-1)]:
                    hip=lookup["Hip."+side];phase=wave+(0 if sign>0 else math.pi*.76)
                    loc[hip]=rig.add(loc[hip],(.021*sign,-.045+.015*math.sin(phase),.014))
                    rot[hip]=rig.euler(13*sign,sign*(9+6*math.sin(phase)),6+27*math.sin(phase))
                    rot[lookup["Shoulder."+side]]=rig.euler(-sign*(41+23*math.cos(phase)),sign*(12+26*math.sin(phase)),6*math.cos(phase))
                    rot[lookup["Wrist."+side]]=rig.euler(-sign*10,sign*13*math.cos(phase-.9),25*math.sin(phase-.7))
            if name=="Berry_Hop" and 32 < f < 63:
                t=(f-32)/31
                loc[lookup["Hips"]]=rig.add(loc[lookup["Hips"]],(0,.126*4*t*(1-t),.029*math.sin(math.pi*t)))
                for side,sign in [("L",1),("R",-1)]:
                    hip=lookup["Hip."+side]; tuck=math.sin(math.pi*t)**2
                    rot[hip]=rig.multiply(rot[hip],rig.quat(0,-(26+sign*7)*tuck))
            for i in skin["joints"]:
                rot.setdefault(i,nodes[i]["rotation"]);loc.setdefault(i,nodes[i]["translation"])
                tracks[i,"rotation"].append(rot[i]);tracks[i,"translation"].append(loc[i])
            bite=CONTACT.get(name)
            def pulse(a,b,c,d):
                return rig.ramp(a,b,f)*(1-rig.ramp(c,d,f))
            squash=pulse(bite+2,bite+5,bite+11,bite+20) if bite else 0
            lid=squash or (pulse(10,14,22,33) if name=="Alert_Skid" else 0)
            tracks[lookup["Croco"],"weights"].append(expression or (squash*.7,squash,lid,0))
            # The hidden fruit's pivot is a measurable socket between two painted lip vertices.
            tracks[lookup["Snack_Berry"],"translation"].append(lip_center(rot,loc))
            tracks[lookup["Snack_Berry"],"scale"].append((.0001,)*3)
        times=store([(i/60,) for i in range(end+1)],"SCALAR")
        samplers=[]; channels=[]
        for (i,path),rows in tracks.items():
            kind={"rotation":"VEC4","weights":"SCALAR"}.get(path,"VEC3")
            if path=="weights": rows=[(v,) for sample in rows for v in sample]
            samplers.append(dict(input=times,output=store(rows,kind),interpolation="LINEAR"))
            channels.append(dict(sampler=len(samplers)-1,target=dict(node=i,path=path)))
        extras=dict(fps=60)
        if any(travel): extras["deskTravel"]=travel[:-1]
        g["animations"].append(dict(name=name,samplers=samplers,channels=channels,extras=extras))
    g["buffers"][0]["byteLength"]=len(data)
    js=json.dumps(g,separators=(",",":")).encode();js+=b" "*(-len(js)%4)
    output.write_bytes(struct.pack("<4sII",b"glTF",2,28+len(js)+len(data))+struct.pack("<I4s",len(js),b"JSON")+js+
                       struct.pack("<I4s",len(data),b"BIN\0")+data)


if __name__=="__main__":
    author(Path(sys.argv[1]).resolve(), Path(sys.argv[2]))
