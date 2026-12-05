extends SceneTree
# Bake Croco's dust poof (the note left at his feet vanishing, PutAwayGround) into a flipbook the
# app plays at the note. Seen through the pet camera, so it sits on his desk like the note does.
# Every layer is an opaque cel shape, so it composites cleanly over any wallpaper:
#   flash   - a starburst on top of everything, biggest on frame 1, that hides the note going
#   puffs   - lumpy three-tone dust balls that pop out past full size, billow up and out, and
#             erode from their outline inward through big noise holes
#   skirt   - flattened dust rolling out along the desk, eroding first, so the poof sits on it
#   specks  - flecks flung out that fall back
#   streaks - tapered speed lines thrown out in the first frames
# Usage: godot --path <stage> --script res://bake_fx.gd -- <out dir>
const FRAMES := 30                     # at 60 fps: the last half second of Life_SignPutAwayGround
const PX := 2                          # pixels per plate point in the sheet
const SUPER := 2                       # rendered this many times bigger, then shrunk (smooth cut edges)
const BOX := Vector2(140.0, 92.0)      # the frame, in plate points
const ANCHOR := Vector2(70.0, 28.0)    # where the note lay (its middle, on the desk), from the frame's bottom left
const GROW := 1.2                      # the poof drawn this much bigger than the pet's own scale, to swallow the note
const POINT := 1.42 / 194.0 / GROW     # world units per plate point
const EYE := Vector3(-2.4, 1.28, 2.8)  # the pet camera (bake.gd)
const LOOK := Vector3(0.0, 0.55, 0.0)
const SEED := 20261202
const GONE := 29                       # the last frame anything shows

const DUST := """
shader_type spatial;
render_mode unshaded, cull_back;
uniform sampler2D noise_tex : filter_linear, repeat_enable;
uniform vec3 hi : source_color = vec3(1.0, 0.969, 0.902);
uniform vec3 mid : source_color = vec3(0.925, 0.855, 0.725);
uniform vec3 lo : source_color = vec3(0.776, 0.667, 0.506);
uniform float erode = 0.0;
uniform float lump = 0.24;
uniform vec2 seed = vec2(0.0);
uniform vec2 boil = vec2(0.0);
void vertex() {
	float n = texture(noise_tex, UV * vec2(2.0, 1.0) + seed + boil).r;
	VERTEX += NORMAL * (n - 0.5) * lump;
}
void fragment() {
	vec3 l = normalize(vec3(-0.45, 0.8, 0.4));
	float d = dot(normalize(NORMAL), l);
	vec3 c = mix(lo, mid, smoothstep(-0.3, -0.24, d));
	c = mix(c, hi, smoothstep(0.44, 0.5, d));
	// Erode from the outline inward: big noise holes, the silhouette going first.
	float rim = 1.0 - clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0);
	float n = texture(noise_tex, UV * vec2(1.2, 0.6) + seed * 1.7).r;
	float e = n * 0.7 + (1.0 - rim) * 0.3;
	if (e < erode) discard;
	c = mix(c, hi, (1.0 - smoothstep(erode, erode + 0.05, e)) * step(0.001, erode) * 0.8);
	ALBEDO = c;
}
"""

const STAR := """
shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, blend_mix;
uniform vec3 core : source_color = vec3(1.0, 1.0, 0.98);
uniform vec3 rim : source_color = vec3(1.0, 0.937, 0.792);
uniform vec3 outline : source_color = vec3(0.776, 0.667, 0.506);
uniform float points = 8.0;
uniform float spike = 0.5;
uniform float spin = 0.0;
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float a = atan(p.y, p.x) + spin;
	float edge = 1.0 - spike + spike * pow(abs(cos(a * points * 0.5)), 5.0);
	float r = length(p);
	if (r > edge) discard;
	vec3 c = mix(core, rim, smoothstep(edge * 0.5, edge * 0.62, r));
	ALBEDO = mix(c, outline, step(edge * 0.86, r));
	ALPHA = 1.0;
}
"""

