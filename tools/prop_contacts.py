"""Measure the shipped prop geometry against the same posed mesh used for skin QA."""
import json
import numpy as np
from finger_rig import DIGITS, HANDS, RELEASE, CYLINDERS, pad_masks
from book_takes import BOOK
from sign_acting import BOARD_T, SIGN_CLIPS, STICK_R
STICK_BELOW = 58.0  # Godot's stick runs this many points below the board (prop_performance.gd)


class PropContact:
    names = {"Life_ShadowBox",*BOOK,*CYLINDERS,*SIGN_CLIPS}

    def __init__(self, path, name, frames, weight, triangles, vertices):
        proof = json.loads((path / "fit" / (name + ".json")).read_text())
        self.name = name
        self.samples = np.asarray(proof["samples"])
        if len(self.samples) != frames:
            raise ValueError(f"{name}: expected a prop transform for each rendered pose")
        self.covers = np.asarray(proof["covers"]) if "covers" in proof else None
        solid = weight(("Belly", "Hips", "Head", "LowerJaw")) > .65
        self.body_faces = triangles[solid[triangles].all(axis=1)]
        self.body_vertices = np.unique(self.body_faces)
        self.paws = [weight("Wrist." + side) > .55 for side in ("R", "L")]
        self.rings = np.asarray(proof["rings"]) if "rings" in proof else None
        if name in SIGN_CLIPS:
            # A picket is held like the pennant: every pad of the holding paw on the stick.
            self.faces = triangles
            self.owner = {part: weight(part) for part in ("Wrist.R", "Wrist.L", "Belly", "Head", "Shoulder.R", "Shoulder.L")}
            self.sign_pads = {side: pad_masks(vertices, triangles, side) for side in "RL"}
        if name in CYLINDERS:
            self.faces = triangles
            self.pad_faces = [pad_masks(vertices,triangles,side) for side in HANDS[name]]
            if name!="Life_DustOff": self.grip = proof["grip"]
        if name == "Life_DustOff":
            self.shaft = proof["shaft"]
            self.fingers = self.pad_faces[0]
            self.thumb_pad = np.unique(triangles[self.fingers[0]])
            self.little_pad = np.unique(triangles[self.fingers[-1]])
            self.tip_centers = [weight("Wrist.R."+digit+".Tip")>.85 for digit in DIGITS]
            x,y,z = vertices.T
            self.palm_heel = (weight("Wrist.R")>.35)&(x<-.376)&(y>.499)&(z>-.095)&(z<-.048)
        camera = np.array([-2.4, .73, 2.8])
        camera /= np.linalg.norm(camera)
        right = np.cross([0, 1, 0], camera)
        right /= np.linalg.norm(right)
        self.camera = np.column_stack((right, np.cross(camera, right), camera)) * 194 / 1.42

    def check(self, frame, beat, mesh):
        pose = self.samples[frame]
        camera_mesh = (mesh-[0,.55,0]) @ self.camera + [97,97,0]
        if self.name in SIGN_CLIPS:
            self.check_sign(frame, pose, camera_mesh)
            return
        if self.name == "Life_DustOff":
            if pose[0] > .035:
                raise ValueError(f"Broom slides {pose[0]:.2f} points at frame {frame}")
            planted = any(lo <= beat <= hi for lo, hi in [(17,39),(58,73),(91,105),(134,153)])
            if planted and abs(pose[4]) > .0001:
                raise ValueError(f"Broom lifts on its working stroke at frame {frame}")
            if 10<beat<174:
                grip,axis=pose[5:8],pose[8:11]
                offsets=camera_mesh-pose[1:4]
                height=offsets@axis
                radial=offsets-height[:,None]*axis
                tips=radial[self.faces]
                # Conservative broad phase: even a face whose three corners
                # miss the shaft can cross its centre.
                near=(tips.min(axis=1)<4).all(axis=1)&(tips.max(axis=1)>-4).all(axis=1)
                for bottom,top,radius in self.shaft:
                    reach=height[self.faces]
                    hit=near&(reach.max(axis=1)>=bottom)&(reach.min(axis=1)<=top)
                    distance,_=shaft_distance(tips[hit],axis)
                    if len(distance) and distance.min()<radius-.012:
                        raise ValueError(f"Broom enters the skin at frame {frame} by {radius-distance.min():.2f} points")
                if 17<=beat<=166:
                    # A closed grip can still be backwards. From the desktop
                    # camera the palm enters on the left and the thumb is capmost.
                    screen_right=np.array([axis[1],-axis[0],0.])
                    screen_right/=np.linalg.norm(screen_right)
                    heel=camera_mesh[self.palm_heel].mean(axis=0)-grip
                    thumb=camera_mesh[self.thumb_pad].mean(axis=0)
                    little=camera_mesh[self.little_pad].mean(axis=0)
                    if heel@screen_right>=-1 or (thumb-little)@axis<=5:
                        raise ValueError(f"Broom hand wraps from the wrong side at frame {frame}")
                    # Check the visible silhouette as well as physical contact.
                    # Each fingertip gets its own place along the shaft, with
                    # the thumb peeking out on the opposite side of the sleeve.
                    pads=np.array([camera_mesh[mask].mean(axis=0)-grip for mask in self.tip_centers])
                    front=np.array([0.,0.,1.])-axis*axis[2]
                    front/=np.linalg.norm(front)
                    if (np.min((pads[:-1]-pads[1:])@axis)<2.5 or
                            np.min(pads[1:4]@front)<1.5 or pads[0]@screen_right<1.5):
                        raise ValueError(f"Broom hides the finger wrap at frame {frame}")
                    height_at_grip=(grip-pose[1:4])@axis
                    center=np.abs(height[self.faces].mean(axis=1)-height_at_grip)<13
                    hit=near&center
                    distance,normal=shaft_distance(tips[hit],axis)
                    bearing=[]
                    for finger in self.fingers:
                        ids=np.flatnonzero(finger[hit])
                        if not len(ids) or distance[ids].min()>self.shaft[1][2]+.125:
                            raise ValueError(f"Finger loses the broom at frame {frame}")
                        bearing.append(normal[ids[distance[ids].argmin()]])
                    if min(np.dot(bearing[0],finger) for finger in bearing[1:4])>-.72:
                        raise ValueError(f"Thumb loses opposition at frame {frame}")
            return
        if self.name in CYLINDERS:
            if 12<=beat<=RELEASE[self.name]-5:
                bottom,top,radius=self.grip
                for pads,(grip,axis) in zip(self.pad_faces,pose.reshape(-1,2,3)):
                    offset=camera_mesh-grip
                    height=offset@axis
                    radial=offset-height[:,None]*axis
                    tips=radial[self.faces]
                    reach=height[self.faces]
                    near=(tips.min(axis=1)<4).all(axis=1)&(tips.max(axis=1)>-4).all(axis=1)
                    hit=near&(reach.max(axis=1)>=bottom)&(reach.min(axis=1)<=top)
                    distance,normal=shaft_distance(tips[hit],axis)
                    if distance.min()<radius-.012:
                        raise ValueError(f"{self.name} handle enters the skin at frame {frame} by {radius-distance.min():.2f} points")
                    bearings=[]
                    for pad in pads:
                        ids=np.flatnonzero(pad[hit])
                        if not len(ids) or distance[ids].min()>radius+.25:
                            raise ValueError(f"{self.name} loses finger contact at frame {frame}")
                        bearings.append(normal[ids[distance[ids].argmin()]])
                    if min(bearings[0]@finger for finger in bearings[1:4])>-.6:
                        raise ValueError(f"{self.name} loses thumb opposition at frame {frame}")
            return
        if self.name in BOOK:
            first, last = BOOK[self.name]["hold"]
            if first <= beat <= last:
                for hand, target in zip(self.paws, pose[:6].reshape(2, 3)):
                    gap = np.linalg.norm(camera_mesh[hand]-target, axis=1).min()
                    if gap > 4:
                        raise ValueError(f"Book edge misses its supporting paw by {gap:.2f} points at frame {frame}")
                for cover, transform in zip(self.covers,pose[6:].reshape(2,4,3)):
                    local=(camera_mesh-transform[3])@transform[:3].T
                    if crosses_cover(local[self.body_faces],cover):
                        raise ValueError(f"Book cover crosses the belly or muzzle at frame {frame}")
            return
        for i, transform in enumerate(pose.reshape(2,4,3)):
            # Use the transform recorded on this particular mitten. A screen-space
            # hand swap or a wrist roll discontinuity must fail even on a hidden paw.
            axes = transform[:3]
            impact = (28<=beat<=30 or 95<=beat<=97) if i==0 else 48<=beat<=50
            if impact and axes[1,0]<.8:
                raise ValueError(f"Glove {i} does not lead with its knuckles at frame {frame}")
            if frame:
                prior = self.samples[frame-1].reshape(2,4,3)[i,:3]
                if (np.trace(axes @ prior.T)-1)*.5 < .8:
                    raise ValueError(f"Glove {i} flips its roll at frame {frame}")
            points = (camera_mesh[self.paws[i]]-transform[3]) @ axes.T
            rings = self.rings[i]
            levels = rings[:,0,1]
            if points[:,1].min()<levels[0] or points[:,1].max()>levels[-1]:
                raise ValueError(f"Glove {i} exposes a fingertip at frame {frame}")
            signed = glove_depth(points,rings)
            if signed.min()<-.1:
                raise ValueError(f"Glove {i} exposes {abs(signed.min()):.2f} points of paw at frame {frame}")
            body = (camera_mesh[self.body_vertices]-transform[3]) @ axes.T
            lower,upper = rings.min(axis=(0,1)),rings.max(axis=(0,1))
            nearby = body[((body>lower)&(body<upper)).all(axis=1)]
            if len(nearby) and glove_depth(nearby,rings).max()>.3:
                raise ValueError(f"Glove {i} intersects the muzzle or torso at frame {frame}")

    def check_sign(self, frame, pose, camera_mesh):
        rows = np.asarray(pose).reshape(-1, 3)
        if len(rows) > 8 and rows[6][0] > .5:
            # The felt marker in his near fist, gripped like the picket stick.
            tip, cap = rows[7], rows[8]
            along = (tip - cap) / np.linalg.norm(tip - cap)
            self.check_fist(frame, camera_mesh, self.sign_pads["R"], cap, along, 0.0,
                            float(np.linalg.norm(tip - cap)), "marker")
        origin, x, y, normal, width, height, flags = board_frame(pose)
        if flags[0] < .5:
            return
        thickness = BOARD_T * 194 / 1.42
        local = camera_mesh[self.body_vertices] - origin
        u, v, depth = local @ x, local @ y, local @ normal
        inside = (u > 1) & (u < width - 1) & (v > 1) & (v < height - 1)
        # The board may face either way (he writes with it hugged to his chest), so a cut is
        # skin inside the cardboard, or skin on both sides of it within its rectangle.
        within = inside & (depth > -thickness) & (depth < 0)
        both_sides = (inside & (depth > .5)).any() and (inside & (depth < -thickness - .5)).any()
        if within.any() or both_sides:
            raise ValueError(f"{self.name}: the board cuts through the body at frame {frame}")
        grip = round(float(flags[2]))
        below = float(rows[5][0]) if len(rows) > 5 else STICK_BELOW
        if grip in (2, 3):
            gap = stick_distance(camera_mesh[self.paws[grip - 2]], origin, x, y, normal, width, height, below).min()
            if gap > 6:
                raise ValueError(f"{self.name}: the picket slips {gap:.1f} points from his paw at frame {frame}")
            radius = STICK_R * 194 / 1.42
            if stick_distance(camera_mesh[self.body_vertices], origin, x, y, normal, width, height, below).min() < radius:
                raise ValueError(f"{self.name}: the picket stick passes through his body at frame {frame}")
            foot = origin + x * width / 2 - normal * (BOARD_T + STICK_R) * 194 / 1.42
            self.check_fist(frame, camera_mesh, self.sign_pads["RL"[grip - 2]], foot, y, -below, height / 2, "picket")
        elif grip in (4, 5, 6, 7, 8, 9):
            # 6/7: his far paw alone on the bottom/top edge, 8/9: his near paw.
            self.check_pinch(frame, camera_mesh, origin, x, y, normal, width, height,
                             {6: "L", 7: "L", 8: "R", 9: "R"}.get(grip, "RL"))
        elif grip == 1:
            for hand in self.paws:
                gap = rect_distance(camera_mesh[hand], origin, x, y, normal, width, height).min()
                if gap > 6:
                    raise ValueError(f"{self.name}: the board slips {gap:.1f} points from a paw at frame {frame}")


    def check_pinch(self, frame, camera_mesh, origin, x, y, normal, width, height, sides="RL"):
        """The pinching paws (both, or the far one on a hinge) hold the cardboard: middle and
        ring pads on its front face, the thumb on its back, within 1.5 pt where they lie over
        the board, and no paw inside it."""
        thickness = BOARD_T * 194 / 1.42
        for side, hand in zip("RL", self.paws):
            if side not in sides:
                continue
            local = camera_mesh - origin
            u, v, depth = local @ x, local @ y, local @ normal
            over = (u > -.5) & (u < width + .5) & (v > -.5) & (v < height + .5)
            # A pinching paw's crook meets the edge by design; a cut is flesh more than a point in
            # from the edges (the same margin as the body check above).
            inside = (u > 1) & (u < width - 1) & (v > 1) & (v < height - 1)
            if (hand & inside & (depth < -.3) & (depth > -thickness + .3)).any():
                raise ValueError(f"{self.name}: his {side} paw cuts into the board at frame {frame}")
            pads = self.sign_pads[side]
            for digit, face in ((2, 0.0), (3, 0.0), (0, -thickness)):
                ids = np.unique(self.faces[pads[digit]])
                ids = ids[over[ids]]
                if not len(ids) or np.abs(depth[ids] - face).min() > 1.5:
                    raise ValueError(f"{self.name}: his {side} paw lets go of the board's edge at frame {frame}")

    def check_fist(self, frame, camera_mesh, pads, foot, y, bottom, top, what):
        """The holding paw closes on a rod (the picket stick or the marker) like the pennant:
        each pad within a quarter point of its surface, none inside it, the thumb opposing the
        fingers. The rod runs along `y` from `foot`, between `bottom` and `top` points along it."""
        radius = STICK_R * 194 / 1.42
        offset = camera_mesh - foot
        height_along = offset @ y
        radial = offset - height_along[:, None] * y
        tips, reach = radial[self.faces], height_along[self.faces]
        near = (tips.min(axis=1) < 4).all(axis=1) & (tips.max(axis=1) > -4).all(axis=1)
        hit = near & (reach.max(axis=1) >= bottom) & (reach.min(axis=1) <= top)
        distance, bearing = shaft_distance(tips[hit], y)
        if len(distance) and distance.min() < radius - .012:
            face = self.faces[hit][distance.argmin()]
            part = max(self.owner, key=lambda k: self.owner[k][face].mean())
            raise ValueError(f"{self.name}: the {what} enters his {part} at frame {frame} by "
                             f"{radius - distance.min():.2f} points, {reach[hit][distance.argmin()].mean():.1f} pt along it")
        bearings = []
        for pad in pads:
            ids = np.flatnonzero(pad[hit])
            if not len(ids) or distance[ids].min() > radius + .25:
                raise ValueError(f"{self.name}: a finger loses the {what} at frame {frame}")
            bearings.append(bearing[ids[distance[ids].argmin()]])
        if min(bearings[0] @ finger for finger in bearings[1:4]) > -.6:
            raise ValueError(f"{self.name}: his thumb loses opposition on the {what} at frame {frame}")


