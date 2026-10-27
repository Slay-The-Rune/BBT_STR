using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 边框装饰：战斗框上下缘的四芒星，大小不一，最大不超过 3 倍魂高（120px）。
/// 相对战斗框完全静止。一次建好，不再每帧改位置、旋转或材质，避免滚屏时一卡一卡。
/// 不是子弹，没有伤害，也没有蓝锯齿。
/// </summary>
internal static class DanmakuCryBorderStars
{
    internal const float MaxDiameterPx = DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx;

    private static readonly Color SmallCyan = new(0.42f, 0.86f, 1f, 0.9f);

    private static readonly Color LargeCyan = new(0.78f, 1f, 1f, 1f);

    /// <summary>
    /// 中心点加八个外点的三角扇。Godot 4.5 的 <c>Polygons</c> 是 <c>Array</c>，
    /// 每一项是一颗三角形的顶点下标，不是一条摊平的 <c>int[]</c>。
    /// </summary>
    private static readonly Godot.Collections.Array StarFan = CreateFan();

    internal static Node2D Create(Node parent, Vector2 interiorSize)
    {
        var root = new Node2D
        {
            Name = "CryBorderStars",
            ZAsRelative = true,
            ZIndex = 1,
        };
        parent.AddChildSafely(root);

        var width = Mathf.Max(1f, interiorSize.X);
        var height = Mathf.Max(1f, interiorSize.Y);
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
                AddStar(root, new Vector2(cx, cy), radius, salt);

                if (Hash01(salt + 4) > 0.38f)
                {
                    var outer = Mathf.Clamp(RadiusFor(salt + 97) * 0.7f, 14f, MaxDiameterPx * 0.5f);
                    var outY = edge == 0 ? cy - radius * 0.62f : cy + radius * 0.62f;
                    var ox = cx + (Hash01(salt + 6) - 0.5f) * radius * 0.8f;
                    AddStar(root, new Vector2(ox, outY), outer, salt + 2);
                }

                x += step;
                i++;
            }
        }

        return root;
    }

    private static void AddStar(Node parent, Vector2 center, float radius, int salt)
    {
        var poly = new Polygon2D
        {
            Color = ColorFor(salt, radius),
            Polygon = StarPoints(radius),
            Polygons = StarFan,
            Position = center,
        };
        parent.AddChildSafely(poly);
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

    private static Color ColorFor(int salt, float radius)
    {
        var t = Mathf.Clamp(radius / (MaxDiameterPx * 0.5f), 0f, 1f);
        var color = SmallCyan.Lerp(LargeCyan, t);
        var shift = (Hash01(salt + 13) - 0.5f) * 0.08f;
        color.R = Mathf.Clamp(color.R + shift, 0f, 1f);
        return color;
    }

    private static Vector2[] StarPoints(float radius)
    {
        var inner = radius * 0.34f;
        var pts = new Vector2[9];
        pts[0] = Vector2.Zero;
        for (var i = 0; i < 8; i++)
        {
            var ang = -Mathf.Pi * 0.5f + i * Mathf.Pi * 0.25f;
            var r = (i & 1) == 0 ? radius : inner;
            pts[i + 1] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
        }

        return pts;
    }

    private static Godot.Collections.Array CreateFan()
    {
        var fan = new Godot.Collections.Array();
        for (var i = 1; i <= 8; i++)
        {
            var next = i == 8 ? 1 : i + 1;
            fan.Add(new int[] { 0, i, next });
        }

        return fan;
    }

    private static float Hash01(int salt)
    {
        var n = (uint)salt * 747796405u + 2891336453u;
        n = ((n >> ((int)(n >> 28) + 4)) ^ n) * 277803737u;
        n = (n >> 22) ^ n;
        return (n & 0xFFFFFF) / 16777215f;
    }
}
