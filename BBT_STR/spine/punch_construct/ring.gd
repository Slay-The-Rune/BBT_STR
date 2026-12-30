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

var enemy := Opponent.new()
var player := Shell.new()
var paint := Paint.new()
var display := Ringside.new()
var water := ColorRect.new()
var gloves: Node2D
var _guard := false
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


func _punch(age: float) -> float:
	var chamber := smoothstep(0, 3, age) * (1.0 - smoothstep(3, 5, age))
	var extend := clampf((age-5.0)/9.0, 0.0, 1.0)
	var release := clampf((age-17.0)/14.0, 0.0, 1.0)
	var settle := smoothstep(30, 33, age) * (1.0 - smoothstep(33,38,age))
	return extend * (1.0-release) - 0.41*chamber - 0.10*settle


func _reach(f: float, start: float, timing: Vector4, cue: Vector4) -> float:
	var age := 2.0*(f-start)
	if start == timing.x and start >= 0:
		var stuck := _punch(2.0*(timing.y-start))
		return stuck * (1.0 - smoothstep(3, 11, 2.0*(f-timing.y)))
	if _guard and age < 14.0:
		return minf(_punch(age), 0.73)
	if int(cue.z) == GUARD and absf(start + 7 + cue.w - f) < 0.01 and age >= 14:
		return 0.73 * (1.0 - smoothstep(14,24,age))
	return _punch(age)


func _weave(age: float) -> float:
	return smoothstep(0,4,age) * (1.0 - smoothstep(11.5,17.5,age))


