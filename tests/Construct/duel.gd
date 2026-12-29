extends "res://preview.gd"
## Player puppet and opponent share only a presentation clock.
## No damage, save data or multiplayer actions are issued here.

const Motion = preload("res://motion.gd")
const Effects = preload("res://effects.gd")
const SHELL := "res://BBT_STR/spine/punch_construct/shell.gd"
const PAINT := "res://BBT_STR/spine/punch_construct/paint.gd"
const NAMES := ["背面架势", "左拳", "右拳", "向左闪避", "向右闪避", "后仰", "受击打断", "交替连拳"]
const KEYS := { KEY_Z: Motion.Move.LEFT, KEY_X: Motion.Move.RIGHT,
	KEY_LEFT: Motion.Move.SLIP_LEFT, KEY_RIGHT: Motion.Move.SLIP_RIGHT,
	KEY_DOWN: Motion.Move.LEAN, KEY_H: Motion.Move.INTERRUPT }
const HELP := "Z / X  出拳     ← ↓ →  闪避     H  受击     A  演示     空格  暂停     S  慢放     , / .  逐帧     Tab  隐藏对手    V  分辨率    F1  提示"

var clock = Motion.new()
var hero
var paint
var effects
var room: ColorRect
var gloves: Node2D
var alone := false
var coarse := false
var recording := false


func _start() -> void:
	root.content_scale_size = Vector2i(1280, 800)
	root.size = Vector2i(1088, 680)
	super._start()
	if not actor:
		return
	room = root.get_child(0)
	room.material.shader = load("res://BBT_STR/spine/punch_construct/harbour.gdshader")
	paint = load(PAINT).new()
	paint.z_index = 4
	root.add_child(paint)
	gloves = actor.face_opponent(paint.figures)
	var shade := Polygon2D.new()
	shade.polygon = PackedVector2Array([Vector2(0,314), Vector2(1280,314), Vector2(1280,760), Vector2(0,760)])
	shade.vertex_colors = PackedColorArray([Color("09152100"),Color("09152100"),Color("08131ff0"),Color("08131ff0")])
	shade.z_index = 2
	root.add_child(shade)
	hero = load(SHELL).new()
	hero.z_index = 10
	paint.figures.add_child(hero)
	effects = Effects.new()
	effects.clock = clock
	effects.hero = hero
	effects.z_index = 8
	root.add_child(effects)
	_sample()


func _sample() -> void:
	if not hero:
		return
	var t: float = clock.frame / Motion.FPS
	var force := 1.0 - smoothstep(1, 10, clock.impact_age)
	var kick := Vector2(cos(clock.impact_age*1.6), sin(clock.impact_age*2.1)) * force
	kick *= 7.5 if clock.interrupted else 3.3

	actor.position = Vector2(640, 658) + kick
	actor.scale = Vector2.ONE * 0.707
	actor.visible = not alone
	var sway := Vector2(5.0*sin(t*2.4),4.5*sin(t*4.8))
	actor.sample(clock.incoming, clock.windup, sway, clock.stagger, clock.drop)
	gloves.visible = not alone
	gloves.z_index = 20 if (absf(clock.slip) > 0.45 or clock.back > 0.5) else 0

	hero.position = Vector2(640, 525 if alone else 572) + kick
	hero.sample(t, clock.fists.x, clock.fists.y, clock.slip, clock.back,
		clock.recoil, clock.flash, clock.lag, clock.returning)
	room.material.set_shader_parameter("time_sec", t)
	room.material.set_shader_parameter("hurt", clock.flash)
	room.material.set_shader_parameter("contact", force)
	effects.headline = NAMES[clock.selected]
	effects.alone = alone
	effects.help = "" if recording else HELP
	var rate := "0.25×" if slow else "1×"
	if not playing:
		rate = "暂停  %03d" % int(clock.frame)
	var step := "%02d   /   08" % (clock.section + 1) if clock.automatic else "手动"
	effects.mode = step + "     " + rate + ("     低分辨率" if coarse else "")
	effects.queue_redraw()


func _title() -> void:
	root.title = "拳击构装体 · 玩家背视图"


func _process(delta: float) -> bool:
	if hero and playing:
		clock.step(minf(delta, 0.05) * Motion.FPS * (0.25 if slow else 1.0))
		_sample()
	return false


func _key(event: InputEvent) -> void:
	if not event is InputEventKey or not event.pressed or not hero:
		return
	var key: Key = event.keycode
	if event.echo and key not in [KEY_COMMA, KEY_PERIOD]:
		return
	match key:
		KEY_ESCAPE:
			quit()
		KEY_SPACE:
			playing = not playing
		KEY_S:
			slow = not slow
		KEY_A:
			clock.replay()
			playing = true
		KEY_TAB:
			alone = not alone
		KEY_V:
			coarse = not coarse
			paint.set_coarse(coarse)
		KEY_F1:
			effects.show_tags = not effects.show_tags
		KEY_COMMA, KEY_PERIOD:
			playing = false
			clock.seek(floorf(clock.frame) + (1.0 if key == KEY_PERIOD else -1.0))
		_:
			if key in KEYS:
				clock.command(KEYS[key])
			elif key >= KEY_1 and key <= KEY_8:
				clock.replay()
				clock.seek(Motion.STARTS[key - KEY_1])
			else:
				return
			playing = true
	_sample()
