extends RefCounted
## Low-poly solids in Croco's camera-coordinate workspace (194 points across the sprite).
## The volume bake turns that workspace back into world coordinates before depth testing.
var materials := {}
var textures := {}
var cardboard:Mesh
var sphere := SphereMesh.new()
var cylinder := CylinderMesh.new()
var box := BoxMesh.new()

func _init() -> void:
	sphere.radius=1.0; sphere.height=2.0; sphere.radial_segments=24; sphere.rings=12
	cylinder.top_radius=1.0; cylinder.bottom_radius=1.0; cylinder.height=1.0; cylinder.radial_segments=16
	box.size=Vector3.ONE

func finish(hex:String, rough:float=0.73, metal:float=0.0, texture:String="") -> StandardMaterial3D:
	var id := "%s/%s/%s/%s" % [hex,rough,metal,texture]
	if materials.has(id): return materials[id]
	var m := StandardMaterial3D.new()
	m.albedo_color=Color(hex); m.roughness=rough; m.metallic=metal
	m.cull_mode=BaseMaterial3D.CULL_DISABLED
	if texture!="":
		if not textures.has(texture):
			var img := Image.load_from_file("res://paint/"+texture+".png")
			img.generate_mipmaps()
			textures[texture]=ImageTexture.create_from_image(img)
		m.albedo_texture=textures[texture]
	materials[id]=m
	return m

func group(parent:Node3D) -> Node3D:
	var node:=Node3D.new(); parent.add_child(node)
	return node

func part(parent:Node3D,mesh:Mesh,mat:Material) -> MeshInstance3D:
	var node:=MeshInstance3D.new(); node.mesh=mesh; node.material_override=mat
	parent.add_child(node)
	return node

func oval(parent:Node3D,p:Vector3,r:Vector3,mat:Material) -> MeshInstance3D:
	var node:=part(parent,sphere,mat); node.position=p; node.scale=r
	return node

func basis_y(direction:Vector3) -> Basis:
	var up:=direction.normalized()
	var ref:=Vector3.BACK if absf(up.z)<0.94 else Vector3.RIGHT
	var right:=up.cross(ref).normalized()
	return Basis(right,up,right.cross(up))

func place_rod(node:Node3D,a:Vector3,b:Vector3,r:float) -> void:
	var v:=b-a
	node.transform=Transform3D(basis_y(v)*Basis.from_scale(Vector3(r,maxf(0.001,v.length()),r)),(a+b)*0.5)

func rod(parent:Node3D,a:Vector3,b:Vector3,r:float,mat:Material) -> MeshInstance3D:
	var node:=part(parent,cylinder,mat); place_rod(node,a,b,r)
	return node

func slab(parent:Node3D,p:Vector3,size:Vector3,mat:Material) -> MeshInstance3D:
	var node:=part(parent,box,mat); node.position=p; node.scale=size
	return node

# UV-mapped, smoothly shaded sheet. Thickness is added by its own edge and reverse face.
func sheet(node:MeshInstance3D,points:PackedVector3Array,cols:int,rows:int,thickness:float=0.0) -> void:
	var vertices:=PackedVector3Array(); var normals:=PackedVector3Array(); var uv:=PackedVector2Array()
	var index:=PackedInt32Array()
	for y in rows+1:
		for x in cols+1:
			var i:=y*(cols+1)+x
			var dx:=points[y*(cols+1)+mini(x+1,cols)]-points[y*(cols+1)+maxi(x-1,0)]
			var dy:=points[mini(y+1,rows)*(cols+1)+x]-points[maxi(y-1,0)*(cols+1)+x]
			var n:=dy.cross(dx).normalized()
			if n.length_squared()<0.1: n=Vector3.BACK
			vertices.append(points[i]); normals.append(n); uv.append(Vector2(float(x)/cols,float(y)/rows))
			if x<cols and y<rows:
				index.append_array([i,i+1,i+cols+1,i+1,i+cols+2,i+cols+1])
	if thickness>0.0:
		var count:=points.size()
		for i in count:
			vertices.append(points[i]-normals[i]*thickness); normals.append(-normals[i]); uv.append(uv[i])
		var front:=index.duplicate()
		for i in range(0,front.size(),3):
			index.append_array([count+front[i],count+front[i+2],count+front[i+1]])
		var rim:=PackedInt32Array()
		for x in cols: rim.append(x)
		for y in rows: rim.append(y*(cols+1)+cols)
		for x in range(cols,0,-1): rim.append(rows*(cols+1)+x)
		for y in range(rows,0,-1): rim.append(y*(cols+1))
		for k in rim.size():
			var a:=rim[k]; var b:=rim[(k+1)%rim.size()]
			index.append_array([a,a+count,b,b,a+count,b+count])
	var arrays:=[]; arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX]=vertices; arrays[Mesh.ARRAY_NORMAL]=normals
	arrays[Mesh.ARRAY_TEX_UV]=uv; arrays[Mesh.ARRAY_INDEX]=index
	var mesh:=ArrayMesh.new(); mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,arrays); node.mesh=mesh