def board_frame(pose):
    """Front-face corners and flags from a sign fit sample -> origin (BL), unit axes, size, flags."""
    rows = np.asarray(pose).reshape(-1, 3)
    tl, tr, br, bl, flags = rows[:5]
    x, y = tr - tl, tl - bl
    width, height = np.linalg.norm(x), np.linalg.norm(y)
    x, y = x / width, y / height
    return bl, x, y, np.cross(x, y), width, height, flags


def rect_distance(points, origin, x, y, normal, width, height):
    """Distance from each point to the board's front rectangle."""
    local = points - origin
    u, v = np.clip(local @ x, 0, width), np.clip(local @ y, 0, height)
    return np.linalg.norm(local - u[:, None] * x - v[:, None] * y, axis=1)


def stick_distance(points, origin, x, y, normal, width, height, below=STICK_BELOW):
    """Distance from each point to the picket stick behind the board's bottom centre."""
    behind = (BOARD_T + STICK_R) * 194 / 1.42   # stick axis behind the front face
    foot = origin + x * width / 2 - normal * behind
    local = points - foot
    along = np.clip(local @ y, -below, height / 2)
    return np.linalg.norm(local - along[:, None] * y, axis=1)


def shaft_distance(radial,axis,with_weights=False):
    """Minimum radius of each projected triangle, including its interior."""
    edges=np.roll(radial,-1,axis=1)-radial
    t=np.clip(-(radial*edges).sum(axis=2)/np.maximum((edges*edges).sum(axis=2),1e-14),0,1)
    closest=radial+t[:,:,None]*edges
    radii=np.linalg.norm(closest,axis=2)
    rows=np.arange(len(radial))
    best=radii.argmin(axis=1)
    distance=radii[rows,best]
    normal=closest[rows,best]/np.maximum(distance[:,None],1e-10)
    signs=np.cross(radial,np.roll(radial,-1,axis=1))@axis
    distance[(signs.min(axis=1)>0)|(signs.max(axis=1)<0)]=0
    if with_weights:
        fraction=t[rows,best]
        weights=np.zeros_like(t)
        weights[rows,best]=1-fraction
        weights[rows,(best+1)%3]=fraction
        return distance,normal,weights
    return distance,normal


