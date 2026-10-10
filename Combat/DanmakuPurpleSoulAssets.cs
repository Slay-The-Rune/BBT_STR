using Godot;

namespace BBT_STR.Combat;

/// <summary>紫魂贴图（PCK：<c>res://BBT_STR/images/danmaku/soul/purple/</c>）。</summary>
internal static class DanmakuPurpleSoulAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/soul/purple";

    private static Texture2D? _heart;

    internal static Texture2D? Heart => _heart ??= Load($"{Root}/purpleheart.png");

    private static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
            return null;

        return GD.Load<Texture2D>(path);
    }
}
