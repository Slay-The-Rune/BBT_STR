extends SceneTree
## Run with Godot --headless --path tests/Construct --script res://check_motion.gd.

const Motion = preload("res://motion.gd")
var failed := false


func check(ok: bool, label: String) -> void:
	if not ok:
		failed = true
		push_error(label)


func _initialize() -> void:
	var c := Motion.new()
	c.seek(107)
	check(c.fists == Vector2.RIGHT and c.contact == -1, "left punch")
	c.seek(189)
	check(c.fists == Vector2.DOWN and c.contact == 1, "right punch")
	for target in [281, 375]:
		c.seek(target)
		check(c.incoming == c.slip and absf(c.slip) == 1.0, "slip away from the incoming glove")
	c.seek(469)
	check(c.back == 1.0 and c.incoming == -1.0 and c.drop < 150, "high punch and lean")

	for marker in [573, 641]:
		var arm := 0 if marker == 573 else 1
		c.seek(marker)
		var held: float = c.fists[arm]
		check(held > 0.25 and held < 1.0 and c.interrupted, "hit partway through the reach")
		c.seek(marker+2)
		check(c.fists[arm] == held and c.flash > 0.5, "brief freeze")
		for t in range(marker+1, marker+40):
			c.seek(t)
			check(c.stagger == 0 and c.fists[arm] <= held, "cancelled punches cannot land")
		c.seek(marker+12)
		check(absf(c.recoil) == 1 and c.fists == Vector2.ZERO, "open guard")
	for t in range(c.LENGTH):
		c.seek(t)
		check(c.fists.is_finite() and absf(c.incoming) <= 1, "valid pose")
	c.step(1)
	check(c.frame == 0 and c.fists == Vector2.ZERO and c.recoil == 0, "loop returns to guard")

	c.command(Motion.Move.LEFT)
	c.step(8)
	var at_hit: Vector2 = c.fists
	c.command(Motion.Move.INTERRUPT)
	check(not c.automatic and c.interrupted and c.fists == at_hit, "live interrupt")
	c.step(12)
	c.command(Motion.Move.RIGHT)
	check(c.fists == Vector2.ZERO and c.selected == Motion.Move.INTERRUPT, "recovery")
	c.step(30)
	c.command(Motion.Move.RIGHT)
	c.step(14)
	check(c.fists.y == 1.0 and c.contact == 1, "new strike after recovery")
	c.step(4)
	c.command(Motion.Move.LEFT)
	c.step(14)
	check(c.fists.x == 1.0 and c.contact == -1, "opposite hand can chain")
	c.replay()
	check(c.automatic and c.frame == 0, "restart")
	if not failed:
		print("PASS 840 poses, both punches and slips, lean, interrupts, recovery and alternating input")
	quit(1 if failed else 0)
