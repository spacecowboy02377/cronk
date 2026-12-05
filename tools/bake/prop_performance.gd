extends RefCounted
const Models=preload("res://prop_models.gd")
const TAKES=["Life_ChinRest","Calm_Read_Start","Calm_Read_Scan","Calm_Read_Ponder","Calm_Read_Page",
	"Calm_Read_Chuckle","Calm_Read_Nod","Calm_Read_Finish","Life_DustOff","Life_ShadowBox","Life_Squats","Life_Patrol",
	"Life_SnoutWipe","Life_ToeCheck","Life_ScentCheck","Life_Tiptoe","Life_ArmCircles",
	"Life_TippyToes","Life_FloorDetective","Life_Backpedal","Life_TailChase","Life_PawWash",
	"Life_SignWrite","Life_SignHold","Life_SignSetDown","Life_SignPoint","Life_SignMarch",
	"Life_SignDone","Life_SignPutAway"]
const SIGN_THICKNESS:=1.64 # sign_acting.BOARD_T in plate points
const SIGN_STICK_R:=1.45 # sign_acting.STICK_R in plate points: the board's back rests on it
var model:=Models.new()
var root:Node3D
var nodes:={}
var clip:String
var frames:Array
var travel:Array
const BOOK_WIDTH:=40.4
var f:float
var sample:int
var beats:Array
var book:Dictionary # the clip's picture-book timing (tools/book_takes.py), empty without a book
var camera_floor:Vector3 # world height at the plate origin, and the changes per unit of Y and Z
var fade:float

func sample_at(beat:float) -> int:
	if beats.is_empty(): return clampi(roundi(beat),0,frames.size()-1)
	var i:=clampi(beats.bsearch(beat),0,beats.size()-1)
	return i-1 if i>0 and absf(beats[i-1]-beat)<absf(beats[i]-beat) else i

func v(i:int,at:float=-1) -> Vector3:
	var row:Array=frames[sample if at<0 or at==f else sample_at(at)]
	return Vector3(row[3*i],row[3*i+1],row[3*i+2])

func t(a:int,b:int,at:float=-1) -> float:
	return clampf(float((f if at<0 else at)-a)/(b-a),0,1)

func timing(a:int,b:int,at:float=-1) -> float:
	var u:=t(a,b,at);return u*u*(3-2*u)

func hold(a:int,b:int,c:int,d:int) -> float:
	return timing(a,b)*(1-timing(c,d))

func on_floor(x:float,y:float) -> Vector3:
	return Vector3(x,y,-(camera_floor.x+camera_floor.y*y)/camera_floor.z)

func travel_at(i:float) -> float:
	return 0.0 if travel.is_empty() else 194.0*float(travel[sample if i==f else sample_at(i)])

