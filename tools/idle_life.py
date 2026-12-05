"""Short, self-contained desk performances. Every take starts and ends at its seated or standing rest."""
import math

# Keys are also the animation names in the app. The berry beats use 60 Hz frame numbers.
CATALOG = {}


def routine(name, title, family, seated, frames):
    def register(fn):
        CATALOG[name] = (dict(title=title, family=family, seated=seated), frames, fn)
        return fn
    return register


class Pose:
    def __init__(self, rig, nodes, lookup, bind, soles, seated, frame, end):
        self.rig, self.nodes, self.lookup = rig, nodes, lookup
        self.parents = {child: i for i,n in enumerate(nodes) for child in n.get("children", [])}
        base = "Seated_Belly_Pat" if seated else "Desk_Neutral"
        self.rot,self.loc=rig.full_body(dict(name=base,frames=120),0,nodes,lookup,bind,soles,{})
        self.t,self.frame,self.end=frame/end,frame,end
        self.seated=seated
        self.lid=self.cheek=self.pout=0.
        self.travel=0.

    def ramp(self,a,b):
        return self.rig.ramp(a,b,self.t)

    def beat(self,a,b,c,d):
        return self.ramp(a,b)*(1-self.ramp(c,d))

    def keys(self, *poses, delay=0):
        """Shape-preserving Hermite timing. Passing breakdowns keep their speed, reversals ease."""
        keys = ((0, 0.), *poses, (self.end, 0.))
        frame = self.frame - delay
        if frame <= 0 or frame >= self.end:
            return 0.
        def tangent(i):
            if i == 0 or i == len(keys)-1:
                return 0.
            t0,a = keys[i-1]
            t1,b = keys[i]
            t2,c = keys[i+1]
            left,right = (b-a)/(t1-t0),(c-b)/(t2-t1)
            return 2*left*right/(left+right) if left*right > 0 else 0.
        for i, ((t0,a),(t1,b)) in enumerate(zip(keys,keys[1:])):
            if frame <= t1:
                dt = t1-t0
                u = (frame-t0)/dt
                return (1-u)**2*((1+2*u)*a+dt*u*tangent(i)) + u*u*((3-2*u)*b+dt*(u-1)*tangent(i+1))
        return 0.

    def weight(self, x=0, z=0):
        # Transfer the belly over the support polygon, leaving both soles in place.
        if self.seated:
            x*=.54
            z*=.54
        self.move("Hips", x=x, z=z)
        for side in ("L","R"):
            self.move("Hip."+side, x=-x, z=-z)

    def look(self, yaw=0, tilt=0, nod=0):
        self.turn("Head", yaw=yaw, roll=tilt, pitch=nod)

    def tail(self, keys, yaw=0, pitch=0):
        # A broad base moves first. The tip finishes travelling during the hold.
        base = self.keys(*keys)
        tip = self.keys(*keys, delay=5) * (1-self.ramp(.92,1))
        self.turn("Tail", yaw=yaw*base, pitch=pitch*base)
        self.turn("TailTip", yaw=.72*yaw*tip, pitch=.60*pitch*tip)

    def turn(self,bone,yaw=0,roll=0,pitch=0):
        i=self.lookup[bone]
        self.rot[i]=self.rig.multiply(self.rot.get(i,self.nodes[i]["rotation"]),self.rig.euler(yaw,roll,pitch))

    def move(self,bone,x=0,y=0,z=0):
        i=self.lookup[bone]
        self.loc[i]=self.rig.add(self.loc.get(i,self.nodes[i]["translation"]),(x,y,z))

    def pose_to(self,bone,yaw,roll,pitch,amount):
        i=self.lookup[bone];a=self.rot[i];b=self.rig.euler(yaw,roll,pitch)
        if sum(x*y for x,y in zip(a,b))<0: b=[-v for v in b]
        q=self.rig.mix(a,b,amount);self.rot[i]=self.rig.scale(q,1/math.hypot(*q))

    def world(self,i):
        r=self.rig; q=self.rot.get(i,self.nodes[i].get("rotation",(0,0,0,1)))
        v=self.loc.get(i,self.nodes[i].get("translation",(0,0,0)))
        if i not in self.parents: return q,v
        parent,origin=self.world(self.parents[i])
        return r.multiply(parent,q),r.add(origin,r.rotate(parent,v))

    def aim_world(self,bone,local_axis,direction,amount):
        """Swing a bone's working axis to a world direction, preserving its roll."""
        if amount<=0: return
        r=self.rig;joint=self.lookup[bone]
        q,_=self.world(joint)
        a=r.rotate(q,r.scale(local_axis,1/math.hypot(*local_axis)))
        b=r.scale(direction,1/math.hypot(*direction))
        cross=(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
        delta=(*cross,1+sum(x*y for x,y in zip(a,b)))
        delta=r.scale(delta,1/max(1e-8,math.hypot(*delta)))
        parent,_=self.world(self.parents[joint]);inv=(*(-n for n in parent[:3]),parent[3])
        swing=r.multiply(inv,r.multiply(delta,parent))
        swing=r.mix((0,0,0,1),swing,amount)
        self.rot[joint]=r.multiply(r.scale(swing,1/math.hypot(*swing)),self.rot.get(joint,self.nodes[joint]["rotation"]))

    def reach(self, side, bone, offset, blend, max_extension=.064):
        """Aim the short forearm at a point on the posed animal and keep the shoulder attached."""
        if blend<=0: return
        r=self.rig; arm=self.lookup["Shoulder."+side];wrist=self.lookup["Wrist."+side]
        sign=1 if side=="L" else -1
        q,o=self.world(self.lookup[bone]);target=r.add(o,r.rotate(q,offset))
        q,o=self.world(wrist);tip=r.add(o,r.rotate(q,(sign*.052,-.018,-.028)))
        _,origin=self.world(arm)
        source=r.add(tip,r.scale(origin,-1)); dest=r.add(target,r.scale(origin,-1))
        a=r.scale(source,1/max(1e-8,math.hypot(*source)));b=r.scale(dest,1/max(1e-8,math.hypot(*dest)))
        cross=(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
        adjust=(*cross,1+sum(x*y for x,y in zip(a,b)))
        adjust=r.scale(adjust,1/max(1e-8,math.hypot(*adjust)))
        parent,_=self.world(self.parents[arm]); inv=(-parent[0],-parent[1],-parent[2],parent[3])
        local=r.multiply(inv,r.multiply(adjust,parent))
        q=r.mix((0,0,0,1),local,blend)
        self.rot[arm]=r.multiply(r.scale(q,1/math.hypot(*q)),self.rot[arm])
        extension=min(max_extension,max(0,math.hypot(*dest)-math.hypot(*source)))
        self.move("Shoulder."+side,*r.rotate(inv,r.scale(b,blend*extension)))

    def bounce(self,amount):
        self.move("Hips",y=amount)

    def crouch(self,depth):
        self.bounce(-depth)
        for side in ("L","R"): self.move("Hip."+side,y=depth)


@routine("Life_PawWash","Wash his paw pads","Grooming",True,222)
def wash(p):
    # Offer a steady palm. The muzzle does the washing. Finish with the wet paw on his brow.
    offer=p.keys((3,0),(12,.76),(18,1),(24,1),(42,1),(119,1),(132,.86),(149,.25),(163,0))
    sniff=p.keys((18,0),(35,.74),(43,1),(50,.69),(66,.21),(76,.66),(87,.74),(108,.16),(122,.77),(131,0))
    lick=p.keys((13,0),(23,1),(28,1),(38,0),(47,0),(58,1),(66,1),(75,0),(85,0),(98,1),(111,.94),(120,0))
    rub=p.keys((121,0),(137,.25),(153,1),(165,.94),(180,.34),(187,0))
    shake=p.keys((177,0),(186,-.45),(192,1),(198,-.38),(207,.15),(214,0))
    show=p.keys((2,0),(9,.61),(15,.31),(19,0))
    p.weight(.042*offer-.017*rub)
    p.turn("Hips",yaw=-9*offer,roll=5*offer)
    p.turn("Belly",yaw=5*offer-7*rub,roll=7*offer-6*rub,pitch=5*sniff)
    p.look(-21*offer-7*sniff-9*lick+14*rub,-7*sniff-7*lick-12*rub,6*sniff+10*lick-8*rub)
    p.pose_to("Shoulder.R",20,-52,-12,offer)
    p.reach("R","LowerJaw",(-.238,.002,.211),offer*.60)
    p.turn("Wrist.R",roll=18*offer+27*rub-40*shake,pitch=-20*offer+18*rub)
    p.pose_to("Shoulder.R",14,-80,-10,show)
    p.turn("Wrist.R",pitch=-24*show)
    p.reach("R","Head",(-.255,.178,.164),rub)
    p.pose_to("Shoulder.L",-12,-23,4,min(1,offer+rub))
    p.turn("LowerJaw",pitch=23*lick+6*sniff)
    p.lid=min(1,.79*lick+.97*rub);p.cheek=.47*rub
    p.tail(((134,0),(163,-.36),(192,1),(205,-.37),(215,0)),yaw=18)


@routine("Life_SnoutWipe","Stifle a sneeze","Grooming",True,177)
def wipe(p):
    # The first tickle passes. He is still inspecting the used wrist when the sneeze lands.
    sniff=p.keys((8,.38),(16,-.18),(29,.76),(38,.71),(49,0))
    wind=p.keys((2,0),(15,.89),(26,1),(43,.95),(50,.80),(64,0))
    swipe=p.keys((43,0),(58,.48),(66,1),(74,.96),(87,0))
    relief=p.keys((80,0),(95,1),(116,1),(124,0))
    sneeze=p.keys((113,0),(122,-.43),(127,-.38),(134,1),(143,-.17),(156,0))
    cover=p.keys((115,0),(130,.27),(134,1),(145,.88),(161,0))
    p.weight(-.030*wind+.032*swipe)
    p.turn("Belly",yaw=-13*wind+15*swipe,roll=5*relief,pitch=11*sneeze)
    p.look(-16*wind+20*swipe-28*relief,-12*swipe+10*relief, -13*sniff+11*wind+19*sneeze)
    p.pose_to("Shoulder.R",-4,-47,-12,wind)
    p.reach("R","Head",(-.255,.13,.31),swipe)
    p.pose_to("Shoulder.R",9,-56,0,.72*relief)
    p.reach("R","LowerJaw",(-.27,.005,.20),.83*cover)
    flick=p.keys((6,0),(15,-.6),(22,1),(33,0),(118,0),(135,1),(146,-.38),(157,0))
    p.turn("Wrist.R",roll=-21*wind+25*swipe-23*relief,pitch=22*flick)
    p.pose_to("Shoulder.L",-9,50,-5,.72*cover)
    p.turn("LowerJaw",pitch=14*sniff+23*max(0,sneeze))
    p.tail(((42,0),(67,-.7),(86,0),(128,0),(141,1),(153,-.32),(166,0)),pitch=22)
    p.lid=max(.9*swipe,cover);p.cheek=.63*relief;p.pout=.62*max(0,-sneeze)


@routine("Life_CheekScratch","Find the itchy spot","Grooming",True,175)
def scratch(p):
    itch=p.keys((9,.52),(16,-.23),(26,1),(35,.63),(84,.87),(96,0))
    paw=p.keys((3,0),(15,.93),(21,1),(84,1),(98,0))
    rub=p.keys((12,0),(18,.85),(24,-.80),(30,.85),(34,-.32),(39,1),(46,-.52),(53,.73),(59,-.78),(70,1),(78,-.36),(86,0))
    bliss=p.keys((61,0),(78,1),(97,1),(113,.95),(121,0))
    # The involuntary heel has its own rhythm and gets one last tap under his stare.
    foot=p.keys((8,0),(20,.71),(28,0),(38,.65),(44,0),(51,.51),(58,0),(68,.73),(76,0),(86,.94),(94,0),(105,1),(114,0),
                (122,.83),(131,0),(141,.30),(151,0))
    notice=p.keys((111,0),(121,.85),(128,1),(148,1),(162,0))
    p.weight(.043*paw+.026*notice);p.turn("Belly",roll=10*paw-7*bliss+5*notice)
    p.look(-20*itch-22*notice,-21*itch+6*rub+10*bliss,17*paw-16*bliss+21*notice)
    p.reach("R","Head",(-.28,.13+.047*rub,.075),paw)
    p.turn("Wrist.R",pitch=30*rub)
    p.move("Hip.R",y=.089*foot,z=.034*paw+.033*foot);p.turn("Hip.R",pitch=-24*foot)
    p.turn("LowerJaw",pitch=21*bliss);p.lid=max(.66*paw,.98*bliss);p.cheek=.81*bliss;p.pout=.48*notice
    p.tail(((38,0),(64,1),(88,-.65),(109,.27),(123,0)),yaw=19)


@routine("Life_DustOff","Sweep a runaway crumb","Grooming",False,184)
def dust(p):
    # Three broad floor strokes, then a short, exasperated chase for the crumb that escaped.
    grip=p.keys((5,.40),(13,1),(153,1),(169,.96),(180,0))
    sweep=p.keys((8,-.25),(18,-.40),(33,.49),(40,.49),(55,-.37),(69,.66),(74,.66),
                 (89,-.48),(102,.83),(106,.83),(119,-.24),(132,-.27),(146,.91),(153,.91),(175,0))
    stoop=p.keys((5,.19),(17,.83),(41,1),(54,.72),(74,1),(89,.67),(106,1),(119,.34),
                 (130,.38),(143,1),(152,.88),(164,0))
    check=p.keys((104,0),(113,.52),(120,1),(133,1),(145,0))
    proud=p.keys((147,0),(157,1),(167,.88),(178,0))
    # Hips lead the loaded sweep. The shoulders finish after the dirty bristles catch.
    drag=p.keys((17,0),(27,.65),(36,1),(46,.12),(57,0),(66,.69),(72,1),
                (81,.13),(90,0),(99,.85),(105,1),(115,0),(135,0),(145,1),(157,.35),(167,0))
    p.weight(-.022*sweep,z=.014*stoop);p.crouch(.041*stoop+.012*drag)
    p.move("Hip.R",x=-.025*grip,z=.025*grip)
    p.move("Hip.L",z=-.021*grip)
    p.turn("Hips",yaw=-7*grip-4*sweep)
    p.turn("Belly",yaw=-6*sweep,roll=3*sweep,pitch=8*stoop)
    p.look(-6*grip-4*sweep-4*check,6*check,9*stoop-12*proud)
    # Draw the arm back high, then drive the palm down and across the desk.
    # The wrist is fitted around the rigid shaft after the feet are grounded.
    p.aim_world("Shoulder.R",p.nodes[p.lookup["Wrist.R"]]["translation"],
                (-.20-.08*sweep,.12-.073*sweep,.115-.043*sweep),grip)
    # Supinate from the upper arm as he turns the palm onto the brush.
    # Rolling about the forearm's long axis keeps the wrist on its stroke.
    axis=p.nodes[p.lookup["Wrist.R"]]["translation"]
    half=math.radians(-23)*grip*.5
    twist=(*p.rig.scale(axis,math.sin(half)/math.hypot(*axis)),math.cos(half))
    arm=p.lookup["Shoulder.R"]
    p.rot[arm]=p.rig.multiply(p.rot[arm],twist)
    parent,_=p.world(p.parents[arm])
    settle=p.rig.rotate((*(-v for v in parent[:3]),parent[3]),(.014,-.010,-.020))
    p.move("Shoulder.R",x=(-.014+settle[0])*grip,y=settle[1]*grip,z=(.024+settle[2])*grip)
    p.reach("L","Belly",(.29,.31,.29),.70*grip,max_extension=.018)
    p.turn("Shoulder.L",pitch=-17*check+9*drag)
    p.turn("Wrist.L",roll=18*proud+12*check)
    p.look(-3*check,4*proud,-4*drag)

    # Follow the dirt across the floor, then let just the head recoil as it rolls back.
    tracking=p.keys((5,.12),(18,.62),(36,1),(54,.48),(73,.96),(88,.45),(103,1),
                    (114,1),(124,-.18),(134,.22),(147,1),(158,.90),(174,0))
    p.look(-6*tracking,4*tracking-6*check,5*tracking)
    p.turn("LowerJaw",pitch=18*check+12*proud)
    p.lid=.76*proud;p.pout=.76*max(0,sweep)*(1-proud);p.cheek=.61*proud
    p.tail(((9,0),(30,.83),(51,-.42),(70,.77),(88,-.65),(105,.89),(130,0),(146,.60),(171,0)),yaw=22)


@routine("Life_ToeCheck","Dazzled by his own pedicure","Grooming",True,164)
def toe(p):
    lift=p.keys((9,.02),(28,.61),(40,1),(96,1),(111,.94),(125,.76),(139,0))
    polish=p.keys((39,0),(49,1),(57,-.66),(68,.91),(84,-.81),(97,0))
    flaunt=p.keys((85,0),(101,1),(115,.94),(127,.55),(136,0))
    flash=p.keys((96,0),(103,1),(111,.97),(120,0))
    peek=p.keys((110,0),(121,1),(129,1),(142,0))
    p.weight(.065*lift);p.move("Hip.R",x=-.055*lift,y=.116*lift,z=.069*lift)
    p.turn("Hip.R",roll=-20*lift,pitch=-39*lift-13*flaunt)
    p.turn("Belly",roll=13*lift,pitch=14*lift-16*flaunt-4*flash)
    p.look(-28*lift+26*flaunt-13*peek,8*polish+12*flash,15*lift-28*flaunt+14*peek)
    p.pose_to("Shoulder.R",22,-26,-15,lift)
    p.reach("R","Hip.R",(-.113,.048+.024*polish,.142),.94*lift*(1-.88*flaunt))
    p.turn("Wrist.R",pitch=23*polish);p.turn("Shoulder.L",roll=43*lift)
    p.pose_to("Shoulder.R",11,-70,-8,.81*flash)
    p.lid=.99*flash;p.pout=.43*polish if polish>0 else 0;p.cheek=.79*peek


@routine("Life_Squats","Three little squats","Exercise",False,178)
def squats(p):
    # Two confident reps. Sink on the third, stall, then push up in two attempts.
    load=p.keys((4,-.07),(18,.71),(26,.74),(31,.75),(44,-.18),(51,-.09),(67,.89),(72,.88),
                (87,-.16),(97,-.08),(116,1),(127,.96),(133,.73),(138,.89),(154,-.18),(166,.035))
    effort=p.keys((94,0),(114,1),(139,1),(154,.12),(161,0))
    proud=p.keys((146,0),(157,1),(168,.84))
    stance=p.beat(.015,.09,.91,.99)
    p.crouch(.087*load);p.weight(-.022*effort,z=-.017*load)
    p.turn("Belly",pitch=18*load-11*proud,roll=-5*effort)
    p.look(-20*effort+12*proud,7*effort,-18*load-9*proud)
    for side,sign in (("L",1),("R",-1)):
        p.move("Hip."+side,x=sign*.045*stance,z=.041*stance)
        p.turn("Hip."+side,pitch=-12*load)
        p.pose_to("Shoulder."+side,-sign*29,sign*59,-12,stance)
        p.turn("Shoulder."+side,roll=-sign*21*load,pitch=-10*load)
        p.turn("Wrist."+side,roll=-sign*17*effort)
    p.turn("LowerJaw",pitch=22*proud);p.lid=.86*effort;p.pout=.95*effort;p.cheek=.75*proud
    p.tail(((22,-.8),(44,.32),(68,-.96),(88,.41),(115,-1),(137,-.76),(155,.66),(166,-.14)),pitch=19)


@routine("Life_TippyToes","Lose sight of a dandelion seed","Exercise",False,176)
def tiptoes(p):
    up=p.keys((5,-.13),(19,.79),(30,1),(45,1),(67,1),(79,.88),(92,1),(104,.92),(115,-.25),(126,0))
    peek=p.keys((19,0),(38,.64),(55,1),(75,.96),(89,-.53),(103,-.58),(116,0))
    down=p.keys((119,0),(130,.21),(139,1),(156,.96),(169,0))
    for side,sign in (("L",1),("R",-1)):
        p.turn("Hip."+side,pitch=23*max(up,0));p.move("Hip."+side,y=-.035*max(up,0))
        p.pose_to("Shoulder."+side,-sign*18,sign*(44+sign*13*peek),-8,max(0,up))
    p.bounce(.055*up);p.crouch(.041*down)
    p.turn("Belly",roll=7*peek,pitch=-7*up+12*down)
    p.look(25*peek+21*down,-10*peek-11*down,-24*up+26*down)
    p.turn("LowerJaw",pitch=14*max(0,up)+12*down)
    p.tail(((23,0),(57,-1),(90,.70),(121,0),(143,-.33),(163,0)),yaw=19)
    p.lid=p.keys((105,0),(110,1),(116,0));p.cheek=.5*down


@routine("Life_ArmCircles","Skip a rope","Exercise",False,184)
def circles(p):
    ready=p.keys((7,0),(23,.86),(31,1),(140,1),(157,.72),(173,0))
    # Three passages under the feet. The third jump is longer and lands heavily.
    jump=0.;tuck=0.;land=0.
    for lo,hi,height in ((38,57,.115),(74,95,.137),(109,139,.215)):
        u=(p.frame-lo)/(hi-lo)
        if 0<u<1:
            jump=height*4*u*(1-u)
            tuck=math.sin(math.pi*u)
        land+=p.rig.ramp(hi-1,hi+4,p.frame)*(1-p.rig.ramp(hi+5,hi+13,p.frame))
    load=p.keys((21,0),(34,1),(40,0),(66,0),(70,.85),(77,0),(99,0),(105,1),(111,0))
    p.bounce(jump);p.crouch(.037*load+.039*land)
    p.turn("Hips",yaw=-16*ready)
    p.turn("Belly",yaw=-10*ready,roll=4*tuck,pitch=8*load-5*tuck+8*land)
    p.look(-9*ready,-5*tuck,11*load-11*tuck+14*land)
    for side,sign in (("L",1),("R",-1)):
        p.pose_to("Shoulder."+side,-sign*3,sign*15,-8,ready)
        p.turn("Wrist."+side,pitch=23*math.sin((p.frame-47)*math.tau/38)*ready)
        p.move("Hip."+side,x=sign*.032*ready,y=.026*tuck,z=sign*.02*tuck)
        p.turn("Hip."+side,pitch=(-24 if sign<0 else -14)*tuck)
    p.turn("LowerJaw",pitch=19*land+7*tuck)
    p.tail(((33,-.5),(52,.65),(60,-.53),(85,.85),(99,-.60),(126,1),(145,-.9),(162,.22)),pitch=23)
    p.lid=.8*land;p.pout=.55*load


@routine("Life_LongStretch","Do windmill stretches","Exercise",False,172)
def stretch(p):
    # Brace the feet wide and trace opposite diagonals. A slow hold separates the two sides.
    brace=p.keys((5,.27),(14,1),(144,1),(161,.55))
    lean=p.keys((6,0),(20,.79),(31,1),(57,1),(69,.62),(83,0),
                (96,-.75),(109,-1),(129,-.98),(143,-.43),(154,0))
    p.weight(.044*lean,z=.027*abs(lean));p.crouch(.044*abs(lean))
    for side,sign in (("L",1),("R",-1)):
        p.move("Hip."+side,x=sign*.040*brace)
        overhead=max(0,sign*lean);down=max(0,-sign*lean)
        p.pose_to("Shoulder."+side,-sign*13,sign*91,-9,overhead)
        p.pose_to("Shoulder."+side,sign*19,-sign*14,12,down)
        p.turn("Wrist."+side,roll=sign*(19*down-15*overhead))
    p.turn("Belly",roll=17*lean,pitch=15*abs(lean));p.look(-21*lean,15*lean,13*abs(lean))
    p.tail(((15,0),(37,-1),(65,-.95),(85,0),(109,.92),(131,.90),(158,0)),yaw=24)
    p.lid=.70*abs(lean);p.pout=.49*abs(lean)


@routine("Life_Flamingo","Balance on one foot","Exercise",False,166)
def flamingo(p):
    lift=p.beat(.015,.115,.72,.87)
    wobble=p.keys((43,0),(60,.26),(76,-.49),(88,.99),(100,-.80),(107,.38),(120,0))
    save=p.keys((91,0),(103,1),(114,.84),(127,0))
    glance=p.keys((118,0),(132,1),(148,1),(158,.12))
    p.weight(.050*lift+.018*wobble);p.move("Hip.R",x=-.036*lift,y=.096*lift,z=.040*lift)
    p.turn("Hip.R",pitch=-38*lift,roll=-10*lift)
    p.turn("Hips",roll=7*wobble)
    p.turn("Belly",roll=6*lift+11*wobble,pitch=-7*save);p.look(-30*glance,-16*wobble,9*lift-8*save)
    for side,sign in (("L",1),("R",-1)):
        p.pose_to("Shoulder."+side,-sign*13,sign*43+25*wobble,6*wobble,lift)
    p.turn("LowerJaw",pitch=29*save);p.pout=.78*glance;p.lid=.67*glance
    p.tail(((49,0),(78,.62),(95,-1),(111,.60),(135,0)),yaw=33)


def steps(p,stops,reach,lift,facing,style):
    """Place each foot in world space in turn. Both travel and the turnaround belong to the baked rig."""
    offsets=[0.,0.]; heights=[0.,0.];active=0.
    for k,(start,end,which,place) in enumerate(stops):
        f=p.ramp(start,end);old=offsets[which]
        offsets[which]=old+(place*reach-old)*f
        heights[which]+=lift*math.sin(math.pi*f)**2
        active+=(-1 if which==0 else 1)*math.sin(math.pi*f)
    center=sum(offsets)/2
    # Follow the stride with the sprite camera. The native perch restores the projected travel.
    p.travel=.64*center/1.42
    p.move("Hips",x=.36*.76*center,y=.014*abs(active),z=.36*.65*center)
    for i,side in enumerate(("L","R")):
        p.move("Hip."+side,x=.76*(offsets[i]-center),y=heights[i]-.014*abs(active),z=.65*(offsets[i]-center))
        p.turn("Hip."+side,pitch=-heights[i]*180)
        sign=1 if i==0 else -1
        p.turn("Shoulder."+side,roll=sign*(style+15*active)*p.beat(.04,.17,.84,.97),pitch=sign*19*active)
    p.turn("Hips",yaw=facing);p.turn("Belly",roll=6*active);p.turn("Head",roll=-4*active)
    p.turn("Tail",yaw=-16*active)


def round_trip(p,reach,lift,turn,style):
    footfalls=[(.04,.18,0,.52),(.14,.32,1,1),(.27,.41,0,1),
               (.52,.66,1,.51),(.62,.81,0,0),(.78,.94,1,0)]
    steps(p,footfalls,reach,lift,turn,style)


@routine("Life_Patrol","Lead a tiny parade","Explore",False,227)
def patrol(p):
    # Both feet arrive at the post. Only the near foot fails to get the message to halt.
    turn=13*p.beat(.025,.11,.46,.59)-81*p.beat(.55,.65,.86,.98)
    steps(p,[(.02,.105,0,.32),(.085,.18,1,.64),(.15,.24,0,.90),(.21,.30,1,1),(.26,.32,0,1),
             (.61,.70,1,.72),(.67,.75,0,.45),(.72,.80,1,.18),(.77,.85,0,0),(.82,.94,1,0)],
          .31,.085,turn,7)
    salute=p.keys((53,0),(65,.24),(73,1),(107,1),(123,.82),(137,0))
    leg=p.keys((79,0),(87,.63),(96,1),(110,1),(122,.78),(132,0))
    stare=p.keys((94,0),(105,.21),(112,1),(130,1),(141,0))
    p.move("Hip.R",y=.096*leg,z=.034*leg);p.turn("Hip.R",pitch=-20*leg)
    p.look(16*salute-25*stare,-7*salute-8*stare,-15*salute+30*stare)
    carry=p.keys((3,.20),(12,.92),(23,1),(193,1),(215,.60))
    p.pose_to("Shoulder.R",13,-47,-8,carry)
    p.pose_to("Shoulder.L",-16,77,-12,salute)
    p.turn("Wrist.L",pitch=-23*salute);p.turn("Belly",pitch=-7*salute+6*stare)
    p.pout=.76*stare;p.cheek=.41*leg
    p.tail(((49,.24),(76,-.70),(95,-.72),(128,.5),(155,1),(184,-.54),(210,0)),pitch=15)


@routine("Life_Tiptoe","Sneak past a sleeping mouse","Explore",False,176)
def sneak(p):
    crouch=p.beat(.005,.076,.80,.97)
    freeze=p.keys((48,0),(60,.23),(66,1),(91,1),(98,.62),(116,0))
    steps(p,[(.03,.19,0,.56),(.13,.29,1,1),(.25,.38,0,1),
             (.56,.70,1,.54),(.63,.82,0,0),(.78,.95,1,0)],.255,.083,-30*p.beat(.51,.66,.82,.98)-10*freeze,18)
    for side,sign in (("L",1),("R",-1)):
        p.move("Hip."+side,x=sign*.043*crouch,z=.040*crouch)
    p.crouch(.057*crouch);p.turn("Belly",pitch=18*crouch-8*freeze,roll=-7*freeze)
    stalk=p.keys((3,.12),(14,1),(37,1),(53,.50),(68,.10),(114,0))
    p.pose_to("Shoulder.R",-16,-53,-20,stalk)
    p.turn("Wrist.R",pitch=29*stalk)
    p.pose_to("Shoulder.L",-36,25,11,.81*stalk)
    p.look(-30*freeze,12*freeze,-16*crouch-6*freeze)
    hush=p.keys((5,.12),(18,.85),(39,.78),(50,.25),(61,1),(93,1),(111,.27),(129,0))
    p.reach("R","LowerJaw",(-.245,.001,.192),.84*hush)
    p.turn("Wrist.R",pitch=-24*crouch)
    p.turn("LowerJaw",pitch=19*freeze);p.lid=.6*crouch*(1-freeze)
    p.tail(((30,0),(61,-.32),(72,1),(96,1),(119,-.35),(150,0)),pitch=27)


@routine("Life_Backpedal","Blow one bubble too big","Explore",False,237)
def backpedal(p):
    inhale=p.keys((6,0),(19,1),(29,.97),(37,0))
    blowing=p.keys((22,0),(41,.67),(66,.9),(84,1),(91,1),(94,0))
    alarm=p.keys((68,0),(83,.8),(90,1),(97,.64),(113,0))
    # One heel gives way after the burst. Rock on the rounded back, try once, then get up.
    fall=p.keys((92,0),(99,.09),(112,.68),(124,1),(143,1),
                (152,.94),(160,1),(177,1),(190,.50),(199,0),(209,.045),(222,0))
    low=p.keys((94,0),(117,.92),(126,1),(179,1),(196,.62),(207,0))
    # Roll the pelvis and its descendants together. The tumble has active
    # limbs, so the shoulders stay in their sockets while the feet bicycle.
    p.pose_to("Hips",-130.6,0,-114,fall)
    center=p.rig.rotate(p.rot[p.lookup["Hips"]],(0,.32,0))
    p.move("Hips",x=-.84*center[0]*fall,z=-.84*center[2]*fall)
    p.turn("Belly",pitch=-10*inhale+8*blowing)
    p.look(10*blowing-10*alarm+7*low,7*alarm,-11*inhale-8*blowing-15*low)
    p.pose_to("Tail",-30,0,45,fall)
    p.move("Tail",z=.019*low)
    p.pose_to("TailTip",20,0,-20,low)
    kick=p.keys((119,0),(132,.8),(142,-.66),(154,.94),(165,-.61),(177,.20),(188,0))
    for side,sign in (("L",1),("R",-1)):
        p.turn("Hip."+side,pitch=sign*20*kick,roll=sign*6*low)
        p.move("Hip."+side,x=sign*.023*low,z=sign*.022*kick)
        p.pose_to("Shoulder."+side,-sign*13,-sign*25,4,low)
        p.turn("Shoulder."+side,pitch=sign*8*kick)
        p.turn("Wrist."+side,roll=sign*17*kick)
    pop=p.keys((91,0),(97,1),(107,.76),(118,0))
    p.turn("LowerJaw",pitch=13*inhale+2*blowing+32*pop+6*low)
    p.cheek=blowing;p.pout=.80*blowing
    p.lid=p.keys((89,0),(95,1),(106,.98),(115,0),(147,0),(154,.88),(164,0),(183,0),(191,.91),(201,0))
    p.tail(((15,.38),(83,-.37),(101,.65),(118,0),(174,0),(199,.43),(218,0)),yaw=18)


@routine("Life_TailChase","Catch the tip of his tail","Explore",False,213)
def chase(p):
    # The spine circles a point on the desk. Each sole stays at its last
    # footprint until it is picked up and placed on the next tangent.
    q=p.ramp(36/213,138/213)
    angle=math.tau*q
    radius=.114
    profile=p.keys((27,0),(54,1),(170,1),(189,.65),(205,0))
    heading=24*p.keys((3,.30),(9,1),(32,1),(50,0))-45*profile
    def center(frac):
        a=math.tau*frac
        return p.rig.rotate(p.rig.quat(1,-45),(radius*(math.cos(a)-1),0,radius*math.sin(a)))
    orientation=p.rig.quat(1,heading-360*q)
    hips=p.lookup["Hips"]
    body=center(q);track=(.76*body[0]+.65*body[2])*.64
    p.travel=track/1.42
    p.move("Hips",x=body[0]-.76*track,z=body[2]-.65*track)
    run=math.sin(math.pi*q)**.75
    for side,offset,sign in (("L",0,1),("R",.5,-1)):
        i=p.lookup["Hip."+side]
        anchor=p.loc[i]
        def footprint(at):
            at=min(1,max(0,at))
            return p.rig.add(center(at),p.rig.rotate(p.rig.quat(1,heading-360*at),anchor))
        cycle=q*8+offset;step=math.floor(cycle)
        u=p.rig.ramp(.42,.97,cycle-step)
        a=(step-offset+.20)/8;b=a+1/8
        if step==0: a=0.
        if step==8: a=b=1.
        u*=p.rig.ramp(0,.035,q)
        world=p.rig.mix(footprint(a),footprint(b),u)
        local=p.rig.rotate(p.rig.quat(1,360*q-heading),p.rig.add(world,p.rig.scale(body,-1)))
        p.loc[i]=p.rig.add(local,(0,.070*math.sin(math.pi*u)*run,0))
        tangent=min(1,max(0,a))*(1-u)+min(1,max(0,b))*u
        p.turn("Hip."+side,yaw=360*(q-tangent),pitch=-26*math.sin(math.pi*u)*run)
        p.pose_to("Shoulder."+side,-sign*12,sign*(29+17*math.sin(2*math.pi*cycle)),2,run)
    p.rot[hips]=p.rig.multiply(p.rot[hips],orientation)
    spy=p.keys((15,0),(23,.19),(35,1),(46,1),(62,.78),(123,.55),(144,.91),(154,1),(168,.52),(183,.97),(196,.66))
    # Counterbalance the tightest twists over a planted outside heel.
    lean=p.keys((15,0),(27,.045),(49,.045),(72,0),(124,0),(142,.047),(157,.047),(178,0))
    weight=(.76*lean,0,.65*lean)
    p.move("Hips",*weight)
    bx,by,bz,bw=p.rot[hips]
    plant=p.rig.rotate((-bx,-by,-bz,bw),p.rig.scale(weight,-1))
    for side in ("R","L"): p.move("Hip."+side,*plant)
    coil=p.keys((22,0),(43,1),(54,.91),(70,.37),(126,.41),(144,.82),(157,.20),(177,0))
    p.crouch(.032*coil)
    p.turn("Belly",yaw=-16*spy,roll=6*run,pitch=6*coil)
    p.turn("Shoulder.R",roll=-15*spy)
    depart=p.keys((168,0),(181,.87),(192,1),(202,.55))
    p.look(-32*spy-6*run,-7*spy+4*run,8*coil+8*spy-28*depart)
    p.tail(((4,0),(14,-.20),(24,-.20),(33,-.15),(43,.28),(54,.81),(92,.80),(134,1),(148,-.13),
            (163,.25),(177,.62),(183,-.16),(191,.18),(204,0)),yaw=47,pitch=16)
    p.turn("TailTip",yaw=14*spy)
    snap=p.keys((128,0),(139,1),(146,.91),(150,0),(157,.16),(164,0))
    p.turn("LowerJaw",pitch=3*coil+6*run+33*snap)
    p.pout=.76*p.beat(.77,.83,.91,.985)


@routine("Life_FloorDetective","Pounce on a moth","Explore",False,196)
def inspect(p):
    stare=p.keys((7,0),(20,1),(49,1),(66,.72),(82,0),(119,0),(141,.92),(157,1),(175,.26))
    coil=p.keys((3,0),(18,.82),(35,.62),(46,.80),(58,.86),(70,1),(74,0))
    stalk=p.keys((6,0),(20,1),(34,.92),(48,.72),(63,.95),(75,0))
    rump=p.keys((17,0),(24,.72),(30,-.76),(38,.85),(45,-.66),(53,.34),(62,0))
    p.weight(.026*rump);p.turn("Hips",yaw=9*rump)
    p.turn("Belly",pitch=7*stalk)
    p.pose_to("Shoulder.R",13,-25,-7,.88*stalk)
    p.pose_to("Shoulder.L",-14,23,-7,.82*stalk)
    flight=max(0,min(1,(p.frame-73)/24))
    air=4*flight*(1-flight)
    belly=p.keys((72,0),(82,.32),(98,1),(109,.96),(139,.97),(155,.72),(170,.28),(180,0))
    travel=p.keys((42,0),(65,-.044),(74,-.016),(98,.218),(111,.25),(147,.25),(158,.18),(172,.08),(188,0))
    p.travel=.64*travel/1.42
    p.move("Hips",x=.36*.76*travel,z=.36*.65*travel)
    p.crouch(.050*coil);p.bounce(.168*air)
    p.turn("Hips",yaw=30*belly,pitch=49*belly)
    center=p.rig.rotate(p.rot[p.lookup["Hips"]],(0,.36,0))
    p.move("Hips",x=(-center[0]-.065)*.92*belly,z=(-center[2]-.056)*.92*belly)
    peer=p.keys((102,0),(120,1),(133,.93),(150,-.62),(165,-.65),(183,0))
    p.turn("Belly",pitch=10*coil+4*belly,roll=3*peer)
    p.look(13*stare-31*peer,12*stare-9*peer,16*coil-16*belly-12*peer)
    for side,sign in (("L",1),("R",-1)):
        p.pose_to("Shoulder."+side,-sign*32,-sign*12,-6,min(1,belly+.34*air))
        p.move("Shoulder."+side,z=.018*belly,x=sign*.010*belly)
        p.turn("Hip."+side,pitch=-22*air-39*belly,roll=sign*12*belly)
        p.move("Hip."+side,x=sign*.041*belly,y=.033*air)
    p.turn("LowerJaw",pitch=11*air);p.pout=.68*peer if peer>0 else 0
    p.lid=p.keys((91,0),(98,1),(108,.91),(117,0),(142,0),(149,.75),(157,0))
    p.tail(((25,0),(48,.6),(56,-.37),(63,.83),(71,-.30),(89,1),(104,-.77),(128,.24),(157,-.18),(179,0)),yaw=21,pitch=-29)


def berry_arm(p,wind,throw,watch):
    ready=p.beat(.012,.13,.86,.98)
    p.turn("Belly",yaw=-29*ready-19*wind+15*throw,roll=9*wind-11*throw)
    p.pose_to("Shoulder.L",-16,21,0,ready)
    p.pose_to("Shoulder.L",-9,89,-20,wind)
    p.pose_to("Shoulder.L",-43,13,-19,throw)
    p.move("Shoulder.L",x=.047*throw,z=.038*throw)
    p.turn("Wrist.L",pitch=-41*wind+48*throw)
    p.look(17*watch,7*wind,-16*watch);p.turn("LowerJaw",pitch=13*throw)


@routine("Life_WallBall","Survive the return shot","Berry play",False,169)
def wall(p):
    wind=p.keys((5,0),(19,.77),(24,1),(32,0),(73,0),(85,1),(88,1),(96,0))
    throw=p.keys((23,0),(32,1),(39,.93),(56,0),(87,0),(96,1),(104,.91),(118,0))
    watch=p.keys((30,0),(45,1),(58,.96),(70,0),(94,0),(106,.82),(118,1),(134,0))
    catch=p.keys((61,0),(69,.57),(76,.49),(83,0),(122,0),(133,1),(139,.76),(151,-.12),(160,0))
    fumble=p.keys((108,0),(121,.75),(130,1),(138,.63),(153,0))
    p.weight(-.049*wind+.063*throw-.061*catch)
    p.crouch(.039*wind+.082*catch)
    berry_arm(p,wind,throw,watch);p.turn("Belly",pitch=8*catch,roll=9*fumble)
    p.pose_to("Shoulder.R",11,-76,5,fumble)
    p.look(-18*fumble,14*catch,-11*fumble)
    # First rebound earns a smirk. The second sends the free paw up as a shield.
    smug=p.keys((60,0),(72,1),(82,.81),(90,0))
    peek=p.keys((134,0),(142,.55),(148,1),(157,.94),(165,0))
    p.pose_to("Shoulder.R",8,-68,-9,.82*peek)
    p.look(-18*peek,8*smug,13*peek)
    p.turn("LowerJaw",pitch=16*fumble*(1-catch)+9*smug)
    p.turn("Wrist.L",roll=-27*catch);p.lid=max(.81*max(0,catch),.58*smug)
    p.cheek=.72*smug;p.pout=.71*peek
    p.tail(((18,-.61),(38,1),(71,-.62),(86,-1),(104,1),(139,-.81),(156,.22)),yaw=27)


@routine("Life_SkyToss","Wait for the sky to pay up","Berry play",True,146)
def toss(p):
    wind=p.keys((8,0),(24,1),(31,.96),(40,0))
    send=p.keys((29,0),(40,1),(46,.92),(63,0))
    watch=p.keys((39,0),(54,1),(78,.97),(89,.67),(102,0))
    catch=p.keys((84,0),(95,.24),(101,1),(109,.91),(124,0))
    grin=p.keys((104,0),(119,1),(133,.82))
    p.weight(-.048*wind+.043*send-.035*catch)
    berry_arm(p,wind,send,watch)
    p.turn("Belly",pitch=11*wind-14*watch+18*catch)
    p.look(-11*wind,11*catch,-26*watch+14*catch)
    p.pose_to("Shoulder.R",13,-62,5,catch);p.turn("LowerJaw",pitch=18*watch)
    # Hold out an empty palm and look away; the head catches up to the landing late.
    wait=p.keys((52,0),(63,1),(79,1),(89,0))
    jolt=p.keys((98,0),(103,1),(112,-.24),(121,0))
    treasure=p.keys((108,0),(120,.80),(128,1),(138,.61))
    p.look(-30*wait,9*wait+7*jolt,15*wait-15*jolt+17*treasure)
    p.pose_to("Shoulder.R",13,-39,-9,wait)
    p.pose_to("Shoulder.L",-24,47,-8,.70*treasure)
    p.turn("LowerJaw",pitch=17*max(0,jolt))
    p.lid=max(.69*wait,.92*grin);p.cheek=.89*grin


@routine("Life_Dribble","Try a no-look dribble","Berry play",False,156)
def dribble(p):
    ready=p.beat(.02,.13,.83,.96)
    tap=p.keys((9,-.33),(22,1),(32,.68),(46,-.48),(58,.79),(69,.5),(82,-.62),
               (94,1.12),(107,.71),(122,-.36),(136,0))
    strut=p.keys((96,0),(114,1),(130,1),(144,0))
    p.weight(-.049*tap);p.turn("Belly",yaw=-34*ready,roll=-11*tap)
    p.pose_to("Shoulder.L",-18,34,0,ready);p.turn("Shoulder.L",roll=-48*tap,pitch=14*tap)
    p.turn("Wrist.L",pitch=34*tap);p.crouch(.056*tap)
    p.look(15*ready-35*strut,12*strut,14*ready+7*tap-26*strut)
    # Keep the tapping paw on its old marks. He checks the audience over the other shoulder.
    shut=p.keys((83,0),(95,.86),(109,.90),(115,0))
    glance=p.keys((119,0),(125,1),(134,.92),(142,0))
    p.look(-17*shut+24*glance,-7*glance,11*glance)
    p.pose_to("Shoulder.R",11,-51,2,.75*strut)
    p.turn("Wrist.R",roll=21*strut);p.pout=.71*strut;p.lid=shut;p.cheek=.77*glance
    p.tail(((23,.7),(41,-.5),(61,.85),(84,-.5),(101,1),(137,0)),yaw=21)


@routine("Life_NoseBalance","Keep a very straight snout","Berry play",True,155)
def balance(p):
    hold=p.keys((15,0),(35,.79),(49,1),(106,1),(125,0))
    slip=p.keys((51,0),(65,.19),(77,-.45),(89,.86),(97,-.58),(105,.24),(113,0))
    catch=p.keys((109,0),(120,.33),(125,1),(132,.64),(144,0))
    p.weight(.057*slip);p.turn("Belly",roll=-13*slip,pitch=-8*hold+9*catch)
    p.look(-15*slip,-16*slip,-20*hold+13*catch)
    for side,sign in (("L",1),("R",-1)):
        p.pose_to("Shoulder."+side,-sign*14,sign*51+25*slip,-5,hold)
    offer=p.keys((5,0),(16,1),(25,.87),(41,0),(105,0),(116,.76),(125,1),(139,.95),(150,0))
    p.turn("Belly",yaw=-24*offer)
    p.pose_to("Shoulder.L",-23,33,-14,offer)
    p.move("Shoulder.L",x=.044*offer,z=.028*offer)
    p.look(18*offer,-6*offer,4*offer)
    # The nose is the bearing surface. Act through the cheeks and free wrist while it is loaded.
    tickle=p.keys((48,0),(64,.47),(70,.19),(81,.78),(87,.53),(97,1),(105,.91),(113,0))
    proud=p.keys((125,0),(133,.88),(140,1),(149,0))
    p.turn("Wrist.R",roll=27*tickle);p.look(-16*proud,6*proud,-13*proud)
    p.turn("LowerJaw",pitch=24*catch+9*proud)
    p.lid=.87*catch;p.pout=.67*hold+.21*tickle;p.cheek=.75*tickle+.68*proud
    p.tail(((53,0),(79,.55),(96,-1),(114,.37),(139,0)),yaw=29)


@routine("Life_ShadowBox","Pick a fight with his shadow","Exercise",False,195)
def box(p):
    guard=p.keys((3,.12),(14,1),(161,1),(183,0))
    jab=p.keys((16,0),(22,-.16),(28,1),(31,1),(43,0),(79,0),(87,-.22),(95,1),(98,.99),(114,0))
    cross=p.keys((32,0),(40,-.19),(48,1),(51,.98),(64,0))
    duck=p.keys((99,0),(113,1),(122,.96),(140,0))
    peep=p.keys((122,0),(139,.82),(149,1),(161,.76),(176,0))
    p.crouch(.033*guard+.048*duck)
    drive=max(0,jab,cross)
    p.weight(x=.024*drive,z=.048*drive)
    p.move("Hip.R",x=-.035*guard,z=.036*guard)
    p.move("Hip.L",z=-.026*guard)
    # Turn into profile so the target lies in front of the muzzle on the desktop.
    lead_turn=p.keys((16,0),(20,-.13),(26,1),(31,1),(43,0),(81,0),(85,-.16),(93,1),(98,1),(114,0))
    pivot=21*lead_turn-4*cross
    p.turn("Hips",yaw=17*guard+pivot)
    p.turn("Belly",yaw=6*guard+31*jab-13*cross,pitch=3*drive+9*duck)
    # Wind the chest above the planted feet. Rotate the offset to its pivot
    # with it, so the shoulders keep their reach as the hips settle.
    torso=p.lookup["Belly"]
    twist=p.rig.quat(1,12*lead_turn-12*cross)
    p.rot[torso]=p.rig.multiply(twist,p.rot[torso])
    p.loc[torso]=p.rig.rotate(twist,p.loc.get(torso,p.nodes[torso]["translation"]))
    for side in ("R","L"):
        hip=p.lookup["Hip."+side]
        # Turn on the balls of the feet, letting the heels pivot slightly.
        p.loc[hip]=p.rig.rotate(p.rig.quat(1,-.80*pivot),p.loc[hip])
    p.look(-8*guard-10*jab+11*cross+8*peep,3*duck-6*peep,4*guard+10*duck)
    # Tuck the chin behind the working shoulder so the jab clears the muzzle.
    lead=max(0,jab)
    p.move("Head",y=.008*lead,z=-.029*lead)
    p.look(-3*lead,0,5*lead)
    facing=p.rig.euler(yaw=42*guard)
    for side,sign,strike in (("R",-1,jab),("L",1,cross)):
        hit=max(0,strike);coil=max(0,-strike)
        upper=(sign*(.155-.15*hit),.154+.022*hit,-.041+.335*hit-.14*coil)
        arm="Shoulder."+side;wrist="Wrist."+side
        p.aim_world(arm,p.nodes[p.lookup[wrist]]["translation"],p.rig.rotate(facing,upper),guard*(1-(.34 if side=="R" else .22)*hit))
        p.move(arm,x=sign*(.016*guard+.004*hit),y=.013*hit,z=(.020 if side=="R" else .031)*hit)
        # Lead with the padded knuckles. The other glove stays at cheek height.
        palm=(sign*.806,-.572,-.152)
        target=p.rig.rotate(facing,(sign*(.16-.11*hit),.83-.75*hit,.46+.52*hit))
        p.aim_world(wrist,palm,target,guard)
        if side=="R":
            reach=p.rig.scale(p.nodes[p.lookup[wrist]]["translation"],.105*hit)
            p.move(wrist,*reach)
    p.turn("LowerJaw",pitch=12*peep)
    p.pout=.71*guard*(1-peep);p.lid=.95*duck;p.cheek=.63*peep
    p.tail(((6,0),(19,-.30),(30,.68),(49,-.81),(63,0),(81,-.55),(97,.90),(112,-.43),(151,.29),(181,0)),yaw=23)


@routine("Life_Hello","Wave hello","Quiet",True,162)
def hello(p):
    # The first wave already clears his cheek. He checks for a reply, then waves with both paws.
    hello=p.keys((3,.10),(13,1),(42,1),(55,.35),(65,0),(78,0),(91,1),(126,1),(146,0))
    fan=p.keys((12,0),(18,1),(26,-1),(34,.86),(43,-.60),(54,0),(86,0),(95,.86),(104,-.91),(113,1),(124,-.64),(136,0))
    listen=p.keys((45,0),(58,.83),(65,1),(76,1),(88,0))
    second=p.keys((77,0),(93,.80),(100,1),(127,.94),(141,0))
    p.weight(-.035*hello+.026*listen)
    p.turn("Belly",yaw=-13*hello,roll=-10*hello+5*fan,pitch=7*listen)
    p.look(-24*hello-13*listen,13*listen-6*fan,-13*hello+9*listen)
    p.pose_to("Shoulder.R",11,-99,-10,hello)
    p.turn("Shoulder.R",roll=-13*fan,pitch=17*fan)
    p.turn("Wrist.R",roll=-21*fan,pitch=18*fan)
    p.pose_to("Shoulder.L",-15,78,-14,second);p.turn("Wrist.L",pitch=-17*fan*second)
    p.turn("LowerJaw",pitch=23*hello+8*second);p.cheek=.84*hello
    p.lid=p.keys((51,0),(58,.77),(64,0),(129,0),(140,.80),(150,0))
    p.tail(((8,0),(22,1),(35,-.65),(49,.55),(65,0),(89,.68),(105,-.80),(119,.67),(145,0)),yaw=20)


@routine("Life_Yawn","Swallow a yawn","Quiet",True,200)
def yawn(p):
    # A paw politely suppresses the first yawn. The second creeps out around it.
    resist=p.keys((3,.07),(13,.79),(22,1),(32,.92),(48,.32),(58,0))
    cover=p.keys((13,0),(31,.93),(44,1),(58,0),(73,0),(92,.54),(107,1),(131,.84),(146,0))
    yawn=p.keys((63,0),(79,.13),(94,.66),(108,1),(123,.97),(139,.57),(152,0))
    slump=p.keys((132,0),(150,.85),(161,1),(179,.76),(192,0))
    smack=p.keys((156,0),(164,.56),(169,0),(177,.32),(184,0))
    p.weight(.030*yawn);p.turn("Belly",pitch=7*resist-13*yawn+12*slump,roll=6*yawn)
    p.look(-14*resist,11*yawn-7*slump,9*resist-22*yawn+17*slump)
    p.look(0,0,-13*resist)
    p.turn("LowerJaw",pitch=37*resist+46*yawn+18*smack)
    p.pout=.84*resist+.56*smack
    p.reach("R","LowerJaw",(-.255,.017,.19),.82*cover)
    p.turn("Shoulder.L",roll=30*yawn);p.turn("Wrist.L",pitch=-17*yawn)
    p.tail(((75,0),(108,-1),(136,-.58),(159,.32),(186,0)),pitch=22)
    p.lid=max(.93*resist,.99*yawn,.90*slump)


@routine("Life_Hiccups","Hold his breath. Hic!","Quiet",True,184)
def hiccups(p):
    small=p.keys((9,0),(15,-.15),(21,.49),(30,-.14),(39,0),(46,-.12),(53,.68),(65,0))
    hold=p.keys((58,0),(74,.83),(85,1),(119,1),(132,.94),(139,0))
    flight=p.keys((131,0),(139,-.16),(146,.91),(149,1),(155,.65),(162,0))
    land=p.keys((153,0),(163,1),(170,-.22),(180,0))
    free=p.keys((139,0),(148,.60),(153,1),(162,.78),(172,0))
    p.bounce(.104*small+.177*flight);p.crouch(.023*max(0,land))
    p.turn("Belly",pitch=-11*small+5*hold-10*flight+8*land,roll=5*small)
    p.look(-18*hold,9*small-6*free,-19*small+9*hold-18*flight+10*land)
    p.turn("LowerJaw",pitch=33*max(0,small)+33*max(0,flight))
    for side,sign in (("L",1),("R",-1)):
        p.turn("Shoulder."+side,roll=sign*(27*small+34*free))
        p.turn("Wrist."+side,pitch=19*free)
        p.move("Hip."+side,y=(.033 if side=="R" else .019)*free)
        p.turn("Hip."+side,pitch=-(18 if side=="R" else 10)*free)
    p.tail(((17,0),(30,.52),(39,0),(51,0),(62,.77),(74,0),(143,0),(156,1),(171,-.31),(181,0)),pitch=19)
    p.cheek=.98*hold;p.pout=.86*hold
    p.lid=p.keys((16,0),(21,.88),(29,0),(48,0),(54,1),(62,0),(84,.34),(118,.36),(134,0),(158,0),(164,.92),(171,0))


@routine("Life_ChinRest","Fall asleep reading","Quiet",True,209)
def chin(p):
    cradle=p.keys((12,.07),(37,.86),(48,1),(133,1),(153,.73),(180,.89),(195,.59))
    droop=p.keys((54,0),(67,.36),(74,.06),(89,.59),(98,.14),(115,.74),(127,1),(134,1),(141,-.22),(154,0))
    caught=p.keys((132,0),(141,1),(155,.96),(169,.28),(182,0))
    nest=p.keys((157,0),(173,.80),(188,1),(202,0))
    p.weight(-.032*cradle);p.turn("Belly",pitch=5*cradle+2.5*droop,roll=-6*cradle-5*nest)
    p.look(-21*caught,11*cradle-7*caught+8*nest,5*cradle+6.5*droop-14*caught+5*nest)
    book=p.keys((2,.24),(13,1),(190,1),(204,.34))
    scan=p.keys((10,0),(19,-.77),(32,.73),(38,-.72),(48,.53),(59,-.60),(73,.36),(85,0))
    turn_page=p.keys((70,0),(80,.65),(89,1),(99,-.18),(108,0))
    p.look(9*scan,-2*turn_page,5*book)
    # Both forearms curl forwards around a book resting against his belly.
    # He keeps the near board in his palm and flicks a page with the far wrist.
    for side,sign in (("R",-1),("L",1)):
        lift=turn_page if side=="L" else 0
        p.reach(side,"Belly",(sign*(.253-.018*lift),.265+.012*lift+.017*caught,
                               .463+.015*lift),book,max_extension=.056)
        p.turn("Wrist."+side,roll=sign*(6*book+7*lift),pitch=-5*book)
    p.tail(((45,0),(62,.51),(86,-.24),(120,0),(142,.60),(163,0)),yaw=17)
    p.lid=max((.38*cradle+.59*max(0,droop))*(1-caught),.95*nest);p.pout=.66*caught


# Reading: an activity he sticks with for up to a minute. One
# reading pose meets every seam, the picture book from Life_ChinRest against his belly, so any piece
# follows the start or another piece. `arms`, `body` and `head` blend each part from his seated
# rest (0) into the reading pose (1); the rest is this piece's acting on top, zero at its seams.
READ_LID=.15


def read_pose(p,arms=1.,body=1.,head=1.,lean=0.,sway=0.,look=(0,0,0),lift=0.,close=0.,lid=0.,tail=None,breaths=0):
    # Motion pass: he breathes through every piece in whole cycles, so the breath is zero at each seam
    # and still rising as the next piece takes it up.
    breath=math.sin(2*math.pi*breaths*p.t)*body
    p.weight(-.032*body)
    p.turn("Belly",pitch=5*body+lean+.9*breath,roll=-6*body+sway)
    p.look(look[0],11*head+look[1],10*head+look[2]-.6*breath)
    # The near paw keeps the board in its palm; the far wrist flicks the pages. `close` brings the
    # paws together, which folds the book shut on its hinge.
    for side,sign in (("R",-1),("L",1)):
        l=lift if side=="L" else 0
        p.reach(side,"Belly",(sign*(.253-.018*l-.11*close),.265+.012*l,.463+.015*l),arms,max_extension=.056)
        p.turn("Wrist."+side,roll=sign*(6*arms+7*l),pitch=-5*arms)
    if tail: p.tail(tail[0],yaw=tail[1])
    p.lid=min(1.,max(0.,READ_LID*head+lid))


@routine("Calm_Read_Start","Open his book","Activity",True,150)
def read_start(p):
    # He perks up, the book arrives between his paws, he settles in with a little wriggle and a
    # contented blink.
    perk=p.keys((12,.7),(22,1),(32,.9),(58,0))
    settle=p.keys((96,-2.5),(116,1.1),(132,-.3),(144,0))
    blink=p.keys((118,0),(124,1),(134,0))
    read_pose(p,p.ramp(24/150,72/150),p.ramp(22/150,102/150),p.ramp(46/150,112/150),
              lean=-3*perk,sway=settle,look=(-2*perk,0,-6*perk),lid=.6*blink,
              tail=(((40,.2),(70,.5),(110,-.35),(140,0)),10),breaths=1)


@routine("Calm_Read_Scan","Read a page","Activity",True,360)
def read_scan(p):
    # Four lines, left to right with a quick return (a small lift of the snout), a little lower each
    # time; breathing, one blink.
    eyes=p.keys((8,-4),(78,4),(90,-4),(160,4),(172,-4),(242,4),(254,-4),(324,4),(340,0))
    down=p.keys((78,1),(160,2),(242,3),(324,4),(345,1))
    back=p.keys((78,0),(84,1),(92,0),(160,0),(166,1),(174,0),(242,0),(248,1),(256,0))
    blink=p.keys((196,0),(201,1),(207,0))
    read_pose(p,look=(eyes,0,down-1.2*back),lid=.8*blink,tail=(((60,.3),(200,-.3),(330,0)),8),breaths=2)


@routine("Calm_Read_Ponder","Think it over","Activity",True,360)
def read_ponder(p):
    # He looks up over the book (his nod first, the turn following), eyes wide; his gaze drifts while
    # he mulls it over, a tilt, a pursed mouth and two small nods, then he goes back to the page.
    up=p.keys((40,.7),(62,1),(250,1),(284,.35),(320,0))
    turn=p.keys((58,1),(240,1),(300,0))
    drift=p.keys((70,0),(105,1),(140,.2),(190,1.1),(228,.3),(262,0))
    hmm=p.keys((118,0),(146,1),(204,1),(232,0))
    nods=p.keys((158,0),(166,1),(174,0),(182,.8),(190,0))
    read_pose(p,lean=-2*up,look=(-10*turn+4*hmm+3*drift,-8*up-6*hmm-2*drift,-18*up+2*nods),lid=-READ_LID*up,
              tail=(((80,.5),(170,-.4),(260,.3),(330,0)),10),breaths=2)
    p.pout=.35*hmm


@routine("Calm_Read_Page","Turn the page","Activity",True,180)
def read_page(p):
    # Life_ChinRest's page flick by the far wrist; his eyes follow it and dip to the new page's top.
    lift=p.keys((30,0),(40,.65),(49,1),(59,-.18),(68,0))
    follow=p.keys((35,0),(55,1),(80,0))
    settle=p.keys((62,0),(78,1),(100,0))
    eyes=p.keys((90,-4),(150,3),(170,0))
    read_pose(p,lift=lift,look=(7*follow+eyes,-2*lift,2*settle),breaths=1)


@routine("Calm_Read_Chuckle","Chuckle at the book","Activity",True,180)
def read_chuckle(p):
    # Something funny: snout up, eyes squeezed, his belly shakes with it, each shake smaller.
    laugh=p.keys((30,0),(46,1),(120,1),(150,0))
    shake=p.keys((40,0),(50,1),(60,-.5),(70,.8),(80,-.35),(90,.55),(100,-.2),(112,0))
    read_pose(p,lean=2.5*shake-1.5*laugh,look=(0,4*laugh,-8*laugh+2*shake),lid=.35*laugh,
              tail=(((40,.6),(80,-.6),(120,.5),(160,0)),12),breaths=1)
    p.cheek=.6*laugh
    p.turn("LowerJaw",pitch=8*laugh)


@routine("Calm_Read_Nod","Nod off and catch himself","Activity",True,240)
def read_nod(p):
    # His head sinks and his lids fall; a jolt brings him back, eyes wide; he shakes it off with a
    # little wobble, blinks and reads on.
    droop=p.keys((24,.15),(70,.45),(112,1),(128,1.15),(136,0))
    catch=p.keys((128,0),(136,1),(160,.6),(200,0))
    shake=p.keys((148,0),(156,1),(165,-.8),(174,.45),(183,-.2),(192,0))
    blink=p.keys((196,0),(201,1),(207,0))
    read_pose(p,lean=2.5*droop-1.5*catch,look=(4*shake,3*droop,8*droop-9*catch),
              lid=.6*droop-READ_LID*catch+.8*blink,breaths=1)


@routine("Calm_Read_Finish","Close his book","Activity",True,120)
def read_finish(p):
    # The paws come together and fold the book half shut (further, its cover swings into his
    # belly); it goes as they lower; he lets out a breath and settles back.
    sigh=p.keys((56,0),(78,-1.4),(102,.4),(116,0))
    read_pose(p,1-p.ramp(44/120,96/120),1-p.ramp(40/120,110/120),1-p.ramp(20/120,90/120),
              lean=sigh,close=.45*p.ramp(10/120,36/120),tail=(((60,.3),(100,0)),8))


@routine("Life_BellyPat","Play a belly solo","Quiet",True,176)
def belly_pat(p):
    # Alternating pads play a short phrase. He stops and listens; his belly answers once.
    right=p.keys((12,-.36),(24,1),(33,-.39),(47,1),(57,-.26),(69,.97),(80,0))
    left=p.keys((19,-.38),(35,1),(45,-.35),(58,1),(69,-.32),(78,1),(93,0))
    listen=p.keys((83,0),(96,.84),(105,1),(127,1),(138,0))
    rumble=p.keys((123,0),(129,.55),(136,-.32),(143,.15),(151,0))
    grin=p.keys((138,0),(150,1),(161,.96),(171,0))
    p.weight(.022*(right-left));p.turn("Belly",roll=4*(right-left),pitch=6*listen+5*rumble)
    p.look(-11*right+9*left-13*listen,15*listen-6*grin,11*max(right,left,0)+13*listen-11*grin)
    # Different hands prepare the next stroke in the air; the sticks of this drum kit are his wrists.
    right_up=p.keys((12,.85),(15,.90),(24,0),(35,.83),(47,0),(56,.79),(69,0),(85,.74),(112,.66),(131,.64),(145,.88),(165,0))
    left_up=p.keys((21,.82),(25,.88),(35,0),(45,.78),(58,0),(69,.66),(78,0),(96,.53),(124,.61),(143,.80),(160,0))
    for side,sign,tap,up in (("R",-1,right,right_up),("L",1,left,left_up)):
        p.pose_to("Shoulder."+side,-sign*12,sign*67,-8,up)
        contact=max(0,tap)
        p.reach(side,"Belly",(sign*.23,.24,.22),.98*contact)
        p.move("Shoulder."+side,x=-sign*.012*contact,y=-.008*contact)
        p.turn("Wrist."+side,pitch=16*contact-21*up)
    p.turn("LowerJaw",pitch=20*grin)
    p.pout=.55*listen;p.cheek=.78*grin;p.lid=.72*grin
    p.tail(((81,0),(101,.57),(121,.59),(133,-.48),(148,.20),(161,0)),pitch=18)


@routine("Life_ScentCheck","Sniff a daisy","Explore",False,169)
def scent_check(p):
    offer=p.keys((3,.11),(12,.94),(23,1),(124,1),(149,.86),(165,0))
    inhale=p.keys((9,0),(19,.80),(25,.97),(36,.20),(44,.22),(54,1),(63,.93),(78,.34),(90,0))
    dust=p.keys((80,0),(88,-.31),(97,1),(104,.70),(118,0))
    watch=p.keys((101,0),(115,.79),(125,1),(140,.98),(154,0))
    # Lift the blossom under the snout, sniff twice, then blow a petal across his desk.
    p.weight(-.030*offer+.020*watch)
    p.turn("Belly",yaw=-11*offer,pitch=4*inhale-8*watch,roll=-7*offer)
    p.look(-24*offer-9*inhale+28*watch,-8*inhale+7*watch,6*inhale-16*watch+9*dust)
    p.pose_to("Shoulder.R",12,-26,-11,offer)
    p.turn("Wrist.R",roll=23*inhale-19*watch,pitch=-17*offer)
    p.pose_to("Shoulder.L",-11,33,-6,.62*inhale)
    p.turn("LowerJaw",pitch=6*inhale+19*max(0,dust)+16*watch)
    p.cheek=.87*inhale;p.lid=.88*inhale;p.pout=.93*max(0,dust)
    p.tail(((12,0),(26,.65),(51,-.37),(78,.55),(98,-.72),(124,.43),(153,0)),yaw=15)


def perform(rig,name,f,nodes,lookup,bind,soles,travel=None):
    meta,end,act=CATALOG[name]
    p=Pose(rig,nodes,lookup,bind,soles,meta["seated"],f,end)
    act(p)
    if travel is not None: travel.append(round(p.travel,6))
    return p.rot,p.loc,(0,min(1,p.cheek),min(1,p.lid),min(1,p.pout))


# Times are deliberate looks at an object or a change of thought. The near eye
# can get there first or stay raised while the far brow returns to neutral.
EYE_BEATS = {
    "Life_PawWash": ((12,23,36,47,.85,.44),(119,130,141,153,.72,.30)),
    "Life_SnoutWipe": ((3,11,21,32,.88,.45),(86,97,111,119,.86,.27),(145,151,156,166,.90,.38),),
    "Life_CheekScratch": ((1,9,16,24,.93,.36),(113,121,147,157,1,.36),),
    "Life_DustOff": ((4,13,23,37,.79,.34),(104,113,130,140,1,.53)),
    "Life_ToeCheck": ((5,18,34,47,.80,.49),(111,118,130,141,1,.14),),
    "Life_Squats": ((121,130,137,147,.96,.30),),
    "Life_TippyToes": ((11,29,60,78,.88,.64),(119,134,153,167,1,.34),),
    "Life_ArmCircles": ((96,105,123,132,.99,.87),),
    "Life_LongStretch": ((57,68,76,88,.78,.26),(132,143,151,161,.86,.53)),
    "Life_Flamingo": ((76,90,103,119,1,1),(119,130,143,153,.92,.28)),
    "Life_Patrol": ((55,67,86,96,.86,.68),(99,111,127,138,1,.28),),
    "Life_Tiptoe": ((55,65,91,103,1,1),),
    "Life_Backpedal": ((62,78,90,97,1,1),(132,142,149,156,.91,.25)),
    "Life_TailChase": ((7,17,41,56,1,.56),(165,177,192,202,1,.30)),
    "Life_FloorDetective": ((2,14,48,64,1,.66),(111,119,144,153,.96,.36)),
    "Life_WallBall": ((105,116,128,134,1,1),(137,146,157,166,1,.21),),
    "Life_SkyToss": ((45,54,60,69,.82,.59),(92,100,107,117,1,1),),
    "Life_Dribble": ((14,25,37,44,.53,.42),(115,122,134,144,1,.22),),
    "Life_NoseBalance": ((36,45,57,65,.66,.48),(73,84,104,114,.97,.45),(130,137,143,152,.72,.26),),
    "Life_ShadowBox": ((8,18,42,50,1,.55),(120,134,153,168,.85,.33)),
    "Life_Hello": ((44,55,72,83,1,.28),(80,88,103,114,.81,.62)),
    "Life_Yawn": ((16,27,41,54,.70,.27),(52,59,65,75,.74,.38),),
    "Life_Hiccups": ((12,19,25,36,.86,.77),(93,108,130,139,.98,.30),(142,148,155,163,1,1),),
    "Life_ChinRest": ((3,10,26,34,.81,.49),(128,139,149,162,1,.72)),
    "Life_BellyPat": ((85,99,119,128,.78,.28),(126,134,142,151,1,.86),),
    "Life_ScentCheck": ((1,8,15,23,.82,.39),(91,99,111,118,.96,.78),(116,126,140,151,.84,.35)),
}


# The sign clips register themselves into CATALOG.
import sign_acting  # noqa: E402,F401
