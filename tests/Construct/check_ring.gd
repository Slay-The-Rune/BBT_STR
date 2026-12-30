extends SceneTree
## Check both hands after a slip and retain the previous point of contact.
## Arguments match the standalone pose viewer.

var failed := false


func _initialize() -> void:
	call_deferred("_check")


func check(ok: bool, message: String) -> void:
	if not ok:
		failed = true
		push_error(message)


func _check() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 3:
		quit(1)
		return
	if not ClassDB.class_exists("SpineSprite"):
		GDExtensionManager.load_extension(args[0])
	if not ClassDB.class_exists("SpineSprite") or not ProjectSettings.load_resource_pack(args[1], false) \
			or not ProjectSettings.load_resource_pack(args[2], false):
		quit(1)
		return
	var ring = load("res://BBT_STR/spine/punch_construct/ring.gd").new()
	root.add_child(ring)
	ring.setup({}, 182, true)
	var weave := Vector3(-100,0,-100)
	for side in [-1, 1]:
		var hand := 0 if side < 0 else 1
		var motion := Vector4(1,3,2,0)
		var feedback := Vector4(-side,side,2,0)
		var series := Vector4(0,4,1,1)
		var hp := Vector4(80,0,51,0)
		ring.show_frame(30,Vector4(side,1,0,0),motion,feedback,16,series,0,-side,hp,Vector4(30,15,9,-100),weave)
		var fist: Vector2 = ring.player.position + ring.player._arms[hand].knuckles
		var error := fist.distance_to(ring.enemy.position + Vector2(50*side,-482))
		check(error < 1.0,"same-side counter did not return to target")
		check(ring.gloves.z_index < ring.player.z_index, "retracting fist covers the pilot")
		var point: Vector2 = ring._impact_at
		feedback.w = 8
		ring.show_frame(38,Vector4(-side*0.08,0.41,0,0),Vector4(1,0,0,0),feedback,16,
			series,0,-side,hp,Vector4(38,15,9,-100),weave)
		check(ring._impact_at == point,"contact migrated to the second hand")
	print("Boxing ring checks ", "failed" if failed else "passed")
	quit(1 if failed else 0)
