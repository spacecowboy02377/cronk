"""Fit the broom in the cupped near palm after grounding the body."""
import math
import numpy as np
from prop_contacts import shaft_distance

POINT = 1.42 / 194
GRIP_HEIGHT = 91.
# From straw to cap, the shaft crosses the palm towards the thumb.
SOCKET = np.array([-0.006377, -0.059739, -0.011976])
AXIS = np.array([.15, -.03, 1.])
AXIS /= np.linalg.norm(AXIS)


def quaternion(matrix):
    # Choose the largest component to stay well-conditioned at a half turn.
    xx, yy, zz = matrix.diagonal()
    sizes = [1+xx-yy-zz, 1-xx+yy-zz, 1-xx-yy+zz, 1+xx+yy+zz]
    i = int(np.argmax(sizes))
    a, b, c = matrix
    rows = [(sizes[0], a[1]+b[0], c[0]+a[2], c[1]-b[2]),
            (b[0]+a[1], sizes[1], b[2]+c[1], a[2]-c[0]),
            (c[0]+a[2], c[1]+b[2], sizes[2], b[0]-a[1]),
            (c[1]-b[2], a[2]-c[0], b[0]-a[1], sizes[3])]
    return np.asarray(rows[i])/(2*math.sqrt(sizes[i]))


def lift(beat):
    # Lift the straw through the return, set it down before the next push.
    for start, peak, release, end, height in [(0,1,7,17,7),(39,48,50,58,8),
                                               (73,81,84,91,9),(105,117,127,134,10),
                                               (153,166,183,185,10)]:
        if start<=beat<=end:
            return height*ramp(start,peak,beat)*(1-ramp(release,end,beat))
    return 0.


def ramp(a,b,t):
    t=min(1.,max(0.,(t-a)/(b-a)))
    return t*t*(3-2*t)


def seat_pads(points, faces, influence, amount):
    """Seat all five pads together, including the shared skin between fingers."""
    offset = points-SOCKET
    correction = np.zeros((len(faces),3))
    for _ in range(12):
        error = 0.
        for pad in faces:
            triangles = offset[pad]
            radial = triangles-(triangles@AXIS)[:,:,None]*AXIS
            distance,normal,bary = shaft_distance(radial,AXIS,with_weights=True)
            nearest = distance.argmin()
            travel = 1.61*POINT-distance[nearest]
            error = max(error,abs(travel))
            if abs(travel)<.00008: continue
            # At the webbing, carrying just one knuckle can pull the adjacent
            # pad through the wood. Share the correction using the skin weights
            # at the exact bearing point on this triangle's edge.
            weights = bary[nearest]@influence[pad[nearest]]
            step = np.outer(weights,normal[nearest])*np.clip(
                travel/max(.04,weights@weights),-.005,.005)
            correction += step
            offset += influence@step
        if error<.00008: break
    return correction*amount


def roll_forearm(rotation, reach, amount):
    # Share the turn up the arm. Rolling about the line to the wrist keeps the
    # hand and bristles on their authored path through the entire stroke.
    half = math.radians(70)*.5*amount
    axis = reach*(math.sin(half)/np.linalg.norm(reach))
    xyz,w = rotation[:3],rotation[3]
    return np.r_[math.cos(half)*xyz+w*axis+np.cross(xyz,axis),
                 w*math.cos(half)-xyz@axis]


def fit(wrist, shoulder, rest_quat, beat):
    side = np.array([2.8,0,2.4])/math.hypot(2.4,2.8)
    toward = np.array([-side[2],0,side[0]])
    horizontal = math.cos(math.radians(30))*side+math.sin(math.radians(30))*toward
    horizontal /= np.linalg.norm(horizontal)
    back = np.cross(horizontal,[0,1,0])
    # Bring the heel of the hand to screen left of the shaft. The knuckles
    # pass in front of the wrap and the finger pads close on its right.
    outer = np.array([-math.cos(math.radians(-15)),math.sin(math.radians(-15)),0.])
    outer -= AXIS*np.dot(outer,AXIS)
    outer /= np.linalg.norm(outer)
    normal = np.cross(AXIS,outer)
    local = np.column_stack((AXIS,outer,normal))
    lever = GRIP_HEIGHT*POINT-np.dot(SOCKET,AXIS)
    offset = np.dot(SOCKET,normal)
    rise = (wrist[1]-lift(beat)*POINT)/math.hypot(lever,offset)
    angle = math.asin(np.clip(rise,-1,1))-math.atan2(offset,lever)
    up = horizontal*math.cos(angle)+np.array([0,math.sin(angle),0])
    world = np.column_stack((up,back,np.cross(up,back)))
    target=quaternion(shoulder.T@world@local.T)
    if np.dot(target,rest_quat)<0: target=-target
    amount=ramp(0,10,beat)*(1-ramp(174,184,beat))
    q=(1-amount)*rest_quat+amount*target
    return q/np.linalg.norm(q)
