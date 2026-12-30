extends Node
## Temporary, post-constraint pose on the actual attacker in the combat room.
## The descending ring instance uses the same two-link legs and compression.

var _body: Node2D
var _bones := {}
var _load := 0.0
var _flight := 0.0
var _exit := Vector2.ZERO


func bind_body(body: Node2D) -> bool:
	if not body.has_method("get_skeleton") or not body.has_signal("world_transforms_changed"):
		return false
	var skeleton = body.call("get_skeleton")
	if not skeleton:
		return false
	for bone in skeleton.get_bones():
		var key: String = bone.get_data().get_bone_name()
		_bones[key] = bone
	if not _bones.has_all(["leg_upper_f", "leg_lower_f", "foot_f",
			"leg_upper_b", "leg_lower_b", "foot_b", "shadow"]):
		return false
	# Compute a point above the visible screen in skeleton space. This also
	# handles mirrored attackers on the other side of a Punch Off encounter.
	var canvas := body.get_global_transform_with_canvas()
	var view := body.get_viewport_rect()
	var target := Vector2(lerpf(canvas.origin.x, view.get_center().x, 0.42),
		view.position.y - view.size.y * 0.18)
	_exit = canvas.affine_inverse() * target
	_body = body
	return _body.connect("world_transforms_changed", _pose) == OK


func rise(spring: float, flight: float) -> void:
	_load = smoothstep(0.0, 0.66, spring) * (1.0 - smoothstep(0.66, 1.0, spring))
	_flight = clampf(flight, 0.0, 1.0)


func unbind() -> void:
	if is_instance_valid(_body) and _body.is_connected("world_transforms_changed", _pose):
		_body.disconnect("world_transforms_changed", _pose)
	_body = null
	_bones.clear()


func _exit_tree() -> void:
	unbind()


func _pose(_sprite) -> void:
	var u := _flight
	# Push hard off the floor, lose vertical speed while still going up.
	var offset := Vector2(_exit.x * u, _exit.y * u * (1.65 - 0.65 * u))
	legs(_bones, 86.0 * _load, smoothstep(0.10, 0.85, u))
	for key in _bones:
		if key == "shadow":
			continue
		var bone = _bones[key]
		bone.set_world_x(bone.get_world_x() + offset.x)
		bone.set_world_y(bone.get_world_y() + offset.y)
	var shadow = _bones.shadow
	shadow.set_a(shadow.get_a() * (1.0 - 0.95 * u))
	shadow.set_d(shadow.get_d() * (1.0 - 0.95 * u))


static func _point(bone) -> Vector2:
	return Vector2(bone.get_world_x(), bone.get_world_y())


static func _aim(bone, origin: Vector2, old: Vector2, direction: Vector2) -> void:
	var turn := old.angle_to(direction)
	var x := Vector2(bone.get_a(),bone.get_c()).rotated(turn)
	var y := Vector2(bone.get_b(),bone.get_d()).rotated(turn)
	bone.set_world_x(origin.x)
	bone.set_world_y(origin.y)
	bone.set_a(x.x)
	bone.set_c(x.y)
	bone.set_b(y.x)
	bone.set_d(y.y)


static func legs(bones: Dictionary, sink: float, tuck: float, lateral := 0.0) -> void:
	if is_zero_approx(sink) and is_zero_approx(tuck) and is_zero_approx(lateral):
		return
	# Shift weight through the hips without sliding either foot.
	var shift := Vector2(lateral, sink)
	for key: String in bones:
		if key != "shadow" and not key.begins_with("leg_") and not key.begins_with("foot_"):
			var bone = bones[key]
			bone.set_world_x(bone.get_world_x() + lateral)
			bone.set_world_y(bone.get_world_y() + sink)
	for suffix in ["f","b"]:
		var thigh = bones["leg_upper_" + suffix]
		var shin = bones["leg_lower_" + suffix]
		var foot = bones["foot_" + suffix]
		var hip := _point(thigh)
		var knee := _point(shin)
		var ankle := _point(foot)
		var a := hip.distance_to(knee)
		var b := knee.distance_to(ankle)
		var pivot := hip + shift
		var goal := ankle + Vector2(-50.0 if suffix == "f" else 50.0, -117.0) * tuck
		var axis := (goal - pivot).normalized()
		var length := maxf(0.001, pivot.distance_to(goal))
		var along := (a*a - b*b + length*length) / (2.0 * length)
		var across := axis.orthogonal()
		var outward := signf((ankle - hip).orthogonal().dot(knee - hip))
		var bend := sqrt(maxf(0.0, a*a - along*along))
		var hinge := pivot + axis * along + across * (outward * bend)
		_aim(thigh, pivot, knee - hip, hinge - pivot)
		_aim(shin, hinge, ankle - knee, goal - hinge)
		foot.set_world_x(goal.x)
		foot.set_world_y(goal.y)
