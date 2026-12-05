"""Check posed surfaces, adjust distal-paw clearances, and bake carry material maps."""
from pathlib import Path
import os
import ctypes
import json
import struct
import sys
import zlib
import numpy as np
import book_takes
import broom_grip
import finger_rig
import sign_acting
from desk_acting import LENGTH
from idle_timing import beats
from idle_life import CATALOG, EYE_BEATS
from life_contacts import LifeContacts

# The Life_SignMarch accent row the app reads, by name: 19 values per frame. The Swift side indexes it
# with DeskMotion.swift's MarchRow (and IdleStage): keep the two in step. Pairs are (x, y) in the plate's uv.
MARCH_ROW = dict(nose=0, crown=2, centre=4,       # pairs: his nose, the top of his head, its middle
                 vein=6, huff=7,                  # how strong the vein is, how far through a huff (-1: none)
                 sole_R=8, sole_L=10,             # pairs: his soles
                 stomp_age=12, stomp_foot=13,     # how far through the stomp's dust (-1: none), which foot (1 R, -1 L)
                 note_left=14, note_right=16,     # pairs: the note's bottom corners
                 slam_age=18)                     # how far through the slam's dust (-1: none)
MARCH_ROW_LENGTH = 19


def march_row(**parts):
    """The accent row with each named part (see MARCH_ROW) placed at its index."""
    row = [0.0] * MARCH_ROW_LENGTH
    for name, values in parts.items():
        start = MARCH_ROW[name]
        row[start:start + len(values)] = values
    return row


