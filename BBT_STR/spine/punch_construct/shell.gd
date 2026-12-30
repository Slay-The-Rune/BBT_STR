extends Node2D
## Back view in local screen units. The origin is the idle heart position.
## Both hands share a fist model with the opponent but extend away from us.

const CORE := preload("res://BBT_STR/spine/punch_construct/socket.gdshader")
const ARMOUR := preload("res://BBT_STR/spine/punch_construct/armour.gdshader")
const TUBE := preload("res://BBT_STR/spine/punch_construct/bellows.gdshader")
const FIST := preload("res://BBT_STR/spine/punch_construct/brass_fist.gdshader")
const SOUL := preload("res://BBT_STR/images/danmaku/soul/red/redheart.png")

class Arm:
	var side: float
	var joint: ColorRect
	var pauldron: ColorRect
	var cuff: ColorRect
	var fist: ColorRect
	var pipes: Array[Line2D] = []
	var mount := Vector2.ZERO
	var elbow := Vector2.ZERO
	var knuckles := Vector2.ZERO

var _arms: Array[Arm] = []
var _waist: Array[Line2D] = []
var _core: ColorRect
var _strip := GradientTexture1D.new()
var heart := Vector2.ZERO
var hip := Vector2.ZERO
var aim := Vector2.ZERO
var advance := -1.0


func _ready() -> void:
	_strip.gradient = Gradient.new()
	for i in 7:
		_waist.append(_tube(22.0 + (i % 3) * 2.0, 0, i in [1, 4]))
	for side in [-1.0, 1.0]:
		var arm := Arm.new()
		arm.side = side
		for i in 4:
			arm.pipes.append(_tube(22.0, 1, (i == 1 and side < 0.0) or (i == 3 and side > 0.0)))
		arm.pauldron = _panel(ARMOUR, 2)
		arm.pauldron.material.set_shader_parameter("shoulder", true)
		arm.pauldron.material.set_shader_parameter("lateral", side)
		arm.joint = _panel(ARMOUR, 2)
		arm.joint.material.set_shader_parameter("bearing", true)
		arm.cuff = _panel(ARMOUR, 3)
		arm.cuff.material.set_shader_parameter("lateral", side)
		arm.fist = _panel(FIST, 4)
		arm.fist.material.set_shader_parameter("side", -side)
		arm.fist.material.set_shader_parameter("rear", true)
		_arms.append(arm)

	_core = _panel(CORE, 7)
	_core.material.set_shader_parameter("soul", SOUL)
	sample(0.0)


func _panel(shader: Shader, depth: int) -> ColorRect:
	var panel := ColorRect.new()
	panel.mouse_filter = Control.MOUSE_FILTER_IGNORE
	panel.material = ShaderMaterial.new()
	panel.material.shader = shader
	panel.z_index = depth
	add_child(panel)
	return panel


func _tube(width: float, depth: int, repaired := false) -> Line2D:
	var tube := Line2D.new()
	tube.width = width
	tube.texture = _strip
	tube.texture_mode = Line2D.LINE_TEXTURE_STRETCH
	tube.material = ShaderMaterial.new()
	tube.material.shader = TUBE
	tube.material.set_shader_parameter("repaired", repaired)
	tube.z_index = depth
	add_child(tube)
	return tube


func _bend(tube: Line2D, a: Vector2, c: Vector2, d: Vector2, b: Vector2) -> void:
	var points := PackedVector2Array()
	var length := 0.0
	for i in 17:
		var p := a.bezier_interpolate(c, d, b, i / 16.0)
		if i > 0:
			length += p.distance_to(points[i-1])
		points.append(p)
	tube.points = points
	tube.material.set_shader_parameter("ridges", length / 9.6)


func _span(panel: ColorRect, a: Vector2, b: Vector2, width: float, hit: float) -> void:
	var angle := (b - a).angle() - PI / 2
	panel.size = Vector2(width, a.distance_to(b))
	panel.pivot_offset = panel.size * 0.5
	panel.position = (a + b) * 0.5 - panel.pivot_offset
	panel.rotation = angle
	panel.material.set_shader_parameter("turn", angle)
	panel.material.set_shader_parameter("hit", hit)


func _drive(extension: float) -> float:
	return smoothstep(0.0, 0.92, extension) if extension > 0 else 0.7 * extension


## Directions are the player's screen directions. Negative reach is chambering.
## A hit can start anywhere along a punch instead of snapping the rig to guard.
func sample(time: float, left := 0.0, right := 0.0, slip := 0.0, back := 0.0,
		recoil := 0.0, flash := 0.0, lag := 0.0, returning := Vector2.ZERO) -> void:
	var impact := absf(recoil)
	# The shoulder rolls in before the forearm comes across.
	var twist := _drive(left) - _drive(right)
	var reach := maxf(0.0, _drive(maxf(left, right)))
	var breathing := Vector2(6.0*sin(3.1*time), 5.0*sin(6.2*time))
	var roll := 0.43*slip + 0.31*twist + 0.42*recoil
	var pitch := -0.1 + 0.78*back - 0.17*reach + 0.21*impact
	var yaw := 0.64*twist + 0.31*slip - 0.65*recoil
	var size := 1.0 + 0.18*back - 0.08*reach + 0.08*impact
	# The chest surges with the punch from the very first tick. The arm
	# can stay extended during the impact without freezing the chassis.
	var rise := 96*reach if advance < 0 else 111*advance
	var across := 111*twist if advance < 0 else 45*twist + 24*(reach-advance)*signf(twist)
	heart = breathing + Vector2(247*slip + across + 109*recoil,
		26*absf(slip) + 48*back - rise + 19*impact)
	_core.size = Vector2.ONE * 335 * size
	_core.position = heart - _core.size * 0.5
	_core.material.set_shader_parameter("turn", Vector3(pitch, yaw, roll))
	_core.material.set_shader_parameter("pulse", sin(time*6.2))
	_core.material.set_shader_parameter("impact", flash)

	# Armor leads a slip. The hydraulic cables trail and still meet the planted hips.
	hip = Vector2(slip*58.0 + recoil*22.0, 286.0)
	for i in _waist.size():
		var offset := (i - 3) * 18.0
		var root := heart + Vector2(offset, 55).rotated(roll)
		var end := hip + Vector2(offset * 1.45, 0.0)
		var weave := 42.0 * sin(i*3.88 + sin(time*3.0) * 0.3) + 19.0*lag
		_bend(_waist[i], root, root + Vector2(weave, 67), end + Vector2(-weave, -71), end)

	for arm in _arms:
		_articulate(arm, left if arm.side < 0 else right, roll, yaw, size,
			slip, back, recoil, flash, lag, returning.x if arm.side < 0 else returning.y)


