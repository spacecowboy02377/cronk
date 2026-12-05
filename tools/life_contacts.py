"""Bake and independently recheck the exposed pieces of Croco's skin in each living take."""
import ctypes
import numpy as np


class LifeContacts:
    def __init__(self, native, pos, tris, weight, uv, jiggle):
        self.uv, self.jiggle = uv, jiggle
        self.measure = native.patch_clearance
        ptr, integer = ctypes.c_void_p, ctypes.c_int
        self.measure.argtypes = [ptr, ptr, integer, ptr, integer, integer]
        self.measure.restype = ctypes.c_double

        def patch(mask):
            faces = np.ascontiguousarray(tris[mask[tris].all(axis=1)], dtype=np.int32)
            if not len(faces):
                raise ValueError("Empty Croco skin contact patch")
            return faces

        # Select the exposed end in the neutral mesh. The adjoining skin at a joint
        # is continuous and is excluded from both sides of that joint's test.
        trunk = weight(("Belly","Hips")) > .50
        face = weight(("Head","LowerJaw")) > .58
        arms = weight(("Wrist","Shoulder"))
        legs = weight("Hip.")
        self.pads={}
        self.touch_targets={}
        for side,sign in (("R",-1),("L",1)):
            tip=(weight("Wrist."+side)>.78)&(pos[:,0]*sign>.384)
            unique=np.unique(pos[tip],axis=0,return_index=True)[1]
            self.pads[side]=np.flatnonzero(tip)[unique]
            toe=(weight("Hip."+side)>.86)&(pos[:,1]<.070)
            side_face=face&(pos[:,0]*sign>.13)
            for label,mask in (("toe",toe),("jaw",side_face&(pos[:,2]>.15)&(pos[:,1]<.704)),
                               ("cheek",side_face&(pos[:,2]>.025)&(pos[:,1]<.76)),
                               ("belly",trunk&(pos[:,2]>.12))):
                unique=np.unique(pos[mask],axis=0,return_index=True)[1]
                self.touch_targets[side,label]=np.flatnonzero(mask)[unique]
        self.pairs = []
        def pair(joint,parent,moving,targets,directions):
            bases=[]
            for direction in directions:
                d=np.asarray(direction,dtype=float)
                d/=np.linalg.norm(d)
                up=np.eye(3)[np.argmin(abs(d))]
                v=np.cross(d,up)
                v/=np.linalg.norm(v)
                bases.append(np.column_stack((d,v,np.cross(d,v))))
            for target in targets:
                self.pairs.append((joint,parent,patch(moving),patch(target),bases))

        for side,sign in (("L",1),("R",-1)):
            sole=(weight("Hip."+side)>.88)&(pos[:,1]<.054)
            pair("Hip."+side,"Hips",sole,[trunk],[(sign,0,0),(0,0,1),(sign,0,1),(sign,0,-1),(0,-1,0)])
        tail=(weight("TailTip")>.80)&(pos[:,2]<-.444)
        pair("Tail","Hips",tail,[trunk,legs>.73],[(0,0,-1),(1,0,-1),(-1,0,-1),(0,1,-1)])
        snout=(pos[:,2]>.335)&face
        pair("Head","Belly",snout,[trunk,legs>.73],[(0,1,0),(0,0,1),(0,1,1),(-1,1,0),(1,1,0)])
        self.first_paw=len(self.pairs)
        for side,sign in (("L",1),("R",-1)):
            forepaw=(pos[:,0]*sign>.356)&(arms>.68)
            other=(pos[:,0]*sign<-.356)&(arms>.68)
            pair("Shoulder."+side,"Belly",forepaw,
                 [trunk,face,legs>.60,weight(("Tail","TailTip"))>.70,other],
                 [(sign,0,0),(0,0,1),(0,1,0),(sign,0,1),(sign,1,0),
                  (sign,-1,0),(0,1,1),(0,-1,1),(0,-1,0),(0,0,-1)])

    def spring(self, world_at):
        # Same 120 Hz two-anchor integrator and end fade as the workshop shader.
        cfg=self.jiggle
        anchors=np.asarray((cfg["right_anchor"],cfg["left_anchor"]))
        samples=np.stack([anchors@w[:3,:3].T+w[:3,3] for w in world_at])
        out=np.zeros_like(samples)
        speed=np.zeros((2,3));previous_speed=speed.copy();point=speed.copy()
        dt=1/120
        for i in range(1,len(samples)):
            driver=(samples[i]-samples[i-1])/dt
            speed-=(driver-previous_speed)*cfg["inertia"]
            speed+=dt*(-cfg["stiffness"]*point-cfg["damping"]*speed)
            point+=speed*dt
            distance=np.linalg.norm(point,axis=1)
            point*=np.minimum(1,cfg["max_travel"]/np.maximum(distance,1e-12))[:,None]
            fade=min(1,(len(samples)-1-i)*dt/.095)
            out[i]=point*(fade*fade*(3-2*fade))
            previous_speed=driver
        return out[::2]

    def sample(self, posed, world, impulses, indices):
        # Each projected pair of triangles is clipped exactly. Any separating
        # direction proves these surfaces are disjoint, including edge-only hits.
        visible=posed+self.uv@impulses
        locals_={bone:(visible-m[:3,3])@m[:3,:3] for bone,m in world.items()}
        frames={}
        results=[]
        for i in indices:
            joint,parent,moving,target,bases=self.pairs[i]
            gaps=[]
            for basis in bases:
                key=parent,tuple(basis[:,0])
                if key not in frames:
                    frames[key]=np.ascontiguousarray(locals_[parent]@basis)
                points=frames[key]
                gap=self.measure(points.ctypes.data,target.ctypes.data,len(target),moving.ctypes.data,len(moving),1)
                gaps.append(gap)
                if gap>=.0018: break
            results.append((joint,max(gaps),gaps))
        return results

    def gaps(self,posed,world,impulses):
        samples=self.sample(posed,world,impulses,range(len(self.pairs)))
        return np.array([gap for _,gap,_ in samples])

    def touch(self,name,rows,lookup,surface,world_names,impulses,cues_at):
        # The four numbers are approach, first touch, last touch and release.
        # Use a patch of painted skin for these gestures rather than a joint origin.
        cues={
            "Life_BellyPat":[("R","belly",((14,23,25,32),(36,46,48,55),(59,68,70,78))),
                             ("L","belly",((22,34,36,43),(48,57,59,66),(70,77,79,88)))],
            "Life_ToeCheck":[("R","toe",((28,46,87,100),))],
            "Life_CheekScratch":[("R","cheek",((27,39,80,93),))],
            "Life_SnoutWipe":[("R","cheek",((45,61,73,86),))],
            "Life_PawWash":[("R","jaw",((13,22,28,38),(48,58,67,75),(85,98,110,119)))],
        }.get(name,[])
        def ease(x):
            x=min(1,max(0,x))
            return x*x*(3-2*x)
        for side,target,beats in cues:
            offsets=np.zeros((len(impulses),3))
            for f in range(len(impulses)):
                beat=cues_at[f]
                amount=max(ease((beat-a)/(b-a))*(1-ease((beat-c)/(d-c))) for a,b,c,d in beats)
                if amount==0: continue
                posed,_,world=surface(f)
                skin=posed+self.uv@impulses[f]
                pads=skin[self.pads[side]]
                receiver=skin[self.touch_targets[side,target]]
                displacement=receiver[None,:,:]-pads[:,None,:]
                ds=np.einsum("ijk,ijk->ij",displacement,displacement)
                pad,hit=np.unravel_index(np.argmin(ds),ds.shape)
                r=np.sqrt(ds[pad,hit])
                # Slide the pad up to the bearing surface while retaining the
                # keyed wrist rotation and room for the skin clearance sweep.
                reach=min(.075,max(0,r-.0035))
                direction=displacement[pad,hit]@world_names(world)["Belly"][:3,:3]
                offsets[f]=amount*reach*direction/max(r,1e-9)
            kernel=np.array([1,4,6,4,1])/16
            smooth=np.stack([np.convolve(offsets[:,k],kernel,mode="same") for k in range(3)],axis=1)
            rows[lookup["Shoulder."+side],"translation"]+=smooth

    def solve(self, name, rows, lookup, surface, world_names, impulses,cues_at):
        count=len(impulses)
        # Choose one axis per joint for this entire take. Switching to the
        # nearest exit each frame can make a perfectly clear hand snap sideways.
        chosen={}
        for group in (range(self.first_paw),range(self.first_paw,len(self.pairs))):
            if group.start==self.first_paw:
                self.touch(name,rows,lookup,surface,world_names,impulses,cues_at)
            for attempt in range(5):
                needs={}
                for f in range(count):
                    posed,_,world=surface(f)
                    samples=self.sample(posed,world_names(world),impulses[f],group)
                    for index,(joint,gap,gaps) in zip(group,samples):
                        if gap>=.0017: continue
                        bases=self.pairs[index][-1]
                        table=needs.setdefault(joint,np.zeros((count,len(bases))))
                        table[f]=np.maximum(table[f],.0021-np.array(gaps))
                if not needs: break
                for joint,table in needs.items():
                    bases=next(pair[-1] for pair in self.pairs if pair[0]==joint)
                    if joint not in chosen:
                        # A weight-bearing sole stays on its ground plane. A hand
                        # beside the face can exit up, forward or toward its flank.
                        possible=[i for i,b in enumerate(bases) if
                                  not (joint.startswith("Hip.") and b[1,0]<-.5)]
                        cost=table.max(axis=0)+.4*table.mean(axis=0)
                        chosen[joint]=min(possible,key=lambda i:cost[i])
                    k=chosen[joint]
                    offset=table[:,k].copy()*1.017
                    # Put an approach and a recovery around each clearance key.
                    # A new closest triangle cannot introduce a one-frame pop.
                    for f in range(1,count):
                        offset[f]=max(offset[f],offset[f-1]-.006)
                    for f in reversed(range(count-1)):
                        offset[f]=max(offset[f],offset[f+1]-.006)
                    peak=np.pad(offset,(2,2),mode="edge")
                    peak=np.maximum.reduce([peak[i:i+count] for i in range(5)])
                    offset=np.convolve(np.pad(peak,(2,2),mode="edge"),[1/16,4/16,6/16,4/16,1/16],mode="valid")
                    rows[lookup[joint],"translation"]+=offset[:,None]*bases[k][:,0]
