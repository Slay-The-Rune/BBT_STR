extends Node2D

const GOLD := Color("ffdb81")
const ICE := Color("7ef2e8")
const RED := Color("ff715e")
const FONT := preload("res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf")
var words: Dictionary
var kind: int
var active: bool
var _time: float
var _end: int
var _count: int
var _flags: int
var _cue: Vector4
var _beat: float
var _hp: Vector4
var _loss := 0
var _hints := 0
var _struck_side := 0
var _impact_at := Vector2.ZERO
var _glove := Vector2.ZERO
var _event := -500


func present(f: float, length: int, count: int, flags: int, cue: Vector4, beat: float, health: Vector4,
		hints: int, struck_side: int, at: Vector2, glove: Vector2) -> void:
	_glove = glove
	_hints = hints
	_struck_side = struck_side
	_impact_at = at
	var next := roundi(f - cue.w)
	if next != _event:
		_event = next
		_loss = 0
	if cue.w < 9 and health.z + health.w < _hp.z + _hp.w:
		_loss = int(_hp.z+_hp.w-health.z-health.w)
	_time = f
	_end = length
	_count = count
	_flags = flags
	_cue = cue
	_beat = beat
	_hp = health
	queue_redraw()


func _text(at: Vector2, message: String, ink: Color, size := 34, space := 380.0) -> void:
	var width := FONT.get_string_size(message, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
	if width > space:
		size = maxi(14, int(size * space / width))
	var start := at + Vector2(-space*0.5,size*0.35)
	draw_string_outline(FONT,start,message,HORIZONTAL_ALIGNMENT_CENTER,space,size,6,Color("091321"))
	draw_string(FONT,start,message,HORIZONTAL_ALIGNMENT_CENTER,space,size,ink)


func _flag(bit: int) -> bool:
	return (_flags & bit) != 0


func _draw() -> void:
	if words.is_empty():
		return
	var left := _cue.x < 0
	var side := Vector2(182 if left else 1098, 226)
	var key: String = words.z if left else words.x
	var event := int(_cue.z)
	var age := _cue.w * 2.0
	var title: String = words.ready if kind == 181 else words.fast if kind == 182 else words.heavy
	_text(Vector2(188,62), title, GOLD, 38, 335)
	_text(Vector2(1096,62), "× %d" % _count, ICE, 42)
	var enemy_health := "HP %d" % int(_hp.z)
	if _hp.w > 0:
		enemy_health += "  +%d" % int(_hp.w)
	_text(Vector2(188,110), enemy_health, Color("f4dfcd"), 28, 300)

	var warning := _flag(1)
	var lesson := kind == 181 and (_hints & 12) != 0
	var intercept := (_hints & 3) != 0
	if lesson or warning:
		if warning:
			var progress := clampf(_beat / (38.0 if kind==183 else 26.0),0.0,1.0)
			draw_arc(_glove, 97.0 + progress*23.0, -PI*0.5, TAU*(1.0-progress)-PI*0.5, 44,RED,6,true)
			var evade_key: String = words.d if kind == 183 else words.r if left else words.l
			var dodge: String = words.lean if kind == 183 else words.slipR if left else words.slipL
			var hot := (_hints & 16) != 0
			var at := Vector2(1100 if left else 180, 338)
			_text(at, dodge, ICE if hot else Color("afc2c6"), 38, 287)
			if hot:
				_text(at + Vector2(0,64), evade_key, ICE, 56, 245)
		if lesson or intercept:
			var color := ICE if lesson else GOLD
			_text(side, key, color, 59, 283)
			_text(side+Vector2(0,61), words.punch if lesson else words.counter, color, 36, 276)
	if _flag(16) and (_hints & 12) != 0:
		_text(Vector2(1096,156),words.chain,ICE,39,300)
	if age < 18 and event != 0:
		if event != 4: _spark(_impact_at, age, event)
		var text: String = ["",words.guard,"",words.counter,words.dodge,words.hurt][event]
		var label := Vector2(640 + _cue.y*305,236-age)
		if event == 5 or event == 4:
			label = Vector2(640 + _struck_side*450,335-age)
		if event in [2,3]:
			text += "  −%d" % _loss if _loss > 0 else ""
		_text(label, text, RED if event==5 else GOLD, 41, 282)
	draw_rect(Rect2(0,715,1280,85),Color("040b13d9"))
	var hint: String = words.practice if kind == 181 else words.jab if kind==182 else words.sweep
	var controls: String = words.z + " " + words.left + "    " + words.x + " " + words.right
	_text(Vector2(285,752), controls if active else words.wait, ICE,32,523)
	_text(Vector2(895,752), hint,Color("fff0d2"),32,717)
	draw_rect(Rect2(0,792,1280*clampf(1.0-_time/float(_end),0,1),8),ICE)


func _spark(at: Vector2, age: float, result: int) -> void:
	var u := age/19.0
	var size := 21 + 118*ease(u,0.53)
	var tint := Color(RED if result==5 else ICE if result==1 else GOLD,1.0-u)
	if age<5:
		draw_circle(at,22-age*2,Color(1,0.95,0.73,0.9-age*0.13))
	for i in 13:
		var dir := Vector2.from_angle(i*TAU/13.0+0.25*sin(i*17.1))
		var tip := at + dir*size*(0.65+0.38*absf(sin(i*49.3))) + Vector2(0,61*u*u)
		var tail := tip-dir*(10+38*(1.0-u))
		draw_line(tail,tip,tint,6-4*u,true)
		draw_line(tail,tip,Color(1,1,0.84,1.0-u),2,true)