def polish(file, destination, lib, jiggle_settings):
    raw=file.read_bytes()
    length=struct.unpack_from("<I", raw,12)[0]
    g=json.loads(raw[20:20+length]); binary=bytearray(raw[28+length:])
    nodes=g["nodes"]; skin=g["skins"][0]; ids=skin["joints"]
    lookup={node["name"]:i for i,node in enumerate(nodes)}
    parents={c:i for i,n in enumerate(nodes) for c in n.get("children",[])}
    prim=g["meshes"][0]["primitives"][0]
    attr=prim["attributes"]
    def read(i):
        acc=g["accessors"][i];view=g["bufferViews"][acc["bufferView"]]
        dtype={5121:"u1",5123:"<u2",5125:"<u4",5126:"<f4"}[acc["componentType"]]
        width={"SCALAR":1,"VEC2":2,"VEC3":3,"VEC4":4,"MAT4":16}[acc["type"]]
        return np.frombuffer(binary,dtype=dtype,count=acc["count"]*width,
                             offset=view.get("byteOffset",0)+acc.get("byteOffset",0)).reshape(-1,width).copy()
    def store(values,kind,component=5126):
        blob=np.asarray(values,dtype={5126:"<f4",5123:"<u2"}[component]).tobytes()
        binary.extend(bytes(-len(binary)%4))
        g["bufferViews"].append(dict(buffer=0,byteOffset=len(binary),byteLength=len(blob)))
        binary.extend(blob)
        a=dict(bufferView=len(g["bufferViews"])-1,componentType=component,type=kind,count=len(values))
        if kind=="SCALAR": a.update(min=[float(np.min(values))],max=[float(np.max(values))])
        g["accessors"].append(a)
        return len(g["accessors"])-1
    def tracks(clip):
        out={}
        for c in clip["channels"]:
            key=(c["target"]["node"],c["target"]["path"]);v=read(clip["samplers"][c["sampler"]]["output"])
            out[key]=v.reshape(-1,len(prim["targets"])) if key[1]=="weights" else v
        return out
    # Give the two painted eye openings independent controls. The far and near
    # brows can answer an object at different times without moving the skull.
    mesh=g["meshes"][0]
    pos=read(attr["POSITION"]).astype(float)
    x,y,z=pos.T
    across=.88*(abs(x)-.101)-.475*(z-.224)
    outward=.475*(abs(x)-.101)+.88*(z-.224)
    def ease(t):
        t=np.clip(t,0,1)
        return t*t*(3-2*t)
    mask=(1-ease((abs(across)-.028)/.04))*(1-ease((abs(y-.802)-.019)/.036))*(1-ease((abs(outward)-.014)/.038))
    original_count=len(prim["targets"])
    for sign,side in ((-1,"R"),(1,"L")):
        w=mask*(sign*x>0)
        eye=np.stack((sign*w*(.006+.10*across),
                      w*(.007+.82*(y-.802)-.09*across),
                      w*.005),axis=1)
        a=store(eye,"VEC3")
        g["accessors"][a].update(min=eye.min(axis=0).tolist(),max=eye.max(axis=0).tolist())
        prim["targets"].append({"POSITION":a})
        mesh["extras"]["targetNames"].append("CuriousEye."+side)
        mesh["weights"].append(0.)
    for clip in g["animations"]:
        for channel in clip["channels"]:
            if channel["target"]!={"node":lookup["Croco"],"path":"weights"}: continue
            sampler=clip["samplers"][channel["sampler"]]
            source=read(sampler["output"]).reshape(-1,original_count)
            frames=read(sampler["input"]).ravel()*60
            if clip["name"] in CATALOG:
                frames=np.asarray(beats(clip["name"],CATALOG[clip["name"]][1]))
            eyes=np.zeros((len(source),2))
            for a,b,c,d,near,far in EYE_BEATS.get(clip["name"],()):
                def gaze(t):
                    return ease((t-a)/(b-a))*(1-ease((t-c)/(d-c)))
                eyes[:,0]=np.maximum(eyes[:,0],near*gaze(frames))
                eyes[:,1]=np.maximum(eyes[:,1],far*gaze(frames-3))
            source[:,2]*=1-eyes.max(axis=1)
            sampler["output"]=store(np.column_stack((source,eyes)).reshape(-1,1),"SCALAR")
    takes={a["name"]:a for a in g["animations"]}
    miss=tracks(takes["Snack_Nip_Miss"]);sit=tracks(takes["Sit_Down"])
    take=dict(name="Berry_Tantrum",samplers=[],channels=[])
    for (i,path),rows in miss.items():
        down=sit[i,path][np.rint(np.linspace(0,71,34)).astype(int)]
        blend=np.linspace(0,1,10)[1:-1,None]
        blend=blend*blend*(3-2*blend)
        values=np.vstack([down,down[-1]*(1-blend)+rows[70]*blend,rows[70:]])
        if path=="rotation":values/=np.linalg.norm(values,axis=1)[:,None]
        if i==lookup["Snack_Berry"] and path=="scale":values[:]=.0001
        if not take["samplers"]: times=store(np.arange(len(values))[:,None]/60,"SCALAR")
        kind={"weights":"SCALAR","rotation":"VEC4"}.get(path,"VEC3")
        sampler=len(take["samplers"])
        take["samplers"].append(dict(input=times,output=store(values.reshape(-1,1) if path=="weights" else values,kind)))
        take["channels"].append(dict(sampler=sampler,target=dict(node=i,path=path)))
    g["animations"].append(take)
    finger_rig.bind_hands(g,read,store,{n:np.asarray(beats(n,CATALOG[n][1])) for n in finger_rig.HANDS})
    lookup = {node["name"]: i for i,node in enumerate(nodes)}
    parents = {child: i for i,node in enumerate(nodes) for child in node.get("children",[])}
    pos=read(attr["POSITION"]).astype(float); joints=read(attr["JOINTS_0"]);weights=read(attr["WEIGHTS_0"])
    bind=read(skin["inverseBindMatrices"]).reshape(-1,4,4).transpose(0,2,1)
    tris=np.ascontiguousarray(read(prim["indices"]).reshape(-1,3),dtype=np.int32)
    names=[nodes[k]["name"] for k in ids]
    def weight(group):
        mask=np.array([n.startswith(group) for n in names])
        return (weights*mask[joints]).sum(axis=1)
    materials=np.ascontiguousarray(np.column_stack([weight(("Shoulder","Wrist")),weight("Hip."),weight("Tail"),
                       read(attr["TEXCOORD_1"]).sum(axis=1).clip(0,1)]),dtype=float)
    torso=weight(("Belly","Hips"))
    bodytri=np.ascontiguousarray(tris[np.all((torso>.82)[tris],axis=1)])
    pads={sign:np.ascontiguousarray(np.flatnonzero((weight("Wrist."+side)>.70)&(pos[:,0]*sign>.35))[::3],dtype=np.int32)
          for side,sign in [("L",1),("R",-1)]}
    morph=np.array([read(t["POSITION"]) for t in prim["targets"]],dtype=float)
    by_joint=[(np.nonzero(joints==j)) for j in range(len(ids))]
    def rotations_for(rows):
        quaternions=np.stack([rows[i,"rotation"] for i in ids],axis=1)
        x,y,z,w=quaternions.transpose(2,0,1)
        return np.stack([1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w),
                         2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w),
                         2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)],axis=-1).reshape(len(quaternions),len(ids),3,3)

    def joint_frames(rows,rotations,f):
        world=np.tile(np.eye(4),(len(ids),1,1))
        for j,i in enumerate(ids):
            world[j,:3,:3]=rotations[f,j]
            world[j,:3,3]=rows[i,"translation"][f]
            if i in parents: world[j]=world[ids.index(parents[i])]@world[j]
        return world

    def smooth(value):
        t=np.clip(value,0,1)
        return t*t*(3-2*t)

    def ground_supports(rows,frame,world,posed,settle,contacts):
        floor=posed[:,1].min()
        for joint,tip in contacts:
            reach=max(0,posed[tip,1].min()-floor)
            parent=world[ids.index(parents[joint]),:3,:3]
            rows[joint,"translation"][frame]-=settle*reach*parent[1]

    def sculpt_sleep():
        # Sculpt in the final lying pose, then map the offsets back to bind space.
        # This keeps the floor plane exact despite the rotation of the hips and belly.
        reference=tracks(takes["Sleep_Back"])
        rotations=rotations_for(reference)
        world=joint_frames(reference,rotations,0)
        rest=pos+np.einsum("i,ijk->jk",reference[lookup["Croco"],"weights"][0],morph)
        transforms=np.einsum("vk,vkij->vij",weights,(world@bind)[joints])
        basis=transforms[:,:3,:3]
        lying=np.einsum("vij,vj->vi",basis,rest)+transforms[:,:3,3]
        ground_supports(reference,0,world,lying,1,supports)
        world=joint_frames(reference,rotations,0)
        pivots=np.einsum("vk,vki->vi",weights,(world@bind)[joints,:3,3])
        lying=np.einsum("vij,vj->vi",basis,rest)+pivots
        height=lying[:,1]-lying[:,1].min()

        # Average stiffness in the *supported pose*. Adjacent sheets of skin
        # where the flanks meet the thighs must settle together.
        a,b,c=lying[tris].transpose(1,0,2)
        area=np.linalg.norm(np.cross(b-a,c-a),axis=1)
        share=np.bincount(tris.ravel(),weights=np.repeat(area,3),minlength=len(pos))
        tissue=np.empty(len(pos))
        for start in range(0,len(pos),128):
            rows=slice(start,start+128)
            distance=lying[rows,None,:]-lying[None,:,:]
            radius2=np.einsum("ijk,ijk->ij",distance,distance)
            nearby=np.exp(-radius2/(2*.085**2))*share
            tissue[rows]=(nearby@torso)/nearby.sum(axis=1)
        tissue=smooth((tissue-.09)/.80)
        central=lying[torso>.88]
        lateral=lying[:,[0,2]]-(central.max(axis=0)+central.min(axis=0))[[0,2]]/2

        # A flat pad underneath transitions smoothly into the curved flanks.
        # Displaced tissue spreads out along the desk as the dome settles.
        above=height-.086
        band=.040
        settled=np.maximum(above-band,0) + np.clip(above,0,band)**2/(2*band)
        # Return some volume to the midsection; the wider floor contact should
        # leave a round, breathing upper contour.
        settled+=.031*smooth((height-.10)/.28)
        rest_offset=np.zeros_like(lying)
        rest_offset[:,1]=settled-height
        rest_offset[:,[0,2]]=lateral*(.045+.043*(1-smooth(height/.62)))[:,None]

        # The supported back is stationary through the breath. Only the upper
        # belly and flanks inflate, independently of the skull and limb sockets.
        upper=smooth((height-.16)/.48)
        breath_offset=np.zeros_like(lying)
        breath_offset[:,1]=.023*upper
        breath_offset[:,[0,2]]=.020*lateral*upper[:,None]

        # Weld UV seams for the normal calculation. Preserve the sculpted
        # shading at untouched vertices when adding the two normal deltas.
        _,weld=np.unique(pos,axis=0,return_inverse=True)
        def normals(points):
            a,b,c=points[tris].transpose(1,0,2)
            face=np.cross(b-a,c-a)
            sums=np.zeros((weld.max()+1,3))
            for corner in tris.T: np.add.at(sums,weld[corner],face)
            return (sums/np.maximum(np.linalg.norm(sums,axis=1,keepdims=True),1e-9))[weld]
        base_normal=normals(lying)
        artists_normal=read(attr["NORMAL"]).astype(float)
        deltas=[]
        for name,offset in [("RestingWeight",rest_offset),("SleepingBreath",breath_offset)]:
            local=np.zeros_like(offset)
            soft=tissue>0
            local[soft]=np.linalg.solve(basis[soft],(offset[soft]*tissue[soft,None])[...,None])[...,0]
            # Transport the normal change measured on the *posed* flank. In the
            # bind pose the folded hip has a different tangent plane.
            normal=artists_normal.copy()
            displacement=offset*tissue[:,None]
            normal_delta=normals(lying+displacement)-base_normal
            affected=np.linalg.norm(normal_delta,axis=1)>1e-7
            normal[affected]+=np.linalg.solve(basis[affected],normal_delta[affected,:,None])[...,0]
            normal/=np.maximum(np.linalg.norm(normal,axis=1,keepdims=True),1e-9)
            a=store(local,"VEC3")
            g["accessors"][a].update(min=local.min(axis=0).tolist(),max=local.max(axis=0).tolist())
            prim["targets"].append({"POSITION":a,"NORMAL":store(normal-artists_normal,"VEC3")})
            g["meshes"][0]["extras"]["targetNames"].append(name)
            g["meshes"][0]["weights"].append(0.)
            deltas.append(local)
        return deltas

    def camera_basis(eye_y, target_y):
        target=np.array([0,target_y,0])
        forward=target-np.array([-2.4,eye_y,2.8])
        forward/=np.linalg.norm(forward)
        right=np.cross(forward,[0,1,0]);right/=np.linalg.norm(right)
        up=np.cross(right,forward)
        return target,np.column_stack([right*48/1.42,-up*48/1.42,forward])
    default_view=camera_basis(1.28,.55)
    sleep_views={}
    prop_anchors={}
    sign_report={} if os.environ.get("SIGN_LAB_REPORT") else None
    solid_body=weight(("Belly","Hips","Head","LowerJaw"))>.65
    sign_paws=[weight("Wrist."+side)>.55 for side in ("R","L")]
    prop_takes={*book_takes.BOOK,"Life_DustOff","Life_ShadowBox","Life_Squats","Life_Patrol",
                "Life_SnoutWipe","Life_ToeCheck","Life_ScentCheck","Life_Tiptoe","Life_ArmCircles",
                "Life_TippyToes","Life_FloorDetective","Life_Backpedal","Life_TailChase","Life_PawWash",
                *sign_acting.SIGN_CLIPS}
    routines={name:dict(spec) for name,(spec,_,_) in CATALOG.items()}
    for name,take in book_takes.BOOK.items():
        if name in routines: routines[name]["book"]=take   # the prop's timing, for prop_performance.gd
    paw=weight("Wrist.L")>.8
    fingertips=paw & (pos[:,0]>np.quantile(pos[paw,0],.68))
    toe_vertices=(weight("Hip.R")>.90)&(pos[:,1]<.065)
    toe_tip=toe_vertices&(pos[:,2]>np.quantile(pos[toe_vertices,2],.72))
    soles={side:(weight("Hip."+side)>.90)&(pos[:,1]<.065) for side in "RL"}
    skull=weight("Head")>.72
    snout_edges=tris[np.all(skull[tris],axis=1)][:,[0,1,2,0]]
    glove_axes={}
    for side,sign in (("R",-1),("L",1)):
        name="Wrist."+side
        j=ids.index(lookup[name])
        points=pos[weight(name)>.55]
        tips=points[points[:,0]*sign>np.quantile(points[:,0]*sign,.68)]
        along=bind[j,:3,:3]@tips.mean(axis=0)+bind[j,:3,3]
        along/=np.linalg.norm(along)
        across=np.cross(along,bind[j,:3,:3]@np.array([0.,1.,0.]))
        across/=np.linalg.norm(across)
        glove_axes[name]=(along,np.cross(across,along))
    pinch_pads={}
    for hand,mirror in (("R",1),("L",-1)):
        sites=np.array([[-.41333,.46289,-.022705],[-.43726,.46631,-.030518]])*[mirror,1,1]
        pinch_pads[hand]=[np.linalg.norm(pos-site,axis=1).argmin() for site in sites]
    berry_pads=[weight("Wrist.L."+digit+".Tip")>.80 for digit in ("Thumb","Index","Middle")]
    near_paw=weight("Wrist.R")>.8
    near_tips=near_paw & (pos[:,0]<np.quantile(pos[near_paw,0],.32))
    tail_cap=(weight("TailTip")>.70)&(pos[:,2]<np.quantile(pos[weight("TailTip")>.70,2],.18))
    upper_lip=np.argmin(np.linalg.norm(pos-[-.035,.674,.486],axis=1))
    lower_lip=np.argmin(np.linalg.norm(pos-[-.035,.643,.466],axis=1))
    # The grooming stroke goes from the near corner of the mouth to the
    # facing pad. Using the centre of the snout and the far side of the toes
    # makes the tongue span the width of the paw as well as the actual gap.
    wash_upper=np.argmin(np.linalg.norm(pos-[-.117,.674,.486],axis=1))
    wash_lower=np.argmin(np.linalg.norm(pos-[-.117,.643,.466],axis=1))
    wash_pad=np.argmin(np.linalg.norm(pos-[-.407,.461,-.002],axis=1))
    nose=np.argmin(np.linalg.norm(pos-[0,.714,.456],axis=1))
    # Support the crown, palms and heels against the same plane as the back.
    supports=[(lookup["Head"], weight("Head")>.90)]
    supports += [(lookup[socket+"."+side], weight(tip+"."+side)>.93)
                 for side in ("L","R") for socket,tip in (("Shoulder","Wrist"),("Hip","Hip"))]
    directory=destination/"grip";directory.mkdir(exist_ok=True,parents=True)
    native=ctypes.CDLL(str(lib.resolve()))
    ptr=ctypes.c_void_p;integer=ctypes.c_int
    native.paint.argtypes=[ptr,ptr,integer,ptr,ptr,ptr];native.paint.restype=None
    native.palm_clearance.argtypes=[ptr,ptr,integer,ptr,integer,integer];native.palm_clearance.restype=ctypes.c_double
    simulator=LifeContacts(native,pos,tris,weight,read(attr["TEXCOORD_1"]).astype(float),
                           json.loads(jiggle_settings.read_text()))
    active=set(json.loads((destination/"clips.json").read_text())) | set(LENGTH) | {"Berry_Tantrum"}
    if os.environ.get("CROCO_CLIPS") and not os.environ.get("CROCO_ALL_GRIPS"):
        active.intersection_update(os.environ["CROCO_CLIPS"].split(","))
    if max(len(tris),len(pos))>65535: raise ValueError("Carry correspondence exceeds the 16-bit mesh format")
    (directory/"triangles.bin").write_bytes(tris.astype("<u2").tobytes())
    regions=np.column_stack([weight(("Shoulder.L","Wrist.L")),weight(("Shoulder.R","Wrist.R")),weight("Tail")])[tris].mean(axis=1)
    (directory/"supports.bin").write_bytes(np.where(regions.max(axis=1)>.50,1+regions.argmax(axis=1),0).astype("u1").tobytes())
    if any(name.startswith("Sleep_") for name in active):
        count_before=len(morph)
        morph=np.concatenate([morph,sculpt_sleep()])
        for clip in g["animations"]:
            for channel in clip["channels"]:
                if channel["target"]!={"node":lookup["Croco"],"path":"weights"}: continue
                sampler=clip["samplers"][channel["sampler"]]
                previous=read(sampler["output"]).reshape(-1,count_before)
                added=np.zeros((len(previous),2))
                if clip["name"].startswith("Sleep_"):
                    root=next(ch for ch in clip["channels"] if ch["target"]=={"node":lookup["Hips"],"path":"rotation"})
                    q=read(clip["samplers"][root["sampler"]]["output"])
                    # Load the tissue as his back meets the desk, release it on waking.
                    recline=2*(q[:,0]**2+q[:,2]**2)
                    added[:,0]=smooth((recline-.40)/.56)
                    if clip["name"]=="Sleep_Back":
                        times=read(sampler["input"]).ravel()
                        added[:,1]=.5-.5*np.cos(2*np.pi*times/times[-1])
                sampler["output"]=store(np.column_stack((previous,added)).reshape(-1,1),"SCALAR")
    for clip in g["animations"]:
        name=clip["name"]
        if name not in active: continue
        if name in routines and "deskTravel" in clip.get("extras",{}):
            routines[name]["travel"]=clip["extras"]["deskTravel"]
        rows=tracks(clip);count=len(rows[ids[0],"rotation"])
        rotations=rotations_for(rows)
        living=name in routines
        cue=np.asarray(beats(name,CATALOG[name][1])) if living else np.arange(count)
        if living: routines[name]["beats"]=cue[:-1].tolist()
        if name in sign_acting.SIGN_CLIPS: routines[name]["ink"]=sign_acting.ink_frames(name,cue[:-1].tolist())
        def surface(f,skeleton_only=False):
            world=joint_frames(rows,rotations,f)
            shape_weights=rows[lookup["Croco"],"weights"][f]
            if skeleton_only: shape_weights=shape_weights[:count_before]
            origin=pos+np.einsum('i,ijk->jk',shape_weights,morph[:len(shape_weights)])
            posed=np.zeros_like(origin)
            maps=world@bind
            for j,(v,k) in enumerate(by_joint):
                posed[v]+=(origin[v]@maps[j,:3,:3].T+maps[j,:3,3])*weights[v,k,None]
            if living:
                return posed, (), world
            belly=world[ids.index(lookup["Belly"])]
            local=np.ascontiguousarray((posed-belly[:3,3])@belly[:3,:3])
            gaps=[native.palm_clearance(local.ctypes.data,bodytri.ctypes.data,len(bodytri),pad.ctypes.data,len(pad),sign)
                  for sign,pad in pads.items()]
            return posed,gaps,world
        sleeping=name.startswith("Sleep_")
        if sleeping or name in ("Desk_Recover","Life_Backpedal","Life_FloorDetective"): sleep_views[name]=[]
        adjustments=np.zeros((count,2)); lows=[]
        for f in range(count):
            posed,gaps,world=surface(f,skeleton_only=sleeping)
            if sleeping or name=="Life_Backpedal":
                upright_y=world[ids.index(lookup["Hips"]),1,1]
                recline=np.clip(1-upright_y,0,1)
                # Ease the camera down to desk height as he reclines.
                view=recline*recline*(3-2*recline)
                sleep_views[name].append([1.28-.65*view,.55+.04*view,1-(.115 if sleeping else .035)*view])
                settle=np.clip((recline-.60)/.40,0,1)
                settle=settle*settle*(3-2*settle)
                if sleeping and settle>0:
                    ground_supports(rows,f,world,posed,settle,supports)
                posed,gaps,_=surface(f)
            elif name=="Life_FloorDetective":
                support=smooth((cue[f]-87)/12)*(1-smooth((cue[f]-142)/22))
                impact=smooth((cue[f]-94)/5)*(1-smooth((cue[f]-102)/13))
                sleep_views[name].append([1.28-.45*support,.55+.022*support,1-.035*impact])
                if support>0:
                    for joint,patch in supports[1:]:
                        reach=min(.021,max(0,posed[patch,1].min()-posed[:,1].min()))
                        rows[joint,"translation"][f]-=support*reach*world[ids.index(parents[joint]),1,:3]
                    posed,gaps,_=surface(f)
            elif name=="Desk_Recover":
                plant=smooth((f-11)/9)*(1-smooth((f-42)/19))
                compression=1-.215*smooth((f-16)/7)*(1-smooth((f-38)/23))+.033*smooth((f-50)/11)*(1-smooth((f-61)/12))
                sleep_views[name].append([1.28,.55,compression,compression**-.36])
                if plant>0:
                    palms=[contact for contact in supports if contact[0] in (lookup["Shoulder.L"],lookup["Shoulder.R"])]
                    ground_supports(rows,f,world,posed,plant,palms)
                    posed,gaps,_=surface(f)
            lows.append(posed[:,1].min())
            if not living: adjustments[f]=np.maximum(0,.002-np.array(gaps))
        # At the intentional pats the pad can touch, but must not pass through the trunk.
        if name=="Seated_Belly_Pat": adjustments=np.maximum(0,adjustments-.0017)
        for k,(side,sign) in enumerate([("L",1),("R",-1)]):
            a=adjustments[:,k].copy()
            # A smooth anticipatory envelope avoids popping when a new vertex becomes closest.
            for step in range(1,9):
                factor=(1-step/9)**2
                adjustments[step:,k]=np.maximum(adjustments[step:,k],a[:-step]*factor)
                adjustments[:-step,k]=np.maximum(adjustments[:-step,k],a[step:]*factor)
            rows[lookup["Shoulder."+side],"translation"][:,0]+=sign*adjustments[:,k]
        if name.startswith("Sleep_") or name=="Life_Flamingo":
            # The balance has no flight phase. A whole-body wobble rotates
            # the supporting heel, so translate the root back to the desk.
            root=rows[lookup["Hips"],"translation"];root[:,1]-=np.array(lows)
        elif name in ("Life_Backpedal","Life_FloorDetective"):
            f=cue
            supported=(smooth((f-97)/19)*(1-smooth((f-189)/18)) if name=="Life_Backpedal"
                       else smooth((f-94)/9)*(1-smooth((f-151)/20)))
            ground=np.asarray(lows)
            rows[lookup["Hips"],"translation"][:,1]-=np.minimum(ground,0)+supported*np.maximum(ground,0)
        elif not name.startswith("Held_"):
            floor=smooth(np.arange(count)/26) if name.startswith("Release_") else 1.
            root=rows[lookup["Hips"],"translation"];root[:,1]-=floor*np.minimum(lows,0)
        translated={lookup["Hips"],lookup["Shoulder.L"],lookup["Shoulder.R"]}
        broom_wrist=lookup["Wrist.R"]
        def fit_broom_wrist():
            track=rows[broom_wrist,"rotation"]
            for f in range(count):
                world=joint_frames(rows,rotations,f)
                arm=world[ids.index(parents[broom_wrist]),:3,:3]
                wrist=world[ids.index(broom_wrist),:3,3]
                track[f]=broom_grip.fit(wrist,arm,open_wrist[f],cue[f])
            return rotations_for(rows)
        if name=="Life_DustOff":
            forearm=parents[broom_wrist]
            open_wrist=rows[broom_wrist,"rotation"].copy()
            for f in range(count):
                world=joint_frames(rows,rotations,f)
                arm=world[ids.index(forearm),:3,:3]
                reach=broom_grip.ramp(0,10,cue[f])*(1-broom_grip.ramp(174,184,cue[f]))
                hand=rows[broom_wrist,"translation"][f]
                hand+=arm.T@np.array([-.053,0,.028])*reach
                rows[forearm,"rotation"][f]=broom_grip.roll_forearm(rows[forearm,"rotation"][f],hand,reach)
            translated.add(broom_wrist)
            rotations=rotations_for(rows)
            rotations=fit_broom_wrist()
        if name in book_takes.BOOK or name=="Life_ScentCheck":
            # Retarget the arm to the authored cover edge / stem after closing
            # the fingers. Keeping the original reach preserves muzzle clearance.
            toward_camera=-default_view[1][:,2]
            for f in range(count):
                posed,_,world=surface(f)
                hold=(book_takes.holding(name,cue[f]) if name in book_takes.BOOK else
                      smooth(cue[f]/10)*(1-smooth((cue[f]-finger_rig.RELEASE[name])/9)))
                for hand in finger_rig.HANDS[name]:
                    wi=ids.index(lookup["Wrist."+hand])
                    tips=near_tips if hand=="R" else fingertips
                    open_tip=(world[wi]@bind[wi]@np.r_[pos[tips].mean(axis=0),1])[:3]
                    target=open_tip
                    if name in book_takes.BOOK:
                        target=.82*target+.18*world[wi,:3,3]-.9*broom_grip.POINT*toward_camera
                        target[2]+=.008
                    arm=lookup["Shoulder."+hand]
                    delta=target-posed[pinch_pads[hand]].mean(axis=0)
                    rows[arm,"translation"][f]+=hold*(world[ids.index(parents[arm]),:3,:3].T@delta)
        if name=="Life_Patrol":
            # Turn the marching hand under the upright staff. Keep the arm's
            # authored swing and blend back to its original rotation on release.
            original=rows[broom_wrist,"rotation"].copy()
            for f in range(count):
                world=joint_frames(rows,rotations,f)
                hand=world[ids.index(broom_wrist),:3,:3]
                arm=world[ids.index(parents[broom_wrist]),:3,:3]
                direction=hand@broom_grip.AXIS
                target=np.array([-.11,.96,-.24])+.12*direction
                target/=np.linalg.norm(target)
                cross=np.cross(direction,target)
                x,y,z=cross
                turn=np.array([[0,-z,y],[z,0,-x],[-y,x,0]])
                aimed=(np.eye(3)+turn+turn@turn/(1+direction@target))@hand
                q=broom_grip.quaternion(arm.T@aimed)
                if q@original[f]<0: q=-q
                hold=smooth(cue[f]/9)*(1-smooth((cue[f]-207)/14))
                q=original[f]*(1-hold)+q*hold
                rows[broom_wrist,"rotation"][f]=q/np.linalg.norm(q)
            rotations=rotations_for(rows)
        if living:
            # Evaluate the belly driver on the workshop spring's own 120 Hz clock.
            # Quaternion midpoints are evaluated before hierarchy composition.
            driver_rows={}
            for bone in ("Hips","Belly"):
                for path in ("rotation","translation"):
                    values=rows[lookup[bone],path]
                    mid=np.empty((2*count-1,values.shape[1]))
                    mid[::2]=values
                    other=values[1:].copy()
                    if path=="rotation":
                        other*=np.where((values[:-1]*other).sum(axis=1)<0,-1,1)[:,None]
                    mid[1::2]=(values[:-1]+other)/2
                    if path=="rotation": mid/=np.linalg.norm(mid,axis=1)[:,None]
                    driver_rows[bone,path]=mid
            def matrices(bone):
                x,y,z,w=driver_rows[bone,"rotation"].T
                matrix=np.tile(np.eye(4),(len(x),1,1))
                matrix[:,:3,:3]=np.stack((1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w),
                                           2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w),
                                           2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)),axis=1).reshape(-1,3,3)
                matrix[:,:3,3]=driver_rows[bone,"translation"]
                return matrix
            impulses=simulator.spring(matrices("Hips")@matrices("Belly"))
            def world_names(world):
                return {bone:world[ids.index(lookup[bone])] for bone in ("Hips","Belly")}
            simulator.solve(name,rows,lookup,surface,world_names,impulses,cue)
            # Shoulder clearance can move the wrist. Refit from the original
            # open-hand pose so the second pass keeps the straw on the desk.
            if name=="Life_DustOff":
                rotations=fit_broom_wrist()
                digits=["Wrist.R."+digit for digit in finger_rig.DIGITS]
                knuckles=[lookup[digit] for digit in digits]
                pad_faces=[tris[mask] for mask in finger_rig.pad_masks(pos,tris,"R")]
                pad_vertices=np.unique(np.concatenate(pad_faces))
                pad_faces=[np.searchsorted(pad_vertices,faces) for faces in pad_faces]
                influence=np.column_stack([weight(digit) for digit in digits])[pad_vertices]
                translated.update(knuckles)
                for f,beat in enumerate(cue):
                    bearing=smooth((beat-7)/3)*(1-smooth((beat-174)/3))
                    if bearing==0: continue
                    posed,_,world=surface(f)
                    wrist=world[ids.index(broom_wrist)]
                    local=(posed[pad_vertices]-wrist[:3,3])@wrist[:3,:3]
                    correction=broom_grip.seat_pads(local,pad_faces,influence,bearing)
                    for joint,shift in zip(knuckles,correction):
                        rows[joint,"translation"][f]+=shift
            translated.update(lookup[pair[0]] for pair in simulator.pairs)
            worst_patches=np.ones(len(simulator.pairs))
        if sleeping: translated.update(joint for joint,_ in supports)
        for ch in clip["channels"]:
            n=ch["target"]["node"]; path=ch["target"]["path"]
            if path=="rotation" and ((name=="Life_DustOff" and n in (broom_wrist,parents[broom_wrist])) or
                                    (name=="Life_Patrol" and n==broom_wrist)):
                clip["samplers"][ch["sampler"]]["output"]=store(rows[n,path],"VEC4")
            if path=="translation" and n in translated:
                clip["samplers"][ch["sampler"]]["output"]=store(rows[n,path],"VEC3")
        payload=bytearray();offsets=[];picks=bytearray();pick_offsets=[];vertices=bytearray();worst=1.
        follow=bytearray();follow_offsets=[]
        tracking_head=weight(("Head","LowerJaw"))
        for f in range(count-1):
            posed,gaps,world=surface(f)
            if living:
                clearance=simulator.gaps(posed,world_names(world),impulses[f])
                worst_patches=np.minimum(worst_patches,clearance)
                posed=posed+simulator.uv@impulses[f]
            else:
                worst=min(worst,*gaps)
            target,cam=default_view
            if name in sleep_views:
                eye,look_at,compression,*width=sleep_views[name][f]
                target,cam=camera_basis(eye,look_at)
                posed[:,1]*=compression
                if width: posed[:,[0,2]]*=width[0]
            screen=np.ascontiguousarray((posed-target)@cam+[24,24,0])
            if name in prop_takes:
                # A camera-aligned 3D basis, in desktop points. Z increases towards
                # the camera. The two wrist pivots also give each mitten its cuff axis.
                def pivot(bone,offset=None):
                    joint=world[ids.index(lookup[bone])]
                    point=joint[:3,3].copy()
                    if offset is not None: point+=joint[:3,:3]@offset
                    if name in sleep_views:
                        point[1]*=compression
                        if width: point[[0,2]]*=width[0]
                    return (point-target)@cam+[24,24,0]
                near=screen[wash_pad] if name=="Life_PawWash" else screen[near_tips].mean(axis=0)
                lip=(screen[wash_upper]*.68+screen[wash_lower]*.32 if name=="Life_PawWash"
                     else screen[upper_lip]*.63+screen[lower_lip]*.37)
                anchors=np.array([near,screen[fingertips].mean(axis=0),lip,screen[nose],
                                  screen[tail_cap].mean(axis=0),pivot("Wrist.R"),pivot("Wrist.L")])
                if name in finger_rig.CYLINDERS and name!="Life_DustOff":
                    ends=[]
                    for i,hand in enumerate(finger_rig.HANDS[name]):
                        mirror=np.array([1 if hand=="R" else -1,1,1])
                        socket=finger_rig.HANDLE_SOCKET*mirror
                        axis=broom_grip.AXIS*mirror
                        anchors[i]=pivot("Wrist."+hand,socket)
                        ends.append(pivot("Wrist."+hand,socket+axis*.075))
                    anchors=np.vstack((anchors,ends))
                elif name in book_takes.BOOK or name in ("Life_SnoutWipe","Life_ScentCheck","Life_ToeCheck"):
                    faces=[]
                    for i,hand in enumerate(finger_rig.HANDS[name]):
                        pinch=screen[pinch_pads[hand]]   # not `pads`: that is the palm-clearance pad sets
                        anchors[i]=pinch.mean(axis=0)
                        faces.append(pinch[0])
                    anchors=np.vstack((anchors,faces))
                    if name=="Life_ToeCheck":
                        anchors=np.vstack((anchors,screen[toe_tip].mean(axis=0)))
                if name=="Life_ShadowBox":
                    guides=[pivot(bone,axis*.08) for bone in ("Wrist.R","Wrist.L") for axis in glove_axes[bone]]
                    anchors=np.vstack((anchors,guides))
                if name=="Life_DustOff":
                    socket=broom_grip.SOCKET
                    foot=socket-broom_grip.AXIS*(broom_grip.GRIP_HEIGHT*broom_grip.POINT)
                    anchors=np.vstack((anchors,pivot("Wrist.R",socket),pivot("Wrist.R",foot)))
                if name in sign_acting.SIGN_CLIPS:
                    # The board hangs from his palms (or one wrist) and faces the way his hips face.
                    hips=ids.index(lookup["Hips"])
                    facing=(world[hips]@bind[hips])[:3,:3]@np.array([0.,0.,1.])
                    facing[1]=0;facing/=np.linalg.norm(facing)
                    held=sign_acting.POSES[name](cue[f])
                    def socket(hand,point):
                        mirror=np.array([1 if hand=="R" else -1,1,1])
                        joint=world[ids.index(lookup["Wrist."+hand])]
                        return joint[:3,3]+joint[:3,:3]@(point*mirror),joint[:3,:3]*mirror   # mirror the paw's columns
                    if held.grip=="picket":
                        # Same grip socket and axis as the parade's pennant staff.
                        grip,turn=socket(held.hand,finger_rig.HANDLE_SOCKET)
                        ends=([grip],[grip+turn@broom_grip.AXIS*.075])
                    elif held.grip in ("sides","bottom","hinge","top","air"):
                        # Each paw pinches the cardboard's edge at its edge socket (hinge/top: one paw
                        # alone, held.hand, and the board rides that socket's whole frame).
                        holder=held.hand if held.grip in ("hinge","top") else "L"
                        other="R" if holder=="L" else "L"
                        ends=([socket(other,finger_rig.EDGE_SOCKET)[0]],[socket(holder,finger_rig.EDGE_SOCKET)[0]])
                        turn_=socket(holder,finger_rig.EDGE_SOCKET)[1]
                        paw_frame=[(turn_@finger_rig.EDGE_AXIS,turn_@finger_rig.EDGE_NORMAL)]
                    else:
                        ends=([posed[pinch_pads["R"]].mean(axis=0)],[posed[pinch_pads["L"]].mean(axis=0)])
                    (corners,flags),=sign_acting.board_track(name,[cue[f]],*ends,[facing],
                                                             paws=paw_frame if held.grip in ("hinge","top") else None)
                    stick=sign_acting.stick_length(held,ends[0][0],ends[1][0])*194/1.42
                    marker=sign_acting.MARKERS.get(name,lambda beat:False)(cue[f])
                    pen,turn=socket("R",finger_rig.HANDLE_SOCKET)
                    pen=np.array([pen-turn@broom_grip.AXIS*sign_acting.MARKER_TIP,pen+turn@broom_grip.AXIS*sign_acting.MARKER_CAP])
                    pen=(pen-target)@cam+[24,24,0]
                    pen=np.column_stack((pen[:,0]*194/48,194*(1-pen[:,1]/48),pen[:,2]*-194/1.42))
                    grips=(np.array([ends[0][0]])-target)@cam+[24,24,0]
                    grips=np.column_stack((grips[:,0]*194/48,194*(1-grips[:,1]/48),grips[:,2]*-194/1.42))
                    anchors=np.vstack((anchors,(np.asarray(corners)-target)@cam+[24,24,0]))
                anchors[:,0]*=194/48
                anchors[:,1]=194*(1-anchors[:,1]/48)
                anchors[:,2]*=-194/1.42
                if name in sign_acting.SIGN_CLIPS and sign_report is not None:
                    plate=screen.copy()
                    plate[:,0]*=194/48;plate[:,1]=194*(1-plate[:,1]/48);plate[:,2]*=-194/1.42
                    sign_report.setdefault(name,[]).append({**sign_acting.board_metrics(
                        anchors[7:11],flags,plate[solid_body],[plate[m] for m in sign_paws],anchors[2],stick),
                        "grips":grips.round(1).tolist()})
                if name in sign_acting.SIGN_CLIPS:
                    # Rows 7-10 are the board's front corners; row 11 carries visible, stick, grip;
                    # row 12 the stick's length below the board in plate points; row 13 whether
                    # the marker is in his fist, rows 14-15 its felt tip and cap.
                    routines[name].setdefault("board",[]).append(sign_acting.normalize_board(anchors[7:11]))
                    if name=="Life_SignMarch":
                        # His nose, crown and head centre for the app's anger vein and steam puffs
                        # (they follow his head as he marches), then how strong the vein is and how
                        # far through a huff of steam he is (-1: none); his soles (R, L) for the dust
                        # his stomps kick up, how far through it he is (-1: none) and which foot
                        # stomped (1 R, -1 L, 0 none); the note's bottom corners (left, right; plate
                        # points over 194) and how far through the dust its slam bursts out (-1: none).
                        head=screen[skull,:2]
                        marks=np.array([screen[nose,:2],head[head[:,1].argmin()],head.mean(axis=0),
                                        *[(screen[soles[s],0].mean(),screen[soles[s],1].max()) for s in "RL"]])/48
                        marks[:,1]=1-marks[:,1]
                        who,age=sign_acting.march_stomp(cue[f])
                        routines[name].setdefault("accent",[]).append(march_row(
                            nose=marks[:3].round(5).ravel().tolist(),       # nose, crown, head centre
                            vein=[round(sign_acting.march_vein(cue[f]),4),round(sign_acting.march_puff(cue[f]),4)],   # vein, huff
                            sole_R=marks[3:].round(5).ravel().tolist(),     # soles R, L
                            stomp_age=[round(age,4),{"R":1.0,"L":-1.0}.get(who,0.0)],
                            note_left=(np.vstack((anchors[10,:2],anchors[9,:2]))/194).round(5).ravel().tolist(),
                            slam_age=[round(sign_acting.march_slam(cue[f]),4)]))
                    anchors=np.vstack((anchors,flags,(stick,0,0),(1.0 if marker else 0.0,0,0),pen))
                prop_anchors.setdefault(name,[]).append(anchors.round(4).ravel().tolist())
            if name in routines and routines[name]["family"]=="Berry play":
                tip=screen[fingertips].mean(axis=0)
                # Paint the curved fingertip silhouette back over the fruit at a
                # handoff. A distant ball passes freely in front of the actor.
                rims=[]
                if not any(start+4<cue[f]<end-4 for start,end in finger_rig.FLIGHTS[name]):
                    for pad in berry_pads:
                        outline=finger_rig.outline(screen[pad,:2]/48)
                        outline[:,1]=1-outline[:,1]
                        rims.append(outline.round(5).ravel().tolist())
                routines[name].setdefault("berryRim",[]).append(rims)
                top=screen[nose,:2].copy()
                if name=="Life_NoseBalance":
                    # The painted nostril can face the camera. Rest the fruit on
                    # the dorsal outline under its center, not on that painted dot.
                    start=screen[snout_edges[:,:-1],:2].reshape(-1,2)
                    finish=screen[snout_edges[:,1:],:2].reshape(-1,2)
                    hits=((start[:,0]<top[0])!=(finish[:,0]<top[0]))
                    if hits.any():
                        u=(top[0]-start[hits,0])/(finish[hits,0]-start[hits,0])
                        top[1]=(start[hits,1]+u*(finish[hits,1]-start[hits,1])).min()
                points=np.array([tip[:2],top])/48
                points[:,1]=1-points[:,1]
                routines[name].setdefault("sockets",[]).append(points.round(5).ravel().tolist())
            if name in ("Life_ArmCircles","Life_PawWash","Life_Backpedal","Life_FloorDetective",
                        "Life_DustOff","Life_TippyToes","Life_ScentCheck","Life_BellyPat",
                        "Life_ChinRest","Life_Squats","Life_Patrol","Life_ShadowBox","Life_SnoutWipe",
                        "Life_ToeCheck","Life_Hiccups","Life_CheekScratch") or name in book_takes.BOOK:
                # Outside props are attached to the visible skin after correction.
                # The tongue starts inside the open jaws. A cheek vertex ends up
                # below the mouth when the lower jaw opens.
                mouth=screen[upper_lip,:2]*.63+screen[lower_lip,:2]*.37
                paw=screen[near_tips,:2].mean(axis=0)
                if name=="Life_PawWash":
                    mouth=screen[wash_upper,:2]*.68+screen[wash_lower,:2]*.32
                    paw=screen[wash_pad,:2]
                points=[paw,screen[fingertips,:2].mean(axis=0),mouth]
                if name in finger_rig.HANDS and name!="Life_DustOff":
                    for i,hand in enumerate(finger_rig.HANDS[name]):
                        points[i]=np.array([anchors[i,0]*48/194,48-anchors[i,1]*48/194])
                if name=="Life_DustOff": points.extend((pivot("Wrist.R",socket)[:2],pivot("Wrist.R",foot)[:2]))
                if name=="Life_ScentCheck": points.append(screen[nose,:2])
                if name=="Life_ToeCheck":
                    points.append(screen[toe_tip,:2].mean(axis=0))
                elif name=="Life_Squats":
                    head=screen[skull,:2]
                    points.append(np.array([head[:,0].min(),np.quantile(head[:,1],.25)]))
                marks=np.array(points)/48
                marks[:,1]=1-marks[:,1]
                routines[name].setdefault("accent",[]).append(marks.round(5).ravel().tolist())
            out=np.zeros((48,48,4),dtype=np.uint8)
            pick=np.zeros_like(out)
            native.paint(screen.ctypes.data,tris.ctypes.data,len(tris),materials.ctypes.data,out.ctypes.data,pick.ctypes.data)
            if name=="Life_SignPutAwayGround":
                # It carries no note: the app keeps drawing the one waiting at his feet. Whether that
                # note is gone, and how far through its puff he is (-1: none).
                routines[name].setdefault("accent",[]).append(
                    [1.0 if sign_acting.put_away_gone(cue[f]) else 0.0,round(sign_acting.put_away_puff(cue[f]),4)])
            if name=="Life_TailChase":
                tip=screen[tail_cap].mean(axis=0)
                x,y=np.clip(tip[:2].astype(int),0,47)
                lo,hi,u,v=map(int,pick[y,x])
                depth=screen[tris[lo+256*hi],2]@np.array([255-u-v,u,v])/255
                visible=float(tip[2]-depth<.073)
                routines[name].setdefault("accent",[]).append([round(tip[0]/48,5),round(1-tip[1]/48,5),visible])
            if name.startswith(("Held_","Release_")) or name=="Desk_Recover":
                vertices.extend(np.rint(screen[:,:2]*(16384/48)).astype("<i2").tobytes())
            if name.startswith(("Held_","Release_")):
                # Signed camera-space lever from the neck, weighted by the skull and jaw skin.
                # A small head turn can then be projected at runtime in the actual direction of travel.
                neck=world[ids.index(lookup["Head"]),:3,3]
                lever=((posed-neck)@cam)*np.array([1/48,1/48,-1/1.42])*tracking_head[:,None]
                face=pick[:,:,0].astype(int)+256*pick[:,:,1].astype(int)
                u,v=pick[:,:,2:].astype(float).transpose(2,0,1)/255
                bary=np.stack([1-u-v,u,v],axis=-1)
                xyz=np.einsum("ijk,ijkd->ijd",bary,lever[tris[face]])
                buf=np.rint(np.clip(xyz*255+128,0,255)).astype("u1")
                compressor=zlib.compressobj(5,zlib.DEFLATED,-15)
                follow_offsets.append(len(follow)+4*count)
                follow.extend(compressor.compress(buf.tobytes())+compressor.flush())
            compressor=zlib.compressobj(5,zlib.DEFLATED,-15)
            pick_offsets.append(len(picks)+count*4)
            picks.extend(compressor.compress(pick.tobytes())+compressor.flush())
            compressor=zlib.compressobj(5,zlib.DEFLATED,-15)
            offsets.append(len(payload)+count*4)
            payload.extend(compressor.compress(out.tobytes())+compressor.flush())
        if name in sign_acting.SIGN_CLIPS:
            # Where a paw tosses or catches the board, blend the bake's small reach residue
            # across the hand-off so the board never pops (rows 7-10 corners, row 11 flags).
            frames=np.array(prop_anchors[name]).reshape(len(prop_anchors[name]),-1,3)
            corners=np.array(sign_acting.smooth_handoffs(frames[:,7:11],frames[:,11]))
            frames[:,7:11]=corners
            prop_anchors[name]=[row.round(4).ravel().tolist() for row in frames]
            routines[name]["board"]=[sign_acting.normalize_board(c) for c in corners]
        offsets.append(count*4+len(payload))
        pick_offsets.append(count*4+len(picks))
        (directory/(name+".pick")).write_bytes(struct.pack("<"+"I"*len(pick_offsets),*pick_offsets)+picks)
        if vertices: (directory/(name+".vertices")).write_bytes(struct.pack("<I",len(pos))+vertices)
        if follow:
            follow_offsets.append(len(follow)+4*count)
            (directory/(name+".follow")).write_bytes(struct.pack("<"+"I"*count,*follow_offsets)+follow)
        (directory/(name+".grip")).write_bytes(struct.pack("<"+"I"*len(offsets),*offsets)+payload)
        if living:
            print(name,"free surface gaps in mm",np.round(worst_patches*1000,2),flush=True)
            if worst_patches.min()<-.0002:
                raise ValueError(f"{name} intersects a protected skin surface")
        else:
            print(name,"paw correction / final minimum mm",round(1000*adjustments.max(),1),round(1000*worst,1),flush=True)
    file.with_suffix(".props.json").write_text(json.dumps(prop_anchors,separators=(",",":")))
    if sign_report is not None:
        Path(os.environ["SIGN_LAB_REPORT"]).write_text(json.dumps(sign_report,separators=(",",":")))
    file.with_suffix(".views.json").write_text(json.dumps(sleep_views,separators=(",",":")))
    file.with_suffix(".living.json").write_text(json.dumps(routines,separators=(",",":")))
    g["buffers"][0]["byteLength"]=len(binary)
    js=json.dumps(g,separators=(",",":")).encode();js+=b" "*(-len(js)%4)
    file.write_bytes(struct.pack("<4sII",b"glTF",2,28+len(js)+len(binary))+struct.pack("<I4s",len(js),b'JSON')+js+struct.pack("<I4s",len(binary),b'BIN\0')+binary)

if __name__=="__main__": polish(*map(Path,sys.argv[1:]))
