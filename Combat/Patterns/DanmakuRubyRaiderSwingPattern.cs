using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=36</c> 挥舞。小柄白斧 <c>spr_ruby_axe_handled</c> 从劫掠者斧侧掷进框，
/// 按 <c>obj_axebullet</c> 向左初速、向右重力划开口朝右的弧，飞过可玩区右缘后消失。
/// d=0 三挥，d≥1 四挥且间隔更短，精灵相同。
/// 规格 tip <c>e16143379290ccf05fe80b98464bf46453d7c8c5</c>。
/// </summary>
internal static class DanmakuRubyRaiderSwingPattern
{
    internal const int PatternId = 36;

    /// <summary>与其它 Deltarune 移植相同的框高参考（<see cref="DanmakuKnightToothBullet.DrBoxPx"/>）。</summary>
    private const float DrBoxPx = DanmakuKnightToothBullet.DrBoxPx;

    /// <summary>
    /// 原作 <c>x &gt;= view_x + 700</c> 才销毁。640 宽画面的右缘大约在 +640，多出去 60px。
    /// 这里把可玩区右缘当成那条边。
    /// </summary>
    private const float DestroyPastEdgeDr = 60f;

    /// <summary>
    /// 最左初速回到抛出点约 4.7 秒（比例尺在速度和加速度里约掉），再飞过右缘。上限只防卡死。
    /// </summary>
    private const float FlightCapSeconds = 6.5f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, swings: 3, gapSeconds: 0.42f);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, swings: 4, gapSeconds: 0.16f);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, int swings, float gapSeconds) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            _ = arena;
            if (!await DanmakuRubyRaiderSession.Wait(enemy, field, 0.12f))
                return;

            var origin = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            var scale = bounds.Size.Y / DrBoxPx;
            var (spawn, destroyX) = SpawnAndDestroy(bounds, origin, scale);
            for (var i = 0; i < swings; i++)
            {
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return;

                TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.12f));
                DanmakuCombatSounds.PlayWideSlashLow();
                var axe = DanmakuRubyRaiderBullets.CreateSwingAxe(spawn, scale, destroyX, damagePerBullet);
                if (field.Spawn(axe, enemy) == null)
                    return;

                if (!await DanmakuRubyRaiderSession.WaitWhile(
                        enemy,
                        field,
                        () => field.AnyUnconsumed(bullet => ReferenceEquals(bullet, axe)),
                        FlightCapSeconds))
                    return;

                if (i + 1 < swings && !await DanmakuRubyRaiderSession.Wait(enemy, field, gapSeconds))
                    return;
            }
        });

    /// <summary>
    /// 原作出生在 <c>view_x + 540</c>、<c>battlesolid.y</c>。这里改到斧手朝框的一侧（可玩区右缘），
    /// 竖直仍用框心，初速自己带上下散布。出生点必须在销毁线左边，否则第一帧就会被删掉。
    /// </summary>
    private static (Vector2 Spawn, float DestroyX) SpawnAndDestroy(Rect2 bounds, Vector2? origin, float scale)
    {
        var right = bounds.Position.X + bounds.Size.X;
        var destroyX = right + DestroyPastEdgeDr * Mathf.Max(scale, 0.01f);
        var spawnX = right + 8f;
        if (origin is { } from && from.X > bounds.GetCenter().X)
            spawnX = Mathf.Clamp(from.X, right, destroyX - 16f);

        if (spawnX > destroyX - 8f)
            spawnX = destroyX - 16f;

        return (new Vector2(spawnX, bounds.GetCenter().Y), destroyX);
    }
}
