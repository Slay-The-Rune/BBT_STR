extends RefCounted
## Frame-addressable choreography shared by the reel and the preview keys.
## This visual timing study runs independently of combat, damage and game RNG.

enum Move { GUARD, LEFT, RIGHT, SLIP_LEFT, SLIP_RIGHT, LEAN, INTERRUPT, FLURRY }
const FPS := 60.0
const LENGTH := 840
const PUNCH_CONTACT := 14.0
const STARTS := [0, 78, 160, 242, 336, 430, 526, 672]
const HIT := 9
const FOE := 10

var frame := 0.0
var automatic := true
var cues: Array[Vector3] = []
var selected := Move.GUARD
var section := 0
var lock_until := -1.0

# Signed hand extensions, defensive lean, knockback and impact accents.
var fists := Vector2.ZERO
var returning := Vector2.ZERO
var slip := 0.0
var back := 0.0
var lag := 0.0
var recoil := 0.0
var flash := 0.0
var incoming := 0.0
var windup := 0.0
var stagger := 0.0
var drop := 282.0
var impact_age := 999.0
var contact := 0.0
var interrupted := false


func _init() -> void:
	replay()


func replay() -> void:
	automatic = true
	cues.clear()
	selected = Move.GUARD
	lock_until = -1.0
	# Events are (time, action, screen direction). A dodge and a punch can overlap.
	_add(93, Move.LEFT)
	_add(175, Move.RIGHT)
	_dodge(267, Move.SLIP_LEFT, 1)
	_dodge(361, Move.SLIP_RIGHT, -1)
	_dodge(455, Move.LEAN, 1)
	_break_punch(573, -1)
	_break_punch(641, 1)
	for i in 4:
		_add(685 + 25*i, Move.LEFT if i%2 == 0 else Move.RIGHT)
	seek(0)


func _add(at: float, kind: int, side := 0.0) -> void:
	cues.append(Vector3(at, kind, side))


func _dodge(at: float, kind: int, side: float) -> void:
	_add(at, kind)
	_add(at + 14, FOE, side)


func _break_punch(at: float, side: float) -> void:
	_add(at - 10, Move.LEFT if side < 0 else Move.RIGHT)
	_add(at, FOE, side)
	_add(at, HIT, side)


func command(kind: int) -> void:
	if automatic:
		cues.clear()
		automatic = false
		frame = 0.0
		lock_until = -1.0
	if frame < lock_until:
		return
	if kind == Move.INTERRUPT:
		# Capture a punch already in flight. With an idle player, demonstrate
		# a windup and a strike that lands four frames before our own.
		var hand := 0.0
		for event in cues:
			if frame >= event.x and frame - event.x < PUNCH_CONTACT:
				if int(event.y) in [Move.LEFT, Move.RIGHT]:
					hand = -1.0 if int(event.y) == Move.LEFT else 1.0
		if hand == 0.0:
			_break_punch(frame + 33, -1.0)
			lock_until = frame + 71
		else:
			_add(frame, FOE, hand)
			_add(frame, HIT, hand)
			lock_until = frame + 38
	elif kind in [Move.SLIP_LEFT, Move.SLIP_RIGHT, Move.LEAN]:
		_dodge(frame, kind, -1.0 if kind == Move.SLIP_RIGHT else 1.0)
		lock_until = frame + 25
	else:
		for event in cues:
			if int(event.y) in [Move.LEFT, Move.RIGHT]:
				var age := frame - event.x
				if age < (26.0 if int(event.y) == kind else 15.0):
					return
		_add(frame, kind)
	selected = kind
	seek(frame)


func step(delta: float) -> void:
	seek(frame + delta)


