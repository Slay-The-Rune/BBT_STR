using Godot;

namespace BBT_STR.Combat;

/// <summary>黄魂贴图（PCK：<c>res://BBT_STR/images/danmaku/soul/yellow/</c>）。</summary>
internal static class DanmakuYellowSoulAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/soul/yellow";

    private static readonly Dictionary<string, Texture2D> Cache = new();

    internal static Texture2D? HeartFrame(int index) =>
        Load($"{Root}/yellowheart_{Math.Clamp(index, 0, 2)}.png");

    internal static Texture2D? Shot => Load($"{Root}/yheart_shot.png");

    internal static Texture2D? BigShot => Load($"{Root}/yheart_bigshot.png");

    internal static Texture2D? ChargeOrb => Load($"{Root}/yheart_charge.png");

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
