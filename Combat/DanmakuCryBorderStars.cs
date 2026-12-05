using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>仪式兽招式共用的边框星：贴当前框边，按招式选择滚屏、上下边和擦弹值。</summary>
internal static class DanmakuCryBorderStars
{
    internal const float MaxDiameterPx = DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx;

    internal static void Spawn(DanmakuBulletField field, Rect2 bounds, MonsterModel enemy, int damage,
        bool includeTop = true, bool includeBottom = true, bool followsWorld = true, float grazePoints = 0f)
    {
        foreach (var star in Layout(bounds.Size, includeTop, includeBottom))
        {
            var center = new Vector2(bounds.Position.X + star.X,
                (star.Bottom ? bounds.End.Y : bounds.Position.Y) + star.Inset);
            field.Spawn(DanmakuCeremonialBeastCryStarBullet.Create(
                DanmakuCeremonialBeastCryStarKind.Border,
                center,
                DanmakuOrangeSoulGameplay.VisualFakeCamXDr,
                0f, 0f, 0f, 0f,
                damage, enemy,
                followsWorld: followsWorld,
                extentPx: star.Diameter,
                borderBottom: star.Bottom,
                borderInset: star.Inset,
                borderXFraction: star.X / Mathf.Max(1f, bounds.Size.X),
                grazePoints: grazePoints), enemy, "beast.border.star");
        }
    }

    internal readonly record struct Star(float X, float Inset, float Diameter, bool Bottom);

    internal static IEnumerable<Star> Layout(Vector2 interiorSize, bool includeTop = true, bool includeBottom = true)
    {
        var width = Mathf.Max(1f, interiorSize.X);
        for (var edge = 0; edge < 2; edge++)
        {
            if (edge == 0 ? !includeTop : !includeBottom)
                continue;
            var x = 0f;
            var i = 0;
            while (x < width && i < 480)
            {
                var salt = edge * 10007 + i * 31 + 5;
                var radius = RadiusFor(salt);
                var step = Mathf.Max(20f, radius * 1.15f);
                var cx = x + radius * 0.42f;
                var jitter = (Hash01(salt + 9) - 0.5f) * radius * 0.18f;
                yield return new Star(cx, jitter, radius * 2f, edge == 1);

                if (Hash01(salt + 4) > 0.38f)
                {
                    var outer = Mathf.Clamp(RadiusFor(salt + 97) * 0.7f, 14f, MaxDiameterPx * 0.5f);
                    var inset = jitter + (edge == 0 ? -1f : 1f) * radius * 0.62f;
                    var ox = cx + (Hash01(salt + 6) - 0.5f) * radius * 0.8f;
                    yield return new Star(ox, inset, Mathf.Clamp(outer * 2f, 36f, MaxDiameterPx), edge == 1);
                }
                x += step;
                i++;
            }
        }
    }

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

    private static float Hash01(int salt)
    {
        var n = (uint)salt * 747796405u + 2891336453u;
        n = ((n >> ((int)(n >> 28) + 4)) ^ n) * 277803737u;
        n = (n >> 22) ^ n;
        return (n & 0xFFFFFF) / 16777215f;
    }
}