func start(space:Node3D,name:String,anchors:Array,routine:Dictionary) -> void:
	if root: root.free()
	root=model.group(space);nodes={};clip=name;frames=anchors;travel=routine.get("travel",[]);beats=routine.get("beats",[])
	book=routine.get("book",{})
	var ivory=model.finish("f4dfb6")
	if clip.begins_with("Life_Sign"):
		nodes=model.sign_board(root)
		return
	if not book.is_empty():
		for i in 2:
			nodes[i]=model.group(root)
			model.book_half(nodes[i],-1 if i==0 else 1,BOOK_WIDTH+3.0).position.y=8.5
		nodes.turn=model.surface(root,model.finish("ffffff",.84,0,"page_right"))
		nodes.spine=model.part(root,model.cylinder,model.finish("346b69",.60))
		nodes.ribbon=model.surface(root,model.finish("ce6857"))
		return
	match clip:
		"Life_DustOff":
			nodes.broom=model.broom(root)
			for i in 4:
				var crumb:=model.oval(root,Vector3.ZERO,Vector3(3.0-.35*i,2,2.35),model.finish(["a35f37","d5954b","bf8445","e1b06b"][i]))
				crumb.rotation.z=.36*i;nodes["crumb%d"%i]=crumb
		"Life_ShadowBox","Life_Squats":
			for i in 2:
				nodes[i]=model.mitten(root,i==1) if clip=="Life_ShadowBox" else model.weight(root)
		"Life_Patrol":
			var staff:=model.group(root);nodes.staff=staff
			model.rod(staff,Vector3(0,-11,0),Vector3(0,39,0),1.45,model.finish("aa8052"))
			model.oval(staff,Vector3(0,40,0),Vector3(2.4,2.85,2.4),model.finish("d9a95c",.36,.2))
			nodes.flag=model.surface(staff,model.finish("ffffff",.8,0,"pennant"))
		"Life_SnoutWipe": nodes.cloth=model.surface(root,model.finish("ffffff",.9,0,"linen"))
		"Life_ToeCheck":
			var file:=model.group(root);nodes.file=file
			model.oval(file,Vector3.ZERO,Vector3(11.9,2.9,1.3),model.finish("c78492",.93))
			model.oval(file,Vector3(3.8,0,0.27),Vector3(8.4,2.53,1.2),model.finish("e9aea8",.86))
			for j in 5: model.rod(file,Vector3(-9+j*2.7,-1,1.0),Vector3(-7.9+j*2.7,1.05,1.18),.29,ivory)
		"Life_ScentCheck":
			nodes.stem=model.surface(root,model.finish("658650"))
			nodes.leaf=model.oval(root,Vector3.ZERO,Vector3(6,1.6,2.8),model.finish("8ca164"))
			var head:=model.group(root);nodes.flower=head
			for i in 8:
				var petal:=model.group(head);petal.rotation.z=TAU*i/8.0
				var lobe:=model.oval(petal,Vector3(0,5.6,0),Vector3(2.7,5.7,1.48),model.finish("f7dbce",.72))
				lobe.rotation.x=.22
				if i==1: nodes.depart=petal
			model.oval(head,Vector3(0,0,1.2),Vector3(3.65,3.55,2.35),model.finish("eab74c"))
			for j in 7:
				var a:=TAU*j/7.0
				model.oval(head,Vector3(2.4*cos(a),2.4*sin(a),2.75),Vector3(.58,.58,.52),model.finish("f7cb6b"))
			nodes.loose=model.oval(root,Vector3.ZERO,Vector3(2.7,5.7,1.48),model.finish("f7dbce"))
		"Life_Tiptoe": make_mouse()
		"Life_ArmCircles":
			nodes.rope=model.surface(root,model.finish("e0ad5d",.59))
			for i in 2:
				var handle:=model.group(root);nodes[i]=handle
				model.rod(handle,Vector3(0,-9,0),Vector3(0,9.5,0),1.98,model.finish("a35f48"))
				model.rod(handle,Vector3(0,8.6,0),Vector3(0,10.7,0),2.25,model.finish("d59461"))
		"Life_TippyToes":
			var seed:=model.group(root);nodes.seed=seed
			model.oval(seed,Vector3(0,-4,0),Vector3(1.65,3,1.55),model.finish("a17945"))
			model.rod(seed,Vector3(0,-3,0),Vector3(0,2,0),.64,model.finish("9c8b68"))
			for j in 13:
				var a:=TAU*j/13.0;var end:=Vector3(7*sin(a),8.6+1.6*cos(j*2.7),4.8*cos(a))
				model.rod(seed,Vector3(0,1.6,0),end,.42,model.finish("efdfba"))
				model.oval(seed,end,Vector3(.87,1.16,.85),model.finish("fbedd0"))
		"Life_FloorDetective": make_moth()
		"Life_TailChase": make_leaf()
		"Life_Backpedal":
			var gum:=model.finish("ef9bb6",.21)
			gum.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
			gum.cull_mode=BaseMaterial3D.CULL_BACK
			gum.albedo_color.a=.77
			nodes.gum=model.oval(root,Vector3.ZERO,Vector3.ONE,gum)
		"Life_PawWash":
			nodes.tongue=model.surface(root,model.finish("e68c84",.43))

