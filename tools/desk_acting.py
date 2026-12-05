"""Acting beats for the desk states. Frame numbers are authored at 60 Hz."""
import math
import idle_life
from idle_timing import beats

LENGTH = {"Desk_Idle": 210, "Nudge_Tap": 112, "Nudge_Wave": 130, "Nudge_Fuss": 147,
          "Reply_Hop": 124, "New_Chat": 155, "Sleep_Down": 90, "Sleep_Back": 180, "Sleep_Up": 60,
          "Desk_Peer": 137, "Pat_Lean": 141, "Held_Yield": 63, "Held_Breathe": 177,
          "Held_Paw_L": 183, "Held_Paw_R": 183, "Held_Tail": 183, "Desk_Recover": 89}
RELEASE_FROM={"Release_Quick":"Desk_Idle","Release_Body":"Held_Yield","Release_Left":"Held_Paw_L",
              "Release_Right":"Held_Paw_R","Release_Tail":"Held_Tail"}
LENGTH.update({name:28 for name in RELEASE_FROM})
LENGTH.update({name:len(beats(name,take[1]))-1 for name,take in idle_life.CATALOG.items()})


def sleep_pose(rig, name, frame, nodes, lookup, rot, loc):
    """Lay the long axis across the desk and keep the breastbone facing upward."""
    end = LENGTH[name]
    if name == "Sleep_Down":
        lay = rig.curve([(0,0),(12,.02),(23,.09),(45,.56),(67,.96),(79,1),(end,1)], frame, 1)
        loose = rig.curve([(0,0),(20,0),(48,.27),(65,.78),(81,1),(end,1)], frame, 1)
    elif name == "Sleep_Up":
        lay = rig.curve([(0,1),(9,1),(22,.84),(42,.12),(end,0)], frame, 1)
        loose = rig.curve([(0,1),(6,1),(19,.66),(40,.03),(end,0)], frame, 1)
    else:
        lay = loose = 1.

    def turn(bone, destination, amount):
        joint = lookup[bone]
        start = rot.get(joint, nodes[joint]["rotation"])
        if sum(a*b for a,b in zip(start,destination)) < 0:
            destination = [-v for v in destination]
        mixed = rig.mix(start, destination, amount)
        rot[joint] = rig.scale(mixed, 1/math.hypot(*mixed))

    def move(bone, offset, amount):
        joint = lookup[bone]
        loc[joint] = rig.add(loc.get(joint, nodes[joint]["translation"]),rig.scale(offset,amount))

    root = lookup["Hips"]
    # The direction is perpendicular to the viewing azimuth. No axial roll in bed.
    turn_in = 1-(1-lay)**2
    rot[root] = rig.euler(-130.6*turn_in, 0, -90*lay)
    centre = rig.rotate(rot[root], (0,.32,0))
    loc[root] = rig.add(loc[root], (-.84*centre[0],0,-.84*centre[2]))
    turn("Belly", rig.euler(pitch=-3), lay)
    turn("Head", rig.euler(yaw=19, pitch=-36), lay)
    move("Head", (0,.012,-.078), lay)
    # Sweep the tail across the desk in world space as the pelvis rolls over it.
    sweep = rig.euler(yaw=145*rig.ramp(0,.90,lay),pitch=-8-12*lay)
    turn("Tail", rig.multiply(rig.quat(0,90*lay),sweep), rig.ramp(0,.23,lay))
    turn("TailTip", rig.euler(yaw=-16,pitch=8), loose)
    for side, sign in (("L",1),("R",-1)):
        near = side == "L"
        shoulder, wrist, hip = ("Shoulder."+side, "Wrist."+side, "Hip."+side)
        # Draped down the flank, with softer wrists and toes turned away from the belly.
        arm = rig.euler(-sign*(17 if near else 10),-sign*(49 if near else 43),3)
        turn(shoulder, arm, loose)
        move(shoulder, (sign*.064,-.058,-.248), loose)
        # Turn the entire palm face down. The splayed fingertips point along the desk.
        palm = rig.multiply(rig.quat(2,sign*16),rig.multiply(rig.quat(0,84),rig.quat(1,-sign*90)))
        x,y,z,w = arm
        turn(wrist, rig.multiply((-x,-y,-z,w),palm), loose)
        move(wrist, (sign*.010,-.008,-.025), loose)
        # Rest on the side of the heel with the toes turned out.
        heel = rig.multiply(rig.quat(2,-sign*(35 if near else 27)),
                            rig.multiply(rig.quat(0,32),rig.quat(1,sign*(76 if near else 68))))
        turn(hip, heel, loose)
        move(hip, (sign*.037,-.108,-.184), loose)

    return min(1,lay*1.65), .16*lay


