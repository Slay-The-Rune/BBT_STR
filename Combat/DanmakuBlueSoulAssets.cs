using Godot;

namespace BBT_STR.Combat;

/// <summary>蓝魂贴图（PCK：<c>res://BBT_STR/images/danmaku/soul/blue/</c>）。按剩余冲刺次数切图。</summary>
internal static class DanmakuBlueSoulAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/soul/blue";

    private static readonly Dictionary<string, Texture2D> Cache = new();

    /// <summary>0 / 1 / 2 次冲刺可用时的心形贴图。</summary>
    internal static Texture2D? HeartForDashes(int dashes)
    {
        var clamped = Mathf.Clamp(dashes, 0, 2);
        return Load($"{Root}/blueheart_{clamped}.png")
               ?? Load($"{Root}/blueheart_1.png");
    }

    /// <summary>冲刺残影用的心形。和站立贴图同尺寸，黑边已抠成透明。</summary>
    internal static Texture2D? HeartTrailForDashes(int dashes)
    {
        var clamped = Mathf.Clamp(dashes, 0, 2);
        return Load($"{Root}/blueheart_{clamped}_rb.png")
               ?? HeartForDashes(clamped);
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
