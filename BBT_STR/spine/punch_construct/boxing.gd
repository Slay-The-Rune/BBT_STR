extends Node2D
## Front-facing visual for Punch Construct. The caller owns the clock and the
## node. A private Spine instance leaves the encounter's animator untouched.

const SKELETON := "res://animations/monsters/punch_construct/punch_construct_skel_data.tres"
const FIST := preload("res://BBT_STR/spine/punch_construct/brass_fist.gdshader")
const Leap := preload("res://BBT_STR/spine/punch_construct/leap.gd")
const MANUAL := 2 # SpineConstant.UpdateMode
const TORSO := ["cog", "body", "tummy bend", "gut_base", "gut_top",
	"torso_bulge_1", "torso_bulge_2", "torso_bulge_3", "tummy_bulge_1"]
const LEFT_ARM := ["arm_upper_b", "arm_bulge_back_1", "arm_bulge_back_2", "arm_bulge_back_3"]
const RIGHT_ARM := ["arm_upper_f", "arm_pump_1", "arm_pump_2", "arm_pump_3",
	"arm_pump_4", "shoulder_f"]

var _sprite
var _bones := {}
var _tubes := ["neck2"]
var _hands := []
var _left: ColorRect
var _right: ColorRect
var _punch := 0.0
var _windup := 0.0
var _bob := Vector2.ZERO
var _glove_layer: Node2D
var _stagger := 0.0
var _drop := 0.0
var open_side := 0.0
var weave := 0.0
var glint := 0.0
var face_shift := Vector2.ZERO
var _upper := []
var sweep := 0.0
var fatigue := 0.0
var catch_side := 0.0
var sweeping := 0.0
var altitude := 0.0
var tuck := 0.0
var sink := 0.0


func _ready() -> void:
	_sprite = ClassDB.instantiate("SpineSprite")
	_sprite.set_update_mode(MANUAL)
	_sprite.skeleton_data_res = load(SKELETON)
	add_child(_sprite)
	var track = _sprite.get_animation_state().set_animation("idle_loop", true, 0)
	track.set_track_time(0.18)
	_sprite.update_skeleton(0.0)
	var skeleton = _sprite.get_skeleton()
	for bone in skeleton.get_bones():
		var key: String = bone.get_data().get_bone_name()
		_bones[key] = bone
		if key != "shadow" and not key.begins_with("leg_") and not key.begins_with("foot_"):
			_upper.append(bone)
		if key.begins_with("neck_tubes_") and key != "neck_tubes_base":
			_tubes.append(key)

	# The fixed idle sample gives a stable draw order. Bring both guards
	# in front of the chest and suppress the two original palm-side sprites.
	var slots = skeleton.get_draw_order()
	for i in slots.size():
		match slots[i].get_data().get_name():
			"bottom_hand", "top_hand":
				_hands.append(slots[i])
			"bottom_forearm", "top_forearm":
				_sprite.get_child(i, true).z_index = 1

	_left = _make_fist(1.0)
	_right = _make_fist(-1.0)
	_sprite.connect("world_transforms_changed", _pose)
	sample(0.0)


## Pair with a nearer opponent. Only procedural parts share the low-density
## render pass. Spine keeps its native textures and animation draw order.
func face_opponent(layer: Node2D) -> Node2D:
	_glove_layer = Node2D.new()
	layer.add_child(_glove_layer)
	_left.reparent(_glove_layer, false)
	_right.reparent(_glove_layer, false)
	return _glove_layer


## Positive extension throws the fist on the viewer's left, negative on the right.
## Windup follows the same sign convention. Sway is in unscaled Spine units.
func sample(extension: float, windup := 0.0, sway := Vector2.ZERO,
		stagger := 0.0, drop := 0.0) -> void:
	if not _left:
		return
	_punch = clampf(extension, -1.0, 1.0)
	_windup = clampf(windup, -1.0, 1.0)
	_stagger = stagger
	_drop = drop
	if _glove_layer:
		_glove_layer.transform = transform
	_bob = sway
	_sprite.update_skeleton(0.0)


func _make_fist(side: float) -> ColorRect:
	var fist := ColorRect.new()
	fist.mouse_filter = Control.MOUSE_FILTER_IGNORE
	fist.material = ShaderMaterial.new()
	fist.material.shader = FIST
	fist.material.set_shader_parameter("side", side)
	add_child(fist)
	return fist


func _fist(node: ColorRect, center: Vector2, reach: float, size_at_rest: float, roll: float) -> void:
	# Perspective grows fastest near contact. Finish pronating before impact.
	node.size = Vector2.ONE * lerpf(size_at_rest, 631.0, reach / (2.0 - reach))
	node.position = center - node.size * 0.5
	node.z_index = 3 if reach > 0.0 else 2
	node.material.set_shader_parameter("reach", smoothstep(0.0, 0.94, reach))
	node.material.set_shader_parameter("roll", roll)