def perform(rig, name, frame, nodes, lookup, bind, soles,travel=None):
    end = LENGTH[name]
    if name in idle_life.CATALOG:
        return idle_life.perform(rig,name,beats(name,idle_life.CATALOG[name][1])[frame],nodes,lookup,bind,soles,travel)
    if name in RELEASE_FROM:
        source=RELEASE_FROM[name]
        old=perform(rig,source,0 if source=="Desk_Idle" else 62,nodes,lookup,bind,soles)
        reach=perform(rig,"Desk_Recover",min(10,frame*10/27),nodes,lookup,bind,soles)
        rot,loc={},{}
        # Right the chest first. The released wrist and tail tip catch up on the way down.
        for joint in set(old[0])|set(reach[0])|set(old[1])|set(reach[1]):
            bone=nodes[joint]["name"]
            delay=5 if bone.startswith(("Wrist","TailTip")) else 2 if bone.startswith(("Shoulder","Head")) else 0
            blend=rig.ramp(delay,26,frame)
            a=old[0].get(joint,nodes[joint]["rotation"]);b=reach[0].get(joint,nodes[joint]["rotation"])
            if sum(x*y for x,y in zip(a,b))<0: b=[-v for v in b]
            q=rig.mix(a,b,blend);rot[joint]=rig.scale(q,1/math.hypot(*q))
            loc[joint]=rig.mix(old[1].get(joint,nodes[joint]["translation"]),reach[1].get(joint,nodes[joint]["translation"]),blend)
        return rot,loc,rig.mix(old[2],reach[2],rig.ramp(3,24,frame))
    u = frame/end
    w = 2*math.pi*u
    def curve(keys):
        return rig.curve(keys, frame, 1)
    def pulse(a,b,c,d):
        return rig.ramp(a,b,frame)*(1-rig.ramp(c,d,frame))
    def angle(bone, yaw=0, roll=0, pitch=0):
        i=lookup[bone]
        rot[i]=rig.multiply(rot.get(i,nodes[i]["rotation"]),rig.euler(yaw,roll,pitch))
    def upright():
        return rig.full_body(dict(name="Desk_Neutral",frames=end),frame,nodes,lookup,bind,soles,{})
    rot,loc=upright()
    lid=cheek=pout=0.
    if name in ("Desk_Idle","Desk_Peer","Pat_Lean","Desk_Recover") or name.startswith(("Sleep_","Held_")):
        # Match the workshop's seated endpoint. Both soles and the seat stay down.
        rot,loc=rig.full_body(dict(name="Seated_Belly_Pat",frames=120),0,nodes,lookup,bind,soles,{})
    if name=="Desk_Idle":
        breath=(1-math.cos(w))/2
        angle("Belly",pitch=-2.7*breath)
        angle("Head",yaw=3.6*math.sin(w)**3,roll=1.6*math.sin(w)**3,pitch=-2.5*breath)
        angle("Tail",yaw=8*math.sin(w)**3)
        angle("TailTip",yaw=10*math.sin(w-.12)**3)
        for side,sign in [("L",1),("R",-1)]:
            angle("Shoulder."+side,roll=sign*2.5*breath)
        lid=pulse(128,133,135,143)
    elif name=="Desk_Peer":
        # Notice, crane for a closer look, then cock the head on the held beat.
        look=pulse(4,17,103,133); crane=pulse(13,35,80,108)
        double_take=pulse(65,81,98,123)
        angle("Head",yaw=-22*look+14*double_take,roll=14*crane-10*double_take,pitch=-11*look)
        angle("Belly",roll=5*crane,pitch=4*crane)
        angle("LowerJaw",pitch=9*pulse(28,39,51,64))
        angle("TailTip",yaw=19*pulse(34,49,62,85))
        lid=.95*pulse(0,4,5,11)
    elif name=="Pat_Lean":
        lean=pulse(4,22,100,137); nuzzle=pulse(20,35,40,55)+.8*pulse(46,57,67,84)
        exhale=pulse(70,87,98,115)
        angle("Head",yaw=-12*lean,roll=18*lean+5*nuzzle,pitch=-15*lean-5*nuzzle+6*exhale)
        angle("Belly",roll=6*lean);angle("Shoulder.R",roll=-22*nuzzle)
        angle("Wrist.R",pitch=-18*nuzzle);angle("Tail",yaw=18*nuzzle)
        angle("TailTip",yaw=15*pulse(34,48,66,94)-11*pulse(84,101,107,130))
        lid=.97*lean;cheek=.7*lean
    elif name=="Desk_Recover":
        # Hands reach on the way down. The head keeps travelling after the heels meet the desk.
        reach=curve([(0,.22),(12,.95),(16,1),(26,.85),(45,.98),(55,.68),(70,0),(end,0)])
        weight=curve([(0,0),(16,.14),(23,1),(30,.92),(39,.9),(51,.49),(61,-.13),(73,.045),(84,0),(end,0)])
        nod=curve([(0,-9),(16,-4),(25,26),(31,22),(39,23),(51,-12),(62,-17),(74,4),(86,0),(end,0)])
        angle("Hips",pitch=18*weight);angle("Belly",roll=4*weight,pitch=24*weight)
        angle("Head",yaw=-8*weight,roll=-6*weight,pitch=nod)
        angle("LowerJaw",pitch=15*pulse(0,9,16,21)+10*pulse(43,52,58,71))
        angle("Tail",yaw=-15*weight,pitch=-23*weight)
        angle("TailTip",pitch=-18*pulse(18,30,40,64))
        for side,sign in (("L",1),("R",-1)):
            arm=lookup["Shoulder."+side]
            angle("Shoulder."+side,roll=-sign*(35*reach+12*weight),pitch=10*weight)
            loc[arm]=rig.add(loc.get(arm,nodes[arm]["translation"]),(sign*.046*reach,-.056*reach,.073*reach))
            angle("Wrist."+side,pitch=25*reach-16*weight)
            angle("Hip."+side,pitch=-(11+sign*3)*weight)
        lid=.98*pulse(15,20,32,43)+.8*pulse(64,68,70,77)
        cheek=.67*max(0,weight)
    elif name.startswith("Held_"):
        # Start in the desk pose, brace once, let both hind feet unroll, then hang.
        supported=name in ("Held_Paw_L","Held_Paw_R","Held_Tail")
        entering=name=="Held_Yield" or (supported and frame<63)
        if supported and not entering:
            frame-=63
            w=math.tau*frame/(end-63)
        relax=rig.ramp(10,53,frame) if entering else 1.
        brace=pulse(0,7,12,28) if entering else 0.
        toes=pulse(7,13,19,34) if entering else 0.
        breath=0 if entering else .5-.5*math.cos(w)
        peek=0 if entering else pulse(42,66,85,119 if supported else 122)
        def shift(bone,v):
            j=lookup[bone];loc[j]=rig.add(loc.get(j,nodes[j]["translation"]),v)
        angle("Head",yaw=-7*relax-12*peek,roll=6*relax+5*peek,pitch=-12*brace+9*relax-4*breath-8*peek)
        angle("Belly",pitch=-6*relax-2.4*breath)
        angle("LowerJaw",pitch=25*brace+3*breath)
        angle("Tail",yaw=12*brace-13*relax,pitch=17*relax)
        angle("TailTip",yaw=18*toes-9*relax+9*breath,pitch=16*relax)
        if name=="Held_Tail":
            angle("Hips",yaw=52*relax)
            angle("Tail",yaw=-18*relax,pitch=-24*relax)
            angle("TailTip",pitch=-12*relax)
        for side,sign in (("L",1),("R",-1)):
            angle("Shoulder."+side,roll=sign*31*brace)
            shoulder=lookup["Shoulder."+side]
            supporting=name=="Held_Paw_"+side
            loose=(rig.euler(yaw=-sign*65,roll=sign*20,pitch=-8) if supporting
                   else rig.euler(yaw=-sign*23,roll=-sign*(57+sign*6),pitch=9))
            start=rot[shoulder]
            if sum(a*b for a,b in zip(start,loose))<0: loose=[-v for v in loose]
            blend=rig.mix(start,loose,relax)
            rot[shoulder]=rig.scale(blend,1/math.hypot(*blend))
            angle("Wrist."+side,roll=-sign*15*relax,pitch=28*relax-17*toes+sign*4*breath)
            shift("Shoulder."+side,(sign*.034*relax,-.055*relax,.012*relax))
            if supporting:
                shift("Shoulder."+side,(sign*.055*relax,.085*relax,.058*relax))
                angle("Wrist."+side,roll=sign*29*relax,pitch=-33*relax)
            angle("Hip."+side,pitch=(23+sign*5)*relax-sign*15*toes)
            shift("Hip."+side,(sign*.012*relax,-(.095+sign*.018)*relax,-.035*relax))
        lid=(.87*pulse(16,22,30,43) if entering else .96*pulse(23,28,31,39)+.9*pulse(130,135,137,146))
        cheek=.28*relax+.15*breath
    elif name.startswith("Sleep_"):
        lid,cheek = sleep_pose(rig,name,frame,nodes,lookup,rot,loc)
    elif name.startswith("Nudge"):
        if name=="Nudge_Tap":
            a=pulse(3,16,26,40); b=pulse(29,37,42,53)
            angle("Head",yaw=-16*a,roll=12*a,pitch=-9*a)
            angle("Shoulder.R",roll=-29*a-14*b);angle("Wrist.R",pitch=-19*a+10*b)
            angle("Tail",yaw=11*a);lid=.55*pulse(44,48,51,58)
            # After the knock, cock his head and listen for the answer.
            listen=pulse(38,57,86,109)
            angle("Head",yaw=-17*listen,roll=-15*listen,pitch=-5*listen)
            angle("Belly",roll=-3*listen);angle("TailTip",yaw=13*pulse(54,73,81,104))
        elif name=="Nudge_Wave":
            a=pulse(0,17,55,73); flick=math.sin((frame-12)*.39)*a
            angle("Belly",roll=7*a);angle("Head",yaw=-18*a,roll=-11*a,pitch=-13*a)
            angle("Shoulder.R",yaw=-21*a,roll=-84*a-14*flick);angle("Wrist.R",roll=-37*flick)
            i=lookup["Shoulder.R"];loc[i]=rig.add(loc[i],(-.025*a,.066*a,.014*a))
            angle("Hips",roll=-7*a)
            angle("Hip.L",pitch=-21*a)
            angle("Shoulder.L",roll=16*a);angle("LowerJaw",pitch=21*a);cheek=.28*a
            # The fast wave resolves into one paw held high.
            raised=pulse(52,70,100,126)
            angle("Shoulder.R",roll=-68*raised);angle("Wrist.R",roll=-16*raised)
            loc[i]=rig.add(loc[i],(-.024*raised,.063*raised,.014*raised))
            angle("Head",yaw=-15*raised,roll=-8*raised,pitch=-7*raised)
            lid=.87*pulse(89,94,97,104)
        else:
            a=pulse(1,12,66,85); beat=math.sin((frame-12)*.29)*a
            # Three little stamps travel up through the chest. Hold each heel for the hit.
            bounce=0.
            for start in (15,35,55):
                t=(frame-start)/14
                if 0<t<1: bounce+=4*t*(1-t)
            i=lookup["Hips"];loc[i]=rig.add(loc[i],(.020*beat,.095*bounce,0))
            angle("Hips",roll=7*beat)
            angle("Belly",roll=9*beat,pitch=11*a-13*bounce)
            angle("Head",yaw=-13*a,roll=-11*beat,pitch=-20*a+7*beat)
            for side,sign in [("L",1),("R",-1)]:
                angle("Shoulder."+side,roll=sign*(57*a+sign*27*beat))
                angle("Hip."+side,pitch=(-18-12*sign*beat)*bounce)
                angle("Wrist."+side,pitch=sign*23*beat)
            angle("LowerJaw",pitch=(32+13*math.sin(frame*.34))*a)
            angle("Tail",yaw=21*beat);pout=.78*a
            # Plant both feet, puff up and stare after the last stamp.
            glare=pulse(68,85,116,143)
            angle("Head",pitch=9*glare);angle("Belly",pitch=-5*glare)
            for side,sign in (("L",1),("R",-1)):
                angle("Shoulder."+side,roll=sign*24*glare,pitch=8*glare)
            pout=max(pout,.78*glare);lid=.32*glare
    else:
        launches=[(15,39,.107)] if name=="Reply_Hop" else [(13,35,.082),(43,71,.137)]
        feet=0.
        for start,land,height in launches:
            t=(frame-start)/(land-start)
            if 0<t<1: feet+=4*t*(1-t)*height
        gather=sum(pulse(i-11,i-5,i-3,i+3) for i,_,_ in launches)
        yield_=sum(pulse(j-2,j+3,j+5,j+13) for _,j,_ in launches)
        lift=feet/.137
        i=lookup["Hips"];loc[i]=rig.add(loc[i],(0,feet,0))
        angle("Belly",pitch=10*gather-9*lift+7*yield_)
        angle("Head",roll=7*lift,pitch=-12*lift)
        for side,sign in [("L",1),("R",-1)]:
            angle("Shoulder."+side,roll=sign*(44*lift-8*gather))
            angle("Hip."+side,pitch=-(17+sign*6)*lift)
        angle("LowerJaw",pitch=21*lift);angle("Tail",yaw=19*lift)
        lid=.88*min(1,yield_);cheek=.55*lift
        if name=="Reply_Hop":
            # Land, throw one fist in the air and glance up at it.
            proud=pulse(48,64,92,120)
            angle("Shoulder.R",roll=-67*proud);angle("Wrist.R",roll=-12*proud)
            shoulder=lookup["Shoulder.R"]
            loc[shoulder]=rig.add(loc[shoulder],(-.032*proud,.074*proud,.022*proud))
            angle("Head",yaw=-13*proud,roll=-8*proud,pitch=-12*proud)
            angle("LowerJaw",pitch=10*proud);cheek=max(cheek,.46*proud)
        else:
            # Present the new project with open paws, then take a quick bow.
            present=pulse(77,90,116,143);bow=pulse(111,124,128,150)
            for side,sign in (("L",1),("R",-1)):
                angle("Shoulder."+side,roll=sign*49*present,pitch=-9*present)
                angle("Wrist."+side,roll=sign*20*present)
            angle("Belly",pitch=7*bow);angle("Head",pitch=-8*present+17*bow)
            angle("LowerJaw",pitch=12*present);lid=max(lid,.90*bow)
    return rot,loc,(0,cheek,lid,pout)
