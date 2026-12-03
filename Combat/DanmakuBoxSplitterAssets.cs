using Godot;

namespace BBT_STR.Combat;

/// <summary>BoxSplitter 竖切贴图（PCK：<c>res://BBT_STR/images/danmaku/box-splitter/</c>）。</summary>
internal static class DanmakuBoxSplitterAssets
{
    internal const int QuickslashFrames = 4;

    internal const int FlameBigFrames = 6;

    internal const int FlameEdgeFrames = 5;

    private const string ResRoot = "res://BBT_STR/images/danmaku/box-splitter";
    internal const string ToothTexturePath = ResRoot + "/tooth_0.png";

    private static readonly Dictionary<string, Texture2D> Cache = new();

    internal static Texture2D? PxWhite10 => Load("pxwhite10.png");

    internal static Texture2D? WhitePixel => Load("whitepixel.png");

    internal static Texture2D? SlashMark => Load("slash_mark.png");

    internal static Texture2D? Flow => Load("flow_2.png");

    internal static Texture2D? Tooth(bool opened) => Load(opened ? "tooth_1.png" : "tooth_0.png");

    internal static Texture2D? Quickslash(int frame) =>
        Load($"quickslash_{Mathf.Clamp(frame, 0, QuickslashFrames - 1)}.png");

    internal static Texture2D? QuickslashUpper(int frame) =>
        Load($"quickslash_upper_{Mathf.Clamp(frame, 0, QuickslashFrames - 1)}.png");

    internal static Texture2D? FlameBig(int frame) =>
        Load($"flame_big_{Mathf.Clamp(frame, 0, FlameBigFrames - 1)}.png");

    internal static Texture2D? FlameEdge(int frame) =>
        Load($"flame_edge_{Mathf.Clamp(frame, 0, FlameEdgeFrames - 1)}.png");

    internal static void ApplyNearest(CanvasItem node) =>
        node.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;

    internal static Texture2D? Load(string fileName)
    {
        if (Cache.TryGetValue(fileName, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var path = $"{ResRoot}/{fileName}";
        if (!ResourceLoader.Exists(path))
            return null;

        var texture = GD.Load<Texture2D>(path);
        if (texture == null)
            return null;

        Cache[fileName] = texture;
        return texture;
    }
}
