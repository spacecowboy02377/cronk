extends SceneTree
# Bake lit solids through the animated skin's depth buffer. Two mattes recover
# subpixel coverage even where a prop disappears behind a paw or the belly.
const PropTake=preload("res://prop_performance.gd")
const SIDE=384
const COLUMNS=8
var view:=SubViewport.new()
var camera:=Camera3D.new()
var env:=Environment.new()
var space:=Node3D.new()
var perf:=PropTake.new()

func _initialize() -> void:
	bake.call_deferred()

func read_json(path:String):
	return JSON.parse_string(FileAccess.get_file_as_string(path))

func capture(size:int) -> Image:
	await RenderingServer.frame_post_draw
	var image:=view.get_texture().get_image()
	image.resize(size,size,Image.INTERPOLATE_LANCZOS)
	return image

func bake() -> void:
	var args:=OS.get_cmdline_user_args()
	if args.size()!=3:
		quit(1)
		return
	var gltf:=GLTFDocument.new();var state:=GLTFState.new()
	if gltf.append_from_file(args[2],state)!=OK:
		quit(1)
		return
	view.size=Vector2i(SIDE*2,SIDE*2)
	view.world_3d=World3D.new()
	view.msaa_3d=Viewport.MSAA_2X
	view.render_target_update_mode=SubViewport.UPDATE_ALWAYS
	root.add_child(view)
	env.background_mode=Environment.BG_COLOR
	env.ambient_light_source=Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color=Color("#fffaf3");env.ambient_light_energy=.58
	env.reflected_light_source=Environment.REFLECTION_SOURCE_DISABLED
	view.world_3d.environment=env
	var key:=DirectionalLight3D.new()
	key.rotation_degrees=Vector3(-48,-26,0);key.light_energy=.58
	view.add_child(key)
	camera.projection=Camera3D.PROJECTION_ORTHOGONAL
	camera.size=1.42*SIDE/288.0
	view.add_child(camera);camera.current=true
	view.add_child(space)
	var actor:=gltf.generate_scene(state,60,false,false)
	view.add_child(actor)
	var player:AnimationPlayer=actor.find_children("*","AnimationPlayer",true,false)[0]
	player.callback_mode_process=AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	var solver=load("res://belly_jiggle.gd").new()
	if not solver.attach(actor,read_json(args[0].path_join("croco.jiggle.json"))):
		push_error(solver.issue);quit(1);return
	var matte:=Shader.new()
	matte.code="""shader_type spatial;
	render_mode unshaded,cull_disabled;
	uniform float paper=0.;
	uniform vec3 right_belly=vec3(0.);
	uniform vec3 left_belly=vec3(0.);
	void vertex(){VERTEX+=right_belly*UV2.x+left_belly*UV2.y;}
	void fragment(){ALBEDO=vec3(paper);}"""
	solver.material.shader=matte
	var marker:=actor.find_child("Snack_Berry",true,false) as Node3D
	var base:=args[2].get_basename()
	var anchors:Dictionary=read_json(base+".props.json")
	var living:Dictionary=read_json(base+".living.json")
	var views:Dictionary=read_json(base+".views.json")
	var subset:=OS.get_environment("CROCO_CLIPS").split(",",false)
	for clip:String in PropTake.TAKES:
		if not subset.is_empty() and clip not in subset: continue
		var rows:Array=anchors[clip]
		var count:=rows.size()
		perf.start(space,clip,rows,living[clip])
		player.play(clip);player.advance(0)
		solver.prepare(player,clip)
		var fades:=[]
		var fit:=[]
		for paper in 2:
			var backing:=Color.BLACK if paper==0 else Color.WHITE
			env.background_color=backing;solver.material.set_shader_parameter("paper",float(paper))
			var sheet:=Image.create_empty(SIDE*COLUMNS,SIDE*ceili(float(count)/COLUMNS),false,Image.FORMAT_RGB8)
			for i in count:
				var p:Array=views[clip][i] if views.has(clip) else [1.28,.55,1,1]
				var target:=Vector3(0,p[1],0)
				camera.position=Vector3(-2.4,p[0],2.8)
				camera.look_at(target,Vector3.UP)
				var s:=1.42/194.0
				var axes:=camera.global_transform.basis
				space.transform=Transform3D(axes*Basis.from_scale(Vector3.ONE*s),target-(axes.x+axes.y)*97*s)
				actor.scale=Vector3(p[3] if p.size()>3 else 1.0,p[2],p[3] if p.size()>3 else 1.0)
				player.seek(i/60.0,true);solver.apply(i/60.0,true)
				if marker: marker.visible=false
				perf.pose(i,Vector3(space.position.y,space.transform.basis.y.y,space.transform.basis.z.y))
				if paper==0:
					fades.append(perf.fade)
					var fitted:=perf.fit_sample()
					if not fitted.is_empty(): fit.append(fitted)
				var image:Image=await capture(SIDE)
				image.convert(Image.FORMAT_RGB8)
				sheet.blit_rect(image,Rect2i(0,0,SIDE,SIDE),Vector2i(i%COLUMNS,i/COLUMNS)*SIDE)
			var suffix:=".black.png" if paper==0 else ".white.png"
			if sheet.save_png(args[1].path_join(clip+suffix))!=OK: quit(1);return
		FileAccess.open(args[1].path_join(clip+".json"),FileAccess.WRITE).store_string(JSON.stringify(fades))
		if not fit.is_empty():
			var checks:=args[1].path_join("fit")
			DirAccess.make_dir_recursive_absolute(checks)
			var proof:={"samples":fit}
			if clip=="Life_DustOff": proof["shaft"]=perf.shaft_sections()
			if clip in ["Life_Squats","Life_Patrol","Life_ArmCircles"]: proof["grip"]=perf.handle_contact()
			if living[clip].has("book"): proof["covers"]=perf.cover_surfaces()
			if clip=="Life_ShadowBox": proof["rings"]=perf.glove_surface()
			FileAccess.open(checks.path_join(clip+".json"),FileAccess.WRITE).store_string(JSON.stringify(proof))
		print("Rendered ",clip," (",count," frames)")
	if subset.is_empty() or "Berry" in subset:
		actor.hide()
		if perf.root: perf.root.hide()
		camera.position=Vector3(-2.4,1.28,2.8)
		var target:=Vector3(0,.55,0)
		camera.look_at(target,Vector3.UP);camera.size=2.62
		view.size=Vector2i(192,192);view.transparent_bg=true;env.background_color=Color.BLACK
		space.transform=Transform3D(camera.global_transform.basis,target)
		var fruit:=perf.model.strawberry(space)
		var turn:=Image.create_empty(768,768,false,Image.FORMAT_RGBA8)
		for i in 64:
			var angle:=TAU*i/64
			fruit.rotation=Vector3(.25+.16*sin(angle),.63*sin(angle),angle)
			var im:Image=await capture(96)
			im.convert(Image.FORMAT_RGBA8)
			turn.blit_rect(im,Rect2i(0,0,96,96),Vector2i(i%8,i/8)*96)
		if turn.save_png(args[1].path_join("berry.png"))!=OK: quit(1);return
	quit()