func surface(parent:Node3D,mat:Material) -> MeshInstance3D:
	return part(parent,null,mat)

func tube(node:MeshInstance3D,points:PackedVector3Array,radius:float,sides:int=8) -> void:
	var verts:=PackedVector3Array(); var normals:=PackedVector3Array(); var idx:=PackedInt32Array()
	var radial:=Vector3.BACK
	for i in points.size():
		var tangent:=(points[mini(i+1,points.size()-1)]-points[maxi(0,i-1)]).normalized()
		radial=(radial-tangent*tangent.dot(radial)).normalized()
		if radial.length_squared()<0.1: radial=basis_y(tangent).x
		var second:=tangent.cross(radial)
		for j in sides:
			var angle:=TAU*j/sides
			var n:=radial*cos(angle)+second*sin(angle)
			verts.append(points[i]+radius*n); normals.append(n)
			if i+1<points.size():
				var a:=i*sides+j; var b:=i*sides+(j+1)%sides
				idx.append_array([a,a+sides,b,b,a+sides,b+sides])
	var arrays:=[]; arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX]=verts; arrays[Mesh.ARRAY_NORMAL]=normals; arrays[Mesh.ARRAY_INDEX]=idx
	var mesh:=ArrayMesh.new(); mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,arrays); node.mesh=mesh

# Cross sections follow the wide, webbed hand. The palm is flatter than the
# knuckles, with a tucked thumb, a bound wrist opening and a sewn-on wrist patch.
func leather_form(parent:Node3D,sections:Array,hand:float,mat:Material) -> MeshInstance3D:
	var pts:=PackedVector3Array()
	for ring:Vector3 in sections:
		for i in 41:
			var a:=TAU*i/40
			var x:=signf(cos(a))*pow(absf(cos(a)),.75)
			var z:=signf(sin(a))*pow(absf(sin(a)),.82)
			pts.append(Vector3(ring.y*x+.55*hand,ring.x,ring.z*z-1.6))
	var node:=surface(parent,mat)
	sheet(node,pts,40,sections.size()-1)
	return node

func mitten(parent:Node3D,far:bool) -> Node3D:
	var n:=group(parent)
	var hand:float=-1 if far else 1
	var leather:=finish("b74a3d" if far else "d75b45",.44)
	var trim:=finish("853e39",.62)
	leather_form(n,[Vector3(-3.2,.3,.3),Vector3(-3,7.3,5.4),Vector3(-1,10.45,7.95),
		Vector3(2,12.35,8.4),Vector3(5,13.2,8.9),Vector3(8.5,13.4,8.7),
		Vector3(11.9,12.4,8),Vector3(14.8,10.7,7.1),Vector3(17,7.3,5.1),
		Vector3(18,3.8,2.6),Vector3(18.35,.06,.06)],hand,leather)
	var thumb:=oval(n,Vector3(-hand*11.2,4.9,-6.8),Vector3(5.1,8.0,5.2),finish("a94537" if far else "c65741",.49))
	thumb.rotation.z=-hand*.49
	var palm:=oval(n,Vector3(-hand*1.1,5.3,-8.6),Vector3(8.7,7.1,2.1),finish("a5473d",.67))
	palm.rotation.z=hand*.12
	var palm_seam:=PackedVector3Array()
	for i in 12:
		var u:=i/11.0
		palm_seam.append(Vector3(hand*(5.2-12*u),2.6+6.6*u,-10.0-.65*sin(PI*u)))
	tube(surface(n,finish("763d37",.72)),palm_seam,.5)
	leather_form(n,[Vector3(-11.1,.2,.2),Vector3(-11,8.7,6.65),Vector3(-9.4,9.35,7.27),
		Vector3(-2,9.8,7.6),Vector3(-.2,10.15,7.8),Vector3(.1,9.6,7.36)],hand,trim)
	var ribbon:=finish("e0bc92",.76)
	leather_form(n,[Vector3(-9.15,9.48,7.38),Vector3(-5.65,9.67,7.57)],hand,ribbon)
	var seam:=surface(n,trim)
	tube(seam,PackedVector3Array([Vector3(-hand*7.9,-1,-5.7),Vector3(-hand*8.6,2,-7.2),
		Vector3(-hand*8.4,6,-8.25),Vector3(-hand*7.8,9,-7.75)]),.39)
	# Boxing mitt welt, welt stitches and a small maker's star on the back of the knuckles.
	var piping:=PackedVector3Array()
	for i in 17:
		var u:float=i/16.0
		var x:float=lerpf(-9.8,9.8,u)
		var arc:=sin(PI*u)
		piping.append(Vector3(x+.55*hand,12+2.7*arc,3.0+1.6*arc))
	tube(surface(n,finish("9c473b",.73)),piping,.53)
	for k in range(1,15,3):
		rod(n,piping[k]+Vector3(0,-.8,.3),piping[k+1]+Vector3(0,-.8,.3),.25,finish("efb495",.82))
	var badge:=group(n)
	badge.position=Vector3(-hand*1.6,16.75,2.02)
	badge.rotation.x=-1.05
	var emblem:=PackedVector3Array()
	for i in 11:
		var a:=TAU*i/10+PI*.5
		var r:=2.8 if i%2==0 else 1.24
		emblem.append(Vector3(cos(a)*r,sin(a)*r,0))
	tube(surface(badge,finish("f4d29e",.76)),emblem,.42)
	var patch:=oval(n,Vector3(.55*hand,-2.5,5.28),Vector3(3.6,1.7,.7),ribbon)
	oval(patch,Vector3(.04,0,.8),Vector3(.42,.50,.30),trim)
	return n

