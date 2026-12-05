"""Articulate the sculpted paws and key their grip against each handheld prop."""
import numpy as np
from book_takes import BOOK as BOOK_TAKES

# Pivots in model bind space, in metres. The three long fingers curl under the
# palm; the thumb turns inward across the shaft from the other side.
# Each entry gives the knuckle, distal hinge, tip and local hinge axis.
DIGITS = {
    "Thumb": ((-.389,.496,-.029),(-.398,.477,-.020),(-.407,.459,-.012),((.38,0,.92),(.5,0,-.87))),
    "Index": ((-.402,.497,-.049),(-.427,.483,-.047),(-.438,.466,-.045),((0,0,1),(0,0,1))),
    "Middle": ((-.406,.501,-.080),(-.435,.490,-.080),(-.451,.477,-.081),((0,0,1),(0,0,1))),
    "Ring": ((-.402,.497,-.109),(-.427,.483,-.111),(-.438,.466,-.113),((0,0,1),(0,0,1))),
    "Little": ((-.389,.495,-.121),(-.400,.477,-.128),(-.409,.459,-.134),((0,0,1),(0,0,1))),
}

def smooth(value):
    t = np.clip(value, 0, 1)
    return t*t*(3-2*t)


def pad_masks(vertices, triangles, side):
    """Five bearing surfaces on the original sculpt, ordered from thumb to little finger."""
    x,y,z = vertices[triangles].mean(axis=1).T
    outward = -x if side=="R" else x
    palm = (outward>.392)&(y>.44)&(y<.490)
    bands = [(-.030,.003),(-.064,-.030),(-.096,-.064),(-.125,-.096),(-.150,-.125)]
    return np.array([palm&(lo<z)&(z<hi) for lo,hi in bands])


def influences(vertices):
    """Split wrist ownership at the webbing, following each sculpted fingertip."""
    ownership, distances, distal = [], [], []
    for knuckle, hinge, tip, _ in DIGITS.values():
        a,b,c = np.asarray([knuckle,hinge,tip])
        line = c-a
        u = ((vertices-a)@line)/(line@line)
        guide = a + np.clip(u,0,1)[:,None]*line
        gap = vertices - guide
        distances.append(gap[:,2]**2 + .75*gap[:,0]**2 + .35*gap[:,1]**2)
        ownership.append(smooth((u+.22)/.69))
        distal.append(smooth((u-.39)/.40))
    lane = np.argmin(distances,axis=0)
    v = np.arange(len(vertices))
    return lane, np.asarray(ownership)[lane,v], np.asarray(distal)[lane,v]


# Per digit: proximal/distal bend (degrees), then knuckle travel (millimetres).
# Independent knuckles seat the fleshy pads on opposite faces of the same handle.
# Flatter finger arcs put the knuckles in a row on the viewer's side of the
# shaft. The thumb has a separate bearing surface just below the wooden cap.
SWEEP = np.array([
    (45.06,25.94,17.16,-16.57,8.43),
    (32.72,52.22,-3.90,-29.35,-3.83),
    (35.66,61.26,-3.00,-40.62,1.99),
    (24.38,56.46,-14.65,-24.73,.51),
    (10.46,39.94,-24.84,6.5,-7.4),
])
CARRY = SWEEP.copy()
# Ease the thumb and little knuckles as the straw lifts. Their fleshy tips
# stay seated while the bends higher up the digits relax.
CARRY[0] = (41.06,28.94,20.81,-17.13,7.38)
CARRY[4] = (7.46,41.94,-23.50,6.11,-7.40)
# The cubital fingers fold into the palm for a pinch. Only thumb and index
# move towards one another across the thin object.
PINCH = np.array([(48,37,-3,-5,6),(38,42,1,-1,-3),(39,45,0,0,0),
                  (46,50,0,0,0),(41,47,0,0,0)])
BOOK = np.array([(36,35,-1,-5,8),(23,33,1,-2,-8),(27,37,0,0,0),
                 (31,40,0,0,0),(28,33,0,0,0)])
CUP = np.array([(42,24,1,-2,-4),(24,24,0,-1,1),(30,28,0,0,0),
                (36,34,0,0,0),(39,35,0,0,0)])
