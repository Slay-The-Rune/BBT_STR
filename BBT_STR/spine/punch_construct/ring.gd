extends Node2D
## Only the C# round advances time. The rig can be resampled after a pause,
## a duplicated render frame or a network wait without advancing a strike.

const Opponent := preload("res://BBT_STR/spine/punch_construct/boxing.gd")
const Shell := preload("res://BBT_STR/spine/punch_construct/shell.gd")
const Paint := preload("res://BBT_STR/spine/punch_construct/paint.gd")
const Ringside := preload("res://BBT_STR/spine/punch_construct/ringside.gd")
const GUARD := 1
const CLEAN := 2
const COUNTER := 3
const HURT := 5
const EVADED := 6
const JAB_STEPS := [Vector2.ZERO,Vector2(16,25),Vector2(28,40),Vector2(36,50),Vector2(40,55)]
const HOOK_STEPS := [Vector2.ZERO,Vector2(20,15),Vector2(32,25),Vector2(40,30),Vector2(44,32)]

var enemy := Opponent.new()
var player := Shell.new()
var paint := Paint.new()
var display := Ringside.new()
var water := ColorRect.new()
var gloves: Node2D
var _impact_frame := -500
var _impact_at := Vector2.ZERO
var tick := -1.0
var _spray := Node2D.new()
var _landing := 0.0


func _ready() -> void:
	water.size = Vector2(1280, 800)
	water.material = ShaderMaterial.new()
	water.material.shader = preload("res://BBT_STR/spine/punch_construct/harbour.gdshader")
	add_child(water)
	add_child(enemy)
	var shade := Polygon2D.new()
	shade.polygon = PackedVector2Array([Vector2(0,314), Vector2(1280,314), Vector2(1280,800), Vector2(0,800)])
	shade.vertex_colors = PackedColorArray([Color("09152100"), Color("09152100"),
		Color("08131ff0"), Color("08131ff0")])
	shade.z_index = 2
	add_child(shade)
	_spray.z_index = 3
	_spray.draw.connect(_draw_spray)
	_spray.visible = false
	add_child(_spray)
	paint.z_index = 4
	add_child(paint)
	gloves = enemy.face_opponent(paint.figures)
	player.z_index = 10
	paint.figures.add_child(player)
	display.z_index = 18
	add_child(display)


func setup(words: Dictionary, kind: int, active: bool) -> void:
	display.words = words
	display.kind = kind
	display.active = active


# The room actor has cleared the top edge. Fall feet first in the new view.
# Zero is contact; the legs flex under the chassis, then unfold into guard.
func land(age: float) -> void:
	display.visible = false
	var fall := clampf(1.0 + age / 12.0, 0.0, 1.0)
	var compression := smoothstep(0,2,age) * (1.0 - smoothstep(2,7,age))
	var rebound := smoothstep(5,7,age) * (1.0 - smoothstep(7,11,age))
	var kick := Vector2.DOWN * (10.0 * compression - 3.0 * rebound)
	enemy.altitude = 780.0 * (1.0 - fall * (0.30 + 0.70 * fall))
	enemy.tuck = 1.0 - smoothstep(0.36,0.98,fall)
	enemy.sink = 94.0 * compression
	enemy.position = Vector2(640,658 - enemy.altitude) + kick
	enemy.scale = Vector2.ONE * 0.707
	enemy.sample(0.0, 0.0, Vector2(0, 4.5 - 9.0 * rebound))
	player.position = Vector2(640,572) + kick
	player.advance = -1.0
	player.sample(0.0)
	water.material.set_shader_parameter("time_sec", age / 30.0)
	water.material.set_shader_parameter("contact", compression * 0.8)
	_landing = age
	_spray.visible = age >= 0 and age < 11
	_spray.queue_redraw()