func make_mouse() -> void:
	var mouse:=model.group(root);nodes.mouse=mouse
	var fur=model.finish("a397a4",.9);var pink=model.finish("dbaca6")
	nodes.body=model.oval(mouse,Vector3(1.3,6.1,0),Vector3(10,6.4,6.4),fur)
	var head:=model.group(mouse);nodes.head=head
	model.oval(head,Vector3(-6,5.5,1.3),Vector3(7,5.1,4.8),fur)
	model.oval(head,Vector3(-11,4.5,1.7),Vector3(4.5,3.0,3.1),fur)
	model.oval(head,Vector3(-15,4.7,2.1),Vector3(1.5,1.15,1.3),pink)
	for z:float in [-1.6,4.2]:
		var ear:=model.oval(head,Vector3(-5,10.5,z),Vector3(3.8,4.2,1.4),fur)
		model.oval(ear,Vector3(0,.05,.79),Vector3(.70,.71,.30),pink)
	nodes.eye=model.oval(head,Vector3(-10.2,6.7,4.7),Vector3(1.3,.80,.85),model.finish("463f45",.35))
	for x:float in [-6,5]:
		model.oval(mouse,Vector3(x,1,2.7),Vector3(2.5,1.1,1.4),pink)
	nodes.tail=model.surface(mouse,pink)

func make_moth() -> void:
	var moth:=model.group(root);nodes.moth=moth
	model.oval(moth,Vector3.ZERO,Vector3(1.5,4,1.35),model.finish("71573e"))
	for i in 2:
		var s:=2.0*i-1.0
		var wing:=model.group(moth);nodes[i]=wing
		var pts:=PackedVector3Array()
		for y in 7:
			var v_y:=y/6.0
			for x in 7:
				var u:=x/6.0 if s>0 else 1.0-x/6.0
				var span:=(2.6+7.5*sin(PI*(.1+.77*v_y)))*(1-.32*v_y)
				pts.append(Vector3(s*u*span,6.5-9*v_y+2*u*sin(PI*v_y),1.4*sin(PI*u)))
		model.sheet(model.surface(wing,model.finish("ffffff",.8,0,"wing")),pts,6,6,.45)
		model.rod(moth,Vector3(s*.6,2.5,0),Vector3(s*2.7,6,0),.36,model.finish("765e4a"))

func make_leaf() -> void:
	var leaf:=model.group(root);nodes.leaf=leaf
	var pts:=PackedVector3Array()
	for y in 11:
		var w:=y/10.0
		for x in 7:
			var u:=x/6.0;var spread:=(.15+sin(PI*w))*4.7
			pts.append(Vector3(-w*10+(2*u-1)*spread,14*w+(2*u-1)*spread*.53,2.2*sin(PI*w)-1.4*absf(2*u-1)))
	model.sheet(model.surface(leaf,model.finish("ffffff",.81,0,"leaf")),pts,6,10,.5)
	model.rod(leaf,Vector3(1.4,-2,0),Vector3(-2,3.4,1.0),.58,model.finish("916c45"))

func blossom(at:float) -> Vector3:
	var hand:=v(0,at);var nose:=v(3,at)
	var sniff:=timing(5,18,at)*(1-timing(74,92,at))
	# Keep the blossom just outside the nostril at the two loaded poses.
	var aim:=Vector2(nose.x-hand.x-3,nose.y-hand.y+3)
	var angle:=lerp_angle(1.14,aim.angle(),sniff)
	var reach:=Vector2.from_angle(angle)*44
	return Vector3(hand.x+reach.x,hand.y+reach.y,lerpf(hand.z+18,nose.z+8,sniff))

## A window from tools/book_takes.py: JSON numbers arrive as floats.
func hold_of(window:Array) -> float:
	return hold(int(window[0]),int(window[1]),int(window[2]),int(window[3]))