var view := SubViewport.new()
var camera := Camera3D.new()
var noise := NoiseTexture2D.new()
var rng := RandomNumberGenerator.new()
var puffs := []
var skirt := []
var specks := []
var streaks := []
var flash: MeshInstance3D
var right: Vector3     # along the desk, your right
var toward: Vector3    # along the desk, toward you


func _initialize() -> void:
	bake.call_deferred()


func shader(code: String) -> ShaderMaterial:
	var m := ShaderMaterial.new()
	var s := Shader.new()
	s.code = code
	m.shader = s
	return m


func dust_material(seed: Vector2, colors := []) -> ShaderMaterial:
	var m := shader(DUST)
	m.set_shader_parameter("noise_tex", noise)
	m.set_shader_parameter("seed", seed)
	if colors.size() == 3:
		m.set_shader_parameter("hi", colors[0])
		m.set_shader_parameter("mid", colors[1])
		m.set_shader_parameter("lo", colors[2])
	return m


func flat(color: Color) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = color
	return m


func add(parent: Node3D, mesh: Mesh, material: Material) -> MeshInstance3D:
	var node := MeshInstance3D.new()
	node.mesh = mesh
	node.material_override = material
	parent.add_child(node)
	return node


func sphere(segments: int) -> SphereMesh:
	var mesh := SphereMesh.new()
	mesh.radius = 1.0
	mesh.height = 2.0
	mesh.radial_segments = segments
	mesh.rings = segments / 2
	return mesh


func ease_out(u: float) -> float:
	u = clampf(u, 0.0, 1.0)
	return 1.0 - pow(1.0 - u, 3.0)


func pop(u: float, peak: float) -> float:
	# 0 -> past full size -> settles at 1.
	u = clampf(u, 0.0, 1.0)
	if u < 0.6:
		return peak * ease_out(u / 0.6)
	return lerpf(peak, 1.0, smoothstep(0.0, 1.0, (u - 0.6) / 0.4))


func along(a: float, squash: float) -> Vector3:
	return right * cos(a) + toward * sin(a) * squash