func _draw_spray() -> void:
	var t := clampf(_landing / 11.0, 0.0, 1.0)
	var fade := 1.0 - smoothstep(0.35,1.0,t)
	# The rear foot meets the floor farther up the projected plane.
	for foot: Vector2 in [Vector2(449,617),Vector2(784,675)]:
		var side := signf(foot.x - 640.0)
		_spray.draw_set_transform(foot, 0.0, Vector2(1.0,0.23))
		for delay: float in [0.0, 0.18]:
			if t < delay:
				continue
			var radius := 32.0 + 212.0 * (t-delay)
			_spray.draw_arc(Vector2.ZERO,radius,0,TAU,48,Color(0.54,0.92,1.0,fade*0.8),6,true)
		_spray.draw_set_transform(Vector2.ZERO)
		for i in 12:
			var height := 54.0 + 67.0 * absf(sin(i*8.31))
			var speed := 105.0 + 17.0 * i
			var tip := foot + Vector2(side * speed * t, -4.0 * height * t * (1.0-t))
			var streak := Vector2(side * speed, 4.0 * height * (2.0*t-1.0))
			_spray.draw_line(tip - streak * 0.052,tip,Color(0.64,0.93,1.0,fade),3.5,true)


# Attack displacement is sampled from four forward poses. The last pose
# coincides with the first active contact tick, even at low frame rates.
func _drive(phase: float, hook: bool) -> Vector2:
	var steps: Array = HOOK_STEPS if hook else JAB_STEPS
	var u := clampf(phase,0.0,4.0)
	var i := mini(3,floori(u))
	var point: Vector2 = steps[i]
	return point.lerp(steps[i+1],u-i) / steps[4]


func _weave(age: float) -> float:
	return smoothstep(0,4,age) * (1.0 - smoothstep(11.5,17.5,age))


func _opponent(f: float, cue: Vector4, flags: int, attack: Vector4, evade: Vector3, kick: Vector2,
		guard: float) -> void:
	var feint := (flags & 64) != 0
	var side := guard if feint else cue.x
	var hook := (flags & 8) != 0 and not feint
	var attacking := (flags & 2) != 0
	var finishing := (flags & 32) != 0
	var interrupted := f - attack.w
	var contact := attack.x - attack.y - 2.0
	var wind := 0.0
	var blow := 0.0
	var arrival := _drive(contact + 4.0, hook)
	enemy.glint = 0.0
	if attacking:
		wind = clampf((attack.x + 0.5)/4.0,0.0,1.0) * (1.0-arrival.x)
		blow = arrival.y * (1.0 - smoothstep(2 if hook else 1, 8 if hook else 6, contact))
		var flash_age := attack.x + 1.0 - attack.z
		var light := 1.0 - smoothstep(1,4,flash_age) if flash_age >= 0 else 0.0
		enemy.glint = side * maxf(0.32*(1.0-smoothstep(0,3,attack.x)),light)
	elif feint:
		# Show the loaded shoulder, then close the glove. There is no
		# attacking flash or active hit volume on this movement.
		wind = 0.53*smoothstep(0,4,attack.x)*(1.0-smoothstep(6,13,attack.x))
	elif interrupted < 5.0:
		wind = clampf((attack.x - interrupted + 0.5)/4.0,0.0,1.0) * (1.0-smoothstep(0,5,interrupted))
	elif int(cue.z) == CLEAN and (flags & 16) != 0 and contact - cue.w >= 0 and contact - cue.w < 7.0:
		# A punish can connect while the incoming glove is still extended.
		var struck := contact - cue.w
		blow = (1.0-smoothstep(2 if hook else 1,8 if hook else 6,struck))*(1.0-smoothstep(0,4,cue.w))

	enemy.weave = evade.y * _weave(f - evade.x)
	if evade.z >= evade.x:
		enemy.weave = evade.y * _weave(evade.z - evade.x) * (1.0 - smoothstep(0,5,f-evade.z))
	enemy.open_side = side * wind
	enemy.fatigue = 0.0
	if (flags & 16) != 0:
		enemy.fatigue = smoothstep(0,4,contact) if attacking else 1.0
	if finishing:
		enemy.fatigue = 1.0 - smoothstep(10,17,cue.w)
	var recoil := 0.0
	if int(cue.z) in [CLEAN,COUNTER]:
		var force := 1.65 if finishing else 1.0
		recoil = -cue.y * force * smoothstep(0,1.6,cue.w) * (1.0-smoothstep(3,12 if finishing else 8,cue.w))
	enemy.catch_side = guard
	if feint:
		enemy.catch_side *= smoothstep(-1,3,attack.x)
	elif (flags & 4) != 0:
		enemy.catch_side *= 1.0 - smoothstep(11,16,cue.w)
	elif (flags & 16) != 0:
		enemy.catch_side *= smoothstep(2,6,cue.w)
	else:
		enemy.catch_side *= smoothstep(14,18,f-evade.x)
	var depth := 248.0
	enemy.sweeping = 0.0
	enemy.sweep = 0.0
	if hook:
		var arc := smoothstep(-3,4,contact)
		enemy.sweeping = side * maxf(wind,blow)
		depth = 146 + 26 * sin(PI*arc)
		enemy.sweep = side * (-80.0 + 226.0*arc) * (1.0-smoothstep(4,8,contact))
	var sway := Vector2(5*sin(f*0.08),4.5*sin(f*0.16))
	if finishing:
		sway.y -= 46.0*smoothstep(0,3,cue.w)*(1.0-smoothstep(5,15,cue.w))
	enemy.position = Vector2(640,658) + kick
	enemy.scale = Vector2.ONE * 0.707
	enemy.sample(-side*blow, -side*wind, sway, recoil, depth)
	gloves.z_index = 20 if attacking and blow > 0.83 and contact < 2.5 else 0