func pose_book(near_tip:Vector3,far_tip:Vector3) -> void:
	fade=hold_of(book.fade)
	var lean:=.46
	for tilt:Array in book.tilt: lean+=float(tilt[4])*hold_of(tilt)
	var near:=near_tip
	var far:=far_tip
	var across:=(far-near).normalized()
	var axes:=root.global_transform.basis.orthonormalized().inverse()
	var up:Vector3=axes*(Vector3.UP+Vector3.BACK*lean)
	up=(up-across*across.dot(up)).normalized()
	var outward:=across.cross(up).normalized()
	# At entry the far hand arrives after the near one has picked up the book.
	far=near+across*minf(2*BOOK_WIDTH-.4,near.distance_to(far))
	var half_distance:=near.distance_to(far)*.5
	var hinge:=(near+far)*.5+outward*sqrt(maxf(.01,BOOK_WIDTH*BOOK_WIDTH-half_distance*half_distance))
	for i in 2:
		var x:Vector3=(hinge-near if i==0 else far-hinge).normalized()
		nodes[i].transform=Transform3D(Basis(x,up,x.cross(up)),hinge)
	nodes.spine.transform=Transform3D(model.basis_y(up)*Basis.from_scale(Vector3(1.65,31.0,1.65)),hinge+up*7.9)
	var seam:Vector3=nodes[1].basis.x
	var ribbon:=PackedVector3Array()
	for j in 7:
		var u:=j/6.0
		var sway:=sin(u*2.7+f*.08)*1.5*u
		for k in 2:
			ribbon.append(hinge+seam*(12+2.6*k+sway)-up*(4.5+10*u-k*u*u*1.5)-nodes[1].basis.z*(2.8-3.6*u))
	model.sheet(nodes.ribbon,ribbon,1,6,.22)
	var page:Array=book.page if book.page is Array else []
	nodes.turn.visible=not page.is_empty() and f>float(page[0]) and f<float(page[1])
	if nodes.turn.visible:
		var phase:=timing(int(page[0]),int(page[1]))
		var points:=PackedVector3Array()
		for j in 7:
			var vj:=j/6.0
			for i in 17:
				var u:=i/16.0
				# The loose corner leads. The fold travels into the gutter as the paper lands.
				var turn:=clampf(phase+.25*sin(PI*phase)*(u-.34*vj),0,1)
				var radial:Vector3=nodes[1].basis.x.slerp(-nodes[0].basis.x,turn)
				var curl:=sin(PI*phase)*sin(PI*u)*5.2
				points.append(hinge+radial*(BOOK_WIDTH-1.6)*u+up*(22.4-28.4*vj+curl+9.0*sin(PI*phase)*u*u*(1-vj))-outward*(3.25+curl))
		model.sheet(nodes.turn,points,16,6,.25)

func pose_broom() -> void:
	fade=hold(10,17,166,174)
	# Both landmarks are fixed in the wrist. The skeleton carries the complete tool.
	var grip:=v(7);var base:=v(8)
	var ground_height:=(camera_floor.x+camera_floor.y*base.y+camera_floor.z*base.z)/Vector2(camera_floor.y,camera_floor.z).length()
	var pressure:=1-smoothstep(.15,5.5,ground_height)
	var drag:=clampf((v(8,maxf(0,f-4)).x-base.x)*.55,-4.2,5.6)*pressure
	model.plant_broom(nodes.broom,base,grip,camera_floor.z/camera_floor.y,drag,pressure)
	for i in 4:
		var first:=v(8,17)
		var x:float=first.x-13.0-i*2.15
		var floor_y:float=first.y
		var start:=x
		for stroke:Vector2 in [Vector2(17,39),Vector2(58,73),Vector2(91,105),Vector2(134,153)]:
			if f<stroke.x: break
			var tip:=v(8,minf(f,stroke.y))
			var edge:=tip.x-10.0-i*1.1
			if i==0 and stroke.x==134: x+=18
			if edge<x:
				x=edge
				floor_y=tip.y
		var escape:=t(105,126)
		if i==0 and f<134: x+=18*timing(105,126)
		var bounce:=6.0*absf(sin(escape*PI*1.7))*(1-escape) if i==0 else 0.0
		nodes["crumb%d"%i].position=on_floor(x,floor_y)+Vector3.UP*(1.3+bounce)
		nodes["crumb%d"%i].rotation.z=.34*i+(start-x)*.30