func build(space: Node3D) -> void:
	rng.seed = SEED
	var ball := sphere(24)
	# Puffs: a ring round where the note lay, bursting out along the desk and up, plus a big heart.
	for i in 9:
		var a := TAU * i / 9.0 + rng.randf_range(-0.3, 0.3)
		var out := along(a, 0.6)
		puffs.append({"node": add(space, ball, dust_material(Vector2(rng.randf(), rng.randf()))),
					  "from": Vector3(0, 0.05, 0) + out * 0.03,
					  "to": Vector3(0, rng.randf_range(0.07, 0.13) + max(0.0, sin(a)) * 0.03, 0) + out * rng.randf_range(0.13, 0.19),
					  "drift": out * 0.0022 + Vector3(0, rng.randf_range(0.0018, 0.003), 0),
					  "size": rng.randf_range(0.068, 0.095), "start": rng.randi_range(0, 2), "erode": rng.randi_range(12, 16)})
	puffs.append({"node": add(space, ball, dust_material(Vector2(0.37, 0.61))), "from": Vector3(0, 0.05, 0),
				  "to": Vector3(0, 0.13, 0), "drift": Vector3(0, 0.0032, 0), "size": 0.12, "start": 0, "erode": 11})
	# Skirt: flattened dust rolling out along the desk, overlapping into one low wave.
	var shade := [Color(0.96, 0.92, 0.83), Color(0.85, 0.76, 0.6), Color(0.72, 0.61, 0.45)]
	var low := sphere(16)
	for i in 14:
		var a := TAU * i / 14.0 + rng.randf_range(-0.12, 0.12)
		skirt.append({"node": add(space, low, dust_material(Vector2(rng.randf(), rng.randf()), shade)),
					  "dir": along(a, 0.6), "reach": rng.randf_range(0.17, 0.23),
					  "size": rng.randf_range(0.045, 0.062), "start": rng.randi_range(0, 2), "erode": rng.randi_range(8, 12)})
	# Specks: flecks flung out that fall back.
	var fleck := flat(Color(0.66, 0.55, 0.4))
	var bead := sphere(8)
	for i in 14:
		var a := TAU * i / 14.0 + rng.randf_range(-0.25, 0.25)
		var out := along(a, 0.35)
		specks.append({"node": add(space, bead, fleck), "start": rng.randi_range(2, 5), "size": rng.randf_range(0.011, 0.016),
					   "from": Vector3(0, rng.randf_range(0.05, 0.11), 0) + out * 0.15,
					   "v": out * rng.randf_range(0.016, 0.024) + Vector3(0, rng.randf_range(0.016, 0.026), 0)})
	# Streaks: tapered speed lines thrown out over the top, in the screen's plane.
	var cone := CylinderMesh.new()
	cone.top_radius = 0.0
	cone.bottom_radius = 1.0
	cone.height = 2.0
	cone.radial_segments = 8
	var line := flat(Color(0.776, 0.667, 0.506))
	var bx := camera.global_transform.basis.x
	var by := camera.global_transform.basis.y
	for i in 7:
		var a := deg_to_rad(12.0 + 156.0 * i / 6.0) + rng.randf_range(-0.1, 0.1)
		streaks.append({"node": add(space, cone, line), "dir": (bx * cos(a) + by * sin(a)).normalized(),
						"reach": rng.randf_range(0.11, 0.14)})
	# Flash: a starburst facing you, over everything.
	var quad := QuadMesh.new()
	quad.size = Vector2(2, 2)
	var star := shader(STAR)
	star.render_priority = 10
	flash = add(space, quad, star)


func pose_puffs(f: int) -> void:
	for p in puffs:
		var t := float(f - p.start)
		var node: MeshInstance3D = p.node
		node.visible = t >= 0.0 and f <= GONE
		var wear := smoothstep(float(p.erode), float(GONE), float(f))
		var size: float = p.size * pop(t / 8.0, 1.24) * (1.0 - 0.35 * wear)
		node.position = p.from.lerp(p.to, ease_out(t / 8.0)) + p.drift * max(0.0, t - 6.0)
		node.scale = Vector3(size, size * 0.92, size)
		var m: ShaderMaterial = node.material_override
		m.set_shader_parameter("erode", pow(clampf((f - p.erode) / float(GONE - p.erode), 0.0, 1.0), 0.8) * 0.95)
		m.set_shader_parameter("boil", Vector2(0.006, 0.003) * f)
	for g in skirt:
		var t := float(f - g.start)
		var node: MeshInstance3D = g.node
		node.visible = t >= 0.0 and f < 25
		var size: float = g.size * pop(t / 10.0, 1.3)
		node.position = g.dir * (0.03 + g.reach * ease_out(t / 12.0)) + Vector3(0, size * 0.3 + 0.0012 * max(0.0, t), 0)
		node.scale = Vector3(size * 1.6, size * 0.6, size * 1.6)
		var m: ShaderMaterial = node.material_override
		m.set_shader_parameter("erode", clampf((f - g.erode) / (24.0 - g.erode), 0.0, 1.0) * 0.95)
		m.set_shader_parameter("boil", Vector2(0.006, 0.003) * f)


