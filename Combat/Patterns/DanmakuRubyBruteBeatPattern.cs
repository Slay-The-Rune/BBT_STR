using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=39</c> 殴打：中横带拳头从右缘活塞式捶入，<c>strike_0~5</c> 作冲击帧。
/// 拳头 3 血（<c>d≥1</c> 为 5），小弹 1 伤、Big Shot 3 伤。打碎后溅碎片并取消这一拳。
/// 怒吼不在这里，原版结算后全局 <c>d+1</c>。
/// </summary>
internal static class DanmakuRubyBruteBeatPattern
{
    internal const int PatternId = 39;

    private const int FistCount0 = 4;

    private const int FistCount1 = 6;

    private const int Hp0 = 3;

    private const int Hp1 = 5;

    private const int BigShotDamage = 3;

    private const float Speed0 = 280f;

    private const float Speed1 = 380f;

    private const float DepthFraction = 0.56f;

    private const float HoldSeconds = 0.06f;

    private const float GapSeconds0 = 0.34f;

    private const float GapSeconds1 = 0.18f;

    private static readonly Vector2 FistSize = new(40f, 48f);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "brute", session => RunAsync(session, damagePerBullet, hard: false));

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuRubySession.Run(enemy, "brute", session => RunAsync(session, damagePerBullet, hard: true));

    private static async Task RunAsync(DanmakuRubySession session, int damage, bool hard)
    {
        var count = hard
            ? session.ScaleCount(FistCount1, FistCount0)
            : session.ScaleCount(FistCount0, 3);
        var band = DanmakuRubyLanes.Mid(session.Bounds);
        var speed = hard ? Speed1 : Speed0;
        var hp = hard ? Hp1 : Hp0;
        var gap = session.ScaleInterval(hard ? GapSeconds1 : GapSeconds0);

        for (var i = 0; i < count; i++)
        {
            if (!session.Active)
                return;

            var y = DanmakuRubyLanes.SpreadY(band, i % 2, 2, 30f);
            if (!await PunchAsync(session, damage, y, speed, hp))
                return;

            if (i + 1 < count && !await session.WaitAsync(gap))
                return;
        }
    }

    private static async Task<bool> PunchAsync(
        DanmakuRubySession session,
        int damage,
        float y,
        float speed,
        int hp)
    {
        var bounds = session.Bounds;
        var startX = bounds.End.X + 16f;
        var endX = Mathf.Lerp(bounds.End.X, bounds.Position.X, DepthFraction);
        var bullet = session.SpawnHit(new Vector2(startX, y), FistSize, Vector2.Zero, damage);
        if (bullet == null)
            return session.Active;

        var fist = session.Sprite(DanmakuRubyArt.MawlerStrike(0), FistSize, new Color(1f, 0.72f, 0.62f), "Fist");
        var visual = new Control
        {
            Name = "FistHit",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = FistSize,
        };
        var target = session.Target(visual, new Vector2(startX, y), FistSize, hp);
        target.SmallDamage = 1;
        target.BigDamage = BigShotDamage;

        bullet.Velocity = Vector2.Zero;
        var broken = false;
        if (!await SlideAsync(session, bullet, fist, target, endX, y, -speed))
            return false;

        broken = !target.Alive;
        if (!broken && !await session.WaitAsync(HoldSeconds))
            return false;

        if (!broken && target.Alive)
        {
            if (!await SlideAsync(session, bullet, fist, target, startX + 30f, y, speed * 1.35f))
                return false;
            broken = !target.Alive;
        }

        if (broken)
            session.Burst(target.Center, new Color(1f, 0.45f, 0.35f), 7);

        session.RemoveBullet(bullet);
        fist.Dispose();
        target.Dispose();
        return session.Active;
    }

    private static async Task<bool> SlideAsync(
        DanmakuRubySession session,
        DanmakuBullet bullet,
        DanmakuRubySprite fist,
        DanmakuYellowTarget target,
        float goalX,
        float y,
        float signedSpeed)
    {
        var frame = 0;
        while (session.Active && target.Alive)
        {
            var center = session.BulletCenter(bullet);
            if (signedSpeed < 0f && center.X <= goalX)
                break;
            if (signedSpeed > 0f && center.X >= goalX)
                break;

            var dt = await session.NextFrameAsync();
            if (dt == null)
                return false;

            frame++;
            var nextX = center.X + signedSpeed * dt.Value;
            if (signedSpeed < 0f)
                nextX = Mathf.Max(nextX, goalX);
            else
                nextX = Mathf.Min(nextX, goalX);

            var next = new Vector2(nextX, y);
            bullet.Position = next - bullet.HitboxSize * 0.5f;
            bullet.Velocity = Vector2.Zero;
            fist.Place(next);
            fist.SetTexture(DanmakuRubyArt.MawlerStrike((frame / 3) % DanmakuMawlerStrikeBullet.FrameCount));
            target.Center = next;
            target.Place();
            session.BeginShotScan();
            session.Offer(target);
        }

        return session.Active;
    }
}
