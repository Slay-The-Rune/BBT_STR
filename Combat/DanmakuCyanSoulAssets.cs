using Godot;

namespace BBT_STR.Combat;

/// <summary>青色魂贴图（PCK：<c>res://BBT_STR/images/danmaku/soul/cyan/</c>）。</summary>
internal static class DanmakuCyanSoulAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/soul/cyan";

    private static readonly Dictionary<string, Texture2D> Cache = new();

    /// <summary>有时停次数用 0；用尽用 2。</summary>
    internal static Texture2D? HeartForCharges(int charges)
    {
        // Cache the engraved textures before the player can trigger the intro.
        if (charges > 0) CyanPocketWatch.Prepare();
        var frame = charges > 0 ? 0 : 2;
        return Load($"{Root}/cyanheart_{frame}.png")
               ?? Load($"{Root}/cyanheart_0.png");
    }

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
