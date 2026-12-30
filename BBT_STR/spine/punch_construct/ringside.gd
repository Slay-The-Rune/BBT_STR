extends Node2D

const GOLD := Color("ffdb81")
const ICE := Color("7ef2e8")
const RED := Color("ff715e")
const FONT := preload("res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf")
var words: Dictionary
var kind: int
var active: bool
var weave := 0.0
var tactics := Vector2.ZERO
var _series: Vector4
var _flags: int
var _cue: Vector4
var _flash_age: float
var _hp: Vector4
var _loss := 0
var _hints := 0
var _struck_side := 0
var _impact_at := Vector2.ZERO
var _glove := Vector2.ZERO
var _event := -500


func present(f: float, series: Vector4, flags: int, cue: Vector4, flash_age: float, health: Vector4,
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
	_series = series
	_flags = flags
	_cue = cue
	_flash_age = flash_age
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


func _flash(at: Vector2, age: float) -> void:
	if age < 0.0 or age >= 3.9:
		return
	var strength := 1.0 - smoothstep(1,4,age)
	var center := at + Vector2(_cue.x * 32,-40)
	var star := PackedVector2Array()
	for i in 8:
		var ray := Vector2.from_angle(i*PI*0.25 - 0.16)
		star.append(center + ray * (67.0 if i%2 == 0 else 13.0) * strength)
	draw_arc(center, 21.0 + age*10.0, 0,TAU,36,Color(GOLD,strength),5,true)
	draw_colored_polygon(star, Color(1,1,0.86,strength))


func _trail() -> void:
	if absf(weave) < 0.05:
		return
	for i in 3:
		var head := Vector2(640 + 124*weave, 160 + i*32 + 61*absf(weave))
		var tail := head - Vector2((176-32*i)*weave, 37*absf(weave))
		draw_line(tail,head,Color(ICE,0.74*absf(weave)),4-i,true)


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
	_text(Vector2(1096,62), "× %d" % int(_series.z), ICE, 42)
	# The next exchange starts on recovery. Show the actual number of
	# attacks instead of promising a fixed time for the opponent's turn.
	for i in int(_series.y):
		var ink := GOLD if i == int(_series.x) and (_flag(1) or _flag(64)) else Color("4e636c") if i <= _series.x else ICE
		var marker := Vector2(188 + (i-(_series.y-1)*0.5)*41,146)
		draw_rect(Rect2(marker-Vector2(16,3),Vector2(32,6)),ink)
	var enemy_health := "HP %d" % int(_hp.z)
	if _hp.w > 0:
		enemy_health += "  +%d" % int(_hp.w)
	_text(Vector2(188,110), enemy_health, Color("f4dfcd"), 28, 300)
	var style: String = [words.study,words.pressure,words.cover][int(tactics.x)]
	_text(Vector2(188,179),style,[Color("bed0d5"),RED,ICE][int(tactics.x)],25,280)
	if tactics.y != 0:
		var angle := PI if tactics.y < 0 else 0.0
		draw_arc(_glove,79,angle-1.24,angle+1.24,28,Color("0b2739"),10,true)
		draw_arc(_glove,79,angle-1.24,angle+1.24,28,ICE,5,true)

	_trail()
	if _flag(1):
		_flash(_glove, _flash_age)
		var evade_key: String = words.d if _flag(8) else words.r if left else words.l
		var dodge: String = words.lean if _flag(8) else words.slipR if left else words.slipL
		var hot := (_hints & 16) != 0
		var at := Vector2(1100 if left else 180, 338)
		_text(at, dodge, ICE if hot else Color("afc2c6"), 33, 287)
		if hot:
			_text(at + Vector2(0,64), evade_key, ICE, 56, 245)
		if (_hints & 3) != 0:
			_text(side, key, GOLD, 47, 283)
			_text(side+Vector2(0,50), words.counter, GOLD, 31, 276)
	elif (_hints & 12) != 0 and (_flag(16) or absf(weave) > 0.0 or _flag(64)):
		var follow: String = words.chain
		if (_hints & 12) != 12:
			follow += "  " + (words.z if (_hints & 4) != 0 else words.x)
		_text(Vector2(1096,156),follow,ICE,39,300)
	if age < 18 and event != 0:
		if event not in [4,6]: _spark(_impact_at, age, event)
		var text: String = ["",words.guard,"",words.counter,words.dodge,words.hurt,words.evaded][event]
		var label := Vector2(640 + _cue.y*305,236-age)
		if event == 5 or event == 4:
			label = Vector2(640 + _struck_side*450,335-age)
		if event in [2,3]:
			text += "  −%d" % _loss if _loss > 0 else ""
			if event == 2 and _series.w > 1:
				_text(Vector2(1096,108), "%d / 3" % int(_series.w), GOLD, 31, 270)
		_text(label, text, RED if event==5 else ICE if event==6 else GOLD, 41, 282)
	draw_rect(Rect2(0,715,1280,85),Color("040b13d9"))
	var hint: String = words.practice if kind == 181 else words.jab if kind==182 else words.sweep
	if tactics.y != 0 and not _flag(4):
		hint = words.switchHand
	var controls: String = words.z + " " + words.left + "    " + words.x + " " + words.right
	_text(Vector2(285,752), controls if active else words.wait, ICE,32,523)
	_text(Vector2(895,752), hint,Color("fff0d2"),32,717)
	draw_rect(Rect2(0,794,1280,6),Color(ICE,0.45))


func _spark(at: Vector2, age: float, result: int) -> void:
	var u := age/19.0
	var size := 21 + (158 if _flag(32) else 118)*ease(u,0.53)
	var tint := Color(RED if result==5 else ICE if result==1 else GOLD,1.0-u)
	if age<5:
		draw_circle(at,22-age*2,Color(1,0.95,0.73,0.9-age*0.13))
	var rays := 4 if result == 1 else 13
	if result == 1:
		draw_arc(at,25 + 75*u,0,TAU,32,tint,6-4*u,true)
	for i in rays:
		var dir := Vector2.from_angle(i*TAU/rays+0.25*sin(i*17.1))
		var tip := at + dir*size*(0.65+0.38*absf(sin(i*49.3))) + Vector2(0,61*u*u)
		var tail := tip-dir*(10+38*(1.0-u))
		draw_line(tail,tip,tint,6-4*u,true)
		draw_line(tail,tip,Color(1,1,0.84,1.0-u),2,true)