func show_frame(f: float, pose: Vector4, motion: Vector4, cue: Vector4,
		flags: int, series: Vector4, hints: int, struck_side: int, health: Vector4,
		attack: Vector4, evade: Vector3, tactics := Vector2.ZERO) -> void:
	display.visible = true
	tick = f
	var impact := int(cue.z)
	var age := cue.w * 2.0
	var force := 7.0 if impact in [HURT,COUNTER] or (flags & 32) != 0 else 2.3
	if impact == EVADED or impact == 4:
		force = 0.0
	var kick := Vector2(cos(age*1.3),sin(age*1.7)) * (1.0-smoothstep(0,8,age)) * force
	_opponent(f,cue,flags,attack,evade,kick,tactics.y)

	# Pose is sampled from exactly the same motion as the collision check.
	# Hold a blocked fist on the plate with a small, decaying vibration.
	var blocked := int(motion.z) == GUARD
	var reach := absf(pose.x)
	if blocked or (hints & 32) != 0:
		reach = minf(reach,0.72)
	var shake := sin(cue.w*PI*0.8) * (1.0-smoothstep(0,10,cue.w)) if blocked else 0.0
	var hurt := motion.y if int(motion.x) == 4 else 100.0
	var dizzy := smoothstep(0,2,hurt)*(1.0-smoothstep(4,11,hurt))
	var flash := 1.0 - smoothstep(1,5,hurt)
	var returning := Vector2.ZERO
	if int(motion.x) == 1 and motion.y >= 4:
		returning[0 if pose.x < 0 else 1] = sin(PI*reach) if not blocked else 0.0
	player.position = Vector2(640 + 6*shake,572) + kick
	player.aim = enemy.face_shift
	player.advance = minf(pose.y,1.35)
	player.sample(f/30.0, reach if pose.x < 0 else 0.0, reach if pose.x > 0 else 0.0,
		pose.z, pose.w, -motion.w*dizzy, flash, pose.z*(1.0-absf(pose.z)), returning)
	water.material.set_shader_parameter("time_sec", f/30.0)
	water.material.set_shader_parameter("hurt", flash)
	water.material.set_shader_parameter("contact", (1.0-smoothstep(0,7,age)) if impact in [CLEAN,COUNTER] else 0.0)
	var event := roundi(f - cue.w)
	if event != _impact_frame:
		_impact_frame = event
		if impact == HURT:
			_impact_at = player.position + player.heart + Vector2(struck_side*49,-68)
		elif impact in [GUARD,CLEAN,COUNTER]:
			_impact_at = player.position + player._arms[0 if cue.y < 0 else 1].knuckles
	var focus := tactics.y if tactics.y != 0 else cue.x
	var glove := enemy._left if focus < 0 else enemy._right
	var fist := gloves.transform * (glove.position + glove.size * 0.5)
	display.weave = enemy.weave
	display.tactics = tactics
	display.present(f, series, flags, cue, attack.x + 1.0 - attack.z, health, hints, struck_side, _impact_at, fist)
