extends Node2D
## Match the foreground to the scale of the monster atlas. The first pass
## resolves thin edges; the second stores roughly one texel per 2.42 pixels.

const VIEW := Vector2i(1280, 800)
const NORMAL := Vector2i(528, 330)
const COARSE := Vector2i(400, 250)

var figures: Node2D
var _hi: SubViewport
var _lo: SubViewport
var _resolve: TextureRect


func _ready() -> void:
	_hi = _transparent_view(NORMAL * 2)
	_hi.size_2d_override = VIEW
	_hi.size_2d_override_stretch = true
	figures = Node2D.new()
	_hi.add_child(figures)
	_lo = _transparent_view(NORMAL)
	_resolve = _sample(_lo, _hi, NORMAL)
	_sample(self, _lo, VIEW)


func set_coarse(enabled: bool) -> void:
	var pixels := COARSE if enabled else NORMAL
	_hi.size = pixels * 2
	_lo.size = pixels
	_resolve.size = pixels


func _transparent_view(size: Vector2i) -> SubViewport:
	var view := SubViewport.new()
	view.size = size
	view.transparent_bg = true
	view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(view)
	return view


func _sample(host: Node, source: SubViewport, size: Vector2) -> TextureRect:
	var panel := TextureRect.new()
	panel.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR
	panel.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	panel.mouse_filter = Control.MOUSE_FILTER_IGNORE
	panel.size = size
	panel.texture = source.get_texture()
	host.add_child(panel)
	return panel