func _point(bone) -> Vector2:
	return Vector2(bone.get_world_x(), bone.get_world_y())


func _move(bone, target: Vector2) -> void:
	bone.set_world_x(target.x)
	bone.set_world_y(target.y)


# Work after Spine constraints. Rotate both basis vectors about a shared pivot
# so the weighted tubes continue to follow the armored joints.
func _group(names: Array, target: Vector2, degrees: float, factor := 1.0) -> void:
	var pivot := _point(_bones[names[0]])
	var turn := deg_to_rad(degrees)
	for key in names:
		var bone = _bones[key]
		_move(bone, target + (_point(bone) - pivot).rotated(turn) * factor)
		var x := Vector2(bone.get_a(), bone.get_c()).rotated(turn) * factor
		var y := Vector2(bone.get_b(), bone.get_d()).rotated(turn) * factor
		bone.set_a(x.x)
		bone.set_c(x.y)
		bone.set_b(y.x)
		bone.set_d(y.y)


func _forearm(key: String, hand: String, elbow: Vector2, center: Vector2,
		degrees: float, scale_factor: float, weight: float) -> void:
	var forearm := _point(_bones[hand]) - _point(_bones[key])
	var reach := center - elbow
	var align := weight*smoothstep(110.0, 177.0, reach.length())
	var target := forearm.angle_to(reach)
	var turn := lerp_angle(deg_to_rad(degrees), target, align)
	var length := clampf((reach.length()-54.0*weight)/forearm.length(), 0.76, 2.46)
	_group([key], elbow, rad_to_deg(turn), lerpf(scale_factor, length, align))


# Pivot the entire shoulder assembly, hoses and guards around the waist.
# A windup recedes in depth. A defensive weave goes low and much farther out.
func _lean() -> Transform2D:
	var angle := deg_to_rad(14.0 * open_side + 19.0 * weave)
	var size := 1.0 - 0.065 * absf(open_side)
	var waist := Vector2(0,-328)
	var tilt := Transform2D(angle, Vector2.ONE * size, 0.0, Vector2.ZERO)
	tilt.origin = waist - tilt * waist
	if not is_zero_approx(angle):
		for bone in _upper:
			_move(bone, tilt * _point(bone))
			var x := tilt.basis_xform(Vector2(bone.get_a(),bone.get_c()))
			var y := tilt.basis_xform(Vector2(bone.get_b(),bone.get_d()))
			bone.set_a(x.x)
			bone.set_c(x.y)
			bone.set_b(y.x)
			bone.set_d(y.y)
	return tilt


