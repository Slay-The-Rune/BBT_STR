using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 第五章橙魂原作精灵（<c>res://BBT_STR/images/danmaku/soul/orange/</c>）。
/// 文件名与 data.win 导出一致，显示时再按 2 倍对齐现有 40×40 魂图。
/// </summary>
internal static class DanmakuOrangeSoulAssets
{
    internal const string Root = "res://BBT_STR/images/danmaku/soul/orange";

    /// <summary>GameMaker <c>c_orange</c>（<c>#FF8000</c>）。白心乘这个颜色。</summary>
    /// <summary>GameMaker <c>c_orange</c> = 4235519（BGR 0x40A0FF），即 RGB(255, 160, 64)。原作心和残影的 <c>image_blend</c>。</summary>
    internal static readonly Color GmOrange = Color.Color8(255, 160, 64);

    /// <summary>GameMaker <c>c_yellow</c>。</summary>
    internal static readonly Color GmYellow = Color.Color8(255, 255, 0);

    /// <summary><c>merge_color(c_yellow, c_orange, 0.5)</c>，蓄力槽。</summary>
    internal static readonly Color ChargeSlot = GmYellow.Lerp(GmOrange, 0.5f);

    /// <summary>脚下影子 <c>#593320</c>。</summary>
    internal static readonly Color ShadowTint = Color.Color8(0x59, 0x33, 0x20);

    /// <summary><c>merge_color(c_aqua, c_blue, 0.5)</c>，落地水花。</summary>
    internal static readonly Color SplashTint = new(0f, 0.5f, 1f, 1f);

    internal const float PixelScale = 2f;

    internal const float HeartSourceSize = 20f;

    private static readonly Dictionary<string, Texture2D?> Cache = new();

    internal static Texture2D? HeartWhite(int frame) => LoadFrame("spr_orangeheart_white", frame, 2);

    internal static Texture2D? Outline(int frame) => LoadFrame("spr_orangeheart_outline", frame, 2);

    internal static Texture2D? Dash(int frame) => LoadFrame("spr_orangeheart_dash", frame, 3);

    internal static Texture2D? ChargeOrb => Load($"{Root}/spr_yheart_charge_0.png");

    internal static Texture2D? Shadow => Load($"{Root}/spr_seth_shadow_0.png");

    internal static Texture2D? Sparkle(int frame) => LoadFrame("spr_bellsparkle", frame, 4);

    internal static Texture2D? Ripple(int frame) => LoadFrame("spr_rouxls_ripple", frame, 2);

    internal static Texture2D? Pixel => Load($"{Root}/spr_pxwhite_0.png");

    internal static Texture2D? ThrashSlash(int frame) => LoadFrame("spr_thrash_slash", frame, 3);

    internal static Texture2D? ExplosiveShockwave(int frame) => LoadFrame("spr_explosive_shockwave", frame, 6);

    internal static Texture2D? BattleBg(int frame) => LoadFrame("spr_battlebg_tiny", frame, 2);

    internal static bool HasWhiteHeart => HeartWhite(0) != null;

    private static Texture2D? LoadFrame(string name, int frame, int count)
    {
        var index = ((frame % count) + count) % count;
        return Load($"{Root}/{name}_{index}.png");
    }

    private static Texture2D? Load(string path)
    {
        if (Cache.TryGetValue(path, out var cached))
            return cached != null && GodotObject.IsInstanceValid(cached) ? cached : null;

        if (!ResourceLoader.Exists(path))
        {
            Cache[path] = null;
            return null;
        }

        var texture = GD.Load<Texture2D>(path);
        Cache[path] = texture;
        return texture;
    }
}
