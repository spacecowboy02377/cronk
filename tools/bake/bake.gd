extends SceneTree
## Bake the workshop's finished GLB at its authored speed, including its belly solver.
## Arguments after -- are the workshop example directory and the output directory.

const SIDE := 288
const FPS := 60
const COLS := 8
const MAX_SHEET := 16383   # WebP's largest side: a long clip's sheet grows wider instead
const CLIPS := ["Seated_Belly_Pat", "Standing_Idle", "Sit_Down", "Stand_Up",
	"Scent_Check", "Snack_Nip_Catch", "Warning_Huff", "Water_Shake",
	"Berry_Hop", "Berry_Scoop", "Swipe_Away", "Alert_Dash", "Alert_Skid", "Belly_Dangle", "Soft_Landing",
	"Desk_Idle", "Nudge_Tap", "Nudge_Wave", "Nudge_Fuss", "Reply_Hop", "New_Chat",
	"Sleep_Down", "Sleep_Back", "Sleep_Up", "Berry_Tantrum", "Desk_Peer", "Pat_Lean", "Held_Yield", "Held_Breathe",
	"Held_Paw_L", "Held_Paw_R", "Held_Tail", "Desk_Recover",
	"Release_Quick", "Release_Body", "Release_Left", "Release_Right", "Release_Tail"]
func _initialize() -> void:
	bake.call_deferred()

func bake() -> void:
	var args := OS.get_cmdline_user_args()
	var document := GLTFDocument.new()
	var state := GLTFState.new()
	if args.size() != 3 or document.append_from_file(args[2], state) != OK:
		push_error("Supply the workshop example directory and output directory.")
		quit(1)
		return
	var view := SubViewport.new()
	view.size = Vector2i(SIDE * 2, SIDE * 2)
	view.transparent_bg = true
	view.world_3d = World3D.new()
	view.msaa_3d = Viewport.MSAA_2X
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
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = 1.42
	camera.position = Vector3(-2.4, 1.28, 2.8)
	view.add_child(camera)
	camera.look_at(Vector3(0, 0.55, 0), Vector3.UP)
	camera.current = true
	var jiggle = null
	var solver_path := args[0].path_join("../scripts/belly_jiggle.gd").simplify_path()
	if FileAccess.file_exists(solver_path):
		# Godot loads relative shader preloads from res://, so use the source copied beside this script.
		jiggle = load("res://belly_jiggle.gd").new()
		if not jiggle.attach(actor, JSON.parse_string(FileAccess.get_file_as_string(args[0]+"/croco.jiggle.json"))):
			push_error(jiggle.issue)
			quit(1)
			return
	var marker := actor.find_child("Snack_Berry", true, false) as Node3D
	assert(marker != null)
	var manifest := {}
	var camera_path := args[2].get_basename() + ".views.json"
	var sleep_views := {}
	if FileAccess.file_exists(camera_path):
		var saved_views = JSON.parse_string(FileAccess.get_file_as_string(camera_path))
		if not saved_views is Dictionary:
			push_error("Invalid camera data for the sleep bake.")
			quit(1)
			return
		sleep_views = saved_views
	var measured_jiggle := {}
	var proof_file := OS.get_environment("CROCO_JIGGLE_PROOF")
	var subset := OS.get_environment("CROCO_CLIPS").split(",",false)
	if not subset.is_empty():
		manifest = JSON.parse_string(FileAccess.get_file_as_string(args[1].path_join("clips.json")))
		for saved in manifest.values():
			for k in ["frames","fps","side","columns","bite"]:
				if saved.has(k): saved[k] = int(saved[k])
	var living = JSON.parse_string(FileAccess.get_file_as_string(args[2].get_basename()+".living.json"))
	for clip in CLIPS + living.keys():
		if not subset.is_empty() and clip not in subset: continue
		camera.position.y = 1.28
		actor.scale = Vector3.ONE
		camera.look_at(Vector3(0, 0.55, 0), Vector3.UP)
		player.play(clip)
		player.advance(0)
		if jiggle: jiggle.prepare(player, clip)
		var seconds := player.get_animation(clip).length
		var count := ceili(seconds * FPS - 0.001)
		var cols := maxi(COLS, ceili(float(count) / floori(float(MAX_SHEET) / SIDE)))
		var sheet := Image.create_empty(SIDE * cols, SIDE * ceili(float(count) / cols), false, Image.FORMAT_RGBA8)
		var mouth := []
		if jiggle and not proof_file.is_empty() and living.has(clip):
			var samples := []
			for f in count:
				var tick := mini(roundi(float(f) * jiggle.HZ / FPS), jiggle.right.size()-1)
				var r: Vector3 = jiggle.right[tick]
				var l: Vector3 = jiggle.left[tick]
				samples.append([r.x,r.y,r.z,l.x,l.y,l.z])
			measured_jiggle[clip]=samples
		for i in count:
			var t := float(i) / FPS
			if sleep_views.has(clip):
				var pose_view: Array = sleep_views[clip][i]
				camera.position.y = pose_view[0]
				camera.look_at(Vector3(0, pose_view[1], 0),Vector3.UP)
				actor.scale.y = pose_view[2]
				if pose_view.size()>3:
					actor.scale.x = pose_view[3]
					actor.scale.z = pose_view[3]
			player.seek(t, true)
			if jiggle: jiggle.apply(t, true)
			if clip in ["Berry_Hop", "Berry_Scoop"]:
				var uv := camera.unproject_position(marker.global_position) / Vector2(view.size)
				mouth.append([snappedf(uv.x, 0.00001), snappedf(1.0-uv.y,0.00001)])
			await RenderingServer.frame_post_draw
			var frame := view.get_texture().get_image()
			frame.resize(SIDE, SIDE, Image.INTERPOLATE_LANCZOS)
			frame.convert(Image.FORMAT_RGBA8)
			sheet.blit_rect(frame, Rect2i(0, 0, SIDE, SIDE), Vector2i((i % cols) * SIDE, (i / cols) * SIDE))
		if sheet.save_webp(args[1].path_join(clip + ".webp"), true, 0.91) != OK:
			quit(1)
			return
		manifest[clip] = {"frames": count, "fps": FPS, "side": SIDE, "columns": cols}
		if living.has(clip):
			manifest[clip]["routine"] = living[clip]
		if not mouth.is_empty():
			manifest[clip]["mouth"] = mouth
			manifest[clip]["bite"] = 47 if clip == "Berry_Hop" else 49
	var file := FileAccess.open(args[1].path_join("clips.json"), FileAccess.WRITE)
	file.store_string(JSON.stringify(manifest, "\t"))
	if not proof_file.is_empty():
		FileAccess.open(proof_file,FileAccess.WRITE).store_string(JSON.stringify(measured_jiggle))
	quit()
