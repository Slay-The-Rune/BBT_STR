using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=37</c> 大力挥舞。<c>spr_whiteax2</c> 两帧无柄大斧从框外相向进入，
/// 抬起后在顶上停一拍再落下。落下仍然快。d≥1 是沉的强震，斧身只轻轻颤。
/// </summary>
internal static class DanmakuRubyRaiderHeavySwingPattern
{
    internal const int PatternId = 37;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, strongShake: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, strongShake: true);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, bool strongShake) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            _ = arena;
            _ = TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f));
            var left = Spawn(field, enemy, bounds, fromLeft: true, damagePerBullet, strongShake, shakes: true);
            var right = Spawn(field, enemy, bounds, fromLeft: false, damagePerBullet, strongShake, shakes: false);
            if (left == null || right == null)
                return;

            if (!await DanmakuRubyRaiderSession.WaitWhile(
                    enemy,
                    field,
                    () => field.AnyUnconsumed(bullet => ReferenceEquals(bullet, left) || ReferenceEquals(bullet, right)),
                    6.5f))
                return;

            await DanmakuRubyRaiderSession.Wait(enemy, field, DanmakuRubyRaiderPace.HeavyTailSeconds);
        });

    private static DanmakuBullet? Spawn(
        DanmakuBulletField field,
        MonsterModel enemy,
        Rect2 bounds,
        bool fromLeft,
        int damage,
        bool strongShake,
        bool shakes)
    {
        var margin = 72f;
        var midY = bounds.Position.Y + bounds.Size.Y * 0.58f;
        var topY = bounds.Position.Y + bounds.Size.Y * 0.14f;
        var slamY = bounds.Position.Y + bounds.Size.Y + 36f;
        var leftX = bounds.Position.X;
        var rightX = bounds.Position.X + bounds.Size.X;
        Vector2 start;
        Vector2 enter;
        Vector2 lift;
        if (fromLeft)
        {
            start = new Vector2(leftX - margin, midY);
            enter = new Vector2(leftX + bounds.Size.X * 0.16f, midY);
            lift = new Vector2(leftX + bounds.Size.X * 0.40f, topY);
        }
        else
        {
            start = new Vector2(rightX + margin, midY);
            enter = new Vector2(rightX - bounds.Size.X * 0.16f, midY);
            lift = new Vector2(rightX - bounds.Size.X * 0.40f, topY);
        }

        var axe = DanmakuRubyRaiderBullets.CreateHeavyAxe(
            start,
            enter,
            lift,
            new Vector2(lift.X, slamY),
            damage,
            fromLeft,
            strongShake,
            shakes);
        return field.SpawnAt(axe, enemy, "ruby.heavy-swing.axe", fromLeft ? 0u : 1u);
    }
}
