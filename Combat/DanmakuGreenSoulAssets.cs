using Godot;

namespace BBT_STR.Combat;

/// <summary>绿魂贴图（PCK：<c>res://BBT_STR/images/danmaku/soul/green/</c>）。</summary>
internal static class DanmakuGreenSoulAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/soul/green";

    private static readonly Dictionary<string, Texture2D> Cache = new();

    internal static Texture2D? Heart => Load($"{Root}/greenheart.png");

    internal static Texture2D? Shield => Load($"{Root}/gshield.png");

    internal static Texture2D? SpearArrow => Load($"{Root}/spear_arrow.png");

    internal static Texture2D? SpearArrowHighlight =>
        Load($"{Root}/spear_arrow_highlight.png")
        ?? SpearArrow;

    private static Texture2D? Load(string path)
    {
        if (Cache.TryGetValue(path, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        if (!ResourceLoader.Exists(path))
            return null;

        var texture = GD.Load<Texture2D>(path);
        if (texture == null)
            return null;

        Cache[path] = texture;
        return texture;
    }
}
