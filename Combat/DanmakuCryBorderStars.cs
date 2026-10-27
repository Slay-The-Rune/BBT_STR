using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 边框装饰：战斗框上下缘的四芒星，大小不一，最大不超过 3 倍魂高（120px）。
/// 贴图和青色加色跟中带死亡粒子同一张，共用一张加色材质。一次建好，不再每帧改位置或材质。
/// 相对战斗框完全静止。不是子弹，没有伤害，也没有蓝锯齿。
/// </summary>
internal static class DanmakuCryBorderStars
{
    internal const float MaxDiameterPx = DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx;

    private static readonly Color Cyan = DanmakuCeremonialBeastDeathStarBullet.CyanTint;

    private static CanvasItemMaterial? _additive;

    internal static Node2D Create(Node parent, Vector2 interiorSize)
    {
        var root = new Node2D
        {
            Name = "CryBorderStars",
            ZAsRelative = true,
            ZIndex = 1,
        };
        parent.AddChildSafely(root);

        var texture = LoadTexture();
        if (texture == null)
            return root;

        var native = Mathf.Max(texture.GetSize().X, texture.GetSize().Y);
        if (native < 1f)
            native = 1f;

        var width = Mathf.Max(1f, interiorSize.X);
        var height = Mathf.Max(1f, interiorSize.Y);
        var material = Additive();
        for (var edge = 0; edge < 2; edge++)
        {
            var x = 0f;
            var i = 0;
            while (x < width && i < 480)
            {
                var salt = edge * 10007 + i * 31 + 5;
                var radius = RadiusFor(salt);
                var step = Mathf.Max(20f, radius * 1.15f);
                var cx = x + radius * 0.42f;
                var jitter = (Hash01(salt + 9) - 0.5f) * radius * 0.18f;
                var cy = edge == 0 ? jitter : height + jitter;
                AddStar(root, texture, material, native, new Vector2(cx, cy), radius * 2f);

                if (Hash01(salt + 4) > 0.38f)
                {
                    var outer = Mathf.Clamp(RadiusFor(salt + 97) * 0.7f, 14f, MaxDiameterPx * 0.5f);
                    var outY = edge == 0 ? cy - radius * 0.62f : cy + radius * 0.62f;
                    var ox = cx + (Hash01(salt + 6) - 0.5f) * radius * 0.8f;
                    AddStar(root, texture, material, native, new Vector2(ox, outY), outer * 2f);
                }

                x += step;
                i++;
            }
        }

        return root;
    }

    private static void AddStar(
        Node parent,
        Texture2D texture,
        CanvasItemMaterial material,
        float native,
        Vector2 center,
        float diameter)
    {
        diameter = Mathf.Clamp(diameter, 36f, MaxDiameterPx);
        parent.AddChildSafely(new Sprite2D
        {
            Texture = texture,
            Centered = true,
            Position = center,
            Scale = Vector2.One * (diameter / native),
            Modulate = Cyan,
            Material = material,
        });
    }

    /// <summary>直径 36–120。散列拉开，大星占得够多，不会收成一排一样大的小点。</summary>
    private static float RadiusFor(int salt)
    {
        var t = Hash01(salt);
        float diameter;
        if (t < 0.32f)
            diameter = Mathf.Lerp(36f, 62f, t / 0.32f);
        else if (t < 0.66f)
            diameter = Mathf.Lerp(62f, 96f, (t - 0.32f) / 0.34f);
        else
            diameter = Mathf.Lerp(96f, MaxDiameterPx, (t - 0.66f) / 0.34f);

        return Mathf.Clamp(diameter, 36f, MaxDiameterPx) * 0.5f;
    }

    private static Texture2D? LoadTexture()
    {
        var path = DanmakuCeremonialBeastDeathStarBullet.TexturePath;
        if (!ResourceLoader.Exists(path))
            return null;

        return GD.Load<Texture2D>(path);
    }

    private static CanvasItemMaterial Additive()
    {
        _additive ??= new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            LightMode = CanvasItemMaterial.LightModeEnum.Unshaded,
        };
        return _additive;
    }

    private static float Hash01(int salt)
    {
        var n = (uint)salt * 747796405u + 2891336453u;
        n = ((n >> ((int)(n >> 28) + 4)) ^ n) * 277803737u;
        n = (n >> 22) ^ n;
        return (n & 0xFFFFFF) / 16777215f;
    }
}
