"""Reopen the baked rig, sweep exposed skin with Godot's measured shader offsets, and check sprite borders."""
import ctypes
import json
import os
from pathlib import Path
import struct
import sys

import numpy as np
from PIL import Image
from life_contacts import LifeContacts
from prop_contacts import PropContact
from finger_rig import HANDS, HELD_THROUGH, HELD_AT_END, HELD_AT_START
from sign_acting import SIGN_CLIPS, STRETCH_PEAK, STRETCH_STRAIN


class SkinStrain:
    """Compare local lengths in the visible skin with the first resting frame."""

    # Rest-relative 5th, 95th and 99th percentiles. Folds on the inside of a
    # shoulder can close. The painted upper muzzle and pads should stay rigid.
    limits={"flank":(.58,1.80,2.52),"shoulder":(.31,1.85,2.55),
            "haunch":(.72,1.65,2.28),"tail base":(.57,2.,2.55),
            "muzzle":(.94,1.07,1.18),"paw pads":(.94,1.07,1.18)}

    peak=.080   # metres one edge may stretch past 1.6x its rest length

    def __init__(self, vertices, triangles, weight, finger_segments=(), flexible_sides=""):
        # UV and normal seams split vertices in the GLB. Count each physical edge once.
        points,first,weld=np.unique(vertices,axis=0,return_index=True,return_inverse=True)
        tri=weld[triangles]
        edges=np.unique(np.sort(tri[:,[0,1,1,2,2,0]].reshape(-1,2),axis=1),axis=0)
        edges=edges[np.linalg.norm(points[edges[:,1]]-points[edges[:,0]],axis=1)>.012]
        self.a,self.b=first[edges].T
        def region(weights,minimum):
            return (weights[self.a]+weights[self.b])*.5>minimum
        self.regions={
            "flank":region(weight(("Belly","Hips")),.60),
            "shoulder":region(weight("Shoulder"),.55),
            "haunch":region(weight("Hip."),.70),
            "tail base":region(weight("Tail")-weight("TailTip"),.52),
            "muzzle":region(weight("Head")*(vertices[:,2]>.27),.98),
            "paw pads":region((weight("Wrist")-sum(weight("Wrist."+side+".") for side in flexible_sides))*(abs(vertices[:,0])>.386),.98),
        }
        if finger_segments:
            # Edges spanning a flexing knuckle legitimately change length. Test
            # the pads carried by one phalanx against the original rigid limits.
            fixed=np.zeros(len(self.a),dtype=bool)
            for segment in finger_segments:
                fixed |= (segment[self.a]>.95)&(segment[self.b]>.95)
            if len(flexible_sides)==2:
                self.regions["paw pads"] |= fixed
            else:
                self.regions["finger pads"]=fixed
        self.rest=None

    def check_frame(self,visible,clip,frame):
        lengths=np.linalg.norm(visible[self.b]-visible[self.a],axis=1)
        if not np.isfinite(lengths).all():
            raise ValueError(f"{clip} frame {frame} has nonfinite skin coordinates")
        if self.rest is None:
            self.rest=lengths.copy()
            self.regions={name:mask&(lengths>.012) for name,mask in self.regions.items()}
            if any(mask.sum()<12 for mask in self.regions.values()):
                raise ValueError("Too few skin edges in a strain measurement")
        ratio=lengths/np.maximum(self.rest,1e-8)
        for name,mask in self.regions.items():
            low,high,tip=np.quantile(ratio[mask],[.05,.95,.99])
            floor,ceiling,rim=self.limits["paw pads" if name=="finger pads" else name]
            # A single long spike can disappear in a percentile.
            excess=np.max(lengths[mask]-1.6*self.rest[mask])
            if low<floor or high>ceiling or tip>rim or excess>self.peak:
                raise ValueError(f"{clip} frame {frame}, {name} strain: "
                                 f"p05 {low:.2f}, p95 {high:.2f}, p99 {tip:.2f}, "
                                 f"peak excess {1000*excess:.1f}mm")


