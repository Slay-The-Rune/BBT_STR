extends SceneTree

const TEXTURES := [
	"res://BBT_STR/images/danmaku/bullet/ruby-raider/ruby_raider_bolt.png",
	"res://BBT_STR/images/danmaku/bullet/ruby-raider/spr_ruby_axe_handled.png",
	"res://BBT_STR/images/danmaku/bullet/ceremonial-beast/bell_frames/bell_left/bell_left_00.png",
	"res://BBT_STR/images/danmaku/vfx/ripple_rgba_frames/rgba_white_alpha/frame_0002.png",
]

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not ProjectSettings.load_resource_pack(args[0], false):
		printerr("Could not mount the workshop PCK.")
		quit(2)
		return

	var resources := FileAccess.get_file_as_string(args[1]).split("\n", false)
	var failed := 0
	for entry in resources:
		var path := entry.strip_edges()
		if not ResourceLoader.exists(path):
			printerr("Missing resource: ", path)
			failed += 1

	for texture in TEXTURES:
		if not ResourceLoader.load(texture) is Texture2D:
			printerr("Could not load texture: ", texture)
			failed += 1

	print("Workshop PCK: ", resources.size(), " resources, ", TEXTURES.size(), " texture loads, ", failed, " failures.")
	quit(0 if not resources.is_empty() and failed == 0 else 1)
