extends SceneTree
## Standalone visual check. Reads the installed game's pack and the built mod.
## Space pauses, arrows step one frame, S toggles quarter speed, 1/2/3 select poses.

const POSE := "res://BBT_STR/spine/punch_construct/boxing.gd"
const FPS := 60
const HALF := 120
const CONTACT := 64

var actor
var frame := 0.0
var playing := true
var slow := false


func _initialize() -> void:
	call_deferred("_start")


func _start() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 3:
		push_error("Expected Spine extension, game PCK and mod PCK paths.")
		quit(1)
		return
	if not ClassDB.class_exists("SpineSprite"):
		GDExtensionManager.load_extension(args[0])
	if not ClassDB.class_exists("SpineSprite") or not ProjectSettings.load_resource_pack(args[1], false) \
			or not ProjectSettings.load_resource_pack(args[2], false):
		push_error("Check the local Spine extension and both packs.")
		quit(1)
		return
	var script = load(POSE)
	if not script or not script.can_instantiate() or not ResourceLoader.exists(script.SKELETON):
		push_error("Pose or skeleton unavailable.")
		quit(1)
		return

	var background := ColorRect.new()
	background.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	background.material = ShaderMaterial.new()
	background.material.shader = load("res://stage.gdshader")
	root.add_child(background)
	actor = script.new()
	root.add_child(actor)
	actor.position = Vector2(490, 731)
	actor.scale = Vector2.ONE * 0.77
	root.window_input.connect(_key)
	_title()
	_sample()


func _sample() -> void:
	var tick := fposmod(frame, HALF)
	var side := 1.0 if frame < HALF else -1.0
	var charge := smoothstep(24, 53, tick) * (1.0 - smoothstep(53, 62, tick))
	var extension := smoothstep(53, CONTACT, tick) * (1.0 - smoothstep(68, 93, tick))
	var phase := TAU * frame / HALF
	var sway := Vector2(7 * sin(phase * 0.5), 5 * sin(phase * 2.0))
	actor.sample(extension * side, charge * side, sway)


func _process(delta: float) -> bool:
	if actor and playing:
		frame = fposmod(frame + minf(delta, 0.05) * FPS * (0.25 if slow else 1.0), HALF * 2)
		_sample()
	return false


func _title() -> void:
	var mode := "0.25x" if slow else "1x"
	if not playing:
		mode = "Frame %03d" % floori(frame)
	root.title = "Punch Construct   /   %s      Space   ·   ←  →   ·   S   ·   1  2  3" % mode


func _key(event: InputEvent) -> void:
	if not event is InputEventKey or not event.pressed:
		return
	var key: Key = event.keycode
	if event.echo and key not in [KEY_LEFT, KEY_RIGHT]:
		return
	match key:
		KEY_ESCAPE:
			quit()
		KEY_SPACE:
			playing = not playing
		KEY_S:
			slow = not slow
		KEY_LEFT, KEY_RIGHT:
			playing = false
			frame = fposmod(floorf(frame) + (1 if key == KEY_RIGHT else -1), HALF * 2)
		KEY_1, KEY_2, KEY_3:
			playing = false
			frame = [0, CONTACT, HALF + CONTACT][key - KEY_1]
		_:
			return
	_title()
	_sample()