func weight(parent:Node3D) -> Node3D:
	var n:=group(parent)
	rod(n,Vector3(-17,0,0),Vector3(17,0,0),1.85,finish("91a2a3",0.32,0.45))
	for sign_x:float in [-1,1]:
		for plate in 2:
			var x:=sign_x*(12.4+plate*3.4);var r:=7.4-plate*1.35
			rod(n,Vector3(x-1.6,0,0),Vector3(x+1.6,0,0),r,finish("586b81" if plate==0 else "758494",0.53,0.26))
		oval(n,Vector3(sign_x*17.5,0,0),Vector3(1.0,2.1,2.1),finish("c5beaa",0.4,0.4))
	return n

func broom(parent:Node3D) -> Dictionary:
	var handle:=group(parent)
	var wood:=finish("ad774d",.64)
	var wood_shaft:=rod(handle,Vector3(0,12,0),Vector3(0,106,0),1.48,wood)
	oval(handle,Vector3(0,106,0),Vector3(1.48,1.48,1.48),wood)
	var wrap:=rod(handle,Vector3(0,82,0),Vector3(0,99,0),1.56,finish("536859",.89))
	for j in 4:
		var y:=17.1+j*1.35
		oval(handle,Vector3(0,y,0),Vector3(4.9-.33*j,.99,4.1-.33*j),finish("a45e40") if j%2 else finish("ddb368"))
	var strands:=[]
	for layer in 3:
		for i in 13:
			var u:=i/12.0
			var depth:=(layer-1)*2.1
			var hue:=["bb8544","d7a052","e6b668","cc9650","edbb6b"][(i+2*layer)%5] as String
			strands.append({"base":Vector3(lerpf(-2.7,2.7,u),19.6,depth*.72),
				"foot":Vector3(lerpf(-12.4,12.4,u),1.2+.63*cos(i*7.7+layer),depth+sin(i*3.1)*.86),
				"strand":surface(parent,finish(hue,.91))})
	return {"handle":handle,"wood":wood_shaft,"wrap":wrap,"strands":strands,"bundle":surface(parent,finish("c59450",.93))}

func plant_broom(brush:Dictionary,base:Vector3,pad:Vector3,floor_slope:float,drag:float,pressure:float) -> void:
	var transform:=Transform3D(basis_y(pad-base),base)
	brush.handle.transform=transform
	var bundle:=PackedVector3Array()
	for j in 8:
		var u:=j/7.0
		for i in 33:
			var a:=TAU*i/32
			var head:=transform*Vector3(3.7*cos(a),19.1,2.8*sin(a))
			var tip:=base+Vector3((11.25+pressure)*cos(a)+drag,1.9,2.65*sin(a))
			tip.y-=floor_slope*(tip.z-base.z)
			bundle.append(head.lerp(tip,u)+Vector3(-drag*.53*sin(PI*u),2.1*sin(PI*u),0))
	sheet(brush.bundle,bundle,32,7)
	for strand:Dictionary in brush.strands:
		var local:Vector3=strand.foot
		local.x=local.x*(1+.085*pressure)+drag
		local.y-=floor_slope*local.z
		var start:Vector3=transform*strand.base
		var end:=base+local
		var points:=PackedVector3Array()
		for j in 6:
			var u:=j/5.0
			points.append(start.lerp(end,u)+Vector3(-drag*.57,2.2,.19*local.z)*sin(PI*u))
		tube(strand.strand,points,.84,6)