func _articulate(arm: Arm, reach: float, roll: float, yaw: float, size: float,
		slip: float, back: float, recoil: float, flash: float, lag: float, recovery: float) -> void:
	var s := arm.side
	var t := maxf(0.0, reach)
	var charge := maxf(-reach, 0.0)
	var stunned := absf(recoil)
	var side_size := size * (1.0 + 0.16 * yaw * s)
	var drive := _drive(t)
	var mount := heart + Vector2(s * (100.0 + 43*drive) * cos(yaw), -9 - 56*drive).rotated(roll) * size
	var elbow := heart + Vector2(s*(202.0 + 54*charge), 49 - 61*charge).rotated(roll*0.57)
	var hand := heart + Vector2(s*161.0, -105.0 + s*9).rotated(roll*0.82)
	hand += Vector2(s*21, 11) * charge + Vector2(s*52, -68) * back
	elbow += Vector2(s*29.0, -24.0) * back
	var cover := maxf(0.0, yaw * s - 0.18 * absf(slip)) * (1.0 - stunned)
	hand -= Vector2(s*37, 15) * cover
	elbow.x -= s * 43 * cover
	hand.x -= 28*lag + 22*slip
	elbow.x -= 19*lag

	# Solve a bent-arm punch in the image plane. The shoulder-to-elbow
	# vector runs across the torso at contact. The fist arcs about the
	# elbow, so the forearm follows a rotation instead of stretching to aim.
	var lift := smoothstep(0.0, 0.88, t)
	var outside := Vector2(s, 0).rotated(roll)
	var high := mount + outside * (173.0 if advance < 0 else 136.0)
	var glove := hand - elbow
	# Tuck the elbow on recovery. The wrist comes home on a shorter path.
	elbow = elbow.lerp(high, lift) + outside * (55.0 * sin(PI * lift))
	elbow += Vector2(-s * 58, 21) * recovery
	if t > 0:
		var prepared := Vector2(-s * 22.0, -145.0).rotated(roll * 0.25)
		# Meet the exposed cheek on a lean. The other fist still goes into
		# the old lane if the opponent has slipped out of it.
		var target := Vector2(s * 50, -396)
		if aim.x * s > 0.0:
			target += Vector2(aim.x * 0.74, aim.y)
		var direction := target - high
		var reach_arc := smoothstep(0.44, 1.0, t)
		var axis := prepared.lerp(direction, reach_arc).normalized()
		var length := lerpf(prepared.length(), minf(direction.length(), 235.0), reach_arc)
		hand = elbow + glove.lerp(axis * length, lift)

	hand += Vector2(s * 156 - recoil*17, 25 + 21*recoil*s) * stunned
	elbow += Vector2(s * 46, -22 + 17*recoil*s) * stunned
	arm.mount = mount
	arm.knuckles = hand
	arm.elbow = elbow

	var axis := (elbow - hand).normalized()
	var upper := elbow - mount
	var across := upper.normalized().orthogonal()
	var bend := Vector2(s * 24 * (1.0-lift), 64 - 52*lift - 28*stunned)
	for i in arm.pipes.size():
		var off := i - 1.5
		var a := mount + across * (off*17)
		var b := elbow - axis * 17 + across * (off*14)
		var spring := bend + across * off * (6 + 4*lag)
		_bend(arm.pipes[i], a, a + upper * 0.26 + spring, b - upper * 0.29 + spring, b)
	var out := Vector2(s*0.44, 1.0).rotated(roll).normalized().slerp(upper.normalized(), lift)
	_span(arm.pauldron, mount-out*74, mount+out*86, 115*side_size, flash)
	arm.joint.size = Vector2.ONE * 89 * side_size
	arm.joint.position = elbow - arm.joint.size * 0.5
	arm.joint.material.set_shader_parameter("turn", upper.angle())
	arm.joint.material.set_shader_parameter("hit", flash)
	_span(arm.cuff, hand+axis*(13-29*t), elbow+axis*25, 114*side_size + 11*t, flash)
	arm.fist.size = Vector2.ONE * 259 * side_size * (1.0 - 0.08*t)
	arm.fist.position = hand - arm.fist.size * 0.5
	arm.fist.material.set_shader_parameter("reach", smoothstep(0.02, 0.98, t))
	var wrist_roll := s * Vector2.UP.angle_to(hand - elbow)
	arm.fist.material.set_shader_parameter("roll", lerpf(-0.24 + roll*s + 0.60*stunned, wrist_roll, lift))