func _punch(t: float) -> float:
	if t < 0.0 or t > 38.0:
		return 0.0
	# Linear extension here: the torso, elbow and wrist already use their
	# own timing curves. A second ease would squeeze the swing into two frames.
	var draw := smoothstep(0.0, 3.0, t) * (1.0 - smoothstep(3.0, 5.0, t))
	var hit := clampf((t - 5.0) / (PUNCH_CONTACT - 5.0), 0.0, 1.0)
	var release := clampf((t - 17.0) / 14.0, 0.0, 1.0)
	var settle := smoothstep(30.0, 33.0, t) * (1.0 - smoothstep(33.0, 38.0, t))
	return hit * (1.0 - release) - 0.41 * draw - 0.10 * settle


func _evade(t: float) -> float:
	var lean := smoothstep(0.0, 12.0, t) * (1.0 - smoothstep(23.0, 44.0, t))
	return lean - 0.055 * smoothstep(37.0, 44.0, t) * (1.0 - smoothstep(44.0, 51.0, t))


func seek(tick: float) -> void:
	frame = fposmod(tick, LENGTH) if automatic else maxf(tick, 0.0)
	if automatic:
		for i in STARTS.size():
			if frame >= STARTS[i]:
				section = i
		selected = section
	elif not cues.is_empty() and cues[0].x < frame - 150.0:
		cues = cues.filter(func(c): return c.x >= frame - 150.0)

	fists = Vector2.ZERO
	returning = Vector2.ZERO
	slip = 0.0
	back = 0.0
	lag = 0.0
	recoil = 0.0
	flash = 0.0
	incoming = 0.0
	windup = 0.0
	stagger = 0.0
	drop = 282.0
	contact = 0.0
	impact_age = 999.0
	interrupted = false
	var last_hit := -1000.0
	for event in cues:
		if int(event.y) == HIT and frame >= event.x:
			last_hit = maxf(last_hit, event.x)

	for event in cues:
		var kind := int(event.y)
		var t := frame - event.x
		if t < -37 or t > 75:
			continue
		var side := event.z
		match kind:
			Move.LEFT, Move.RIGHT:
				var hand := 0 if kind == Move.LEFT else 1
				if t < 0.0:
					continue
				if last_hit >= event.x:
					# Hold the interrupted pose on impact, then tear both hands
					# away. Never finish an interrupted punch or emit a late hit.
					var frozen := _punch(last_hit - event.x)
					fists[hand] = frozen * (1.0 - smoothstep(3, 11, frame - last_hit))
					continue
				fists[hand] = _punch(t)
				returning[hand] = sin(PI * clampf((t - 17.0) / 14.0, 0.0, 1.0))
				var age := t - PUNCH_CONTACT
				if age >= 0 and age < 24:
					var dir := 1.0 if hand == 0 else -1.0
					stagger = dir * smoothstep(0, 4, age) * (1.0 - smoothstep(5, 20, age))
					if age < impact_age:
						impact_age = age
						contact = -dir
			Move.SLIP_LEFT, Move.SLIP_RIGHT:
				var direction := -1.0 if kind == Move.SLIP_LEFT else 1.0
				slip += direction * _evade(t)
				lag += direction * (_evade(t) - _evade(t - 4))
			Move.LEAN:
				back = maxf(back, _evade(t))
			FOE:
				if t <= 27:
					var anticipation := smoothstep(-32, -12, t) * (1.0 - smoothstep(-12, -4, t))
					windup += -side * anticipation
					incoming += -side * smoothstep(-12, 0, t) * (1.0 - smoothstep(5, 25, t))
			HIT:
				if t >= -30 and t < 28:
					drop = 248.0
				if t >= 0 and t < 54:
					var snap := smoothstep(3, 11, t) * (1.0 - smoothstep(15, 39, t))
					var bounce := smoothstep(31, 40, t) * (1.0 - smoothstep(40, 53, t))
					recoil = -side * (snap - 0.105 * bounce)
					flash = 1.0 - smoothstep(2, 10, t)
					impact_age = t
					interrupted = true
					contact = side
	if back > 0 or (automatic and selected == Move.LEAN):
		drop = 126.0
	windup = clampf(windup, -1.0, 1.0)
	incoming = clampf(incoming, -1.0, 1.0)