func pose(frame:int,floor_basis:Vector3) -> void:
	sample=frame;f=beats[frame] if not beats.is_empty() else float(frame);camera_floor=floor_basis;fade=1
	var near:=v(0);var far:=v(1);var lip:=v(2)
	if clip.begins_with("Life_Sign"):
		pose_sign()
		return
	if not book.is_empty():
		pose_book(near,far)
		return
	match clip:
		"Life_DustOff": pose_broom()
		"Life_ShadowBox","Life_Squats":
			fade=hold(0,8,178,193) if clip=="Life_ShadowBox" else hold(0,9,161,175)
			for i in 2:
				var pad:=v(i)
				if clip=="Life_ShadowBox":
					var wrist:=v(5+i)
					var along:=(v(7+2*i)-wrist).normalized()
					var dorsal:=(v(8+2*i)-wrist).normalized()
					var across:=along.cross(dorsal).normalized()
					nodes[i].transform=Transform3D(Basis(across,along,across.cross(along)),wrist)
				else:
					var along:=(v(7+i)-pad).normalized()
					nodes[i].transform=Transform3D(model.basis_y(along)*Basis(Vector3.BACK,PI/2),pad)
		"Life_Patrol":
			fade=hold(0,9,203,224)
			nodes.staff.transform=Transform3D(model.basis_y(v(7)-near),near)
			var pts:=PackedVector3Array()
			for j in 5:
				var y:=j/4.0
				for i in 11:
					var u:=i/10.0;var notch:=4.4*(1-absf(y*2-1))*u*u*u
					pts.append(Vector3(1+24*u-notch,37-14*y-u*(2+1.9*sin(u*6-f*.13)),3*u*sin(u*6-f*.13)))
			model.sheet(nodes.flag,pts,10,4,.38)
		"Life_SnoutWipe":
			fade=hold(0,8,158,174)
			var cover:=hold(42,59,76,88)+hold(118,132,147,160)
			var delta:=lip-near
			var edge:=Vector3(22,-2,3).lerp(delta*.88+Vector3(0,2,4),cover)
			var normal:=(v(7)-near).normalized()
			var seam:=edge.slide(normal).normalized()
			var pts:=PackedVector3Array()
			for j in 8:
				var y:=j/7.0
				for i in 11:
					var u:=i/10.0;var fold:=sin(u*PI*3+.4*sin(f*.14))
					var free:=edge*u+Vector3(y*(2+2*fold),-y*(19+2*fold)-3*sin(PI*u),4*fold*y+5*y)
					# A folded corner emerges between the pads before the linen fans out.
					var corner:=seam*free.dot(seam)+normal.cross(seam)*free.dot(normal.cross(seam))*.32
					pts.append(near+corner.lerp(free,smoothstep(0,9,free.length())))
			model.sheet(nodes.cloth,pts,10,7,.38)
		"Life_ToeCheck":
			fade=hold(1,10,89,101)
			var normal:=(v(7)-near).normalized()
			var angle:=-.67+.20*sin((f-45)*.25)*hold(36,44,86,96)
			var rest:=Vector3(cos(angle),sin(angle),-.2)
			var toe:=v(8)-near
			var loaded:=rest.lerp(toe.normalized(),hold(20,35,86,98))
			var along:=loaded.slide(normal).normalized()
			nodes.file.transform=Transform3D(Basis(along,normal.cross(along),normal),near+along*5-normal*.3)
		"Life_ScentCheck":
			fade=hold(0,8,151,167)
			var top:=blossom(f);var mid:=near.lerp(top,.50)+Vector3(2,-2.3,12)
			var tangent:=(mid-near).slide((v(7)-near).normalized()).normalized()
			model.tube(nodes.stem,PackedVector3Array([near-tangent*4,near+tangent*3,mid,top]),1.03)
			nodes.leaf.position=mid+Vector3(-3.1,1.8,0);nodes.leaf.rotation.z=-.49
			nodes.flower.position=top;nodes.flower.rotation=Vector3(.18+.21*sin(f*.09),-.35,.16)
			nodes.depart.visible=f<96;nodes.loose.visible=f>=96 and f<149
			var u:=t(96,149)
			nodes.loose.position=blossom(96)+Vector3(-4+52*u,4+23*sin(PI*u)-9*u,4+11*u)
			nodes.loose.rotation=Vector3(1.9*u,2.8*u,TAU/8+4*u)
			nodes.loose.scale=Vector3(2.7,5.7,1.48)*maxf(.01,1-timing(135,149))
		"Life_Tiptoe":
			fade=hold(0,10,155,174)
			var wake:=hold(49,62,90,112)
			nodes.mouse.position=on_floor(204.5-travel_at(f),19)
			nodes.head.rotation.z=-.17*wake
			nodes.body.scale.y=6.4+.38*sin(f*.085)*(1-wake)
			nodes.eye.scale.y=.48+1.02*wake
			model.tube(nodes.tail,PackedVector3Array([Vector3(6,4,-1),Vector3(9.8,2,-1),Vector3(11.4,4+wake,-2),
				Vector3(11,8+2*wake,-1),Vector3(9,12+wake,0)]),.89)
		"Life_ArmCircles": jump_rope(near,far)
		"Life_TippyToes":
			fade=hold(0,7,145,169)
			var nose:=v(2,50);var rise:=timing(0,51);var fall:=timing(54,130)
			nodes.seed.position=Vector3(nose.x+10+15*rise+11*sin(PI*t(54,130))-5*fall,
				lerpf(nose.y+8+26*rise,22,fall),lerpf(nose.z+8,20.0,fall))
			nodes.seed.rotation=Vector3(.22*sin(f*.09),f*.06,.22+.52*sin(f*.065))
		"Life_FloorDetective":
			fade=hold(0,9,161,182)
			var paw:=v(1,98);var land:=on_floor(paw.x+6+travel_at(98)-travel_at(f),21.5)
			var enter:=timing(0,40);var escape:=t(88,120);var glide:=timing(119,173)
			# It comes down in front of his snout, then banks towards the viewer
			# before crossing the face again. The resting position stays on the desk.
			var flight:=maxf(1-enter,timing(88,108))
			nodes.moth.position=Vector3(land.x+(1-enter)*10+escape*40-glide*52+4*sin(enter*TAU)*(1-enter),
				land.y+(1-enter)*52+14*sin(enter*PI)+57*escape+10*sin(escape*PI)+glide*33,
				lerpf(land.z+2,83.0,flight))
			nodes.moth.rotation=Vector3(-.23+.6*glide,-.22+.29*sin(f*.10),-.23+.35*glide)
			var flap:=.10+1.18*absf(sin(f*(.72 if f<40 or f>=88 else .135)))
			nodes[0].rotation.y=-flap;nodes[1].rotation.y=flap
		"Life_TailChase":
			fade=hold(1,8,189,207)
			var at:=clampf(f,14,171);var tip:=v(4,at);var arrive:=1-timing(0,14);var depart:=t(171,209)
			nodes.leaf.position=tip+Vector3(travel_at(at)-travel_at(f)-arrive*24-depart*22+5*sin(TAU*depart),
				arrive*44+depart*53+10*sin(PI*depart),2+25*arrive+139*timing(171,191))
			nodes.leaf.rotation=Vector3(.22+.39*depart,.45*sin(f*.10),.3+.38*sin(f*.14)*(arrive+depart))
		"Life_Backpedal":
			fade=1.0 if f>=12 and f<92 else 0.0
			var inflate:=.28*timing(12,27)+.72*timing(27,78)
			var r:=.5+24*inflate+1.15*sin((f-40)*.14)*inflate
			nodes.gum.position=lip+Vector3(r*.86,r*.17,r*.31)
			nodes.gum.scale=Vector3(r,r*.97,r*.85)
		"Life_PawWash":
			var lick:=hold(14,22,28,38)+hold(49,58,65,75)+hold(88,99,108,120)
			fade=clampf(lick*8,0,1)
			var end:=lip.lerp(near,lick);var pts:=PackedVector3Array()
			for j in 9:
				var u:=j/8.0;var mid:=lip.lerp(end,u)+Vector3(0,-4.4*sin(PI*u)*lick,2.4*sin(PI*u))
				var wide:=(1.68+.86*sin(PI*u))*(1-.82*maxf(0,(u-.80)/.2))*lick
				for i in 5:
					var k:=i/2.0-1
					pts.append(mid+Vector3(k*wide*.25,k*wide,0.9*(1-k*k)*lick))
			model.sheet(nodes.tongue,pts,4,8,.35)
	root.visible=fade>.002

