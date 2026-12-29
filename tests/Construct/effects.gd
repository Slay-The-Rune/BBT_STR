extends Node2D

var clock
var hero
var show_tags := true
var alone := false
var headline := ""
var mode := ""
var help := ""
var typeface := SystemFont.new()


func _ready() -> void:
	typeface.font_names = PackedStringArray(["Microsoft YaHei UI", "DengXian", "Noto Sans CJK SC"])
	typeface.font_weight = 600


func _draw() -> void:
	if not hero:
		return
	var age: float = clock.impact_age
	if age < 19.0:
		var hit: bool = clock.interrupted
		var side: float = clock.contact
		var at := Vector2(640 + side*29, 159)
		if hit:
			at = Vector2(640 + side*72, 466)
		if alone:
			at.y -= 47.0
		_clash(at, age, hit)
	if show_tags:
		_labels()


func _clash(at: Vector2, age: float, hurt: bool) -> void:
	var progress := age / 19.0
	var fade := 1.0 - smoothstep(0.22, 1.0, progress)
	var radius := 23.0 + 107.0 * ease(progress, 0.51)
	var color := Color("ff6244") if hurt else Color("ffd576")
	if age < 5:
		draw_circle(at, 16.0 + 3.0 * age, Color(1.0,0.96,0.82,0.76*(1.0-age/5.0)))
	for i in 12:
		var a := i * TAU / 12.0 + 0.13 * sin(i*19.4)
		var direction := Vector2.from_angle(a)
		var len_factor := 0.6 + 0.45 * absf(sin(i * 17.95))
		var tip := at + direction * radius * len_factor + Vector2(0, 39*progress*progress)
		var tail := tip - direction * (9 + 37*(1.0-progress)) * len_factor
		var offset := direction.orthogonal() * (1.0 + 3.4*(1.0-progress))
		color.a = fade
		draw_colored_polygon(PackedVector2Array([tail, tip+offset, tip+direction*9.0, tip-offset]), color)
		draw_line(tail, tip, Color(1,0.99,0.87,fade), 1.5 + fade, true)
	for i in 4:
		var angle := i * PI/2.0 + progress*0.48
		draw_arc(at, radius*0.71, angle, angle + 1.07, 20, Color(color, fade*0.76), 1.0+2.6*fade, true)


func _labels() -> void:
	var accent := Color("ffbc79") if clock.interrupted else Color("8bece7")
	draw_rect(Rect2(43,49,31,4),accent)
	draw_string(typeface,Vector2(88,58),mode,HORIZONTAL_ALIGNMENT_LEFT,-1,18,accent)
	draw_string(typeface,Vector2(41,109),headline,HORIZONTAL_ALIGNMENT_LEFT,-1,34,Color("f7f2df"))
	if not help.is_empty():
		draw_rect(Rect2(0,751,1280,49),Color("09131eea"))
		draw_string(typeface,Vector2(0,782),help,HORIZONTAL_ALIGNMENT_CENTER,1280,18,Color("d0e0e5"))
	if clock.automatic:
		draw_rect(Rect2(0,796,1280 * clock.frame / clock.LENGTH,4),accent)