# Fit the bearing pads to the flagstaff, metal bars and wooden rope handles.
# Both paws use the same local fit, reflected at the wrist.
HANDLE_SOCKET = np.array([-.003,-.077,-.013])
HANDLE_POSES = {
    "Life_Patrol":np.array([
        (80.72,69.72,9.32,-24.54,0.1),
        (65.62,45.99,3.1,-2.54,-0.08),
        (76.05,30.65,-21.09,-17.8,-0.12),
        (33.87,67.78,-2.46,-6.93,-0.07),
        (21.1,49.85,-9.63,-7.36,0.02)]),
    "Life_Squats":np.array([
        (81.23,69.22,11.54,-21.64,-0.28),
        (67.99,47.07,0.49,1.13,0.21),
        (74.57,35.13,-23.87,-18.45,0.32),
        (34.04,68.16,-3.63,-4.27,0.19),
        (21.26,49.81,-7.8,-4.58,-0.04)]),
    "Life_ArmCircles":np.array([
        (80.72,68.52,13.49,-22.71,-0.47),
        (65.74,46.49,0.91,2.38,0.36),
        (77.25,30.71,-26.46,-17.88,0.54),
        (34.04,68.16,-4.21,-2.94,0.32),
        (22.18,49.77,-7.56,-3.19,-0.07)]),
}
# The sign's cardboard pinched in the C his fist closes round the pennant staff: finger pads
# on its front face, the thumb pad on its back (the little finger tucks under the edge). Fitted by tools/fit_edge_grip.py; the
# socket sits on the board's mid-plane where its edge meets the crook of his paw (R wrist
# frame), EDGE_AXIS runs along the edge, EDGE_NORMAL from the thumb's face to the fingers'.
EDGE = np.array([(58.69,48.70,9.32,-24.54,0.10),
    (84.49,55.77,3.10,-2.54,-0.08),
    (89.13,37.40,-21.09,-17.80,-0.12),
    (41.13,46.05,-2.46,-6.93,-0.07),
    (38.15,46.52,-9.63,-7.36,0.02)])
EDGE_SOCKET = np.array([-0.0029, -0.0737, -0.0129])
EDGE_AXIS = np.array([0.1483, -0.0297, 0.9885])
EDGE_NORMAL = np.array([-0.7412, 0.6584, 0.1309])
# Pointing: the pennant fist with the index straight out. INDEX_TIP is its fingertip, INDEX_AXIS
# the way it points, INDEX_PALM the way his palm faces (R wrist frame, measured on the skinned paw).
POINTING = np.array(HANDLE_POSES["Life_Patrol"], float)
POINTING[1] = 0.0
INDEX_TIP = np.array([-0.0521, -0.0521, 0.0233])
INDEX_AXIS = np.array([-0.737, -0.662, 0.133])
INDEX_PALM = np.array([0.667, -0.745, -0.017])
# The open paw (waving): its palm's centre, the way its fingers run, the way its palm faces.
OPEN = np.zeros((5, 5))
PALM_POINT = np.array([-0.0131, 0.0063, 0.0014])
PALM_ALONG = np.array([-0.848, -0.481, -0.225])
PALM_NORMAL = np.array([0.499, -0.866, -0.028])
CYLINDERS = {"Life_DustOff",*HANDLE_POSES}
FLIGHTS = {"Life_WallBall":((32,69),(96,133)), "Life_SkyToss":((40,101),),
           "Life_Dribble":((22,51),(58,87),(94,123)), "Life_NoseBalance":((17,125),)}
# Clips that start and end with the sign in hand (the hold loops while shown): their grips
# stay closed through the seams instead of meeting the open idle hand.
HELD_THROUGH = {"Life_SignHold", *(n for n, take in BOOK_TAKES.items() if take["grip"] == "through")}
# Clips that start from his open idle paws and end with the sign in hand (handing it to the hold).
HELD_AT_END = {"Life_SignWrite", "Life_SignDone", *(n for n, take in BOOK_TAKES.items() if take["grip"] == "at_end")}
# Clips that take the sign from the hold, grips closed, and end at his open idle paws.
HELD_AT_START = {"Life_SignSetDown", "Life_SignPutAway", *(n for n, take in BOOK_TAKES.items() if take["grip"] == "at_start")}
HANDS = {"Life_DustOff":"R","Life_Patrol":"R","Life_Squats":"RL","Life_ArmCircles":"RL",
         **{name:"RL" for name in BOOK_TAKES},"Life_SnoutWipe":"R","Life_ToeCheck":"R","Life_ScentCheck":"R",
         **{name:"L" for name in FLIGHTS},
         **{name:"RL" for name in ("Life_SignWrite","Life_SignSetDown","Life_SignPoint",
                                   "Life_SignMarch","Life_SignDone","Life_SignPutAway")},
         **{name:"RL" for name in HELD_THROUGH}}
RELEASE = {"Life_DustOff":179,"Life_Patrol":207,"Life_Squats":165,"Life_ArmCircles":162,
           **{name:take["release"] for name,take in BOOK_TAKES.items() if "release" in take},"Life_SnoutWipe":161,"Life_ToeCheck":93,"Life_ScentCheck":157}


