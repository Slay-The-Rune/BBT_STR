using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 史莱姆的自机狙：出手那一刻看灵魂在哪、正往哪跑，按子弹要飞多久把落点往前推一截。
/// <para>
/// 不再瞄「灵魂若干秒前的位置」：那种打法灵魂站着不动也会打偏，一直跑反而躲不掉，看起来像子弹在追旧影子。
/// 这里只有一个手感参数 <c>lead</c>：0 = 打出手瞬间的位置（直线跑就会被落在身后），1 = 完全拦截（直线跑必中，变向就躲开）。
/// 黏液弹用 0.2 左右，再把前推距离封在 <see cref="BulletLeadCapPx"/>：站着不动会被打中，走一步就躲开。
/// </para>
/// </summary>
internal static class DanmakuSlimeAim
{
    /// <summary>灵魂速度取最近这段时间的平均位移。太短会被单帧抖动带偏，太长会落后于变向。</summary>
    private const float VelocitySampleSeconds = 0.12f;

    /// <summary>跳跃、戳刺的前推上限。冲刺时别把落点甩到框角。</summary>
    private const float MaxLeadPx = 96f;

    /// <summary>黏液弹的前推上限。大约一个灵魂的身位，直线跑也不会被预判到跑不掉。</summary>
    internal const float BulletLeadCapPx = 36f;

    internal static DanmakuSoul? PickSoul(DanmakuArena arena, MonsterModel enemy)
    {
        var candidates = new List<DanmakuSoul>();
        foreach (var soul in arena.Souls)
        {
            if (soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node))
                candidates.Add(soul);
        }

        return candidates.Count == 0 ? null : candidates[enemy.Rng.NextInt(0, candidates.Count)];
    }

    internal static Vector2 Velocity(DanmakuSoul soul)
    {
        var now = soul.GetTrailSampleCenter();
        var before = soul.GetTrailSampleCenterAgo(VelocitySampleSeconds);
        return (now - before) / VelocitySampleSeconds;
    }

    /// <summary>
    /// 出手瞬间算落点：现在的位置 + 速度 × 飞行时间 × <paramref name="lead"/>。
    /// 飞行时间又取决于落点多远，所以迭代两次就够收敛。
    /// </summary>
    internal static Vector2 Intercept(
        Vector2 from,
        DanmakuSoul soul,
        Func<float, float> flightSecondsForDistance,
        float lead,
        Rect2 bounds,
        float pad,
        float maxLeadPx = MaxLeadPx)
    {
        var now = soul.GetTrailSampleCenter();
        var velocity = Velocity(soul);
        var target = now;
        for (var i = 0; i < 2; i++)
        {
            var flight = flightSecondsForDistance(from.DistanceTo(target));
            var push = velocity * flight * lead;
            if (push.Length() > maxLeadPx)
                push = push.Normalized() * maxLeadPx;
            target = now + push;
        }

        return ClampInside(bounds, target, pad);
    }

    internal static Vector2 ClampInside(Rect2 bounds, Vector2 point, float pad) =>
        new(
            Mathf.Clamp(point.X, bounds.Position.X + pad, bounds.End.X - pad),
            Mathf.Clamp(point.Y, bounds.Position.Y + pad, bounds.End.Y - pad));
}