func _pose(_actor) -> void:
	for slot in _hands:
		slot.set_color(Color.TRANSPARENT)

	var left := maxf(0.0, _punch)
	var right := maxf(0.0, -_punch)
	var load_left := maxf(0.0, _windup)
	var load_right := maxf(0.0, -_windup)
	var reach := absf(_punch)
	var load_amount := absf(_windup)
	var drift := Vector2(-42 * _punch - 15 * _windup, 28 * reach - 45 * load_amount) + _bob
	var turn := _punch - 0.55 * _windup
	drift += Vector2(48.0 * _stagger, -18.0 * absf(_stagger))

	_move(_bones.head_twist, _point(_bones.head_twist) + Vector2(33 - 5 * turn, 0))
	_group(["head", "head_twist", "head_orb"], Vector2(0, -707) + drift,
		10 + 8 * turn - 9 * open_side - 11 * weave + 0.12 * _bob.x + 23 * _stagger, 1.03 + 0.04 * reach)
	_group(["neck", "neck_tubes_base"], Vector2(0, -530) + drift, 17)
	_group(_tubes, Vector2(0, -600) + drift, 40)
	_group(TORSO, Vector2(0, -330) + _bob * 0.3, -10 + 9 * turn + 0.12 * _bob.x)
	_group(["leg_upper_f", "leg_lower_f", "foot_f"], Vector2(72, -319), 2)
	_group(["leg_upper_b", "leg_lower_b", "foot_b"], Vector2(-78, -315), -2)
	_group(["cog"], Vector2(0, -336) + _bob * 0.3, 14 - 7 * turn)

	var l_offset := Vector2(-6, -24) * left + Vector2(-46, 8) * right + _bob
	var r_offset := Vector2(6, -24) * right + Vector2(46, 8) * left + _bob
	l_offset.y -= 39 * load_amount
	r_offset.y -= 39 * load_amount
	l_offset += Vector2(-54, -48) * tuck + Vector2(-0.24, 0.16) * sink
	r_offset += Vector2(54, -48) * tuck + Vector2(0.24, 0.16) * sink
	l_offset += Vector2(-32, 22) * load_left + Vector2(-18, 5) * load_right
	r_offset += Vector2(32, 22) * load_right + Vector2(18, 5) * load_left
	l_offset += Vector2(-48, 37) * absf(_stagger)
	r_offset += Vector2(48, 37) * absf(_stagger)
	# Only the committed guard rises. The opposite cheek stays exposed.
	var brace_l := maxf(0,-catch_side)
	var brace_r := maxf(0,catch_side)
	l_offset += Vector2(-28, 44) * fatigue * (1.0-brace_l) + Vector2(-35, 0) * maxf(0,-sweeping)
	r_offset += Vector2(28, 44) * fatigue * (1.0-brace_r) + Vector2(35, 0) * maxf(0,sweeping)
	l_offset += Vector2(18,-29) * brace_l
	r_offset += Vector2(-18,-29) * brace_r
	var dip := _drop / 282.0
	l_offset += Vector2(65, 18) * left * dip
	r_offset += Vector2(-58, 17) * right * dip
	# Carry both ends of the hose with the shoulder through the hook.
	l_offset.x += 0.27 * sweep * left
	r_offset.x += 0.27 * sweep * right
	_group(LEFT_ARM, Vector2(-155, -566) + l_offset, 11 + 4 * left, 1.16 - (0.32 - 0.17*dip)*left)
	_group(RIGHT_ARM, Vector2(147, -566) + r_offset, -42 - 3 * right, 0.91 - (0.27 - 0.16*dip)*right)
	_move(_bones.shoulder_f, _point(_bones.shoulder_f) + Vector2(13, -7))

	var l_elbow := Vector2(-208, -400) + l_offset + Vector2(3, -82) * left
	var r_elbow := Vector2(203, -391) + r_offset + Vector2(-6, -91) * right

	# Keep the idle hand at the cheek while the other approaches the centerline.
	var l_guard := Vector2(-146, -597) + l_offset + Vector2(18, -6) * right
	var r_guard := Vector2(147, -607) + r_offset + Vector2(-18, -6) * left
	l_guard += (Vector2(-71,45)*maxf(0,-open_side) + Vector2(-45,77)*fatigue) * (1.0-brace_l)
	r_guard += (Vector2(71,45)*maxf(0,open_side) + Vector2(45,77)*fatigue) * (1.0-brace_r)
	l_guard += Vector2(40,-42) * brace_l
	r_guard += Vector2(-40,-42) * brace_r
	var l_center := l_guard.lerp(Vector2(-60 - 79*dip, -518 + _drop) + _bob, left)
	var r_center := r_guard.lerp(Vector2(60 + 79*dip, -518 + _drop) + _bob, right)
	l_center.x += sweep * left
	r_center.x += sweep * right
	_forearm("arm_lower_b", "hand_b", l_elbow, l_center, 134 + (40 + dip*90) * left,
		1.23 + (0.46*dip - 0.18) * left, maxf(brace_l,-sweeping))
	_forearm("arm_lower_f", "hand_f", r_elbow, r_center, 34 - (45 + dip*89) * right,
		1.09 + (0.35*dip - 0.16) * right, maxf(brace_r,sweeping))
	if altitude > 0:
		var shadow = _bones.shadow
		shadow.set_world_y(shadow.get_world_y() + altitude / scale.y)
		shadow.set_a(shadow.get_a() * (1.0 - 0.84 * minf(altitude / 760.0, 1.0)))
	var tilt := _lean()
	var shift := Vector2(22 * open_side + 90 * weave, sink - 12 * load_amount + 56 * absf(weave))
	Leap.legs(_bones, shift.y, tuck, shift.x)
	var rest := Vector2(0, -707)
	face_shift = scale * (tilt * (rest + Vector2(15 * open_side,-45 * load_amount)) + shift - rest)
	var depth := tilt.x.length()
	var roll := tilt.get_rotation()
	_fist(_left, tilt * l_center + shift, left, 320 * depth,
		-0.24 + 0.05 * left - 0.10 * load_left + 0.91*maxf(0,-sweeping) + roll)
	_fist(_right, tilt * r_center + shift, right, 305 * depth,
		-0.19 - 0.10 * load_right + 0.91*maxf(0,sweeping) - roll)
	_left.material.set_shader_parameter("warning", maxf(0, -glint))
	_right.material.set_shader_parameter("warning", maxf(0, glint))