# How each sign grip closes his fingers: round the picket stick like the pennant, or on the
# cardboard's edges.
SIGN_GRIPS = {"picket": HANDLE_POSES["Life_Patrol"], "sides": EDGE, "bottom": EDGE}


def sign_hand_at(name, side, beat):
    """How `side`'s fingers close at one beat of a sign clip: round the marker or the picket
    stick (the free paw rests open), on the cardboard's edges, else flat palms. A paw forms a
    grip 6 frames before it is needed and releases 6 frames after, so the 11-frame ease in
    sign_hand never leaves a half-closed paw on a prop."""
    for at in (beat, beat + 6, beat - 6):
        held = _sign_grip_at(name, side, float(at))
        if held is not BOOK:
            return held
    return BOOK


def _sign_grip_at(name, side, beat):
    import sign_acting
    if side == "R" and sign_acting.MARKERS.get(name, lambda b: False)(beat):
        return HANDLE_POSES["Life_Patrol"]
    shape = sign_acting.PAW_SHAPES.get(name, lambda s, b: None)(side, beat)
    if shape == "fist":
        return HANDLE_POSES["Life_Patrol"]      # an empty fist: the pennant grip with no staff
    if shape == "point":
        return POINTING
    if shape == "open":
        return OPEN                             # fingers straight, as at rest (a wave)
    board = sign_acting.POSES[name](beat)
    if board.grip == "picket":
        return HANDLE_POSES["Life_Patrol"] if side == board.hand else BOOK
    if board.grip in ("hinge", "top"):
        return EDGE if side == board.hand else BOOK
    if board.grip in ("sides", "bottom"):
        return EDGE
    return BOOK


def sign_hand(name, side, beats):
    """Per rendered frame (n, 5 digits, 5 values): each beat's grip, eased over 11 frames
    where the paw changes what it holds."""
    targets = np.array([sign_hand_at(name, side, b) for b in beats], dtype=float)
    padded = np.concatenate((np.repeat(targets[:1], 5, axis=0), targets, np.repeat(targets[-1:], 5, axis=0)))
    return np.mean([padded[i:i + len(targets)] for i in range(11)], axis=0)


def finger_pose(name, side, digit, beats):
    lag = (3,1,0,1,2)[digit]
    release = RELEASE.get(name, beats[-1]-8)
    release_length = min(7,beats[-2]-release+lag)
    amount = smooth((beats-lag)/6)*(1-smooth((beats-release+lag)/release_length))
    if name in HELD_THROUGH:
        amount = np.ones_like(beats, dtype=float)
    elif name in HELD_AT_END:
        amount = smooth((beats-lag)/6)
    elif name in HELD_AT_START:
        amount = 1-smooth((beats-release+lag)/release_length)
    if name == "Life_DustOff":
        load = np.zeros_like(beats)
        for start,end in ((17,39),(58,73),(91,105),(134,153)):
            load += smooth((beats-start+5)/5)*(1-smooth((beats-end)/6))
        pose = CARRY[digit]+load[:,None]*(SWEEP[digit]-CARRY[digit])
    elif name in HANDLE_POSES:
        pose = HANDLE_POSES[name][digit]
    elif name in FLIGHTS:
        pose = CUP[digit]
        for start,end in FLIGHTS[name]:
            open_hand = smooth((beats-start+4)/6)*(1-smooth((beats-end+2)/6))
            amount *= 1-open_hand
    elif name.startswith("Life_Sign"):
        pose = sign_hand(name, side, beats)[:, digit]
    elif name in BOOK_TAKES:
        take = BOOK_TAKES[name]
        pose = BOOK[digit]
        if take["grip"] == "at_end":
            amount = smooth((beats-take.get("close", 0)-lag)/6)   # his fingers close as the book arrives
        if take["page"] and side=="L" and digit in (0,1):
            # Let the page slip under the index before the hand takes the cover again.
            first, last = take["page"]
            amount *= 1-.70*smooth((beats-first)/10)*(1-smooth((beats-last+11)/11))
    else:
        pose = PINCH[digit].copy()
        # The folded cloth, daisy stem and file have different thicknesses.
        if digit < 2:
            spread = {"Life_SnoutWipe":(0,0),"Life_ScentCheck":(6,-4),"Life_ToeCheck":(8,-6)}
            pose[4] += spread[name][digit]
    return amount[:,None]*pose


