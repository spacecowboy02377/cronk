extends SceneTree
## Render still poses of Cronk for his app icon. Each shot in a JSON list is one clip at one time,
## framed by its own camera, rendered at 2048 px and resized to 1024 px on a clear background. The
## light and the belly solver are bake.gd's, so the icon matches his sheets.
## Arguments after -- : the workshop example directory (for croco.jiggle.json), the output directory,
## the baked desktop.glb, and the shots JSON (see tools/icon_shots.json).

const SIDE := 1024
const FPS := 60

func _initialize() -> void:
	render.call_deferred()

func fail(message: String) -> void:
	push_error(message)
	quit(1)

func render() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 4:
		fail("Supply the example directory, output directory, desktop.glb and shots JSON.")
		return
	var shots = JSON.parse_string(FileAccess.get_file_as_string(args[3]))
	if not shots is Array or shots.is_empty():
		fail("The shots JSON must be a non-empty list.")
		return
	var document := GLTFDocument.new()
	var state := GLTFState.new()
	if document.append_from_file(args[2], state) != OK:
		fail("Could not read " + args[2])
		return
	var view := SubViewport.new()
	view.size = Vector2i(SIDE * 2, SIDE * 2)
	view.transparent_bg = true
	view.world_3d = World3D.new()
	view.msaa_3d = Viewport.MSAA_4X
	view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(view)
	var actor := document.generate_scene(state, FPS, false, false)
	view.add_child(actor)
	var player := actor.find_children("*", "AnimationPlayer", true, false)[0] as AnimationPlayer
	player.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0, 0, 0, 0)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("#fffaf3")
	env.ambient_light_energy = 0.58
	view.world_3d.environment = env
	var key := DirectionalLight3D.new()
	key.rotation_degrees = Vector3(-48, -26, 0)
	key.light_energy = 0.58
	view.add_child(key)
	var camera := Camera3D.new()
	view.add_child(camera)
	camera.current = true
	var jiggle = null
	var config_path := args[0].path_join("croco.jiggle.json")
	if FileAccess.file_exists("res://belly_jiggle.gd") and FileAccess.file_exists(config_path):
		jiggle = load("res://belly_jiggle.gd").new()
		if not jiggle.attach(actor, JSON.parse_string(FileAccess.get_file_as_string(config_path))):
			push_warning("Belly solver unavailable (" + str(jiggle.issue) + "); rendering without it.")
			jiggle = null
	for shot in shots:
		var clip: String = shot.get("clip", "")
		if not player.has_animation(clip):
			fail("No clip named " + clip)
			return
		var lens: Dictionary = shot.get("camera", {})
		if lens.get("projection", "orthogonal") == "perspective":
			camera.projection = Camera3D.PROJECTION_PERSPECTIVE
			camera.fov = float(lens.get("fov", 30.0))
		else:
			camera.projection = Camera3D.PROJECTION_ORTHOGONAL
			camera.size = float(lens.get("size", 1.42))
		var at: Array = lens.get("position", [-2.4, 1.28, 2.8])
		var aim: Array = lens.get("look_at", [0, 0.55, 0])
		camera.position = Vector3(at[0], at[1], at[2])
		camera.look_at(Vector3(aim[0], aim[1], aim[2]), Vector3.UP)
		var time := float(shot.get("time", 0.0))
		player.play(clip)
		player.advance(0)
		if jiggle: jiggle.prepare(player, clip)
		player.seek(time, true)
		if jiggle: jiggle.apply(time, true)
		await RenderingServer.frame_post_draw
		await RenderingServer.frame_post_draw
		var image := view.get_texture().get_image()
		image.resize(SIDE, SIDE, Image.INTERPOLATE_LANCZOS)
		image.convert(Image.FORMAT_RGBA8)
		if image.save_png(args[1].path_join(str(shot.get("name", clip)) + ".png")) != OK:
			fail("Could not write " + str(shot.get("name", clip)))
			return
	quit()
