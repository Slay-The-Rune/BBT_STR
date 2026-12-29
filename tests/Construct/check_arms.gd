extends SceneTree
## Sample the actual player rig in the exported pack. This test needs no save
## or installed game, and checks projected angles in the player's own view.

const Motion = preload("res://motion.gd")
const PLAYER := "res://BBT_STR/spine/punch_construct/shell.gd"
var failed := false


func check(ok: bool, label: String) -> void:
	if not ok:
		failed = true
		push_error(label)


func _initialize() -> void:
	call_deferred("_check_arms")


func _check_arms() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not ProjectSettings.load_resource_pack(args[0], false):
		push_error("Provide the absolute path to the built mod PCK after --")
		quit(1)
		return
	var actor = load(PLAYER).new()
	root.add_child(actor)
	var clock := Motion.new()
	var contacts := 0
	var peak := 0.0
	var previous := [Vector2.ZERO, Vector2.ZERO]
	for frame in Motion.LENGTH:
		clock.seek(frame)
		actor.sample(frame/Motion.FPS, clock.fists.x, clock.fists.y, clock.slip, clock.back,
			clock.recoil, clock.flash, clock.lag, clock.returning)
		for i in 2:
			var arm = actor._arms[i]
			var upper: Vector2 = arm.elbow - arm.mount
			var fore: Vector2 = arm.knuckles - arm.elbow
			check(upper.is_finite() and fore.is_finite(), "finite joints")
			if frame > 0:
				peak = maxf(peak, previous[i].distance_to(arm.knuckles))
			previous[i] = arm.knuckles
			if clock.fists[i] == 1.0 and clock.impact_age == 0.0 and not clock.interrupted:
				var angle := absf(rad_to_deg(upper.angle_to(actor.heart - actor.hip)))
				var elbow := absf(rad_to_deg(fore.angle_to(-upper)))
				print("contact %d | torso to upper arm %.1f | elbow %.1f" % [frame,angle,elbow])
				check(absf(angle-90.0) < 5.0, "arm across torso")
				check(elbow > 60.0 and elbow < 110.0, "bent elbow")
				check(arm.knuckles.distance_to(Vector2(arm.side*50,-396)) < 1.0, "glove at target")
				contacts += 1
	print("maximum wrist displacement per frame: %.2f" % peak)
	check(contacts == 6, "two individual strikes and four alternating punches")
	if not failed:
		print("PASS 840 frames of player rig")
	quit(1 if failed else 0)