def bind_hands(doc, read, store, timelines):
    skin = doc["skins"][0]
    nodes, joints = doc["nodes"],skin["joints"]
    attr = doc["meshes"][0]["primitives"][0]["attributes"]
    vertices = read(attr["POSITION"])
    indices,weights = read(attr["JOINTS_0"]),read(attr["WEIGHTS_0"])
    inverse = list(read(skin["inverseBindMatrices"]).reshape(-1,4,4).transpose(0,2,1))
    painted = np.zeros((len(vertices),len(joints)+4*len(DIGITS)))
    np.add.at(painted,(np.arange(len(vertices))[:,None],indices),weights)
    animated = []
    wrists = {}
    families = []
    for side,mirror in (("R",np.ones(3)),("L",np.array([-1,1,1]))):
        wrist = next(i for i in joints if nodes[i]["name"]=="Wrist."+side)
        wrists[side] = wrist
        wi = joints.index(wrist)
        wrist_world = np.linalg.inv(inverse[wi])
        lane,free,distal = influences(vertices*mirror)
        original = painted[:,wi].copy()
        family = [wi]
        for digit,(name,(knuckle,hinge,_,axes)) in enumerate(DIGITS.items()):
            moved = original*free*(lane==digit)
            painted[:,wi] -= moved
            parent = wrist
            for segment,(pivot,part) in enumerate(((knuckle,1-distal),(hinge,distal))):
                joint = len(nodes)
                transform = wrist_world.copy()
                transform[:3,3] = pivot*mirror
                local = inverse[joints.index(parent)] @ transform
                nodes.append(dict(name=f"Wrist.{side}.{name}"+(".Tip" if segment else ""),
                                  translation=local[:3,3].tolist(),rotation=[0.,0.,0.,1.]))
                nodes[parent].setdefault("children",[]).append(joint)
                family.append(len(joints))
                painted[:,len(joints)] = moved*part
                inverse.append(np.linalg.inv(transform))
                joints.append(joint)
                axis = axes[segment]*mirror*np.prod(mirror)
                animated.append((joint,side,digit,segment,axis/np.linalg.norm(axis),mirror))
                parent = joint
        families.append((family,original))
    # Preserve the original wrist's aggregate weight and every non-hand influence.
    order = np.argsort(-painted,axis=1,kind="stable")
    keep = order[:,:4].copy()
    for family,original in families:
        member = np.isin(np.arange(painted.shape[1]),family)
        for v in np.flatnonzero((original>0)&((painted>0).sum(axis=1)>4)):
            other = np.flatnonzero((~member)&(painted[v]>0))
            closest = order[v][member[order[v]]][:4-len(other)]
            keep[v] = np.concatenate((other,closest))
            painted[v,closest[0]] += original[v]-painted[v,closest].sum()
    attr["JOINTS_0"] = store(keep,"VEC4",5123)
    attr["WEIGHTS_0"] = store(np.take_along_axis(painted,keep,axis=1),"VEC4")
    skin["inverseBindMatrices"] = store(np.transpose(inverse,(0,2,1)).reshape(-1,16),"MAT4")
    neutral_tracks = {}
    for clip in doc["animations"]:
        name = clip["name"]
        wrist_track = next(c for c in clip["channels"] if c["target"]=={"node":wrists["R"],"path":"rotation"})
        timeline = clip["samplers"][wrist_track["sampler"]]["input"]
        n = len(read(timeline))
        poses = {(side,d):finger_pose(name,side,d,timelines[name]) for side in HANDS.get(name,"") for d in range(5)}
        for joint,side,digit,segment,axis,mirror in animated:
            xyz = np.tile(nodes[joint]["translation"],(n,1))
            half = np.zeros(n)
            active = (side,digit) in poses
            if active:
                pose = poses[side,digit]
                if len(pose)!=n: raise ValueError(f"{name}: finger and wrist keys disagree")
                half = np.radians(pose[:,segment])*.5
                if segment==0: xyz += pose[:,2:]*mirror*.001
            rot = np.column_stack((np.sin(half)[:,None]*axis,np.cos(half)))
            for path,rows,kind in (("rotation",rot,"VEC4"),("translation",xyz,"VEC3")):
                clip["channels"].append(dict(sampler=len(clip["samplers"]),target=dict(node=joint,path=path)))
                key = (n,path,tuple(rows[0]))
                if active and (path=="rotation" or segment==0):
                    output = store(rows,kind)
                else:
                    if key not in neutral_tracks: neutral_tracks[key] = store(rows,kind)
                    output = neutral_tracks[key]
                clip["samplers"].append(dict(input=timeline,output=output))


def outline(points):
    """Convex outline of one distal pad for the native berry depth pass."""
    points = sorted(set(map(tuple,points)))
    def hull(ordered):
        chain=[]
        for p in ordered:
            while len(chain)>=2:
                a,b=chain[-2:]
                if (b[0]-a[0])*(p[1]-a[1])>(b[1]-a[1])*(p[0]-a[0]): break
                chain.pop()
            chain.append(p)
        return chain
    return np.array(hull(points)[:-1]+hull(reversed(points))[:-1])