func show_frame(f: float, starts: Vector4, timing: Vector4, cue: Vector4,
		flags: int, duration: float, count: int, hints: int, struck_side: int, health: Vector4,
		schedule: Vector3, evade: Vector3) -> void:
	display.visible = true
	tick = f
	var side := cue.x
	var beat := timing.w
	var impact := int(cue.z)
	var age := cue.w * 2.0
	var hurt_age := (f - timing.y) * 2.0
	var dizzy := smoothstep(3,11,hurt_age)*(1.0-smoothstep(15,39,hurt_age))
	dizzy -= 0.105*smoothstep(31,40,hurt_age)*(1.0-smoothstep(40,53,hurt_age))
	var flash := 1.0 - smoothstep(2,10,hurt_age)
	var kick := Vector2(cos(age*1.3),sin(age*1.7)) * (1.0-smoothstep(0,10,age))
	kick *= 7.0 if impact in [HURT, COUNTER] else 2.3
	if impact == EVADED:
		kick = Vector2.ZERO
	var t := f/30.0
	var dodge_age := 2.0*(f-starts.z)
	var lean := smoothstep(0, 9, dodge_age) * (1.0 - smoothstep(22, 37, dodge_age))
	# Return to center during a buffered follow-up. Contact must be in
	# range even when the striking hand is on the same side as the slip.
	var last := maxf(starts.x, starts.y)
	if last > starts.z:
		lean *= 1.0 - smoothstep(0.0, 12.0, 2.0*(f-last))
	_guard = (hints & 32) != 0
	var left := _reach(f, starts.x, timing, cue)
	var right := _reach(f, starts.y, timing, cue)
	var recovery := Vector2.ZERO
	for i in 2:
		if starts[i] != timing.x:
			recovery[i] = sin(PI*clampf((2.0*(f-starts[i])-17.0)/14.0, 0.0, 1.0))
	var heavy := (flags & 8) != 0
	var stopped := (flags & 2) != 0
	var missed := (flags & 4) != 0
	var opened := (flags & 16) != 0
	# The first flash, exposed cheek and incoming glove share a single lane.
	# Freeze the actual chamber depth at an interruption, then recoil from it.
	var tell_age := schedule.x - beat
	var recover := f - timing.z
	var draw_time := 9.0 if heavy else 7.0
	var wind := smoothstep(0, draw_time, tell_age) * (1.0 - smoothstep(-schedule.y,0,-beat))
	var blow := smoothstep(-schedule.y, 0, -beat)*(1.0-smoothstep(3,13,-beat))
	if stopped:
		wind = smoothstep(0,draw_time,tell_age-recover)*(1.0-smoothstep(0,5,recover))
		blow = 0
	enemy.glint = side * (1.0 - smoothstep(1,7,tell_age)) if (flags & 1) != 0 else 0.0
	enemy.weave = evade.y * _weave(f - evade.x)
	if evade.z >= evade.x:
		enemy.weave = evade.y * _weave(evade.z - evade.x) * (1.0 - smoothstep(0,6,f-evade.z))
	var sway := Vector2(5*sin(t*2.4),4.5*sin(t*4.8))
	var recoil := 0.0
	if impact == CLEAN or impact == COUNTER:
		recoil = -cue.y*smoothstep(0,4,age)*(1.0-smoothstep(5,20,age))
	enemy.position = Vector2(640,658) + kick
	enemy.scale = Vector2.ONE * 0.707
	enemy.open_side = side * wind
	enemy.fatigue = smoothstep(0,4,recover) * (1.0 - smoothstep(schedule.z-3,schedule.z+2,recover))
	if not opened and recover <= schedule.z:
		# A blocked follow-up resets the spark, not the longer opening.
		enemy.fatigue *= (1.0-smoothstep(0,9,age)) if impact == CLEAN else 0.0
	enemy.catch_side = 0
	if _guard:
		enemy.catch_side = (-1.0 if starts.x > starts.y else 1.0) * smoothstep(2,6,f-last)
	elif impact == GUARD:
		enemy.catch_side = cue.y * (1.0 - smoothstep(0,8,age))

	# The hook turns inward, clips the cockpit and finishes on the promised
	# side. Let the shoulder carry the elbow through the follow-through.
	var drop := 248.0
	if heavy and not stopped:
		blow = smoothstep(-schedule.y,-1,-beat)*(1.0-smoothstep(4,14,-beat))
		var arc := smoothstep(-3,5,-beat)
		enemy.sweeping = side * smoothstep(0,draw_time,tell_age)*(1.0-smoothstep(4,13,-beat))
		drop = 146 + 26 * sin(PI*arc)
		enemy.sweep = side * (-80.0 + 226.0*arc) * (1.0-smoothstep(5,13,-beat))
	else:
		enemy.sweep = 0
		enemy.sweeping = side * wind if heavy else 0.0
	enemy.sample(-side*blow, -side*wind, sway, recoil, drop)
	player.aim = enemy.face_shift
	player.position = Vector2(640,572) + kick
	player.sample(t, left, right, lean*starts.w, lean if starts.w==0 else 0.0,
		-struck_side*dizzy, flash, starts.w*sin(PI*lean)*0.5, recovery)
	# Only the passing fist can cover the cockpit. It must already be behind
	# the player when they rotate back into a same-side counter.
	gloves.z_index = 20 if blow > 0.76 and beat > -4.0 and (missed or heavy or impact == HURT) else 0
	water.material.set_shader_parameter("time_sec", t)
	water.material.set_shader_parameter("hurt", flash)
	water.material.set_shader_parameter("contact", (1.0-smoothstep(0,7,age)) if impact in [CLEAN,COUNTER] else 0.0)
	var event := roundi(f - cue.w)
	if event != _impact_frame:
		_impact_frame = event
		if impact == HURT:
			_impact_at = Vector2(640 + struck_side*64, 468) if not heavy else Vector2(640 + struck_side*48,454)
		elif impact in [GUARD,CLEAN,COUNTER]:
			_impact_at = player.position + player._arms[0 if cue.y < 0 else 1].knuckles
	var glove := enemy._left if side < 0 else enemy._right
	var fist := gloves.transform * (glove.position + glove.size * 0.5)
	display.tell = schedule.x
	display.weave = enemy.weave
	display.present(f, duration, count, flags, cue, beat, health, hints, struck_side, _impact_at, fist)