func jump_rope(a:Vector3,b:Vector3) -> void:
	fade=hold(1,9,155,175)
	var knots:=[Vector2(8,-.65),Vector2(29,0),Vector2(47,.5),Vector2(66,1),Vector2(84,1.5),
		Vector2(104,2),Vector2(124,2.5),Vector2(145,3),Vector2(172,3.18)]
	var angle:=TAU*3.18
	for j in range(1,knots.size()):
		var lo:Vector2=knots[j-1];var hi:Vector2=knots[j]
		if f<=hi.x:
			angle=TAU*lerpf(lo.y,hi.y,t(int(lo.x),int(hi.x)));break
	# The cord swivels at each cap. The handles stay seated in their palms.
	var seats:=[a,b]
	for i in 2:
		var pos:Vector3=seats[i]
		var along:=(v(7+i)-pos).normalized()
		nodes[i].transform=Transform3D(model.basis_y(along),pos)
	a=nodes[0].transform*Vector3(0,10.7,0)
	b=nodes[1].transform*Vector3(0,10.7,0)
	var mid:=(a+b)*.5
	var reach:=179-mid.y if cos(angle)>=0 else mid.y-16
	var low:=mid+Vector3(9*sin(angle),reach*cos(angle)-6*sin(angle),99*sin(angle))
	var pts:=PackedVector3Array()
	for i in 41:
		var u:=i/40.0;var h:=sin(u*PI)
		pts.append(a.lerp(b,u)+Vector3(-12*sin(TAU*u),0,0)+h*(low-mid))
	model.tube(nodes.rope,pts,1.4)