def glove_depth(points,rings):
    """Signed distance to the sides and ends of a rendered leather cross-section."""
    levels=rings[:,0,1]
    k=np.clip(np.searchsorted(levels,points[:,1])-1,0,len(levels)-2)
    u=(points[:,1]-levels[k])/(levels[k+1]-levels[k])
    section=(rings[k]+(rings[k+1]-rings[k])*u[:,None,None])[:,:,[0,2]]
    edges=np.roll(section,-1,axis=1)-section
    normals=np.stack((edges[:,:,1],-edges[:,:,0]),axis=-1)
    normals/=np.maximum(1e-8,np.linalg.norm(normals,axis=-1,keepdims=True))
    center=section.mean(axis=1,keepdims=True)
    normals*=np.sign(((center-section)*normals).sum(axis=-1,keepdims=True))
    sides=((points[:,None,[0,2]]-section)*normals).sum(axis=-1).min(axis=1)
    return np.minimum(sides,np.minimum(levels[-1]-points[:,1],points[:,1]-levels[0]))

def crosses_cover(faces, corners):
    """Intersect the actual cover plane with the body triangles, then clip to the board."""
    low, high = corners.min(axis=0), corners.max(axis=0)
    # A subpixel contact along the binding counts as touching.
    edge_min, edge_max = low[:2]+.5, high[:2]-.5
    bottom, top = faces.min(axis=1), faces.max(axis=1)
    z = low[2]
    candidates = ((bottom[:,2]<z) & (top[:,2]>z) &
                  (top[:,:2]>edge_min).all(axis=1) & (bottom[:,:2]<edge_max).all(axis=1))
    for tri in faces[candidates]:
        line = []
        for a,b in zip(tri,np.roll(tri,-1,axis=0)):
            if (a[2]<z) != (b[2]<z):
                line.append(a[:2]+(b-a)[:2]*((z-a[2])/(b[2]-a[2])))
        if len(line)!=2: continue
        start, direction = line[0], line[1]-line[0]
        enter, leave = 0., 1.
        for axis in (0,1):
            if abs(direction[axis])<1e-8:
                if not edge_min[axis]<=start[axis]<=edge_max[axis]: leave=-1.
            else:
                bounds=sorted((edge-start[axis])/direction[axis] for edge in (edge_min[axis],edge_max[axis]))
                enter,leave=max(enter,bounds[0]),min(leave,bounds[1])
        if enter<=leave: return True
    return False