def check(glb, spring_file, library, art, prop_plates=None):
    payload=glb.read_bytes()
    size=struct.unpack_from("<I",payload,12)[0]
    doc=json.loads(payload[20:20+size])
    blob=memoryview(payload)[28+size:]
    def read(index):
        a=doc["accessors"][index]
        view=doc["bufferViews"][a["bufferView"]]
        dtype={5121:"u1",5123:"<u2",5125:"<u4",5126:"<f4"}[a["componentType"]]
        width={"SCALAR":1,"VEC2":2,"VEC3":3,"VEC4":4,"MAT4":16}[a["type"]]
        return np.frombuffer(blob,dtype,count=a["count"]*width,
                             offset=view.get("byteOffset",0)+a.get("byteOffset",0)).reshape(-1,width)
    skin=doc["skins"][0]
    bones=skin["joints"]
    nodes=doc["nodes"]
    names=[nodes[i]["name"] for i in bones]
    parents={c:p for p,n in enumerate(nodes) for c in n.get("children",[])}
    prim=doc["meshes"][0]["primitives"][0]
    vertices,joints,weights,uv=[read(prim["attributes"][k]) for k in ("POSITION","JOINTS_0","WEIGHTS_0","TEXCOORD_1")]
    triangles=read(prim["indices"]).reshape(-1,3)
    inverse=read(skin["inverseBindMatrices"]).reshape(-1,4,4).transpose(0,2,1)
    def weight(prefix):
        mask=np.array([name.startswith(prefix) for name in names])
        return (weights*mask[joints]).sum(axis=1)
    morphs=np.array([read(t["POSITION"]) for t in prim["targets"]])
    native=ctypes.CDLL(str(library.resolve()))
    contacts=LifeContacts(native,vertices,triangles,weight,uv,{})
    lateral_gap=native.palm_clearance
    pointer=ctypes.c_void_p
    lateral_gap.argtypes=[pointer,pointer,ctypes.c_int,pointer,ctypes.c_int,ctypes.c_int]
    lateral_gap.restype=ctypes.c_double
    drives=json.loads(spring_file.read_text())
    manifest=json.loads((art/"clips.json").read_text())
    view_file=glb.with_suffix(".views.json")
    views=json.loads(view_file.read_text()) if view_file.exists() else {}
    selection=set(filter(None,os.getenv("CROCO_CLIPS","").split(",")))
    expected={name for name,value in manifest.items() if value.get("routine") and (not selection or name in selection)}
    if set(drives)!=expected:
        raise ValueError(f"Missing or unexpected shader recordings: {set(drives)^expected}")
    # A clean clearance sweep also passes if the paw never reaches its target.
    # Check the bearing side of the hand at the authored contact beats.
    forepaw=(weight(("Wrist.R","Shoulder.R"))>.68)&(vertices[:,0]<-.356)
    cheek=(weight("Head")>.75)&(vertices[:,0]<-.14)
    jaw=(weight(("Head","LowerJaw"))>.65)&(vertices[:,2]>.16)
    toe=(weight("Hip.R")>.86)&(vertices[:,1]<.068)
    planted_heel=(weight("Hip.L")>.86)&(vertices[:,1]<.068)
    near_heel=(weight("Hip.R")>.86)&(vertices[:,1]<.068)
    touches={
        "Life_ToeCheck":({49,68,84},toe),
        "Life_CheekScratch":({39,48,71},cheek), "Life_PawWash":({24,60,104},jaw),
    }
    drum_hits={24:"R",35:"L",47:"R",58:"L",69:"R",78:"L"}
    stomach=(weight(("Belly","Hips"))>.50)&(vertices[:,2]>.12)
    drum_surface=np.ascontiguousarray(triangles[stomach[triangles].all(axis=1)],dtype=np.int32)
    pads={side:np.ascontiguousarray(ids,dtype=np.int32) for side,ids in contacts.pads.items()}
    total=0
    for clip in doc["animations"]:
        name=clip["name"]
        if name not in drives: continue
        tracks={(ch["target"]["node"],ch["target"]["path"]):read(clip["samplers"][ch["sampler"]]["output"])
                for ch in clip["channels"]}
        frames=manifest[name]["frames"]
        cue=manifest[name]["routine"].get("beats",list(range(frames)))
        nearest=lambda beat: min(range(frames),key=lambda i:abs(cue[i]-beat))
        contact_samples={nearest(k) for k in touches[name][0]} if name in touches else set()
        drum_samples={nearest(k):side for k,side in drum_hits.items()}
        assert len(drives[name])==frames
        quat=np.stack([tracks[i,"rotation"] for i in bones],axis=1)
        x,y,z,w=quat.transpose(2,0,1)
        world=np.tile(np.eye(4),(len(quat),len(bones),1,1))
        world[:,:,:3,:3]=np.stack((1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w),
                                   2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w),
                                   2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)),axis=-1).reshape(len(quat),len(bones),3,3)
        for j,i in enumerate(bones):
            world[:,j,:3,3]=tracks[i,"translation"]
            if i in parents: world[:,j]=world[:,bones.index(parents[i])]@world[:,j]
        mesh=next(i for i,n in enumerate(nodes) if n["name"]=="Croco")
        shapes=tracks[mesh,"weights"].reshape(len(quat),-1)
        transforms=world@inverse
        sheet=Image.open(art/(name+".webp")).getchannel("A").point(lambda a:255 if a>18 else 0)
        side=manifest[name]["side"];cols=manifest[name]["columns"]
        fit=(PropContact(prop_plates,name,frames,weight,triangles,vertices)
             if prop_plates is not None and name in PropContact.names else None)
        finger_segments=[]
        for side_with_grip in HANDS.get(name,""):
            for j,bone in enumerate(names):
                if bone.startswith("Wrist."+side_with_grip+"."):
                    node=bones[j]
                    ends=[0] if name in HELD_AT_END else [frames-1] if name in HELD_AT_START else [0,frames-1]
                    if name not in HELD_THROUGH and (
                        not np.allclose(tracks[node,"rotation"][ends],[0,0,0,1],atol=1e-5) or
                        not np.allclose(tracks[node,"translation"][ends],nodes[node]["translation"],atol=1e-6)):
                        raise ValueError(f"{name}: {bone} does not meet the open hand at the idle transition")
                    finger_segments.append((weights*(joints==j)).sum(axis=1))
        if len(finger_segments)!=10*len(HANDS.get(name,"")):
            raise ValueError(f"{name}: expected two weighted joints on each of five fingers")
        strain=SkinStrain(vertices,triangles,weight,finger_segments,HANDS.get(name,""))
        if name in SIGN_CLIPS:
            # His arms stretch to reach the sign (approved rubber-hose stretch, sign_acting.STRETCH_STRAIN).
            strain.limits={**strain.limits,"shoulder":(strain.limits["shoulder"][0],*STRETCH_STRAIN)}
            strain.peak=STRETCH_PEAK
        margin=side
        min_gap=1.
        strike_frames=[(nearest(a),nearest(b)) for a,b in [(22,31),(40,51),(87,98)]] if name=="Life_ShadowBox" else []
        stance=None
        for f in range(frames):
            rest=vertices+np.einsum("i,ijk->jk",shapes[f],morphs)
            mat=np.einsum("vk,vkij->vij",weights,transforms[f][joints])
            pose=np.einsum("vij,vj->vi",mat[:,:3,:3],rest)+mat[:,:3,3]
            spring=np.array(drives[name][f]).reshape(2,3)
            parents_now={n:world[f,names.index(n)] for n in ("Belly","Hips")}
            gaps=contacts.gaps(pose,parents_now,spring)
            if gaps.min()<-.0002:
                raise ValueError(f"{name} frame {f}, {contacts.pairs[gaps.argmin()][0]} crosses by {-gaps.min()*1000:.2f} mm")
            min_gap=min(min_gap,gaps.min())
            visible=pose+uv@spring
            if fit: fit.check(f,cue[f],visible)
            displayed=visible
            if name in views:
                _,_,sy,*width=views[name][f]
                sx=width[0] if width else 1.
                displayed=visible*[sx,sy,sx]
            strain.check_frame(displayed,name,f)
            if strike_frames:
                striking=any(a<=f<=b for a,b in strike_frames)
                if striking:
                    soles=np.array([visible[foot].mean(axis=0) for foot in (near_heel,planted_heel)])
                    if stance is None: stance=soles
                    if np.linalg.norm(soles-stance,axis=1).max()>.055:
                        raise ValueError(f"{name} frame {f}: foot slides during the punch")
                else: stance=None
            if name=="Life_Flamingo" and 42<=cue[f]<=119 and abs(visible[planted_heel,1].min())>.005:
                raise ValueError(f"{name} frame {f} loses its supporting heel")
            if name=="Life_TippyToes" and 28<=cue[f]<=103:
                if max(abs(visible[sole,1].min()) for sole in (near_heel,planted_heel))>.005:
                    raise ValueError(f"{name} frame {f} loses contact while peeking")
            if name=="Life_Patrol" and 96<=cue[f]<=110:
                if visible[near_heel,1].min()<.065 or abs(visible[planted_heel,1].min())>.005:
                    raise ValueError(f"{name} frame {f} loses the one-foot halt")
            if name=="Life_Hiccups" and 146<=cue[f]<=151 and visible[:,1].min()<.09:
                raise ValueError(f"{name} frame {f} misses the airborne hiccup")
            if name in touches and f in contact_samples:
                distances=visible[forepaw,None,:]-visible[None,touches[name][1],:]
                nearest=np.sqrt(np.einsum("ijk,ijk->ij",distances,distances).min())
                if nearest>.018:
                    raise ValueError(f"{name} frame {f} misses its contact by {nearest*1000:.1f} mm")
            if name=="Life_BellyPat" and f in drum_samples:
                # The two hands alternate. Measure the pad against the triangular
                # skin surface; the broad belly faces have widely spaced vertices.
                belly=parents_now["Belly"]
                local=np.ascontiguousarray((visible-belly[:3,3])@belly[:3,:3])
                for paw_side,sign in (("R",-1),("L",1)):
                    pad=pads[paw_side]
                    gap=lateral_gap(local.ctypes.data,drum_surface.ctypes.data,len(drum_surface),
                                    pad.ctypes.data,len(pad),sign)
                    if (paw_side==drum_samples[f] and not 0<=gap<=.010) or (paw_side!=drum_samples[f] and gap<.035):
                        raise ValueError(f"{name} frame {f}, {paw_side} drumming pad at {gap*1000:.1f} mm")
            x0,y0=(f%cols)*side,(f//cols)*side
            bounds=sheet.crop((x0,y0,x0+side,y0+side)).getbbox()
            if bounds is None: raise ValueError(f"{name} frame {f} is blank")
            margin=min(margin,*bounds[:2],side-bounds[2],side-bounds[3])
            if margin<1: raise ValueError(f"{name} frame {f} hits the frame border")
        total+=frames
        print(f"{name}: {frames} samples, {margin}px frame margin, {min_gap*1000:.2f}mm minimum separating distance",flush=True)
    if len(drives)!=sum(c["name"] in drives for c in doc["animations"]):
        raise ValueError("Shader samples do not match the rig clips")
    print(f"Verified skin proportions, clearance and frame bounds on {total} poses with measured Godot belly motion.")


if __name__=="__main__":
    check(*map(Path,sys.argv[1:]))