# Anchors 7-10 are the front corners (TL, TR, BR, BL); 11 is (visible, stick, two-handed).
func pose_sign() -> void:
	var tl:=v(7);var tr:=v(8);var br:=v(9);var bl:=v(10);var flags:=v(11)
	var pen:bool=frames[sample].size()>=48 and v(13).x>.5
	fade=maxf(flags.x,1.0 if pen else 0.0)
	nodes.board.visible=flags.x>.5
	for part in [nodes.marker,nodes.nib,nodes.cap]: part.visible=pen
	if pen:
		# The felt marker in his fist: a white barrel, a blue cap end, a dark felt nib at the tip.
		var tip:=v(14);var cap:=v(15);var along:=(tip-cap).normalized()
		model.place_rod(nodes.marker,cap+along*4.0,tip-along*2.5,SIGN_STICK_R)
		model.place_rod(nodes.cap,cap,cap+along*4.0,SIGN_STICK_R+.1)
		model.place_rod(nodes.nib,tip-along*2.5,tip,.9)
	var normal:=(bl-tl).cross(tr-tl).normalized()
	# Pose the authored silhouette in the same face coordinates as the handwriting.
	var basis:=Basis(tr-tl,tl-bl,normal*SIGN_THICKNESS)
	nodes.board.transform=Transform3D(basis,(tl+br)*.5-normal*SIGN_THICKNESS*.5)
	nodes.stick.visible=flags.x>.5 and flags.y>.5
	if flags.y>.5:
		var up:=(tl-bl).normalized()
		var foot:=(bl+br)*.5-normal*(SIGN_THICKNESS+SIGN_STICK_R)
		var below:=v(12).x if frames[sample].size()>=39 else 58.0
		model.place_rod(nodes.stick,foot+up*(tl-bl).length()*.5,foot-up*below,SIGN_STICK_R)