func pose_accents(f: int) -> void:
	for k in specks:
		var t := float(f - k.start)
		var node: MeshInstance3D = k.node
		node.visible = t >= 0.0 and t < 16.0
		node.position = k.from + k.v * t + Vector3(0, -0.0017 * t * t, 0)
		node.visible = node.visible and node.position.y > 0.0   # not through the desk
		var size: float = k.size * (1.0 - t / 16.0)
		node.scale = Vector3(size, size, size)
	var facing := camera.global_transform.basis.z
	for s in streaks:
		var node: MeshInstance3D = s.node
		var u := float(f) / 6.0
		node.visible = f < 6
		var length := 0.05 * sin(PI * clampf(u + 0.15, 0.0, 1.0))
		node.position = Vector3(0, 0.08, 0) + s.dir * (s.reach + 0.12 * ease_out(u))
		node.basis = Basis(s.dir.cross(facing).normalized(), s.dir, facing).orthonormalized()
		node.scale = Vector3(0.007, max(length, 0.0001), 0.007)
	var sizes := [0.15, 0.19, 0.11]
	flash.visible = f < sizes.size()
	var r: float = sizes[min(f, sizes.size() - 1)]
	flash.global_transform = Transform3D(camera.global_transform.basis.scaled(Vector3(r, r, r)), Vector3(0, 0.13, 0))
	flash.material_override.set_shader_parameter("spin", 0.22 * f)


func setup() -> void:
	view.size = Vector2i(int(BOX.x) * PX * SUPER, int(BOX.y) * PX * SUPER)
	view.transparent_bg = true
	view.msaa_3d = Viewport.MSAA_4X
	view.world_3d = World3D.new()
	view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(view)
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0, 0, 0, 0)
	view.world_3d.environment = env
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = BOX.y * POINT
	view.add_child(camera)
	camera.global_position = EYE - LOOK
	camera.look_at(Vector3.ZERO, Vector3.UP)
	camera.h_offset = (BOX.x * 0.5 - ANCHOR.x) * POINT
	camera.v_offset = (BOX.y * 0.5 - ANCHOR.y) * POINT
	camera.current = true
	right = Vector3(camera.global_transform.basis.x.x, 0, camera.global_transform.basis.x.z).normalized()
	toward = Vector3(camera.global_transform.basis.z.x, 0, camera.global_transform.basis.z.z).normalized()
	var fast := FastNoiseLite.new()
	fast.seed = SEED
	fast.frequency = 0.02
	fast.fractal_octaves = 2
	noise.noise = fast
	noise.width = 256
	noise.height = 256
	noise.seamless = true


func bake() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		push_error("Usage: bake_fx.gd -- <out dir>")
		quit(1)
		return
	var out: String = args[0]
	setup()
	await noise.changed
	var space := Node3D.new()
	view.add_child(space)
	build(space)
	var cell := Vector2i(int(BOX.x) * PX, int(BOX.y) * PX)
	var columns := 6
	var rows := int(ceil(float(FRAMES) / columns))
	var sheet := Image.create_empty(cell.x * columns, cell.y * rows, false, Image.FORMAT_RGBA8)
	for f in FRAMES:
		pose_puffs(f)
		pose_accents(f)
		await RenderingServer.frame_post_draw
		await RenderingServer.frame_post_draw
		var image := view.get_texture().get_image()
		image.resize(cell.x, cell.y, Image.INTERPOLATE_LANCZOS)
		image.convert(Image.FORMAT_RGBA8)
		sheet.blit_rect(image, Rect2i(Vector2i.ZERO, cell), Vector2i((f % columns) * cell.x, (f / columns) * cell.y))
	DirAccess.make_dir_recursive_absolute(out)
	if sheet.save_webp(out.path_join("Poof.webp"), true, 0.91) != OK:
		push_error("Could not save the poof sheet")
		quit(1)
		return
	var meta := {"frames": FRAMES, "fps": 60, "columns": columns, "px_per_pt": PX,
				 "box": [BOX.x, BOX.y], "anchor": [ANCHOR.x, ANCHOR.y]}
	var file := FileAccess.open(out.path_join("poof.json"), FileAccess.WRITE)
	if file == null:
		push_error("Could not write the poof metadata")
		quit(1)
		return
	file.store_string(JSON.stringify(meta, "\t"))
	file.close()
	print("Baked the dust poof: %d frames" % FRAMES)
	quit()