# A board, a page block and a bowed endpaper form one genuinely rigid half.
# Positive Z is the outside of the binding; the painted pages face the reader.
func book_half(parent:Node3D,sign_x:float,width:float) -> Node3D:
	var half:=group(parent)
	var s:=sign_x
	var block:=finish("e9cf9f",.88)
	var jade:=finish("2b626b",.73)
	var gold:=finish("ceac72",.61,.12)
	var top:=14.8
	var bottom:=-16.0
	slab(half,Vector3(s*width*.50,(top+bottom)*.5,.4),Vector3(width,top-bottom,1.8),jade)
	var outside:=surface(half,finish("ffffff",.75,0,"cover"))
	sheet(outside,PackedVector3Array([Vector3(minf(0,s*width),top,1.34),Vector3(maxf(0,s*width),top,1.34),
		Vector3(minf(0,s*width),bottom,1.34),Vector3(maxf(0,s*width),bottom,1.34)]),1,1)
	slab(half,Vector3(s*(width-.7)*.5,-.4,-1.7),Vector3(width-1.9,28.6,2.6),block)
	for z:float in [-1.6,-2.4]:
		rod(half,Vector3(s*(width-1.12),-14.4,z),Vector3(s*(width-1.12),13.5,z),.17,gold)
	var page_face:=surface(half,finish("ffffff",.88,0,"page_left" if s<0 else "page_right"))
	var pts:=PackedVector3Array()
	for j in 3:
		for i in 13:
			var u:=i/12.0 if s>0 else 1-i/12.0
			pts.append(Vector3(s*u*(width-1.1),13.9-14.25*j,-3.15-1.3*sin(PI*u)))
	sheet(page_face,pts,12,2,.19)
	return half

func strawberry(parent:Node3D) -> Node3D:
	var n:=group(parent)
	var fruit:=surface(n,finish("d84649",0.34))
	var pts:=PackedVector3Array()
	for i in 25:
		var phi:=0.012+(PI-0.024)*i/24
		var y:=cos(phi);var r:=sin(phi)*(0.91+0.24*y)
		for j in 33:
			var a:=-TAU*j/32
			pts.append(Vector3(r*cos(a),y,r*sin(a)))
	sheet(fruit,pts,32,24)
	var gold:=finish("f5c27c",0.60)
	for row in 5:
		var phi:=0.66+row*0.42;var y:=cos(phi);var r:=sin(phi)*(0.91+0.24*y)
		var count:=roundi(10*r)
		for i in count:
			var a:=TAU*(i+0.42*(row%2))/count
			var seed:=oval(n,Vector3((r+0.005)*cos(a),y,(r+0.005)*sin(a)),Vector3(.034,.073,.028),gold)
			seed.rotation.y=-a+PI/2
	# The calyx drapes down the fruit. The forward leaf breaks the red silhouette
	# even at the small size of a berry resting on Croco's nose.
	for i in 7:
		var azimuth:=TAU*i/7+.18
		var leaf:=group(n);leaf.rotation.y=azimuth
		var leaf_points:=PackedVector3Array()
		for j in 9:
			var u:=j/8.0
			for k in 5:
				var v:=k/2.0-1
				var breadth:=(.045+.15*sin(PI*u))*(1-.83*u)
				leaf_points.append(Vector3(breadth*v,1.034-.34*u*u+.035*(1-v*v)*sin(PI*u),
					.032+.78*u))
		sheet(surface(leaf,finish("53844d" if i%2 else "6b974e")),leaf_points,4,8,.021)
	rod(n,Vector3(0,.95,0),Vector3(.13,1.19,-.02),.060,finish("66864a"))
	return n


# The cut outline and the workshop preview use the same painted mesh.
func sign_board(parent:Node3D) -> Dictionary:
	if not cardboard:
		var gltf:=GLTFDocument.new()
		var state:=GLTFState.new()
		var result:=gltf.append_from_file("res://paint/sign_board.glb",state)
		assert(result==OK,"Could not load the cardboard sign mesh")
		cardboard=state.get_meshes()[0].mesh.get_mesh()
	return {board=part(parent,cardboard,null),
		stick=rod(parent,Vector3.ZERO,Vector3.UP,1.6,finish("a37a4c",.8)),
		marker=rod(parent,Vector3.ZERO,Vector3.UP,1.45,finish("f2efe6",.55)),
		nib=rod(parent,Vector3.ZERO,Vector3.UP,.9,finish("23262b",.7)),
		cap=rod(parent,Vector3.ZERO,Vector3.UP,1.55,finish("2c6fd1",.45))}