# Record the fitted geometry in the same camera coordinates as the posed skin.
func fit_sample() -> Array:
	var result:=[]
	if clip.begins_with("Life_Sign"):
		for i in range(7,16 if frames[sample].size()>=48 else 13 if frames[sample].size()>=39 else 12):
			var p:=v(i);result.append_array([p.x,p.y,p.z])
		return result
	if clip=="Life_ShadowBox":
		for i in 2:
			var m:Transform3D=nodes[i].transform
			for axis:Vector3 in [m.basis.x,m.basis.y,m.basis.z,m.origin]:
				result.append_array([axis.x,axis.y,axis.z])
	elif not book.is_empty():
		for i in 2:
			var p:Vector3=nodes[i].transform*Vector3((-1 if i==0 else 1)*BOOK_WIDTH,0,0)
			result.append_array([p.x,p.y,p.z])
		for i in 2:
			var m:Transform3D=nodes[i].transform
			for axis:Vector3 in [m.basis.x,m.basis.y,m.basis.z,m.origin]:
				result.append_array([axis.x,axis.y,axis.z])
	elif clip in ["Life_Squats","Life_Patrol","Life_ArmCircles"]:
		var hands:=1 if clip=="Life_Patrol" else 2
		for i in hands:
			var part:Node3D=nodes.staff if clip=="Life_Patrol" else nodes[i]
			var axis:=part.basis.x if clip=="Life_Squats" else part.basis.y
			for point:Vector3 in [part.position,axis]:
				result.append_array([point.x,point.y,point.z])
	elif clip=="Life_DustOff":
		var m:Transform3D=nodes.broom.handle.transform
		var grip:=m*(Vector3.UP*91)
		result=[grip.distance_to(v(7)),m.origin.x,m.origin.y,m.origin.z,
			camera_floor.x+camera_floor.y*m.origin.y+camera_floor.z*m.origin.z,grip.x,grip.y,grip.z,
			m.basis.y.x,m.basis.y.y,m.basis.y.z]
	return result

func handle_contact() -> Array:
	# Return the exposed cylindrical grip between the plates, caps or pennant.
	var part:Node3D=nodes.staff.get_child(0) if clip=="Life_Patrol" else nodes[0].get_child(0)
	if clip=="Life_Patrol": return [part.position.y-part.scale.y*.5,26.0,part.scale.x]
	if clip=="Life_Squats":
		var plate:Node3D=nodes[0].get_child(1)
		var reach:=absf(plate.position.x)-plate.scale.y*.5
		return [-reach,reach,part.scale.x]
	return [part.position.y-part.scale.y*.5,part.position.y+part.scale.y*.5,part.scale.x]

func shaft_sections() -> Array:
	var result:=[]
	for part:Node3D in [nodes.broom.wood,nodes.broom.wrap]:
		result.append([part.position.y-part.scale.y*.5,part.position.y+part.scale.y*.5,part.scale.x])
	return result

func glove_surface() -> Array:
	var result:=[]
	for i in 2:
		var shell:MeshInstance3D=nodes[i].get_child(0)
		var points:PackedVector3Array=shell.mesh.surface_get_arrays(0)[Mesh.ARRAY_VERTEX]
		var rings:=[]
		for j in range(0,points.size(),41):
			var ring:=[]
			for k in 40:
				var p:=points[j+k];ring.append([p.x,p.y,p.z])
			rings.append(ring)
		result.append(rings)
	return result

func cover_surfaces() -> Array:
	var result:=[]
	for i in 2:
		var half:Node3D=nodes[i].get_child(0)
		var cover:MeshInstance3D=half.get_child(1)
		var corners:=[]
		for point:Vector3 in cover.mesh.surface_get_arrays(0)[Mesh.ARRAY_VERTEX]:
			var p:=half.transform*(cover.transform*point)
			corners.append([p.x,p.y,p.z])
		result.append(corners)
	return result
