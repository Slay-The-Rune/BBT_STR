extends SceneTree
## Replay the real visual sampler at the two edges of a successful side slip.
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
	var schedule := Vector3(27,6,22)
	var weave := Vector3(-100,0,-100)
	for side in [-1, 1]:
		var hand := 0 if side < 0 else 1
		for dodge in [43, 46]:
			var start := maxi(49, dodge + 5)
			var contact := start + 7
			var inputs := Vector4(-100,-100,dodge,side)
			inputs[hand] = start
			var times := Vector4(-100,-100,48,48-contact)
			var feedback := Vector4(-side,side,2,0)
			ring.show_frame(contact,inputs,times,feedback,20,344.736,1,0,-side,Vector4(80,0,51,0),schedule,weave)
			var fist: Vector2 = ring.player.position + ring.player._arms[hand].knuckles
			# Both actors receive the same camera kick on contact.
			var error := fist.distance_to(ring.enemy.position + Vector2(50*side,-482))
			print("slip ",side," at ",dodge,", face error ",error)
			check(error < 1.0,"same-side counter did not return to target")
			check(ring.gloves.z_index < ring.player.z_index, "retracting fist covers the pilot")
			var point: Vector2 = ring._impact_at
			inputs[1-hand] = contact+2
			feedback.w = 3
			times.w -= 3
			ring.show_frame(contact+3,inputs,times,feedback,20,344.736,1,0,-side,Vector4(80,0,51,0),schedule,weave)
			check(ring._impact_at == point,"contact migrated to the second hand")
	print("Boxing ring checks ", "failed" if failed else "passed")
	quit(1 if failed else 0)
