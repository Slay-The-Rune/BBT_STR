using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 橙魂贴图（PCK：<c>res://BBT_STR/images/danmaku/soul/orange/</c>）。
/// 源图是 Deltarune 20×20 / 冲刺 64×27，这里按现有魂图做成 2 倍最近邻。
/// </summary>
internal static class DanmakuOrangeSoulAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/soul/orange";

    private static readonly Dictionary<string, Texture2D> Cache = new();

    internal static Texture2D? HeartFrame(int index) =>
        Load($"{Root}/orangeheart_white_{Math.Clamp(index, 0, 1)}.png");

    internal static Texture2D? OutlineFrame(int index) =>
        Load($"{Root}/orangeheart_outline_{Math.Clamp(index, 0, 1)}.png");

    internal static Texture2D? DashFrame(int index) =>
        Load($"{Root}/orangeheart_dash_{Math.Clamp(index, 0, 2)}.png");

    /// <summary>蓄力环和黄魂共用 <c>spr_yheart_charge</c>。</summary>
    internal static Texture2D? ChargeOrb => DanmakuYellowSoulAssets.ChargeOrb;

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
